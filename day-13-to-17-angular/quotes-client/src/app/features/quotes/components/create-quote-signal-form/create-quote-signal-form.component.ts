import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import {
  FieldTree,
  FormField,
  FormRoot,
  SchemaPath,
  ValidationError,
  form,
  readonly,
  required,
  validate,
} from '@angular/forms/signals';
import { NewQuote, QUOTE_AUTHOR_MAX_LENGTH, QUOTE_TEXT_MAX_LENGTH } from '../../../../core/models/quote.model';
import { QuoteStore } from '../../data/quote-store';

/**
 * The same "Add a quote" dialog as CreateQuoteFormComponent (reactive forms), rebuilt on the
 * Signal Forms preview API (@angular/forms/signals, experimental in Angular 21).
 *
 * Contract: POST /api/quotes with { text, author } (CreateQuoteRequest, day-1 QuotesApi).
 *   text:   [Required] + Quote.Create → not empty, not only spaces, ≤ 1000 characters (trimmed)
 *   author: [Required] + Quote.Create → not empty, not only spaces, ≤ 200 characters (trimmed)
 *
 * No built-in maxLength() rule on purpose: it counts the raw value AND makes [formField] write a
 * native `maxlength` attribute, so the browser would silently cut a long paste. Same reason the
 * reactive version has no Validators.maxLength.
 */
@Component({
  selector: 'app-create-quote-signal-form',
  imports: [FormRoot, FormField],
  templateUrl: './create-quote-signal-form.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CreateQuoteSignalFormComponent {
  private readonly store = inject(QuoteStore);
  private readonly injector = inject(Injector);

  readonly closed = output<void>();
  readonly created = output<void>();

  protected readonly maxTextLength = QUOTE_TEXT_MAX_LENGTH;
  protected readonly maxAuthorLength = QUOTE_AUTHOR_MAX_LENGTH;
  protected readonly saving = this.store.saving;

  /** Server 5xx / API down. Separate from the fields, so Save again can retry unchanged input. */
  protected readonly formError = signal<string | null>(null);

  /** The model is a plain signal; the form reads and writes it directly. */
  private readonly model = signal<NewQuote>({ text: '', author: '' });

  protected readonly form = form(
    this.model,
    (quote) => {
      quoteFieldRules(quote.text, 'the quote text', 'The quote', QUOTE_TEXT_MAX_LENGTH, this.saving);
      quoteFieldRules(quote.author, "the author's name", 'The author', QUOTE_AUTHOR_MAX_LENGTH, this.saving);
    },
    {
      submission: {
        // [formRoot] calls submit(): it marks every field touched, runs this only when no field is
        // invalid (pending async validators don't block), and refuses a second submit while running.
        action: (quote) => this.save(quote),
        onInvalid: () => {
          this.formError.set(null);
          this.focusFirstInvalid();
        },
      },
    },
  );

  /** Field state is already signals: no events → toSignal bridge as in the reactive version. */
  protected readonly textError = computed(() => visibleError(this.form.text));
  protected readonly authorError = computed(() => visibleError(this.form.author));
  protected readonly textLength = computed(() => this.form.text().value().trim().length);
  protected readonly authorLength = computed(() => this.form.author().value().trim().length);

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  private readonly openOnFirstRender = afterNextRender(() => {
    this.dialog().nativeElement.showModal();
    this.form.text().focusBoundControl();
  });

  /**
   * Returns the server's 400 messages as errors on their own fields. Signal Forms keeps each one
   * until that field's value changes, then drops it, so it clears as soon as the user edits.
   */
  private async save(quote: FieldTree<NewQuote>): Promise<ValidationError.WithOptionalFieldTree[] | undefined> {
    this.formError.set(null);
    const result = await this.store.add(quote().value());
    if (result.ok) {
      this.created.emit();
      return undefined;
    }

    this.formError.set(result.message);
    const { text, author } = result.fieldErrors;
    const errors: ValidationError.WithOptionalFieldTree[] = [];
    if (text) errors.push({ kind: 'server', fieldTree: quote.text, message: text.join(' ') });
    if (author) errors.push({ kind: 'server', fieldTree: quote.author, message: author.join(' ') });
    this.focusFirstInvalid();
    return errors;
  }

  protected requestClose(): void {
    if (this.saving()) return;
    this.closed.emit();
  }

  /** Esc refused while saving; Tab wraps inside the dialog (APG modal pattern). Same as reactive. */
  protected onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape') {
      event.preventDefault();
      this.requestClose();
    } else if (event.key === 'Tab') {
      const controls = this.dialog().nativeElement.querySelectorAll<HTMLElement>('textarea, input, button');
      const first = controls[0];
      const last = controls[controls.length - 1];
      const target = event.shiftKey
        ? document.activeElement === first && last
        : document.activeElement === last && first;
      if (target) {
        event.preventDefault();
        target.focus();
      }
    }
  }

  protected onDialogClick(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) this.requestClose();
  }

  /** After the next render, so the error text and aria-describedby exist when focus lands. */
  private focusFirstInvalid(): void {
    afterNextRender(
      () => {
        if (this.form.text().invalid()) this.form.text().focusBoundControl();
        else if (this.form.author().invalid()) this.form.author().focusBoundControl();
      },
      { injector: this.injector },
    );
  }
}

/** Rules shared by both fields. Order here is the order errors() lists them in. */
function quoteFieldRules(
  path: SchemaPath<string>,
  what: string,
  label: string,
  max: number,
  saving: () => boolean,
): void {
  required(path, { message: `Enter ${what}.` });
  // "   " passes required() (only '' is empty), but the API's [Required] rejects it.
  validate(path, ({ value }) =>
    value() !== '' && value().trim() === '' ? { kind: 'blank', message: `Enter ${what}, not only spaces.` } : null,
  );
  // Trimmed length: that is what QuoteStore.add sends and what Quote.Create checks.
  validate(path, ({ value }) => {
    const length = value().trim().length;
    return length > max ? { kind: 'tooLong', message: `${label} must be ${max} characters or fewer. It has ${length}.` } : null;
  });
  // [readonly] can't be bound on a [formField] element (compile error), so it's a schema rule. NOT the
  // same as the reactive version's [readonly]: a readonly field is "non-interactive", so while saving
  // its touched() and dirty() read false and its validators (and server errors) are skipped. Harmless
  // here only because submit() has already passed validation and the value can't change meanwhile.
  readonly(path, saving);
}

/** One message per field, the first error, shown once the field is touched (blur or submit). */
function visibleError(field: FieldTree<string>): string | null {
  const state = field();
  if (!state.touched()) return null;
  return state.errors()[0]?.message ?? null;
}
