import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Observable, catchError, map, of, startWith, switchMap } from 'rxjs';
import { ApiError } from '../../../../core/http/api-error';
import { Quote } from '../../../../core/models/quote.model';
import { NavbarComponent } from '../../components/navbar/navbar.component';
import { QuoteStore, describeError } from '../../data/quote-store';
import { QuotesApi } from '../../data/quotes-api';

/** One value per request. A union, so "loading with an old quote" or "error with data" can't exist. */
type DetailState =
  | { status: 'loading' }
  | { status: 'ready'; quote: Quote }
  | { status: 'not-found' }
  | { status: 'error'; message: string };

/** The API's route is /api/quotes/{id:int}: a C# int, so nothing above this can match it. */
const MAX_INT32 = 2_147_483_647;

/**
 * /quotes/:id (lazy, behind authGuard). Shows one quote from GET /api/quotes/{id}.
 *
 * When the router changes :id (Previous / Next), switchMap cancels the request for the old id,
 * so a slow answer for an earlier quote can never overwrite the current one.
 */
@Component({
  selector: 'app-quote-detail-page',
  imports: [DatePipe, RouterLink, NavbarComponent],
  templateUrl: './quote-detail-page.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown)': 'onKeydown($event)',
  },
})
export class QuoteDetailPageComponent {
  private readonly api = inject(QuotesApi);
  private readonly store = inject(QuoteStore);
  private readonly router = inject(Router);

  /** The :id route param, bound by withComponentInputBinding(). Raw text: may be "abc", "0", "1.5". */
  readonly id = input.required<string>();

  /** NaN for anything that isn't a positive whole number the API's {id:int} route can take. */
  protected readonly quoteId = computed(() => parseQuoteId(this.id()));
  protected readonly validId = computed(() => !Number.isNaN(this.quoteId()));

  /** Bumped by Retry so the same id is fetched again. */
  private readonly attempt = signal(0);
  private readonly state = signal<DetailState>({ status: 'loading' });

  protected readonly loading = computed(() => this.state().status === 'loading');
  protected readonly notFound = computed(() => this.state().status === 'not-found');
  protected readonly error = computed(() => {
    const s = this.state();
    return s.status === 'error' ? s.message : null;
  });
  protected readonly quote = computed(() => {
    const s = this.state();
    return s.status === 'ready' ? s.quote : null;
  });

  /** Previous / Next walk the cards the user was looking at. Opened from a link: both disabled. */
  private readonly listIndex = computed(() =>
    this.store.filteredQuotes().findIndex((q) => q.id === this.quoteId()),
  );
  protected readonly previousId = computed(() => {
    const i = this.listIndex();
    return i > 0 ? this.store.filteredQuotes()[i - 1].id : null;
  });
  protected readonly nextId = computed(() => {
    const i = this.listIndex();
    const list = this.store.filteredQuotes();
    return i >= 0 && i < list.length - 1 ? list[i + 1].id : null;
  });

  private readonly request = computed(() => ({ id: this.quoteId(), attempt: this.attempt() }));
  private readonly subscription = toObservable(this.request)
    .pipe(
      switchMap(({ id }) => this.load(id)),
      takeUntilDestroyed(),
    )
    .subscribe((state) => this.state.set(state));

  protected retry(): void {
    this.attempt.update((n) => n + 1);
  }

  /** Stepping replaces the history entry, so Back returns to the list, not through every quote. */
  protected step(id: number | null): void {
    if (id !== null) void this.router.navigate(['/quotes', id], { replaceUrl: true });
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape') void this.router.navigateByUrl('/');
    else if (event.key === 'ArrowLeft') this.step(this.previousId());
    else if (event.key === 'ArrowRight') this.step(this.nextId());
  }

  /**
   * The list already has this quote when we came from a card: show it at once, then refresh it
   * from the API. That also gives the View Transition a real quote (not a skeleton) to morph into.
   */
  private load(id: number): Observable<DetailState> {
    if (Number.isNaN(id)) return of({ status: 'not-found' });
    const cached = this.store.quotes().find((q) => q.id === id);
    return this.api.getById(id).pipe(
      map((quote): DetailState => ({ status: 'ready', quote })),
      catchError((err: unknown) => {
        if (err instanceof ApiError && err.kind === 'unauthorized') {
          // The guard let us in, but the API refused the token (expired mid-visit, forged, old key).
          // sessionExpiredInterceptor has already signed out; sign in and come back here.
          void this.router.navigate(['/login'], { queryParams: { returnUrl: `/quotes/${id}` } });
          return of<DetailState>({ status: 'loading' });
        }
        return of<DetailState>(
          err instanceof ApiError && err.kind === 'not-found'
            ? { status: 'not-found' }
            : { status: 'error', message: describeError(err) },
        );
      }),
      startWith<DetailState>(cached ? { status: 'ready', quote: cached } : { status: 'loading' }),
    );
  }
}

/** "12" → 12. "abc", "0", "-3", "1.5", "1e3", " 7", "99999999999" → NaN (no request is made). */
function parseQuoteId(raw: string): number {
  if (!/^\d+$/.test(raw)) return NaN;
  const id = Number(raw);
  return id > 0 && id <= MAX_INT32 ? id : NaN;
}
