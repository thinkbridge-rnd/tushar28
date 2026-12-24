import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom, forkJoin } from 'rxjs';
import { ApiError } from '../../../core/http/api-error';
import { NewQuote, Quote } from '../../../core/models/quote.model';
import { QuotesApi } from './quotes-api';

export const PAGE_SIZE = 6;
/** Wait for a pause in typing, so each keystroke isn't a request. */
export const SEARCH_DELAY_MS = 300;
const SEARCH_STORAGE_KEY = 'quotehub.search';

export type LoadStatus = 'loading' | 'ready' | 'error';
/** Server validation messages per form field, from a 400 ValidationProblem. */
export type QuoteFieldErrors = Partial<Record<keyof NewQuote, string[]>>;
/** On failure: field errors go next to their field; `message` (if any) is for the whole form. */
export type AddResult = { ok: true } | { ok: false; fieldErrors: QuoteFieldErrors; message: string | null };
export type RemoveResult = { outcome: 'deleted' | 'already-gone' } | { outcome: 'failed'; message: string };

/**
 * Holds the current page of quotes from the API, the search term, and request state.
 * Components only read signals and call methods; they never touch HttpClient.
 */
@Injectable({ providedIn: 'root' })
export class QuoteStore {
  private readonly api = inject(QuotesApi);

  private readonly _quotes = signal<Quote[]>([]);
  private readonly _page = signal(1);
  private readonly _hasNextPage = signal(false);
  private readonly _status = signal<LoadStatus>('loading');
  private readonly _hasLoaded = signal(false);
  private readonly _loadError = signal('');
  private readonly _searchTerm = signal(readSavedSearch());
  private readonly _appliedSearch = signal('');
  private readonly _saving = signal(false);
  private readonly _deletingIds = signal<ReadonlySet<number>>(new Set());

  /** Quotes on the current page (at most PAGE_SIZE), newest first. */
  readonly quotes = this._quotes.asReadonly();
  readonly page = this._page.asReadonly();
  readonly hasNextPage = this._hasNextPage.asReadonly();
  readonly hasPreviousPage = computed(() => this._page() > 1);
  readonly status = this._status.asReadonly();
  /** True once any page has loaded, so later reloads keep the grid instead of flashing a skeleton. */
  readonly hasLoaded = this._hasLoaded.asReadonly();
  readonly loadError = this._loadError.asReadonly();
  /** What is in the search box. */
  readonly searchTerm = this._searchTerm.asReadonly();
  /** The search the quotes on screen are the answer to; behind searchTerm while loading. */
  readonly appliedSearch = this._appliedSearch.asReadonly();
  readonly saving = this._saving.asReadonly();
  readonly deletingIds = this._deletingIds.asReadonly();

  /** Side effect: remember the search term across reloads. */
  private readonly persistSearch = effect(() => {
    const term = this._searchTerm();
    try {
      localStorage.setItem(SEARCH_STORAGE_KEY, term);
    } catch {
      // Storage blocked (private mode): search still works for this session.
    }
  });

  /** Incremented per load; a response whose number is no longer current is dropped. */
  private loadSequence = 0;
  private requestedPage = 1;
  private searchTimer: ReturnType<typeof setTimeout> | undefined;

  async loadPage(page: number): Promise<void> {
    const sequence = ++this.loadSequence;
    this.requestedPage = page;
    const search = this._searchTerm().trim();
    this._status.set('loading');
    try {
      const [quotes, hasNextPage] = await firstValueFrom(
        forkJoin([this.api.getPage(page, PAGE_SIZE, search), this.api.hasQuoteAt(page * PAGE_SIZE, search)]),
      );
      if (sequence !== this.loadSequence) return; // a newer load started; ignore this one
      if (quotes.length === 0 && page > 1) {
        // The page emptied (e.g. its last quote was deleted): show the one before it.
        return this.loadPage(page - 1);
      }
      this._quotes.set(quotes);
      this._page.set(page);
      this._appliedSearch.set(search);
      this._hasNextPage.set(hasNextPage);
      this._hasLoaded.set(true);
      this._status.set('ready');
    } catch (error) {
      if (sequence !== this.loadSequence) return;
      this._loadError.set(describeError(error));
      this._status.set('error');
    }
  }

  retry(): Promise<void> {
    return this.loadPage(this.requestedPage);
  }

