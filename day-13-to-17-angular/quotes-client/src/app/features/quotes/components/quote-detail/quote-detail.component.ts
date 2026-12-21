import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Observable, catchError, map, of, startWith, switchMap } from 'rxjs';
import { Quote } from '../../../../core/models/quote.model';
import { describeError } from '../../data/quote-store';
import { QuotesApi } from '../../data/quotes-api';

/** One value per request. A union, so "loading with an old quote" or "error with data" can't exist. */
type DetailState =
  | { status: 'loading' }
  | { status: 'ready'; quote: Quote }
  | { status: 'not-found' }
  | { status: 'error'; message: string };

/**
 * Detail panel for one quote: GET /api/quotes/{id}.
 * Owns its request state (loading / error / data) as signals. The id comes from the parent
 * (the ?quote= query param); when it changes, the previous request is cancelled by switchMap,
 * so a slow response for an earlier quote can never overwrite the current one.
 */
@Component({
  selector: 'app-quote-detail',
  imports: [DatePipe],
  templateUrl: './quote-detail.component.html',
  styleUrl: './quote-detail.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown.escape)': 'closed.emit()',
  },
})
export class QuoteDetailComponent {
  private readonly api = inject(QuotesApi);

  /** The quote to show. Not validated by the router, so it may be NaN or ≤ 0. */
  readonly quoteId = input.required<number>();
  /** Neighbours in the list the user is looking at, for Previous / Next. null at either end. */
  readonly previousId = input<number | null>(null);
  readonly nextId = input<number | null>(null);

  readonly closed = output<void>();
  readonly navigate = output<number>();

  /** Bumped by Retry so the same id is fetched again. */
  private readonly attempt = signal(0);
  private readonly state = signal<DetailState>({ status: 'loading' });

  // The three signals the template reads: loading, error, data.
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

  /** False for junk in the URL (?quote=abc → NaN, 0, -5, 1.5): no request is made for those. */
  protected readonly validId = computed(() => isValidId(this.quoteId()));

  private readonly closeButton = viewChild<ElementRef<HTMLButtonElement>>('closeButton');

  /** A new id or a Retry starts a new request; switchMap unsubscribes (aborts) the old one. */
  private readonly request = computed(() => ({ id: this.quoteId(), attempt: this.attempt() }));
  private readonly subscription = toObservable(this.request)
    .pipe(
      switchMap(({ id }) => this.load(id)),
      takeUntilDestroyed(),
    )
    .subscribe((state) => this.state.set(state));

  private readonly focusOnOpen = afterNextRender(() => this.closeButton()?.nativeElement.focus());

  protected retry(): void {
    this.attempt.update((n) => n + 1);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const target = event.key === 'ArrowLeft' ? this.previousId() : event.key === 'ArrowRight' ? this.nextId() : null;
    if (target !== null) {
      event.preventDefault();
      this.navigate.emit(target);
    }
  }

  private load(id: number): Observable<DetailState> {
    if (!isValidId(id)) return of({ status: 'not-found' });
    return this.api.getById(id).pipe(
      map((quote): DetailState => ({ status: 'ready', quote })),
      catchError((err: unknown) =>
        of<DetailState>(
          err instanceof HttpErrorResponse && err.status === 404
            ? { status: 'not-found' }
            : { status: 'error', message: describeError(err) },
        ),
      ),
      startWith<DetailState>({ status: 'loading' }),
    );
  }
}

/** The API's route is {id:int} and it rejects id ≤ 0 with a 400, so only positive integers are worth asking for. */
function isValidId(id: number): boolean {
  return Number.isInteger(id) && id > 0;
}
