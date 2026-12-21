# Day 14: Signal Forms preview (create a quote, again)

**Exercise:** Brief Claude Code to rebuild the same create-a-quote form with
the Signal Forms preview API, plus a short comparison to the reactive-forms
version. Read the diff like a colleague's PR. Verify the same states as the
reactive version (pristine/dirty/touched, validators firing, error display, a
clean submit and a failed submit). Catch one thing the agent got wrong and make
it fix it.

| Deliverable | Where |
| --- | --- |
| Brief | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| Agent's output (the Signal Forms version) | [2. The agent's output](#2-the-agents-output) ([create-quote-signal-form.component.ts](../quotes-client/src/app/features/quotes/components/create-quote-signal-form/create-quote-signal-form.component.ts), [.html](../quotes-client/src/app/features/quotes/components/create-quote-signal-form/create-quote-signal-form.component.html)) |
| Verification log | [3. Verification log](#3-verification-log) |
| What I caught and made it fix | [4. What I caught](#4-what-i-caught) |
| What breaks if the API contract changes | [5. If the POST contract changes](#5-if-the-post-contract-changes) |
| Signal Forms vs reactive | [6. Comparison](#6-signal-forms-vs-reactive-forms) |
| Screenshots | Same as the reactive version: [screenshots/day-14-reactive-forms/](screenshots/day-14-reactive-forms/) (the template and rendered UI are unchanged) |
| Full diff | Branch `day-14-signal-forms` against `day-14-reactive-forms` |

**The API:** the same Week-1 Quotes API as the reactive version,
[`day-1/piece2/QuotesApi`](../../day-1/piece2/QuotesApi/), not modified. The
endpoint is `POST /api/quotes` with body
[`CreateQuoteRequest`](../../day-1/piece2/QuotesApi/DTOs/CreateQuoteRequest.cs)
`{ author, text }`. Nothing else is accepted.

| Field | API rule | Signal Forms rule |
| --- | --- | --- |
| `text` | `[Required]`, `[StringLength(1000, MinimumLength = 1)]`, `Quote.Create` trims and rejects blank | `required()`, `validate()` not only spaces, `validate()` trimmed length ≤ 1000 |
| `author` | `[Required]`, `[StringLength(200, MinimumLength = 1)]`, `Quote.Create` trims and rejects blank | `required()`, `validate()` not only spaces, `validate()` trimmed length ≤ 200 |

Responses: **201** Created, **400** ValidationProblem (`errors.Text[]` /
`errors.Author[]`), **5xx** with `application/problem+json`, or no answer.

## 1. My brief to the agent

> **Goal:** Rebuild the "Add a quote" dialog with Angular 21's experimental
> Signal Forms (`@angular/forms/signals`). Keep the reactive version and build
> the new one beside it, for comparison.
>
> **API contract (don't add anything):** `POST /api/quotes`, body
> `{ text: string, author: string }`, nothing else.
> - `text`: required, not only spaces, at most 1000 characters after trimming.
> - `author`: required, not only spaces, at most 200 characters after trimming.
> - Responses: 201 Created. 400 ValidationProblem with `errors.text[]` /
>   `errors.author[]`. 5xx, or API down.
>
> **Build:**
> 1. A new `create-quote-signal-form` component. It reuses `QuoteStore.add`,
>    `QUOTE_*_MAX_LENGTH`, and the same dialog, focus and Esc/Tab behaviour.
> 2. The model is `signal({ text: '', author: '' })`, and `form()` gets schema
>    validators: `required`, a custom "not only spaces" rule and a custom "max
>    trimmed length" rule. No `maxLength`/`maxlength` (same reasons as before).
> 3. Errors show only after blur or submit, with the same wording as the
>    reactive form.
> 4. Submit: if invalid, mark all fields touched and focus the first invalid
>    one. On 201, emit `created`. On 400, put each server message on its own
>    field and clear it when that field is edited. On 5xx, show the form-level
>    error, and Save retries with the input unchanged.
> 5. A temporary toggle on the quotes page switches between the reactive and
>    signal versions, so both can be tested the same way.
>
> **Doc:** the brief, a verification log (pristine/dirty/touched, each
> validator, error display, clean submit, failed 400 submit forced by a bypass,
> 5xx submit), one bug caught in the diff and its fix, what breaks if the
> contract changes, and a short comparison. It must not claim parity.
>
> **Rules:** Only what this needs. A new branch `day-14-signal-forms`. Commit
> only `day-13-to-17-angular/`. ~~Run against the Azure SQL dev database.~~

The last line was **my** wrong assumption in the brief. It is corrected in
[section 4](#4-what-i-caught).

## 2. The agent's output

### Files changed

| File | Change |
| --- | --- |
| [`create-quote-signal-form.component.ts`](../quotes-client/src/app/features/quotes/components/create-quote-signal-form/create-quote-signal-form.component.ts) | New. 185 lines (reactive: 199) |
| [`create-quote-signal-form.component.html`](../quotes-client/src/app/features/quotes/components/create-quote-signal-form/create-quote-signal-form.component.html) | New. The reactive template with only the bindings changed (diff below) |
| [`quotes-page.component.ts`](../quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.ts) / [`.html`](../quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.html) | `?form=signal` opens the Signal Forms version; otherwise the reactive one, as before |

`QuoteStore`, `quote.model.ts` and the reactive component are unchanged.

### The form (the part that differs)

```ts
private readonly model = signal<NewQuote>({ text: '', author: '' });

protected readonly form = form(
  this.model,
  (quote) => {
    quoteFieldRules(quote.text, 'the quote text', 'The quote', QUOTE_TEXT_MAX_LENGTH, this.saving);
    quoteFieldRules(quote.author, "the author's name", 'The author', QUOTE_AUTHOR_MAX_LENGTH, this.saving);
  },
  {
    submission: {
      action: (quote) => this.save(quote),          // runs only when no field is invalid
      onInvalid: () => { this.formError.set(null); this.focusFirstInvalid(); },
    },
  },
);

protected readonly textError = computed(() => visibleError(this.form.text));
protected readonly textLength = computed(() => this.form.text().value().trim().length);

function quoteFieldRules(path: SchemaPath<string>, what: string, label: string, max: number, saving: () => boolean) {
  required(path, { message: `Enter ${what}.` });
  validate(path, ({ value }) =>
    value() !== '' && value().trim() === '' ? { kind: 'blank', message: `Enter ${what}, not only spaces.` } : null);
  validate(path, ({ value }) => {
    const length = value().trim().length;
    return length > max ? { kind: 'tooLong', message: `${label} must be ${max} characters or fewer. It has ${length}.` } : null;
  });
  readonly(path, saving);   // see section 4
}

function visibleError(field: FieldTree<string>): string | null {
  const state = field();
  if (!state.touched()) return null;
  return state.errors()[0]?.message ?? null;
}
```

The 400 path returns the server's messages as errors on their fields. `submit()`
stores them, and Signal Forms drops each one when that field's value changes:

```ts
private async save(quote: FieldTree<NewQuote>) {
  this.formError.set(null);
  const result = await this.store.add(quote().value());
  if (result.ok) { this.created.emit(); return undefined; }

  this.formError.set(result.message);
  const { text, author } = result.fieldErrors;
  const errors: ValidationError.WithOptionalFieldTree[] = [];
  if (text) errors.push({ kind: 'server', fieldTree: quote.text, message: text.join(' ') });
  if (author) errors.push({ kind: 'server', fieldTree: quote.author, message: author.join(' ') });
  this.focusFirstInvalid();
  return errors;
}
```

### Template diff against the reactive template

```diff
-  <form novalidate class="p-6 sm:p-8" [formGroup]="form" [attr.aria-busy]="saving()" (ngSubmit)="save()">
+  <form class="p-6 sm:p-8" [formRoot]="form" [attr.aria-busy]="saving()">
 ...
-        #textInput
-        formControlName="text"
+        [formField]="form.text"
-        [readonly]="saving()"
 ...
-        #authorInput
-        formControlName="author"
+        [formField]="form.author"
-        [readonly]="saving()"
```

- `[formRoot]` sets `novalidate` and calls `submit()` itself.
- The `#textInput`/`#authorInput` refs are gone: `field().focusBoundControl()`
  replaces them.
- `[readonly]` had to go, because the compiler rejects it on a `[formField]`
  element ("Binding to 'readonly' is not allowed on nodes using the
  '[formField]' directive"). It became a `readonly()` schema rule.

## 3. Verification log

**Setup:**
- **API:** a second copy of the built day-1 API, on `:5240`, against a
  **scratch** SQLite file. It was seeded with six real quotes. My own API on
  `:5139` and `ng serve` on `:4200` were already running and were not touched.
- **App:** `ng serve --port 4300`, with `/api` proxied to `:5240`.
- **Browser:** headless Chrome, driven over the DevTools Protocol by a
  throwaway Node script (no packages, not committed), the same approach as the
  reactive run.
  - It presses real keys and "pastes" with `Input.insertText`.
  - It reads each field's `dirty`/`touched`/`invalid`/`errors` straight from
    the component with `ng.getComponent()`.
  - It reads `aria-invalid`, the `aria-describedby` text, and the
    `required`/`readonly`/`maxlength` attributes from the DOM.
  - The `Fetch` domain holds the POST, answers it with a 500, fails it as
    connection refused, or rewrites the body once to get a real 400 from the
    API.
- **Build, tests, rule checks:** `ng build` showed no errors and no warnings.
  `ng test` passed 1/1. A `grep` over `src/` for `any`, `NgModule`,
  `constructor(`, `*ngIf`, `*ngFor`, `@Input(`, `@Output(` and `zone.js` found
  nothing.

In the log below, `shown` is the message the template renders, `null` when
hidden.

```text
## 1. Open → pristine
  dialog open=true, component=true, focus=#quote-text
  fresh:
    text  : len=0 dirty=false touched=false invalid=true errors=required  shown=null
    author: len=0 dirty=false touched=false invalid=true errors=required  shown=null
    form  : dirty=false touched=false invalid=true submitting=false
  text  : aria-invalid=null required=true readonly=false maxlength=null description="0 of 1000 characters"

## 2. Type then clear the quote (dirty, not touched yet), then Tab away (touched)
  after typing "B":
    text  : len=1 dirty=true touched=false invalid=false errors=-  shown=null
    author: len=0 dirty=false touched=false invalid=true errors=required  shown=null
    form  : dirty=true touched=false invalid=true submitting=false
  after Backspace (empty again, still focused):
    text  : len=0 dirty=true touched=false invalid=true errors=required  shown=null
    author: len=0 dirty=false touched=false invalid=true errors=required  shown=null
    form  : dirty=true touched=false invalid=true submitting=false
  after Tab (blur):
    text  : len=0 dirty=true touched=true invalid=true errors=required  shown="Enter the quote text."
    author: len=0 dirty=false touched=false invalid=true errors=required  shown=null
    form  : dirty=true touched=true invalid=true submitting=false
  text  : aria-invalid=true required=true readonly=false maxlength=null description="Enter the quote text. 0 of 1000 characters"

## 3. Empty submit (focus Save, Enter)
  POSTs sent: 0; focus moved to: #quote-text
  after empty submit:
    text  : len=0 dirty=true touched=true invalid=true errors=required  shown="Enter the quote text."
    author: len=0 dirty=false touched=true invalid=true errors=required  shown="Enter the author's name."
    form  : dirty=true touched=true invalid=true submitting=false
  text  : aria-invalid=true required=true readonly=false maxlength=null description="Enter the quote text. 0 of 1000 characters"
  author: aria-invalid=true required=true readonly=false maxlength=null description="Enter the author's name. 0 of 200 characters"

## 4. Fix the text only, submit again → focus goes to Author
  POSTs sent: 0; focus: #quote-author
  author: aria-invalid=true required=true readonly=false maxlength=null description="Enter the author's name. 0 of 200 characters"

## 5. Whitespace only
  author "    ": aria-invalid=true required=true readonly=false maxlength=null description="Enter the author's name, not only spaces. 0 of 200 characters"

## 6. Length limits (insertText = a paste)
  author 200: -
  author 201: aria-invalid=true required=true readonly=false maxlength=null description="The author must be 200 characters or fewer. It has 201. 201 of 200 characters"
  text paste 1012: value length kept=1012; aria-invalid=true required=true readonly=false maxlength=null description="The quote must be 1000 characters or fewer. It has 1012. 1012 of 1000 characters"
  text "  "+1000+"  " (raw 1004, trimmed 1000): errors=-
  author " "+199+" " (raw 201, trimmed 199): errors=-

## 7. Esc closes; reopening starts pristine again
  after Esc: dialog=false, focus=#add-quote-button
  reopened:
    text  : len=0 dirty=false touched=false invalid=true errors=required  shown=null
    author: len=0 dirty=false touched=false invalid=true errors=required  shown=null
    form  : dirty=false touched=false invalid=true submitting=false

## 8. Clean submit, POST held ~2 s (submitting state)
  → POST /api/quotes {"author":"A. P. J. Abdul Kalam","text":"Excellence is a continuous process and not an accident."} [mode=hold]
  button="Saving…" aria-disabled=true
  text  : aria-invalid=null required=true readonly=true maxlength=null description="55 of 1000 characters"
  while saving:
    text  : len=55 dirty=false touched=false invalid=false errors=-  shown=null
    author: len=20 dirty=false touched=false invalid=false errors=-  shown=null
    form  : dirty=false touched=true invalid=false submitting=true
  Enter ×2 + Esc while saving: POSTs=1, dialog open=true
  released → dialog open=false, toast="Quote added", first card has Kalam=true, focus=#add-quote-button

## 9. Failed submit: server 400 (client check bypassed once: author rewritten to 201 chars in flight)
  → POST /api/quotes {"author":"Rabindranath Tagore","text":"Faith is the bird that feels the light and sings when the dawn is still dark."} [mode=rewrite-author]
  dialog open=true, focus=#quote-author
  after 400:
    text  : len=77 dirty=true touched=true invalid=false errors=-  shown=null
    author: len=19 dirty=true touched=true invalid=true errors=server  shown="The field Author must be a string with a minimum length of 1 and a maximum length of 200."
    form  : dirty=true touched=true invalid=true submitting=false
  author: aria-invalid=true required=true readonly=false maxlength=null description="The field Author must be a string with a minimum length of 1 and a maximum length of 200. 19 of 200 characters"
  form alert: none
  after editing author:
    text  : len=77 dirty=true touched=true invalid=false errors=-  shown=null
    author: len=20 dirty=true touched=true invalid=false errors=-  shown=null
    form  : dirty=true touched=true invalid=false submitting=false
  author: aria-invalid=null required=true readonly=false maxlength=null description="20 of 200 characters"

## 10. Failed submit: server 500, then retry
  → POST /api/quotes {"author":"Mahatma Gandhi","text":"The weak can never forgive. Forgiveness is the attribute of the strong."} [mode=500]
  alert: "Couldn't save the quote.The Quotes API failed (500). Please try again."; focus=BUTTON "Save quote"; dialog open=true
  after 500:
    text  : len=71 dirty=true touched=true invalid=false errors=-  shown=null
    author: len=14 dirty=true touched=true invalid=false errors=-  shown=null
    form  : dirty=true touched=true invalid=false submitting=false
  → POST /api/quotes {"author":"Mahatma Gandhi","text":"The weak can never forgive. Forgiveness is the attribute of the strong."} [mode=pass]
  Enter again (retry): POSTs=2, dialog open=false

## 11. API unreachable
  → POST /api/quotes {"author":"Swami Vivekananda","text":"Arise, awake, and stop not till the goal is reached."} [mode=down]
  alert: "Couldn't save the quote.Can't reach the Quotes API. Check that it's running, then try again."; dialog open=true

## 12a. Server 400 on the TEXT field; Save again without editing; then Enter inside the author input
  → POST /api/quotes {"author":"Swami Vivekananda","text":"Arise, awake, and stop not till the goal is reached."} [mode=rewrite-text]
  focus=#quote-text; text: aria-invalid=true required=true readonly=false maxlength=null description="The field Text must be a string with a minimum length of 1 and a maximum length of 1000. 52 of 1000 characters"
  Save again, nothing edited: POSTs=1 (server error still blocks), focus=#quote-text
  after editing text: errors=-
  → POST /api/quotes {"author":"Swami Vivekananda","text":"Arise, awake, and stop not till the goal is reached!"} [mode=pass]
  Enter inside author input: POSTs=2, dialog open=false

## 12. Backdrop click closes
  dialog open after backdrop click=false
```

### States covered

| State | What happened | Step |
| --- | --- | --- |
| **Pristine** | `dirty=false touched=false`, `invalid=true` (`required`), but no message shown and no `aria-invalid` | 1, 7 |
| **Dirty, not touched** | Typing "B" sets `dirty=true`. Clearing it makes the field invalid again, but the message stays hidden while the field still has focus | 2 |
| **Touched** | Tab away sets `touched=true`, and "Enter the quote text." appears, wired through `aria-describedby` | 2 |
| `required` fires | Empty submit: no POST, both messages shown, focus on **Quote** | 3 |
| Focus to the first invalid field | Text fixed, submit again: focus goes to **Author** | 4 |
| Custom "not only spaces" fires | `"    "` passes `required()` (only `''` counts as empty); the `blank` rule catches it | 5 |
| Custom trimmed-length rule fires | 200 is OK, 201 is an error. A 1012-character paste is **kept** (no `maxlength` attribute) and shows an error. Spaces around 1000/199 characters are not counted | 6 |
| **Clean submit** | `submitting=true`, fields `readonly`, "Saving…", Enter ×2 + Esc → still **1** POST. 201: dialog closes, toast, new quote on page 1, focus back on the trigger | 8 |
| **Failed submit: 400** | A real API 400 lands on **Author** (step 9) or **Quote** (step 12a). Save again without editing: no POST. Editing that field clears the server message | 9, 12a |
| **Failed submit: 500** | Form-level alert, values kept, and Save again retries (2nd POST → 201) | 10 |
| **Failed submit: API down** | "Can't reach the Quotes API…" alert, dialog stays open | 11 |
| Implicit submit | Enter inside the Author input submits | 12a |
| Esc / backdrop | Both close the dialog; Esc is refused while saving | 7, 8, 12 |

Every step matches the reactive version's log for the same step. The one
difference is that **step 8 shows `touched=false dirty=false` on both fields
while saving**, although I had just typed into them. That led to the next
section.

Screenshots: the dialog renders the same in both versions (only the bindings changed), so these are the reactive version's screenshots of the same states: [01 open, empty](screenshots/day-14-reactive-forms/01-open-empty.png),
[02 empty submit](screenshots/day-14-reactive-forms/02-empty-submit.png),
[03 whitespace](screenshots/day-14-reactive-forms/03-whitespace.png),
[04 too long](screenshots/day-14-reactive-forms/04-too-long.png),
[05 submitting](screenshots/day-14-reactive-forms/05-submitting.png),
[06 created](screenshots/day-14-reactive-forms/06-created.png),
[07 server 400](screenshots/day-14-reactive-forms/07-server-400.png),
[08 server 500](screenshots/day-14-reactive-forms/08-server-500.png),
[09 API down](screenshots/day-14-reactive-forms/09-api-down.png).

## 4. What I caught

### The over-claim: `readonly()` is not the reactive `[readonly]`

**What the agent wrote.** The template couldn't keep `[readonly]="saving()"`,
because the compiler rejects it on a `[formField]` element. The agent replaced
it with `readonly(path, saving)` in the schema, with this comment:

```ts
// [readonly] can't be bound on a [formField] element (compile error); it's a schema rule instead.
```

That presents it as the same thing in another place. It isn't.

**What the run showed.** In step 8, while the POST was held, both fields read
`touched=false dirty=false`, although the form read `touched=true` and I had
just typed into both fields.

**Why.** From `@angular/forms` 21.2.28 (`fesm2022/_validation_errors-chunk.mjs`):

```js
isNonInteractive     = computed(() => this.hidden() || this.disabled() || this.readonly());
touched              = computed(() => this.selfTouched() && !this.isNonInteractive() ...);
dirty                = computed(() => this.selfDirty()   && !this.isNonInteractive() ...);
shouldSkipValidation = computed(() => this.node.hidden() || this.node.disabled() || this.node.readonly());
// errors(): if (this.shouldSkipValidation()) return [];   ← server (submission) errors too
```

A readonly field therefore reports untouched and pristine, and its validators
and server errors are switched off. In reactive forms, `[readonly]` is only a
DOM attribute; the control keeps validating.

**Is it a bug here?** Not yet. The form is readonly only while a submit is
running, and `submit()` has already passed validation by then. The value can't
change meanwhile, and `touched`/`dirty` come back when saving ends (steps 9 and
10 show `touched=true` again). But the comment told the next developer the two
are the same. Here is where that would break:
- Reuse `readonly()` for "lock the author after the first save". Then the
  author's validators and any 400 on it silently disappear, and an invalid
  value can be submitted.
- Add an "unsaved changes?" guard that reads `form().dirty()`. It would say
  "no changes" during every save.

**The fix.** Other ways to set the readonly attribute aren't allowed either:
`[attr.readonly]` and a static `readonly` attribute are rejected on
`[formField]` too. `disabled()` would be worse, because it takes focus away.
So the rule stays, and the comment now says what it does:

```ts
// [readonly] can't be bound on a [formField] element (compile error), so it's a schema rule. NOT the
// same as the reactive version's [readonly]: a readonly field is "non-interactive", so while saving
// its touched() and dirty() read false and its validators (and server errors) are skipped. Harmless
// here only because submit() has already passed validation and the value can't change meanwhile.
```

The agent's comment on `submission` also said the action "runs only when
valid". The precise rule is "when no field is **invalid**": pending async
validators don't block it (`ignoreValidators: 'pending'` is the default). That
comment was corrected too.

### A wrong assumption in my own brief

My brief said to run against "the Azure SQL dev database". The Week-1 API that
this form talks to is the **day-1 SQLite** QuotesApi; Azure SQL belongs to later
days. I caught it before the run, and both form versions were verified against
the same day-1 API.

## 5. If the POST contract changes

The client-side mapping is the same as in the reactive version
([its table](day-14-reactive-forms.md#what-breaks-if-the-post-contract-changes)):
`QuoteStore.add` and `splitAddError` are shared. The differences are in how
each change shows up in this form:

| Change in `CreateQuoteRequest` | What the Signal Forms version does |
| --- | --- |
| **Field renamed** in the API only (`Text` → `Content`) | Compiles. Every POST gets a 400 keyed `Content`, which matches no field, so it shows as the form-level alert. The user can't fix it. |
| …and `NewQuote` renamed to match | **Compile errors** in the template: `form.text` no longer exists. With reactive forms, `formControlName="text"` is a string and only fails at runtime. |
| **New required field** (`Source`) | A 400 shown as the form-level alert. Once `source` is added to `NewQuote`, the model `signal<NewQuote>({ text: '', author: '' })` stops compiling until it has a value. The schema and template then need the field. |
| **Tightened length** (author 200 → 100) | The client still allows up to 200. A 150-character author passes the client, gets the API's 400, and the error lands on **Author** (proven in step 9). The counter still says "of 200". Fix: `QUOTE_AUTHOR_MAX_LENGTH`. |
| **Loosened length** (text → 2000) | The client wrongly blocks 1001–2000 characters. Same constant. |
| **Error key casing / wording** | No change: `splitAddError` matches keys case-insensitively, and server text is shown as-is. |

## 6. Signal Forms vs reactive forms

Same dialog, same store, same behaviour in every step above. This is what
differed while building it. It is **not** at parity, and parts of it are
experimental.

**Simpler:**
- **State is already signals.** The reactive version needed
  `toSignal(this.form.events)` and had to read that in every `computed` so
  OnPush and zoneless would re-render. Here `computed(() =>
  this.form.text().touched())` just works.
- **The model is a typed signal.** `form.text` is checked by the template
  compiler; `formControlName="text"` is not.
- **Submit is built in.** `submit()` marks all fields touched, runs the action
  only when no field is invalid, exposes `submitting()`, and refuses a second
  submit while one runs. The reactive version wrote each of those by hand.
- **Server errors are first-class.** Return `{ fieldTree, kind, message }` from
  the action, and each error is attached to its field and cleared when that
  field's value changes. Reactive forms needed `setErrors({ server })` and
  relied on the validators re-running to clear it.
- **Messages live with the rule**, so error display is `errors()[0]?.message`
  instead of a `switch` over error keys.
- **`focusBoundControl()`** replaced two `viewChild` input refs.

**Still rough:**
- **Experimental.** Every export is marked `@experimental 21.0.0`/`21.2.0`, and
  the API is still moving: `.d.ts` already carries deprecated aliases
  (`WithField`, `WithOptionalField`, `WithoutField` → `…FieldTree`) for renamed types.
- **`[formField]` owns the element.** You can't bind `readonly`, `disabled`,
  `required`, `maxlength` or `value` on it. They go through the schema, and the
  schema versions have side effects:
  - `readonly()`/`disabled()`/`hidden()` switch off `touched`, `dirty` and
    validation (section 4).
  - `maxLength()` writes a native `maxlength`, which truncates a paste, so
    trimmed length still needs a custom `validate()`, as in reactive forms.
  - `required()` writes the native `required` attribute, so the template's
    `aria-required` is now redundant.
- **No `pristine`,** only `!dirty()`. There is no `valueChanges`/`events`
  stream either: you reach for `effect()`.
- **`valid()` ≠ `!invalid()`** once async validators exist. It's easy to pick
  the wrong one.
- **Debugging.** There's no DevTools view of field state; I used
  `ng.getComponent()` in the console.
- **Not compared here:** arrays (`applyEach`), async/HTTP validators
  (`validateAsync`, `validateHttp`), `updateOn: 'blur'`-style timing (closest:
  `debounce()`), and cross-field rules. This form doesn't need them, so I make
  no claim about them.

**Verdict:** for a two-field form like this one, Signal Forms reads better.
There's less glue, especially in a zoneless OnPush app. I would keep reactive
forms as the default until the API is stable: its behaviour (like `readonly`)
is what you'd expect, and the rules are documented and settled.
