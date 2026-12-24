import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NavbarComponent } from '../../components/navbar/navbar.component';
import { QuoteDetailStore } from '../../data/quote-detail-store';
import { WakingNoticeComponent } from '../../../../shared/waking-notice/waking-notice.component';

/**
 * /quotes/:id (lazy, behind authGuard). Shows one quote from GET /api/quotes/{id}.
 * All of its state is in QuoteDetailStore; this component wires the route to it and handles
 * navigation (Previous / Next / Escape, and /login on a 401).
 */
@Component({
  selector: 'app-quote-detail-page',
  imports: [DatePipe, RouterLink, NavbarComponent, WakingNoticeComponent],
  templateUrl: './quote-detail-page.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // One store per visit: destroyed with the page, so a later visit never sees this quote or error.
  providers: [QuoteDetailStore],
  host: {
    '(document:keydown)': 'onKeydown($event)',
  },
})
export class QuoteDetailPageComponent {
  private readonly store = inject(QuoteDetailStore);
  private readonly router = inject(Router);

  /** The :id route param, bound by withComponentInputBinding(). Raw text: may be "abc", "0", "1.5". */
  readonly id = input.required<string>();

  protected readonly quoteId = this.store.quoteId;
  protected readonly validId = this.store.validId;
  /**
   * The template has no "unauthorized" branch: keep the skeleton up while redirectWhenSignedOut
   * goes to /login, instead of an empty card for that moment.
   */
  protected readonly loading = computed(() => this.store.loading() || this.store.unauthorized());
  protected readonly notFound = this.store.notFound;
  protected readonly error = this.store.error;
  protected readonly quote = this.store.quote;
  protected readonly previousId = this.store.previousId;
  protected readonly nextId = this.store.nextId;

  /** Route param → store. Re-runs when the router changes :id (Previous / Next). */
  private readonly selectFromRoute = effect(() => this.store.select(this.id()));

  /** sessionExpiredInterceptor has already signed out on the 401; sign in and come back here. */
  private readonly redirectWhenSignedOut = effect(() => {
    if (this.store.unauthorized()) {
      void this.router.navigate(['/login'], { queryParams: { returnUrl: `/quotes/${this.id()}` } });
    }
  });

  protected retry(): void {
    this.store.retry();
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
}