  nextPage(): Promise<void> {
    return this.loadPage(this._page() + 1);
  }

  previousPage(): Promise<void> {
    return this.loadPage(Math.max(1, this._page() - 1));
  }

  /** Searches all quotes, from page 1. Clearing the box takes effect at once. */
  setSearchTerm(term: string): void {
    if (term === this._searchTerm()) return;
    this._searchTerm.set(term);
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => void this.loadPage(1), term.trim() ? SEARCH_DELAY_MS : 0);
  }

  /**
   * POST, then show page 1, where the API puts the newest quote.
   * Values are trimmed first: the API's [StringLength] counts the RAW string, so " x…x " with
   * 1000 characters inside would be rejected although Quote.Create would accept it trimmed.
   * Validation (both fields required, length limits) belongs to the form; the API re-checks it.
   */
  async add(input: NewQuote): Promise<AddResult> {
    if (this._saving()) return { ok: false, fieldErrors: {}, message: 'A quote is already being saved.' };
    const quote: NewQuote = { author: input.author.trim(), text: input.text.trim() };

    this._saving.set(true);
    try {
      await firstValueFrom(this.api.create(quote));
    } catch (error) {
      return { ok: false, ...splitAddError(error) };
    } finally {
      this._saving.set(false);
    }
    clearTimeout(this.searchTimer);
    this._searchTerm.set(''); // the new quote is on page 1; make sure a search doesn't hide it
    void this.loadPage(1);
    return { ok: true };
  }

  /** The card is removed only after the API confirms (204), by reloading the page. */
  async remove(id: number): Promise<RemoveResult> {
    if (this._deletingIds().has(id)) return { outcome: 'failed', message: 'Already deleting this quote.' };
    this.setDeleting(id, true);
    try {
      let result: RemoveResult;
      try {
        await firstValueFrom(this.api.delete(id));
        result = { outcome: 'deleted' };
      } catch (error) {
        if (error instanceof ApiError && error.kind === 'unauthorized') {
          // DELETE needs sign-in; the list is public. Say so, and stay on the list.
          return { outcome: 'failed', message: 'Sign in to delete quotes.' };
        }
        if (error instanceof ApiError && error.kind === 'forbidden') {
          return { outcome: 'failed', message: 'You can only delete quotes you added.' };
        }
        if (!(error instanceof ApiError && error.kind === 'not-found')) {
          return { outcome: 'failed', message: describeError(error) };
        }
        result = { outcome: 'already-gone' }; // deleted elsewhere: the goal is met
      }
      // Reload so the next quote moves up into the gap; the card stays (busy) until then.
      await this.loadPage(this._page());
      return result;
    } finally {
      this.setDeleting(id, false);
    }
  }

  private setDeleting(id: number, deleting: boolean): void {
    this._deletingIds.update((ids) => {
      const next = new Set(ids);
      if (deleting) next.add(id);
      else next.delete(id);
      return next;
    });
  }
}

function readSavedSearch(): string {
  try {
    return localStorage.getItem(SEARCH_STORAGE_KEY) ?? '';
  } catch {
    return '';
  }
}

/**
 * The sentence to show for a failed request. HTTP failures arrive as ApiError
 * (apiErrorInterceptor), whose message is already written for the user.
 */
export function describeError(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Please try again.';
}

/**
 * POST /api/quotes 400: ApiError.fieldErrors, keys already camelCased by the interceptor
 * (the API sends "Author" / "Text"). A key that is not a form field is shown as a
 * form-level message instead of being lost.
 */
function splitAddError(error: unknown): { fieldErrors: QuoteFieldErrors; message: string | null } {
  if (error instanceof ApiError && error.kind === 'unauthorized') {
    // POST needs sign-in; the list is public. Shown in the dialog, which stays open.
    return { fieldErrors: {}, message: 'Sign in to add quotes.' };
  }
  if (!(error instanceof ApiError && error.kind === 'validation')) {
    return { fieldErrors: {}, message: describeError(error) };
  }
  const fieldErrors: QuoteFieldErrors = {};
  const unmatched: string[] = [];
  for (const [field, messages] of Object.entries(error.fieldErrors)) {
    if (field === 'author' || field === 'text') fieldErrors[field] = [...messages];
    else unmatched.push(...messages);
  }
  return { fieldErrors, message: unmatched.length > 0 ? unmatched.join(' ') : null };
}
