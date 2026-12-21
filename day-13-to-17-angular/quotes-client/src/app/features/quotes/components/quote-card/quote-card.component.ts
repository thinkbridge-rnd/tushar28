import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Quote } from '../../../../core/models/quote.model';

interface CardTheme {
  card: string;
  icon: string;
  button: string;
}

// Full class strings (not built by concatenation) so Tailwind can find them in the source.
const THEMES: readonly CardTheme[] = [
  { card: 'bg-lavender-50 border-lavender-200', icon: 'text-lavender-400', button: 'bg-lavender-100 hover:bg-lavender-200' },
  { card: 'bg-cream-50 border-cream-200', icon: 'text-cream-400', button: 'bg-cream-100 hover:bg-cream-200' },
  { card: 'bg-mint-50 border-mint-200', icon: 'text-mint-400', button: 'bg-mint-100 hover:bg-mint-200' },
  { card: 'bg-powder-50 border-powder-200', icon: 'text-powder-400', button: 'bg-powder-100 hover:bg-powder-200' },
  { card: 'bg-blush-50 border-blush-200', icon: 'text-blush-400', button: 'bg-blush-100 hover:bg-blush-200' },
];

@Component({
  selector: 'app-quote-card',
  imports: [DatePipe],
  templateUrl: './quote-card.component.html',
  styleUrl: './quote-card.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuoteCardComponent {
  readonly quote = input.required<Quote>();
  /** Position in the list; picks the pastel colour (lavender, cream, mint, blue, pink, repeat). */
  readonly index = input<number>(0);
  /** True while this quote's DELETE is in flight: disables the button and shows a spinner. */
  readonly busy = input<boolean>(false);
  /** True while this quote is open in the detail panel. */
  readonly selected = input<boolean>(false);
  readonly remove = output<number>();
  /** Clicking anywhere on the card except Delete opens its detail. */
  readonly open = output<number>();

  protected readonly theme = computed(() => THEMES[this.index() % THEMES.length]);
}
