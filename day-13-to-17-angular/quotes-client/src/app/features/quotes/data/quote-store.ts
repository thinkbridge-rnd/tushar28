import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom, forkJoin } from 'rxjs';
import { NewQuote, Quote } from '../../../core/models/quote.model';
import { QuotesApi } from './quotes-api';

export const PAGE_SIZE = 6;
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
  readonly searchTerm = this._searchTerm.asReadonly();
  readonly saving = this._saving.asReadonly();
  readonly deletingIds = this._deletingIds.asReadonly();

  /**
   * Derived from two signals: re-evaluates when the page of quotes changes (load/add/delete)
   * or when the search term changes. The API has no search parameter, so this filters
   * the quotes on the current page only.
   */
  readonly filteredQuotes = computed<Quote[]>(() => {
    const term = this._searchTerm().trim().toLowerCase();
    const quotes = this._quotes();
    if (!term) return quotes;
    return quotes.filter(
      (q) => q.text.toLowerCase().includes(term) || q.author.toLowerCase().includes(term),
    );
  });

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

  async loadPage(page: number): Promise<void> {
    const sequence = ++this.loadSequence;
    this.requestedPage = page;
    this._status.set('loading');
    try {
      const [quotes, hasNextPage] = await firstValueFrom(
        forkJoin([this.api.getPage(page, PAGE_SIZE), this.api.hasQuoteAt(page * PAGE_SIZE)]),
      );
      if (sequence !== this.loadSequence) return; // a newer load started; ignore this one
      if (quotes.length === 0 && page > 1) {
        // The page emptied (e.g. its last quote was deleted): show the one before it.
        return this.loadPage(page - 1);
      }
      this._quotes.set(quotes);
      this._page.set(page);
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

  setSearchTerm(term: string): void {
    this._searchTerm.set(term);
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
        if (!(error instanceof HttpErrorResponse && error.status === 404)) {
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

/** Turns an HTTP failure into a sentence a user can act on. */
export function describeError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Something went wrong. Please try again.';
  if (isUnreachable(error)) return "Can't reach the Quotes API. Check that it's running, then try again.";
  if (error.status === 400 && isValidationProblem(error.error)) {
    return Object.values(error.error.errors).flat().join(' ');
  }
  if (error.status >= 500) return `The Quotes API failed (${error.status}). Please try again.`;
  return `Request failed (${error.status}).`;
}

/**
 * The API never answered. Direct calls report status 0; gateways report 502/503/504; the
 * Angular dev proxy reports a bare text/plain 500. The API's own 5xx errors always carry
 * an application/problem+json body (its ExceptionMiddleware), so those are not this case.
 */
function isUnreachable(error: HttpErrorResponse): boolean {
  if (error.status === 0 || error.status === 502 || error.status === 503 || error.status === 504) return true;
  const contentType = error.headers.get('Content-Type') ?? '';
  return error.status === 500 && !contentType.includes('application/problem+json');
}

/**
 * POST /api/quotes 400s are ValidationProblem bodies keyed by the C# property name:
 * { "errors": { "Author": [...], "Text": [...] } } (PascalCase, checked against the real API).
 * Keys are matched case-insensitively so a camelCase serializer change doesn't drop them;
 * a key that is not a form field is shown as a form-level message instead of being lost.
 */
function splitAddError(error: unknown): { fieldErrors: QuoteFieldErrors; message: string | null } {
  if (!(error instanceof HttpErrorResponse && error.status === 400 && isValidationProblem(error.error))) {
    return { fieldErrors: {}, message: describeError(error) };
  }
  const fieldErrors: QuoteFieldErrors = {};
  const unmatched: string[] = [];
  for (const [key, messages] of Object.entries(error.error.errors)) {
    const field = key.toLowerCase();
    if (field === 'author' || field === 'text') fieldErrors[field] = messages;
    else unmatched.push(...messages);
  }
  return { fieldErrors, message: unmatched.length > 0 ? unmatched.join(' ') : null };
}

interface ValidationProblem {
  errors: Record<string, string[]>;
}

function isValidationProblem(body: unknown): body is ValidationProblem {
  return (
    typeof body === 'object' &&
    body !== null &&
    'errors' in body &&
    typeof (body as { errors: unknown }).errors === 'object' &&
    (body as { errors: unknown }).errors !== null
  );
}
