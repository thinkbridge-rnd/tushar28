import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NavbarComponent } from '../../components/navbar/navbar.component';
import { QuoteCardComponent } from '../../components/quote-card/quote-card.component';
import { QuoteSearchComponent } from '../../components/quote-search/quote-search.component';
import { QUOTE_AUTHOR_MAX_LENGTH, QUOTE_TEXT_MAX_LENGTH } from '../../../../core/models/quote.model';
import { QuoteStore } from '../../data/quote-store';

type ViewState = 'empty' | 'no-results' | 'list';

@Component({
  selector: 'app-quotes-page',
  imports: [NavbarComponent, QuoteSearchComponent, QuoteCardComponent],
  templateUrl: './quotes-page.component.html',
  styleUrl: './quotes-page.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuotesPageComponent {
  protected readonly store = inject(QuoteStore);
  private readonly injector = inject(Injector);

  protected readonly maxTextLength = QUOTE_TEXT_MAX_LENGTH;
  protected readonly maxAuthorLength = QUOTE_AUTHOR_MAX_LENGTH;

  /** No quotes at all vs. quotes exist but none match the search. */
  protected readonly viewState = computed<ViewState>(() => {
    if (this.store.quotes().length === 0) return 'empty';
    if (this.store.filteredQuotes().length === 0) return 'no-results';
    return 'list';
  });

  // Add-quote dialog (local UI state only).
  protected readonly isAddOpen = signal(false);
  protected readonly draftText = signal('');
  protected readonly draftAuthor = signal('');
  protected readonly canSave = computed(() => this.draftText().trim().length > 0);

  private readonly textArea = viewChild<ElementRef<HTMLTextAreaElement>>('quoteText');

  protected openAdd(): void {
    this.draftText.set('');
    this.draftAuthor.set('');
    this.isAddOpen.set(true);
    afterNextRender(() => this.textArea()?.nativeElement.focus(), { injector: this.injector });
  }

  protected closeAdd(): void {
    this.isAddOpen.set(false);
  }

  protected saveQuote(event: SubmitEvent): void {
    event.preventDefault();
    if (!this.canSave()) return;
    this.store.add({ text: this.draftText(), author: this.draftAuthor() });
    this.store.setSearchTerm(''); // make sure the new quote is visible
    this.closeAdd();
  }

  protected readValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLTextAreaElement).value;
  }
}
