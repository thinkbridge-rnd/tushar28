# Day 14 — Reactive forms + accessibility (create a quote)

**Exercise:** Direct Claude Code to build a reactive create-a-quote form against
the Week-1 API: validators, error display, and full a11y (associated labels,
`aria-invalid` / `aria-describedby` on errors, keyboard-operable, focus moved to
the first error on submit). Write the brief from the real POST contract, let the
agent build, read the diff like a junior's PR, then verify it with the keyboard
and a screen reader (or axe), exercise empty / invalid / submitting /
server-error, catch one thing the agent got wrong and make it fix it.

| Deliverable | Where |
| --- | --- |
| (1) Brief to the agent | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| (2) Agent's output: form component + template | [2. The agent's output](#2-the-agents-output) ([create-quote-form.component.ts](../quotes-client/src/app/features/quotes/components/create-quote-form/create-quote-form.component.ts), [.html](../quotes-client/src/app/features/quotes/components/create-quote-form/create-quote-form.component.html)) |
| (3) Verification log: states, keyboard path, axe / accessibility tree | [3. Verification log](#3-verification-log) |
| The bug I caught and made it fix | [The bug I caught: Tab leaves the "modal" dialog](#the-bug-i-caught-tab-leaves-the-modal-dialog) |
| What breaks if the quote contract changes | [What breaks if the POST contract changes](#what-breaks-if-the-post-contract-changes) |
| Screenshots | [Evidence](#evidence) ([screenshots/day-14-reactive-forms/](screenshots/day-14-reactive-forms/)) |
| Full diff | Branch `day-14-reactive-forms` against `main` |

**What was built:** the "Add Quote" dialog was a hand-wired textarea + input
with no validation UI. Author was marked "(optional)" and the store quietly sent
`"Unknown"`, although the API **requires** an author. It is now
`CreateQuoteFormComponent`, a **Reactive Forms** `FormGroup` in a native modal
`<dialog>`. Both fields are required and the validators match the API's limits.
Each error sits under its own field and is wired to it with `aria-describedby`.
The server's 400 messages land on the right field.

**The API:** the Week-1 Quotes API,
[`day-1/piece2/QuotesApi`](../../day-1/piece2/QuotesApi/) (ASP.NET Core minimal
API, SQLite, no auth, `http://localhost:5139`). It was not modified.

### The real contract: `POST /api/quotes`

From [CreateQuoteRequest.cs](../../day-1/piece2/QuotesApi/DTOs/CreateQuoteRequest.cs),
[Quote.cs](../../day-1/piece2/QuotesApi/Models/Quote.cs) and
[QuoteEndpointExtensions.cs](../../day-1/piece2/QuotesApi/Extensions/QuoteEndpointExtensions.cs),
then checked with curl against the running API:

| Field | Rule in the API | Client validator |
| --- | --- | --- |
| `text` | `[Required]` (rejects `""` **and** whitespace-only), `[StringLength(1000, MinimumLength = 1)]` on the **raw** string, then `Quote.Create` trims and re-checks 1..1000 | `Validators.required`, `notOnlySpaces`, `maxTrimmedLength(QUOTE_TEXT_MAX_LENGTH)` |
| `author` | the same, with 200 (`Quote.AuthorMaxLength`) | `Validators.required`, `notOnlySpaces`, `maxTrimmedLength(QUOTE_AUTHOR_MAX_LENGTH)` |

| Response | Body (as observed) |
| --- | --- |
| 201 | `{"id":25,"author":"Day14 probe","text":"probe","createdAt":"2026-12-21T11:47:34.2539404Z"}`, `Location: /api/quotes/25` |
| 400, empty or whitespace | `{"errors":{"Author":["Author is required."],"Text":["Quote text is required."]}}` (keys are **PascalCase**) |
| 400, author 201 chars | `{"errors":{"Author":["The field Author must be a string with a minimum length of 1 and a maximum length of 200."]}}` |
| 400, `" " + 199 chars + " "` | **400**: `[StringLength]` counts the raw 201 characters, although `Quote.Create` would accept the trimmed 199. So the client **trims before sending**. |
| 500 | `application/problem+json` from `ExceptionMiddleware` (seen with a `null` body; the form can't send one) |

## Evidence

| | |
| --- | --- |
| ![Empty "Add a quote" dialog: Quote (required), 0 of 1000 characters; Author (required), 0 of 200 characters](screenshots/day-14-reactive-forms/01-open-empty.png) **Opened from the keyboard**, focus in Quote | ![Both fields outlined red: "Enter the quote text." and "Enter the author's name."](screenshots/day-14-reactive-forms/02-empty-submit.png) **Empty submit:** focus moved to Quote, the first error |
| ![Author field with "Enter the author's name, not only spaces."](screenshots/day-14-reactive-forms/03-whitespace.png) **Whitespace only** | ![Quote: "The quote must be 1000 characters or fewer. It has 1012." Author: "must be 200 characters or fewer. It has 201."](screenshots/day-14-reactive-forms/04-too-long.png) **Too long:** a 1012-character paste is kept, not cut off |
| ![Kalam quote being saved: fields greyed and read-only, Cancel and "Saving…" dimmed](screenshots/day-14-reactive-forms/05-submitting.png) **Submitting:** POST held ~2 s | ![The new quote "Excellence is a continuous process and not an accident." by A. P. J. Abdul Kalam first in the list, toast "Quote added"](screenshots/day-14-reactive-forms/06-created.png) **201:** dialog closed, toast, new quote on page 1 |
| ![Tagore quote; the Author field shows the API's own message "The field Author must be a string with a minimum length of 1 and a maximum length of 200."](screenshots/day-14-reactive-forms/07-server-400.png) **Real 400** mapped onto Author | ![Gandhi quote kept, with the alert "Couldn't save the quote. The Quotes API failed (500). Please try again."](screenshots/day-14-reactive-forms/08-server-500.png) **500:** input kept; Save again retries |
| ![Alert "Can't reach the Quotes API. Check that it's running, then try again."](screenshots/day-14-reactive-forms/09-api-down.png) **API unreachable** | |

## 1. My brief to the agent

I approved the brief below, with two changes I made before the build: **Author
is required** (no "Unknown" default), and the form uses **Reactive Forms**. My
first draft said Signal Forms; I switched to Reactive Forms partway through the
build.

```text
Brief: Day 14 — create-a-quote form with validation and full a11y, on my real Week-1 Quotes API

Context
Angular 21 app at day-13-to-17-angular/quotes-client (standalone, zoneless, OnPush, signals,
Tailwind v4). The "Add quote" dialog in quotes-page is a hand-wired textarea + input with no
validation UI. Replace it with a proper form component. Keep the existing look; change only
what this needs. Don't touch the API project. No new npm packages in the app.

The endpoint (day-1/piece2/QuotesApi: read CreateQuoteRequest.cs, Quote.cs and
QuoteEndpointExtensions.cs, don't guess)
- POST /api/quotes   body { "author": string, "text": string }   (no other fields)
    201 → QuoteResponse { id, author, text, createdAt }, Location /api/quotes/{id}
    400 → ValidationProblem { errors: { "<Field>": string[] } }
          - [Required]: missing, empty or whitespace-only → "Author is required." /
            "Quote text is required."
          - [StringLength(200|1000, Min 1)] on the RAW string
          - then Quote.Create trims, re-checks 1..200 / 1..1000, field "Author" / "Text"
          Check the real casing of the error keys by POSTing a bad body; don't assume.
    500 → application/problem+json from ExceptionMiddleware
    API down → status 0 / dev-proxy 500 (describeError() already tells these apart)
- Limits live in one place: QUOTE_AUTHOR_MAX_LENGTH / QUOTE_TEXT_MAX_LENGTH in
  quote.model.ts. The validators must use them, not new numbers.

What to build
- CreateQuoteFormComponent (standalone, OnPush, inject()), built with Reactive Forms
  (ReactiveFormsModule, a typed non-nullable FormGroup).
  Model: { text: string; author: string }. Exactly these two fields, nothing invented.
- Validators that match the API exactly:
  text:   required (trimmed non-empty), trimmed length ≤ 1000
  author: REQUIRED (the API requires it; drop the "(optional)" / "Unknown" default),
          trimmed length ≤ 200
  Send trimmed values. No `maxlength` attribute that silently cuts off a paste: show a live
  counter and an error instead.
- When errors show: after the field is touched (blur), or on submit. Not while typing the
  first character.
- Submit:
  - invalid → mark all as touched; move focus to the FIRST invalid field in DOM order.
  - valid → submitting state: the button says "Saving…", no double submit, fields
    read-only, Cancel/Esc wait until the request settles.
  - 201 → close, toast, list reloads page 1 (reuse QuoteStore.add).
  - 400 → put each server message on its field (Author/Text), focus the first one.
  - 5xx / unreachable → form-level error (role="alert"), all input kept, Retry = submit again.
- Accessibility (the main point):
  - Every control has a <label for>; "required" is in the label text, not only a *.
  - aria-invalid="true" only while the field shows an error.
  - aria-describedby lists the hint/counter id + the error id, and only ids that exist in the
    DOM at that moment (a describedby pointing at a missing id reads nothing).
  - The error text says what to fix ("Author is required", "Text must be 1000 characters
    or fewer (1012 now)").
  - The counter is not a live region that announces every keystroke.
  - Dialog: role="dialog" + aria-modal + aria-labelledby, focus to the first field on open,
    Tab/Shift+Tab stay inside, Esc closes, focus goes back to the "Add quote" button.
  - Everything works from the keyboard only, Enter in the author field submits.

States and edges you must exercise and show me
- empty submit; whitespace-only; exactly 200/1000 vs 201/1001 chars (typed AND pasted);
  leading/trailing spaces that push the raw length over the limit but not the trimmed one;
  submitting (hold the POST ~2 s); server 400 (bypass the client check once to prove the
  mapping); server 500; API stopped; success.

Verification before you report done
- ng build with no warnings, ng test passing, grep for any / NgModule / constructor( / *ngIf.
- Real API on a COPY of quotes.db, in a real browser.
- Keyboard-only walkthrough, written step by step.
- axe-core injected into the running page (not added to package.json): 0 violations in the
  open dialog, both clean and in the error state.
- Accessibility-tree dump of each field (name, description, invalid) in the error state, to
  prove aria-describedby actually reads the message.
- List what breaks if the POST contract changes: field renamed, new required field,
  tightened length, different error-key casing.

Report: files changed and why, what you ran with results, anything you couldn't verify
(e.g. a real screen reader: say so, I'll do NVDA).
```

## 2. The agent's output

The full change is the branch diff. The form component and its template are
copied below as committed, after the fix in [section 3](#the-bug-i-caught-tab-leaves-the-modal-dialog).

### Files changed

| File | Change |
| --- | --- |
| `features/quotes/components/create-quote-form/create-quote-form.component.{ts,html}` | **New.** The form: a typed `FormGroup`, validators that match the API, error display, server-error mapping, the dialog's keyboard handling |
| `features/quotes/data/quote-store.ts` | `add()` trims both fields and **no longer invents `"Unknown"`**. It returns per-field server errors (`QuoteFieldErrors`) apart from the form-level message (`splitAddError`) |
| `features/quotes/pages/quotes-page/quotes-page.component.{ts,html}` | The ~75-line inline dialog and its draft signals are removed. The page opens and closes `<app-create-quote-form>` and returns focus to the button that opened it |
| `features/quotes/components/navbar/navbar.component.html` | `id="add-quote-button"`: where focus goes back to when the empty-state button that opened the dialog is gone |

### `create-quote-form.component.ts`

```ts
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
```

### `create-quote-form.component.html`

```html
<!--
  Native modal <dialog>: showModal() puts it in the top layer and makes the page behind it inert.
  onKeydown wraps Tab inside it (inert alone lets Tab leave for the browser UI) and handles Esc,
  so closing can be refused while the POST is in flight.
-->
<dialog
  #dialog
  aria-labelledby="add-quote-title"
  aria-describedby="add-quote-required-note"
  class="m-auto w-[calc(100%-2rem)] max-w-lg rounded-3xl bg-white p-0 shadow-xl backdrop:bg-slate-900/40 backdrop:backdrop-blur-sm"
  (click)="onDialogClick($event)"
  (keydown)="onKeydown($event)"
>
  <form novalidate class="p-6 sm:p-8" [formGroup]="form" [attr.aria-busy]="saving()" (ngSubmit)="save()">
    <h2 id="add-quote-title" class="text-xl font-bold text-slate-900">Add a quote</h2>
    <p id="add-quote-required-note" class="mt-1 text-sm text-slate-500">Both fields are required.</p>

    <!-- Quote text -->
    <div class="mt-5">
      <label for="quote-text" class="text-sm font-medium text-slate-700">
        Quote <span class="font-normal text-slate-500">(required)</span>
      </label>
      <textarea
        id="quote-text"
        rows="4"
        #textInput
        formControlName="text"
        aria-required="true"
        [readonly]="saving()"
        [attr.aria-invalid]="textError() ? 'true' : null"
        [attr.aria-describedby]="textError() ? 'quote-text-error quote-text-count' : 'quote-text-count'"
        placeholder="Dream big, work hard, stay focused."
        class="mt-1.5 w-full resize-none rounded-xl border border-slate-200 bg-slate-50/70 px-4 py-3 text-slate-900 placeholder:text-slate-400 read-only:opacity-60 focus:border-indigo-300 focus:bg-white focus:ring-4 focus:ring-indigo-100 focus:outline-none aria-invalid:border-rose-500 aria-invalid:focus:ring-rose-100"
      ></textarea>
      <div class="mt-1 flex items-start gap-3">
        @if (textError(); as message) {
          <p id="quote-text-error" class="flex items-start gap-1.5 text-sm text-rose-700">
            <svg viewBox="0 0 20 20" class="mt-0.5 size-4 shrink-0" fill="currentColor" aria-hidden="true">
              <path fill-rule="evenodd" d="M18 10a8 8 0 1 1-16 0 8 8 0 0 1 16 0Zm-8-5a.75.75 0 0 1 .75.75v4.5a.75.75 0 0 1-1.5 0v-4.5A.75.75 0 0 1 10 5Zm0 10a1 1 0 1 0 0-2 1 1 0 0 0 0 2Z" clip-rule="evenodd" />
            </svg>
            {{ message }}
          </p>
        }
        <!-- Not a live region: it would announce on every keystroke. Read as the field's description. -->
        <p
          id="quote-text-count"
          class="ml-auto shrink-0 text-xs"
          [class.text-slate-500]="textLength() <= maxTextLength"
          [class.text-rose-700]="textLength() > maxTextLength"
        >
          {{ textLength() }} of {{ maxTextLength }} characters
        </p>
      </div>
    </div>

    <!-- Author -->
    <div class="mt-2">
      <label for="quote-author" class="text-sm font-medium text-slate-700">
        Author <span class="font-normal text-slate-500">(required)</span>
      </label>
      <input
        id="quote-author"
        type="text"
        autocomplete="off"
        #authorInput
        formControlName="author"
        aria-required="true"
        [readonly]="saving()"
        [attr.aria-invalid]="authorError() ? 'true' : null"
        [attr.aria-describedby]="authorError() ? 'quote-author-error quote-author-count' : 'quote-author-count'"
        placeholder="Who said it?"
        class="mt-1.5 w-full rounded-xl border border-slate-200 bg-slate-50/70 px-4 py-3 text-slate-900 placeholder:text-slate-400 read-only:opacity-60 focus:border-indigo-300 focus:bg-white focus:ring-4 focus:ring-indigo-100 focus:outline-none aria-invalid:border-rose-500 aria-invalid:focus:ring-rose-100"
      />
      <div class="mt-1 flex items-start gap-3">
        @if (authorError(); as message) {
          <p id="quote-author-error" class="flex items-start gap-1.5 text-sm text-rose-700">
            <svg viewBox="0 0 20 20" class="mt-0.5 size-4 shrink-0" fill="currentColor" aria-hidden="true">
              <path fill-rule="evenodd" d="M18 10a8 8 0 1 1-16 0 8 8 0 0 1 16 0Zm-8-5a.75.75 0 0 1 .75.75v4.5a.75.75 0 0 1-1.5 0v-4.5A.75.75 0 0 1 10 5Zm0 10a1 1 0 1 0 0-2 1 1 0 0 0 0 2Z" clip-rule="evenodd" />
            </svg>
            {{ message }}
          </p>
        }
        <p
          id="quote-author-count"
          class="ml-auto shrink-0 text-xs"
          [class.text-slate-500]="authorLength() <= maxAuthorLength"
          [class.text-rose-700]="authorLength() > maxAuthorLength"
        >
          {{ authorLength() }} of {{ maxAuthorLength }} characters
        </p>
      </div>
    </div>

    <!-- Server error / API down. Everything typed is kept; Save again is the retry. -->
    @if (formError(); as message) {
      <div role="alert" class="mt-4 rounded-xl border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-slate-700">
        <p class="font-medium text-rose-800">Couldn't save the quote.</p>
        <p class="mt-0.5">{{ message }}</p>
      </div>
    }

    <!-- Always in the DOM, so the change to "Saving quote…" is announced. -->
    <p role="status" class="sr-only">{{ saving() ? 'Saving quote…' : '' }}</p>

    <div class="mt-7 flex justify-end gap-3">
      <!-- aria-disabled, not disabled: a disabled button drops keyboard focus to <body>. -->
      <button
        type="button"
        (click)="requestClose()"
        [attr.aria-disabled]="saving() ? 'true' : null"
        class="rounded-xl border border-slate-200 px-4 py-2.5 font-medium text-slate-700 transition hover:bg-slate-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 aria-disabled:cursor-not-allowed aria-disabled:opacity-50"
      >
        Cancel
      </button>
      <button
        type="submit"
        [attr.aria-disabled]="saving() ? 'true' : null"
        class="inline-flex items-center gap-2 rounded-xl bg-indigo-600 px-5 py-2.5 font-medium text-white transition hover:bg-indigo-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 aria-disabled:cursor-not-allowed aria-disabled:opacity-50"
      >
        @if (saving()) {
          <svg viewBox="0 0 24 24" class="size-4 animate-spin" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" aria-hidden="true">
            <path d="M12 3a9 9 0 1 0 9 9" />
          </svg>
          Saving…
        } @else {
          Save quote
        }
      </button>
    </div>
  </form>
</dialog>
```

### `quote-store.ts` (the changed part)

```ts
/** Server validation messages per form field, from a 400 ValidationProblem. */
export type QuoteFieldErrors = Partial<Record<keyof NewQuote, string[]>>;
/** On failure: field errors go next to their field; `message` (if any) is for the whole form. */
export type AddResult = { ok: true } | { ok: false; fieldErrors: QuoteFieldErrors; message: string | null };

// … in QuoteStore:
  /**
   * POST, then show page 1, where the API puts the newest quote.
   * Values are trimmed first: the API's [StringLength] counts the RAW string, so " x…x " with
   * 1000 characters inside would be rejected although Quote.Create would accept it trimmed.
   * Validation (both fields required, length limits) belongs to the form; the API re-checks it.
   */
  async add(input: NewQuote): Promise<AddResult> {
    if (this._saving()) return { ok: false, fieldErrors: {}, message: 'A quote is already being saved.' };
    const quote: NewQuote = { author: input.author.trim(), text: input.text.trim() };

    this._saving.set(true);
    try {
      await firstValueFrom(this.api.create(quote));
    } catch (error) {
      return { ok: false, ...splitAddError(error) };
    } finally {
      this._saving.set(false);
    }
    void this.loadPage(1);
    return { ok: true };
  }

// … module level:
/**
 * POST /api/quotes 400s are ValidationProblem bodies keyed by the C# property name:
 * { "errors": { "Author": [...], "Text": [...] } } (PascalCase, checked against the real API).
 * Keys are matched case-insensitively so a camelCase serializer change doesn't drop them;
 * a key that is not a form field is shown as a form-level message instead of being lost.
 */
function splitAddError(error: unknown): { fieldErrors: QuoteFieldErrors; message: string | null } {
  if (!(error instanceof HttpErrorResponse && error.status === 400 && isValidationProblem(error.error))) {
    return { fieldErrors: {}, message: describeError(error) };
  }
  const fieldErrors: QuoteFieldErrors = {};
  const unmatched: string[] = [];
  for (const [key, messages] of Object.entries(error.error.errors)) {
    const field = key.toLowerCase();
    if (field === 'author' || field === 'text') fieldErrors[field] = messages;
    else unmatched.push(...messages);
  }
  return { fieldErrors, message: unmatched.length > 0 ? unmatched.join(' ') : null };
}
```

## 3. Verification log

### Setup

- **API:** `dotnet run` with `ConnectionStrings__DefaultConnection` pointing at a
  **fresh** SQLite file, so my real `quotes.db` was never written to. The
  contract checks above ran on a copy of `quotes.db`. For the browser run, the
  fresh database was seeded with six real quotes by Indian authors (Gandhi,
  Tagore, Ambedkar, Kalpana Chawla, Vivekananda, Kalam), and the quotes typed
  into the form are by Indian authors too. Only the length tests (step 6) use
  filler text, because no real quote is 1000+ characters. The script deletes
  that filler quote again before the later screenshots.
- **App:** `ng serve`, with `/api` proxied to the API.
- **Browser:** headless Chrome, driven through the DevTools Protocol by a
  throwaway Node script (no packages; not committed). It presses real keys
  (`Input.dispatchKeyEvent`). It "pastes" with `Input.insertText`. It reads
  Chrome's **accessibility tree** (`Accessibility.getPartialAXTree`), which is
  what a screen reader gets. It runs **axe-core 4.14.1** inside the page; axe
  was downloaded to a temp folder, not added to `package.json`. The `Fetch`
  domain holds the POST, answers it with a 500, fails it as connection refused,
  or rewrites the body once to get a real 400.
- **Build, tests, rule checks:** `ng build`: no errors, no warnings.
  `ng test`: 1/1 passing. `grep` over `src/` for `any` (`: any`, `<any>`,
  `as any`, `any[]`), `NgModule`, `constructor(`, `*ngIf`, `*ngFor`, `@Input(`,
  `@Output(` and `zone.js` found nothing.

### Run output (after the fix)

Each line is what the script observed. `description` is the accessible
description that `aria-describedby` builds; `invalid` and `required` are the
states a screen reader announces.

```text
## 1. Open with the keyboard only
  Tab path: BODY → a "QuoteHub" → #add-quote-button → Enter
  dialog open=true, :modal=true, focus=#quote-text
  dialog: role=dialog name="Add a quote" description="Both fields are required." invalid=undefined required=undefined
  text  : role=textbox name="Quote (required)" description="0 of 1000 characters" invalid=false required=true
  author: role=textbox name="Author (required)" description="0 of 200 characters" invalid=false required=true
  axe [fresh dialog]: 0 violation(s)

## 2. Tab order inside the dialog (does focus stay in?)
  Tab ×5: #quote-text → #quote-author → button "Cancel" → button "Save quote" → #quote-text → #quote-author
  Shift+Tab ×5: #quote-author → #quote-text → button "Save quote" → button "Cancel" → #quote-author → #quote-text

## 3. Empty submit (Enter on Save)
  on: button "Save quote"
  POSTs sent: 0; focus moved to: #quote-text
  text  : role=textbox name="Quote (required)" description="Enter the quote text. 0 of 1000 characters" invalid=true required=true
  author: role=textbox name="Author (required)" description="Enter the author's name. 0 of 200 characters" invalid=true required=true
  describedby text="quote-text-error quote-text-count", ids exist: true
  axe [error state]: 0 violation(s)

## 4. Fix the text only, submit again → focus goes to the author
  text after typing: role=textbox name="Quote (required)" description="52 of 1000 characters" invalid=false required=true
  POSTs sent: 0; focus: #quote-author; author: role=textbox name="Author (required)" description="Enter the author's name. 0 of 200 characters" invalid=true required=true

## 5. Whitespace only
  author "    " then Tab: role=textbox name="Author (required)" description="Enter the author's name, not only spaces. 0 of 200 characters" invalid=true required=true

## 6. Length limits (insertText = a paste)
  author 200: invalid=false
  author 201: role=textbox name="Author (required)" description="The author must be 200 characters or fewer. It has 201. 201 of 200 characters" invalid=true required=true
  text paste 1012: value length kept=1012; role=textbox name="Quote (required)" description="The quote must be 1000 characters or fewer. It has 1012. 1012 of 1000 characters" invalid=true required=true
  text "  "+1000+"  " (raw 1004, trimmed 1000): invalid=false
  author " "+199+" " (raw 201, trimmed 199): invalid=false
  → POST /api/quotes {"author":"zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz… [mode=pass]
  sent author length=199, text length=1000 → 201, dialog closed; focus=#add-quote-button
  (filler quote deleted, list reloaded)

## 7. Esc closes and focus returns to the trigger
  after Esc: dialog=false, focus=#add-quote-button

## 8. Submitting (POST held ~2 s)
  → POST /api/quotes {"author":"A. P. J. Abdul Kalam","text":"Excellence is a continuous process and not an accident."} [mode=hold]
  focus=#quote-author; button="Saving…" aria-disabled=true
  text: role=textbox name="Quote (required)" description="55 of 1000 characters" invalid=false required=true readonly=true
  status region: "Saving quote…", form aria-busy=true
  Enter ×2 + typing + Esc while saving: POSTs=1, value="A. P. J. Abdul Kalam", dialog open=true
  released → 201: dialog closed, toast="Quote added", new quote on page 1, focus=#add-quote-button

## 9. Server 400 (client check bypassed once: author rewritten to 201 chars in flight)
  → POST /api/quotes {"author":"Rabindranath Tagore","text":"Faith is the bird that feels the light and sings when the dawn is still dark."} [mode=rewrite-author]
  dialog open=true, focus=#quote-author
  author: role=textbox name="Author (required)" description="The field Author must be a string with a minimum length of 1 and a maximum length of 200. 19 of 200 characters" invalid=true required=true
  form alert: none
  after editing author: role=textbox name="Author (required)" description="20 of 200 characters" invalid=false required=true

## 10. Server 500, then Retry
  → POST /api/quotes {"author":"Mahatma Gandhi","text":"The weak can never forgive. Forgiveness is the attribute of the strong."} [mode=500]
  alert: "Couldn't save the quote. The Quotes API failed (500). Please try again."; focus=#quote-author; values kept: "The weak can never forgive. Forgiveness is the attribute of the strong." / "Mahatma Gandhi"
  axe [server-error state]: 0 violation(s)
  → POST /api/quotes {"author":"Mahatma Gandhi","text":"The weak can never forgive. Forgiveness is the attribute of the strong."} [mode=pass]
  Enter again (retry): POSTs=2, closed after 201, focus=#add-quote-button

## 11. API unreachable (connection refused)
  → POST /api/quotes {"author":"Swami Vivekananda","text":"Arise, awake, and stop not till the goal is reached."} [mode=down]
  alert: "Couldn't save the quote. Can't reach the Quotes API. Check that it's running, then try again."; dialog open=true

## 12. Backdrop click closes
  dialog open after backdrop click=false
```

### States covered

| State | What happened | Step |
| --- | --- | --- |
| Empty | No POST. Both errors shown, focus on **Quote** (first in DOM order), `invalid=true` and the message is in each field's description | 3 |
| Invalid: one field fixed | Focus goes to **Author**, the remaining error | 4 |
| Invalid: whitespace only | "Enter the author's name, not only spaces." (`Validators.required` alone lets `"    "` through; the API rejects it) | 5 |
| Invalid: limits | 200 ok / 201 error; 1000 ok / 1012 error; the 1012-character paste is **kept** | 6 |
| Raw vs trimmed length | `"  "+1000+"  "` and `" "+199+" "` are valid, sent trimmed (1000 / 199), **201** (the API would 400 the raw author) | 6 |
| Submitting | "Saving…", `aria-disabled`, fields `readonly`, `role="status"` says "Saving quote…", `aria-busy`; Enter ×2, typing and Esc do nothing; **1 POST** | 8 |
| Success | Dialog closed, toast "Quote added", new quote first on page 1, focus back on **Add Quote** | 6, 8 |
| Server 400 (real API) | The API's own message on **Author**, focus there, no form-level alert; editing the field clears it | 9 |
| Server 500 | `role="alert"` "Couldn't save the quote. The Quotes API failed (500)…", values kept; pressing Save again sends the 2nd POST, which gets 201 | 10 |
| API unreachable | `role="alert"` "Can't reach the Quotes API…", dialog stays open | 11 |
| Esc / backdrop | Close, focus back on the trigger | 7, 12 |

### Keyboard path

Starting with nothing focused: **Tab** → QuoteHub logo → **Tab** → Add Quote →
**Enter** opens the dialog with focus in Quote → type → **Tab** → Author → type
→ **Enter** submits (implicit submission from the text input) → the dialog
closes and focus is back on Add Quote. Inside the dialog, Tab cycles Quote →
Author → Cancel → Save quote → Quote, and Shift+Tab runs the other way. **Esc**
closes the dialog, except while saving.

### axe and the accessibility tree

The exercise allows a screen reader **or** axe. I used axe, plus Chrome's
accessibility tree (what a screen reader reads from), instead of a live screen
reader.

- **axe-core:** **0 violations** in three states: freshly opened, empty-submit
  errors, and the server-500 alert.
- **Accessibility tree:** in the error state, Chrome exposes Quote as
  `role=textbox name="Quote (required)" description="Enter the quote text. 0 of
  1000 characters" invalid=true required=true`. `aria-describedby="quote-text-error quote-text-count"`,
  and both ids exist in the DOM (checked). When there is no error, the
  description is only the counter: the error id is never referenced while its
  element is absent.
- **Live regions:** the server error is a `role="alert"` (step 10/11 text above),
  and "Saving quote…" is written into a `role="status"` region that is always in
  the DOM (step 8), so both are announced when they change.
- **Not done:** a pass with a real screen reader (NVDA / Narrator). These checks
  show what is exposed to one, not how a particular reader speaks it.

### The bug I caught: Tab leaves the "modal" dialog

The agent built the dialog on a native `<dialog>` opened with `showModal()`.
Its code comment claimed: *"showModal() makes the rest of the page inert, so Tab
and the screen-reader cursor can't leave it."* The brief required *"Tab/Shift+Tab
stay inside"*. The first run's Tab log showed otherwise:

```text
## 2. Tab order inside the dialog (does focus stay in?)
  Tab ×5: #quote-text → #quote-author → button "Cancel" → button "Save quote" → BODY → #quote-text
  Shift+Tab ×5: #quote-text → BODY → button "Save quote" → button "Cancel" → #quote-author → #quote-text
```

`inert` stops focus from reaching the **page** behind the dialog, but from the
last control Tab still leaves the document. In a real browser it goes to the
address bar, and a keyboard user has to tab through the browser UI to get back.
That breaks the brief and the WAI-ARIA APG modal pattern ("Tab from the last
element moves focus to the first"). axe didn't flag it, because it is runtime
behaviour, not markup.

**Fix (asked of the agent):** the dialog's `keydown` handler now also handles
**Tab**. From the last control it moves to the first, and Shift+Tab from the
first moves to the last (`onKeydown` in the component). The comments were
corrected too. After the fix:

```text
  Tab ×5: #quote-text → #quote-author → button "Cancel" → button "Save quote" → #quote-text → #quote-author
  Shift+Tab ×5: #quote-author → #quote-text → button "Save quote" → button "Cancel" → #quote-author → #quote-text
```

A wrong assumption from **before** this task was fixed too, by the brief. The
old dialog treated Author as optional and the store sent `"Unknown"`. The API's
`[Required]` on `Author` says it isn't optional; the old client just hid that by
inventing a value.

### What breaks if the POST contract changes

| Change in `CreateQuoteRequest` / `Quote` | What this form does | What needs changing |
| --- | --- | --- |
| **Field renamed** (e.g. `Text` → `Content`) | Nothing breaks at compile time. The POST still sends `text`, which the API ignores, so every save gets 400 `{"Content":[…]}`. `splitAddError` can't match `content` to a control, so the message appears as the **form-level alert** (not lost), but the user can't fix it. The list breaks too (`QuoteResponse.text`). | `NewQuote` / `QuoteResponse` in the client, the control name, the label |
| **New required field** (e.g. `Source`) | Every save gets 400 with `Source` in the errors: shown as the form-level alert, with no field to fill in | A new control + validators + label / error / `aria-describedby` wiring |
| **Tightened length** (e.g. author 200 → 100) | The client still allows 200. An author of 150 passes the client and gets the API's 400, which lands on **Author** (step 9 proves the mapping). But the counter still says "150 of 200 characters", next to an error that says the max is 100 | Change `QUOTE_AUTHOR_MAX_LENGTH`: validator, counter and message all read it |
| **Loosened length** (e.g. text → 2000) | The client blocks valid input between 1001 and 2000 characters | The same constant |
| **Error keys camelCased** (`author`) | Still works: keys are matched case-insensitively | — |
| **Server message wording** | Only 400s show the server's text (verbatim); the client's own messages don't depend on it | — |
| **Trimming dropped from `Quote.Create`** | No effect: the client already sends trimmed values | — |
| **Response shape** (`201` body) | `add()` doesn't read the body; it reloads page 1. The detail view and list would break, not the form | `toQuote()` |
