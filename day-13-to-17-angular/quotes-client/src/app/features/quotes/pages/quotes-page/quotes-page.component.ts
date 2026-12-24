import {
  ChangeDetectionStrategy,
  Component,
  Injector,
  OnInit,
  afterNextRender,
  computed,
  inject,
  input,
  signal,
} from '@angular/core';
import { Router } from '@angular/router';
import { ToastService } from '../../../../core/toast/toast.service';
import { CreateQuoteFormComponent } from '../../components/create-quote-form/create-quote-form.component';
import { CreateQuoteSignalFormComponent } from '../../components/create-quote-signal-form/create-quote-signal-form.component';
import { NavbarComponent } from '../../components/navbar/navbar.component';
import { QuoteCardComponent } from '../../components/quote-card/quote-card.component';
import { QuoteSearchComponent } from '../../components/quote-search/quote-search.component';
import { PAGE_SIZE, QuoteStore } from '../../data/quote-store';
import { WakingNoticeComponent } from '../../../../shared/waking-notice/waking-notice.component';

type ViewState = 'loading' | 'error' | 'empty' | 'no-results' | 'list';

@Component({
  selector: 'app-quotes-page',
  imports: [
    NavbarComponent,
    QuoteSearchComponent,
    QuoteCardComponent,
    CreateQuoteFormComponent,
    CreateQuoteSignalFormComponent,
    WakingNoticeComponent,
  ],
  templateUrl: './quotes-page.component.html',
  styleUrl: './quotes-page.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuotesPageComponent implements OnInit {
  protected readonly store = inject(QuoteStore);
  private readonly toast = inject(ToastService);
  private readonly injector = inject(Injector);
  private readonly router = inject(Router);

  /** Day 14 comparison toggle: ?form=signal opens the Signal Forms version of the add dialog. */
  readonly formParam = input<string | undefined>(undefined, { alias: 'form' });
  protected readonly useSignalForm = computed(() => this.formParam() === 'signal');

  protected readonly skeletons = Array.from({ length: PAGE_SIZE }, (_, i) => i);

  protected readonly viewState = computed<ViewState>(() => {
    const status = this.store.status();
    if (status === 'error') return 'error';
    // Skeleton only before the first successful load; later loads keep the grid visible.
    if (status === 'loading' && !this.store.hasLoaded()) return 'loading';
    if (this.store.quotes().length === 0) return this.store.appliedSearch() ? 'no-results' : 'empty';
    return 'list';
  });

  protected readonly isRefreshing = computed(() => this.store.status() === 'loading' && this.store.hasLoaded());
  protected readonly showPager = computed(() => this.store.hasPreviousPage() || this.store.hasNextPage());

  // Add-quote dialog. The form owns its own state; this only opens and closes it.
  protected readonly isAddOpen = signal(false);
  /** The button that opened the dialog, so focus can go back to it. Not rendered, so not a signal. */
  private addTrigger: HTMLElement | null = null;

  /**
   * Coming back from /quotes/:id re-creates this page, but QuoteStore is app-wide and still holds
   * the page the user left: reload THAT page (the grid stays on screen meanwhile), not page 1.
   */
  ngOnInit(): void {
    void this.store.loadPage(this.store.hasLoaded() ? this.store.page() : 1);
  }

  protected openAdd(): void {
    this.addTrigger = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    this.isAddOpen.set(true);
  }

  protected closeAdd(): void {
    this.isAddOpen.set(false);
    this.restoreFocusAfterAdd();
  }

  protected onQuoteCreated(): void {
    this.isAddOpen.set(false);
    this.toast.success('Quote added');
    this.restoreFocusAfterAdd();
  }

  /**
   * Back to the button that opened the dialog. The empty-state "Add Quote" button is gone once
   * the first quote exists, so fall back to the navbar's.
   */
  private restoreFocusAfterAdd(): void {
    const trigger = this.addTrigger;
    this.addTrigger = null;
    afterNextRender(
      () => {
        const target = trigger?.isConnected ? trigger : document.getElementById('add-quote-button');
        target?.focus();
      },
      { injector: this.injector },
    );
  }

  protected async deleteQuote(id: number): Promise<void> {
    const result = await this.store.remove(id);
    switch (result.outcome) {
      case 'deleted':
        this.toast.success('Quote deleted');
        break;
      case 'already-gone':
        this.toast.info('Quote was already deleted', 'The list has been refreshed.');
        break;
      case 'failed':
        this.toast.error("Couldn't delete quote", result.message);
        break;
    }
  }

  /** /quotes/:id is lazy and guarded: signed out, authGuard sends this to /login instead. */
  protected openDetail(id: number): void {
    void this.router.navigate(['/quotes', id]);
  }
}
