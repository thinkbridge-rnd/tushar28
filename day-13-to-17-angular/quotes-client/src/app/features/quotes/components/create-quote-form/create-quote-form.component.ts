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
import { toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators,
} from '@angular/forms';
import { QUOTE_AUTHOR_MAX_LENGTH, QUOTE_TEXT_MAX_LENGTH } from '../../../../core/models/quote.model';
import { QuoteStore } from '../../data/quote-store';

/**
 * "Add a quote" dialog: POST /api/quotes with { text, author } (CreateQuoteRequest, day-1 QuotesApi).
 *
 * The validators mirror the API exactly, so a 400 should only ever come from a client that
 * skipped them:
 *   text:   [Required] + Quote.Create → not empty, not only spaces, ≤ 1000 characters (trimmed)
 *   author: [Required] + Quote.Create → not empty, not only spaces, ≤ 200 characters (trimmed)
 * Values are trimmed before they are sent (QuoteStore.add), so trimmed length is what counts.
 *
 * No Validators.maxLength and no `maxlength` attribute on purpose: maxLength counts the raw value
 * (spaces the API trims off would count), and a `maxlength` attribute makes the browser silently
 * cut off a long paste. Over-long text stays visible and gets an error instead.
 */
@Component({
  selector: 'app-create-quote-form',
  imports: [ReactiveFormsModule],
  templateUrl: './create-quote-form.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CreateQuoteFormComponent {
  private readonly store = inject(QuoteStore);
  private readonly injector = inject(Injector);

  /** Cancel, Esc or a backdrop click. Ignored while the POST is in flight. */
  readonly closed = output<void>();
  /** The API answered 201. */
  readonly created = output<void>();

  protected readonly maxTextLength = QUOTE_TEXT_MAX_LENGTH;
  protected readonly maxAuthorLength = QUOTE_AUTHOR_MAX_LENGTH;

  protected readonly form = inject(NonNullableFormBuilder).group({
    text: ['', [Validators.required, notOnlySpaces, maxTrimmedLength(QUOTE_TEXT_MAX_LENGTH)]],
    author: ['', [Validators.required, notOnlySpaces, maxTrimmedLength(QUOTE_AUTHOR_MAX_LENGTH)]],
  });

  /**
   * Reactive-forms state isn't a signal. Every value / status / touched change (children's too)
   * comes through `events`; reading this in a computed re-runs it, so OnPush + zoneless re-render.
   */
  private readonly formChanged = toSignal(this.form.events, { initialValue: null });

  protected readonly saving = this.store.saving;

  /** Server 5xx / API down. Separate from the controls, so Save again can retry unchanged input. */
  protected readonly formError = signal<string | null>(null);

  /** Shown once the field is touched (blur) or after a submit; never while typing the first character. */
  protected readonly textError = computed(() => {
    this.formChanged();
    return visibleError(this.form.controls.text, 'the quote text', 'The quote');
  });
  protected readonly authorError = computed(() => {
    this.formChanged();
    return visibleError(this.form.controls.author, "the author's name", 'The author');
  });

  protected readonly textLength = computed(() => {
    this.formChanged();
    return this.form.controls.text.value.trim().length;
  });
  protected readonly authorLength = computed(() => {
    this.formChanged();
    return this.form.controls.author.value.trim().length;
  });

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly textInput = viewChild.required<ElementRef<HTMLTextAreaElement>>('textInput');
  private readonly authorInput = viewChild.required<ElementRef<HTMLInputElement>>('authorInput');

  /** showModal() makes the rest of the page inert (the screen-reader cursor stays inside; Tab: see onKeydown). */
  private readonly openOnFirstRender = afterNextRender(() => {
    this.dialog().nativeElement.showModal();
    this.textInput().nativeElement.focus();
  });

  protected async save(): Promise<void> {
    if (this.saving()) return; // the button is aria-disabled, not disabled, so it still submits
    this.formError.set(null);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstInvalid();
      return;
    }

    const result = await this.store.add(this.form.getRawValue());
    if (result.ok) {
      this.created.emit();
      return;
    }

    this.formError.set(result.message);
    // 400 ValidationProblem: each message goes on its own control. The validators run again on
    // the next edit, which replaces this error, so it clears as soon as the user changes the field.
    const { text, author } = result.fieldErrors;
    if (text) this.form.controls.text.setErrors({ server: text.join(' ') });
    if (author) this.form.controls.author.setErrors({ server: author.join(' ') });
    this.form.markAllAsTouched();
    this.focusFirstInvalid();
  }

  protected requestClose(): void {
    if (this.saving()) return; // keep the dialog until the request settles
    this.closed.emit();
  }

  /**
   * Esc: handled here (not the native `cancel`) so it can be refused while saving.
   * Tab: showModal() only makes the page inert; from the last control Tab still leaves for the
   * browser UI. Wrap between the first and last control instead (APG modal dialog pattern).
   */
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

  /** A click whose target is the <dialog> itself landed on the backdrop: the form fills the box. */
  protected onDialogClick(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) this.requestClose();
  }

  /**
   * First invalid field in DOM order (text, then author). After the next render, so its
   * error message and aria-describedby exist when focus lands and the screen reader reads it.
   */
  private focusFirstInvalid(): void {
    afterNextRender(
      () => {
        if (this.form.controls.text.invalid) this.textInput().nativeElement.focus();
        else if (this.form.controls.author.invalid) this.authorInput().nativeElement.focus();
      },
      { injector: this.injector },
    );
  }
}

/** "   " passes Validators.required (it only rejects ''), but the API's [Required] rejects it. */
const notOnlySpaces: ValidatorFn = (control: AbstractControl<string>): ValidationErrors | null =>
  control.value !== '' && control.value.trim() === '' ? { blank: true } : null;

/** Length after trimming, because that is what is sent and what Quote.Create checks. */
function maxTrimmedLength(max: number): ValidatorFn {
  return (control: AbstractControl<string>): ValidationErrors | null => {
    const length = control.value.trim().length;
    return length > max ? { tooLong: { max, length } } : null;
  };
}

/** One message per field: the first error, in the order a user would fix them. */
function visibleError(control: AbstractControl<string>, what: string, label: string): string | null {
  const errors = control.errors;
  if (!control.touched || !errors) return null;
  if (errors['required']) return `Enter ${what}.`;
  if (errors['blank']) return `Enter ${what}, not only spaces.`;
  if (errors['tooLong']) {
    const { max, length } = errors['tooLong'] as { max: number; length: number };
    return `${label} must be ${max} characters or fewer. It has ${length}.`;
  }
  if (typeof errors['server'] === 'string') return errors['server'];
  return null;
}
