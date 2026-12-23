import { DestroyRef, Injectable, computed, inject, signal, untracked } from '@angular/core';
import { Subscription } from 'rxjs';
import { ApiError } from '../../../core/http/api-error';
import { Quote } from '../../../core/models/quote.model';
import { QuoteStore, describeError } from './quote-store';
import { QuotesApi } from './quotes-api';

/** One value per request. A union, so "loading with an old quote" or "error with data" can't exist. */
export type DetailState =
  | { status: 'loading' }
  | { status: 'ready'; quote: Quote }
  | { status: 'not-found' }
  | { status: 'error'; message: string }
  | { status: 'unauthorized' };

/** The API's route is /api/quotes/{id:int}: a C# int, so nothing above this can match it. */
const MAX_INT32 = 2_147_483_647;

/**
 * State of the quote detail page, /quotes/:id, backed by GET /api/quotes/{id}.
 *
 * Not providedIn: 'root'. QuoteDetailPageComponent provides it, so each visit gets a fresh store
 * that is destroyed (and its request cancelled) when the page is left.
 */
@Injectable()
export class QuoteDetailStore {
  private readonly api = inject(QuotesApi);
  private readonly list = inject(QuoteStore);

  private readonly _quoteId = signal(NaN);
  private readonly _state = signal<DetailState>({ status: 'loading' });

  /** The parsed id; NaN when the route param isn't a usable id. */
  readonly quoteId = this._quoteId.asReadonly();
  readonly validId = computed(() => !Number.isNaN(this._quoteId()));
  readonly state = this._state.asReadonly();
  readonly status = computed(() => this._state().status);

  readonly loading = computed(() => this.status() === 'loading');
  readonly notFound = computed(() => this.status() === 'not-found');
  readonly unauthorized = computed(() => this.status() === 'unauthorized');
  readonly error = computed(() => {
    const s = this._state();
    return s.status === 'error' ? s.message : null;
  });
  readonly quote = computed(() => {
    const s = this._state();
    return s.status === 'ready' ? s.quote : null;
  });

  /** Previous / Next walk the cards the user was looking at. Opened from a link: both null. */
  private readonly listIndex = computed(() =>
    this.list.filteredQuotes().findIndex((q) => q.id === this._quoteId()),
  );
  readonly previousId = computed(() => {
    const i = this.listIndex();
    return i > 0 ? this.list.filteredQuotes()[i - 1].id : null;
  });
  readonly nextId = computed(() => {
    const i = this.listIndex();
    const quotes = this.list.filteredQuotes();
    return i >= 0 && i < quotes.length - 1 ? quotes[i + 1].id : null;
  });

  /** The request for the current id. Unsubscribing cancels the HTTP call. */
  private inFlight: Subscription | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.inFlight?.unsubscribe());
  }

  /** Show the quote for a raw :id route param ("12", or junk like "abc" / "0" / "1.5"). */
  select(rawId: string): void {
    // Called from an effect: reading list.quotes() here must not make that effect re-run.
    untracked(() => this.fetch(parseQuoteId(rawId)));
  }

  retry(): void {
    untracked(() => this.fetch(this._quoteId()));
  }

  private fetch(id: number): void {
    this.inFlight?.unsubscribe(); // a newer id (or a retry) wins: the old answer can't land
    this.inFlight = null;
    this._quoteId.set(id);

    if (Number.isNaN(id)) {
      this._state.set({ status: 'not-found' });
      return;
    }

    // Came from a card: show the list's copy now, then refresh it from the API.
    const cached = this.list.quotes().find((q) => q.id === id);
    this._state.set(cached ? { status: 'ready', quote: cached } : { status: 'loading' });

    this.inFlight = this.api.getById(id).subscribe({
      next: (quote) => this._state.set({ status: 'ready', quote }),
      error: (err: unknown) => this._state.set(toFailedState(err)),
    });
  }
}

function toFailedState(err: unknown): DetailState {
  if (err instanceof ApiError) {
    // The guard let us in, but the API refused the token (expired mid-visit, forged, old key).
    if (err.kind === 'unauthorized') return { status: 'unauthorized' };
    if (err.kind === 'not-found') return { status: 'not-found' };
  }
  return { status: 'error', message: describeError(err) };
}

/** "12" → 12. "abc", "0", "-3", "1.5", "1e3", " 7", "99999999999" → NaN (no request is made). */
export function parseQuoteId(raw: string): number {
  if (!/^\d+$/.test(raw)) return NaN;
  const id = Number(raw);
  return id > 0 && id <= MAX_INT32 ? id : NaN;
}
