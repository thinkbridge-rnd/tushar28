import { Location } from '@angular/common';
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
import { ActivatedRoute, Router } from '@angular/router';
import { ToastService } from '../../../../core/toast/toast.service';
import { CreateQuoteFormComponent } from '../../components/create-quote-form/create-quote-form.component';
import { CreateQuoteSignalFormComponent } from '../../components/create-quote-signal-form/create-quote-signal-form.component';
import { NavbarComponent } from '../../components/navbar/navbar.component';
import { QuoteCardComponent } from '../../components/quote-card/quote-card.component';
import { QuoteDetailComponent } from '../../components/quote-detail/quote-detail.component';
import { QuoteSearchComponent } from '../../components/quote-search/quote-search.component';
import { PAGE_SIZE, QuoteStore } from '../../data/quote-store';

type ViewState = 'loading' | 'error' | 'empty' | 'no-results' | 'list';

@Component({
  selector: 'app-quotes-page',
  imports: [
    NavbarComponent,
    QuoteSearchComponent,
    QuoteCardComponent,
    QuoteDetailComponent,
    CreateQuoteFormComponent,
    CreateQuoteSignalFormComponent,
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
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  /** True when the open panel's history entry was pushed by openDetail(). Not rendered, so not a signal. */
  private openedInApp = false;

  /** The ?quote= query param, bound by withComponentInputBinding(). Raw string: may be anything. */
  readonly quoteParam = input<string | undefined>(undefined, { alias: 'quote' });

  /** Day 14 comparison toggle: ?form=signal opens the Signal Forms version of the add dialog. */
  readonly formParam = input<string | undefined>(undefined, { alias: 'form' });
  protected readonly useSignalForm = computed(() => this.formParam() === 'signal');

  /** null = no detail open. Otherwise the parsed id (NaN for junk; the detail shows "not found"). */
  protected readonly selectedId = computed<number | null>(() => {
    const raw = this.quoteParam();
    return raw === undefined || raw === '' ? null : Number(raw);
  });

  /** Previous / Next in the detail walk the cards the user can see (after search). */
  private readonly selectedIndex = computed(() =>
    this.store.filteredQuotes().findIndex((q) => q.id === this.selectedId()),
  );
  protected readonly previousId = computed(() => {
    const i = this.selectedIndex();
    return i > 0 ? this.store.filteredQuotes()[i - 1].id : null;
  });
  protected readonly nextId = computed(() => {
    const i = this.selectedIndex();
    const list = this.store.filteredQuotes();
    return i >= 0 && i < list.length - 1 ? list[i + 1].id : null;
  });

  protected readonly skeletons = Array.from({ length: PAGE_SIZE }, (_, i) => i);

  protected readonly viewState = computed<ViewState>(() => {
    const status = this.store.status();
    if (status === 'error') return 'error';
    // Skeleton only before the first successful load; later loads keep the grid visible.
    if (status === 'loading' && !this.store.hasLoaded()) return 'loading';
    if (this.store.quotes().length === 0) return 'empty';
    if (this.store.filteredQuotes().length === 0) return 'no-results';
    return 'list';
  });

  protected readonly isRefreshing = computed(() => this.store.status() === 'loading' && this.store.hasLoaded());
  protected readonly showPager = computed(() => this.store.hasPreviousPage() || this.store.hasNextPage());

  // Add-quote dialog. The form owns its own state; this only opens and closes it.
  protected readonly isAddOpen = signal(false);
  /** The button that opened the dialog, so focus can go back to it. Not rendered, so not a signal. */
  private addTrigger: HTMLElement | null = null;

  ngOnInit(): void {
    void this.store.loadPage(1);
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
    this.store.setSearchTerm(''); // the new quote is on page 1; make sure it's visible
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

  /** Opening pushes a history entry, so Back closes the panel. */
  protected openDetail(id: number): void {
    this.openedInApp = true;
    void this.router.navigate([], { relativeTo: this.route, queryParams: { quote: id } });
  }

  /** Stepping with Previous / Next replaces the entry instead of filling history. */
  protected stepDetail(id: number): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { quote: id }, replaceUrl: true });
  }

  /**
   * Opened from a card: undo that history entry, so Back doesn't re-open what was just closed.
   * Opened from a link (nothing of ours to go back to): replace ?quote= with the plain list.
   */
  protected closeDetail(): void {
    if (this.openedInApp) {
      this.openedInApp = false;
      this.location.back();
    } else {
      void this.router.navigate([], { relativeTo: this.route, queryParams: { quote: null }, replaceUrl: true });
    }
  }
}
