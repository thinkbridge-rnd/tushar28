import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  OnInit,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { QUOTE_AUTHOR_MAX_LENGTH, QUOTE_TEXT_MAX_LENGTH } from '../../../../core/models/quote.model';
import { ToastService } from '../../../../core/toast/toast.service';
import { NavbarComponent } from '../../components/navbar/navbar.component';
import { QuoteCardComponent } from '../../components/quote-card/quote-card.component';
import { QuoteSearchComponent } from '../../components/quote-search/quote-search.component';
import { PAGE_SIZE, QuoteStore } from '../../data/quote-store';

type ViewState = 'loading' | 'error' | 'empty' | 'no-results' | 'list';

@Component({
  selector: 'app-quotes-page',
  imports: [NavbarComponent, QuoteSearchComponent, QuoteCardComponent],
  templateUrl: './quotes-page.component.html',
  styleUrl: './quotes-page.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuotesPageComponent implements OnInit {
  protected readonly store = inject(QuoteStore);
  private readonly toast = inject(ToastService);
  private readonly injector = inject(Injector);

  protected readonly maxTextLength = QUOTE_TEXT_MAX_LENGTH;
  protected readonly maxAuthorLength = QUOTE_AUTHOR_MAX_LENGTH;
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

  // Add-quote dialog (local UI state only).
  protected readonly isAddOpen = signal(false);
  protected readonly draftText = signal('');
  protected readonly draftAuthor = signal('');
  protected readonly addError = signal('');
  protected readonly canSave = computed(() => this.draftText().trim().length > 0 && !this.store.saving());

  private readonly textArea = viewChild<ElementRef<HTMLTextAreaElement>>('quoteText');

  ngOnInit(): void {
    void this.store.loadPage(1);
  }

  protected openAdd(): void {
    this.draftText.set('');
    this.draftAuthor.set('');
    this.addError.set('');
    this.isAddOpen.set(true);
    afterNextRender(() => this.textArea()?.nativeElement.focus(), { injector: this.injector });
  }

  protected closeAdd(): void {
    if (this.store.saving()) return; // keep the dialog until the request settles
    this.isAddOpen.set(false);
  }

  protected async saveQuote(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    if (!this.canSave()) return;
    this.addError.set('');
    const result = await this.store.add({ text: this.draftText(), author: this.draftAuthor() });
    if (result.ok) {
      this.store.setSearchTerm(''); // the new quote is on page 1; make sure it's visible
      this.isAddOpen.set(false);
      this.toast.success('Quote added');
    } else {
      this.addError.set(result.message); // stays in the dialog so nothing typed is lost
    }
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

  protected readValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLTextAreaElement).value;
  }
}
