import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

@Component({
  selector: 'app-quote-search',
  templateUrl: './quote-search.component.html',
  styleUrl: './quote-search.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuoteSearchComponent {
  readonly term = input<string>('');
  readonly termChange = output<string>();

  protected onInput(event: Event): void {
    this.termChange.emit((event.target as HTMLInputElement).value);
  }
}
