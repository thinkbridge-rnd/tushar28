# Day 13 — Signals + zoneless + standalone

**Exercise:** Angular 21 is signals-first and zoneless. Direct the agent
(Claude Code) to build a standalone app (no NgModules) against your real
Week-1 API: `signal()`/`computed()`/`effect()` for state, the new control flow
(`@if`/`@for`/`@switch`), and `inject()` over constructor injection. Then
verify and defend it: read the diff like a junior's first PR, exercise the
states and edges, and explain what zoneless changes about change detection.
Paste your brief (with the real endpoint and field names), the agent's output
verbatim, and a short verification log: the states and edges you exercised,
one concrete bug you caught the agent making and made it fix, and what would
break if your API contract changed.

| Deliverable | Where |
| --- | --- |
| Brief to the agent | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| Agent's output, verbatim | [2. The agent's output](#2-the-agents-output-verbatim) ([quotes-page.component.ts](../quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.ts), [quote-store.ts](../quotes-client/src/app/features/quotes/data/quote-store.ts), [quotes-api.ts](../quotes-client/src/app/features/quotes/data/quotes-api.ts)) |
| States and edges exercised | [3. Verification log](#3-verification-log) |
| Bugs caught and fixed | [Bugs and wrong assumptions caught and fixed](#bugs-and-wrong-assumptions-caught-and-fixed) |
| What breaks if the API contract changes | [What would break if the API contract changed](#what-would-break-if-the-api-contract-changed) |
| What zoneless changes | [4. What zoneless changes about change detection](#4-what-zoneless-changes-about-change-detection) |
| Evidence screenshots | [Evidence](#evidence) ([screenshots/day-13/](screenshots/day-13/)) |
| Full diff | Branch `day-13-signals-zoneless` against `main` (baseline: the mock-data UI, commit `18a02d1`) |

**The app:** QuoteHub, [`quotes-client/`](../quotes-client/): Angular 21,
standalone, zoneless (no `zone.js` in the project), Tailwind CSS v4. Before
this exercise it read local mock data. It now reads and writes my real Week-1
API. It shows 6 quotes per page, deletes a card only after the server confirms,
reports results through a custom toast component, and covers the loading,
error, empty and no-results states.

**The API:** the Week-1 Quotes API,
[`day-1/piece2/QuotesApi`](../../day-1/piece2/QuotesApi/): ASP.NET Core
minimal API, SQLite, no auth, on `http://localhost:5139`. It was not modified.
The Angular dev server proxies `/api` to it, because it has no CORS policy.

| Endpoint | Request | Response |
| --- | --- | --- |
| `GET /api/quotes?page&size` | `page` ≥ 1, `size` 1–100 | 200 `QuoteResponse[]`, newest first, no total count |
| `POST /api/quotes` | `{ author, text }`: 1–200 and 1–1000 chars | 201 `QuoteResponse`, or 400 ValidationProblem |
| `DELETE /api/quotes/{id}` | | 204, or 404 for an unknown id |

`QuoteResponse` is `{ id: int, author: string, text: string, createdAt: DateTime }`.

## Evidence

The app against the real API: page 1 just after an add, with the success toast.

![QuoteHub showing six pastel quote cards, Previous/Page 1/Next pagination, and a "Quote added" toast in the bottom-right corner](screenshots/day-13/list-page-1-added-toast.png)

| | |
| --- | --- |
| ![Page 2 with two cards; Next disabled](screenshots/day-13/list-page-2.png) Page 2: 2 of 8 quotes, Next disabled | ![No quotes match "zzzz-nothing", with a Clear search button](screenshots/day-13/no-results.png) No-results state |
| ![No quotes yet, with an Add Quote button](screenshots/day-13/empty.png) Empty state (empty database) | ![Error toast "Couldn't delete quote" with the cards still shown](screenshots/day-13/delete-failed-toast.png) API stopped: delete fails, the card stays, error toast |
| ![Couldn't load quotes: The Quotes API failed (500)](screenshots/day-13/error-state-before-fix.png) API stopped, **before** the fix for bug 2: a misleading "failed (500)" | ![Couldn't load quotes: Can't reach the Quotes API](screenshots/day-13/error-state-after-fix.png) **After** the fix: "Can't reach the Quotes API" |

## 1. My brief to the agent

Sent verbatim:

```text
Brief: Day 13 — Signals + zoneless + standalone, against my real Week-1 Quotes API

Context
I have an Angular 21 app at day-13-to-17-angular/quotes-client (standalone, zoneless,
Tailwind v4). The QuoteHub UI already exists but reads local mock data from a signal
store (features/quotes/data/quote-store.ts). Replace the mock data with my real
Week-1 API. Keep the existing UI and component structure; change only what this needs.

My Week-1 API (day-1/piece2/QuotesApi, ASP.NET Core minimal API, no auth,
http://localhost:5139)
- GET    /api/quotes?page={page}&size={size}
    200 → QuoteResponse[] (JSON array, newest first, no total count)
    page ≥ 1, size 1–100 (default 10); out of range → 400 ValidationProblem
- POST   /api/quotes   body { "author": string, "text": string }
    author: required, 1–200 chars; text: required, 1–1000 chars
    201 → QuoteResponse; invalid → 400 ValidationProblem
- DELETE /api/quotes/{id:int}
    204 No Content; unknown id → 404
QuoteResponse fields: id (int), author (string), text (string), createdAt (DateTime)
→ TypeScript Quote { id: number; author: string; text: string; createdAt: string }

Goal
The QuotesPage standalone component renders the quotes from GET /api/quotes with
@for (track quote.id), and shows a computed value derived from two signals:
filteredQuotes = computed(quotes + searchTerm), matching author or text,
case-insensitive, ignoring leading/trailing spaces.

Angular rules (non-negotiable)
- Standalone components only. No NgModules anywhere.
- Zoneless: do not add zone.js or provideZoneChangeDetection.
- State with signal(), derived state with computed(), one meaningful effect().
  Saving quotes to localStorage no longer makes sense now that the API is the
  source of truth; give effect() a real job (e.g. keep the search term across reloads).
- New control flow only: @if / @for (with track) / @switch. No *ngIf / *ngFor.
- inject() only. No constructor injection.
- input() / output() for component APIs, strict TypeScript, no `any`.
- Business logic and HTTP stay in the store/service, not in presentation components.
- HttpClient via provideHttpClient(). No interceptors yet (that's Day 15).
- Don't modify the API project. Handle CORS with an Angular dev-server proxy
  (/api → http://localhost:5139).
- No new npm packages.

States and edges the UI must handle
- loading (first fetch), error (API down or non-2xx, with a Retry button),
  empty (API returns []), no-results (search matches nothing), list.
- Add: disable Save while text is blank; author blank → send "Unknown"
  (the API requires an author); enforce 200/1000 limits; show the API's 400
  validation message if it rejects the request; insert the returned quote,
  don't refetch.
- Delete: remove the card only after a 204; treat 404 as already gone;
  if the request fails, keep the card and show an error.
- Prevent double-submit while a request is in flight.
- Fetch page=1&size=100 (the API max). Note this limit in the doc; no pagination UI yet.

Verification you must do before reporting done
- ng build with no errors or warnings, and ng test passing.
- Run against the real API (dotnet run) and exercise every state above:
  empty DB, list, search by author and by text, no-results, add, add invalid,
  delete, API stopped → error → Retry.
- Confirm the computed value updates when each of its two signals changes
  on its own (quotes changes via add/delete; searchTerm via typing).
- Grep for NgModule, constructor, *ngIf, *ngFor, zone.js and report the result.
- List what would break if the API contract changed (renamed field, paging
  shape, createdAt format, status codes).

Report back with: files changed and why, the verification you actually ran
with results, any assumptions, and anything you couldn't verify.
```

Follow-up instructions after reviewing the brief (verbatim). These replace the brief's "fetch size=100, no pagination UI" item with 6 quotes per page:

```text
yes delete card only when server confirms also create a custom toast notification component according to our ui themse also for each page show only 6 quotes. now start integration with day 1 quotesapi
```

**Where the final code deliberately differs from the brief, because of the 6-per-page follow-up:**
- **Loads 6 quotes per page, not `size=100`.** Prev/Next pagination, plus a 1-row probe to tell whether a next page exists, because the API returns no total count.
- **After an add, page 1 is re-fetched instead of the returned quote being inserted locally.** With paging, a new quote pushes the 6th quote onto page 2. Only the server's order gives a correct page, so a local insert would show 7 cards or the wrong 6.
- **After a delete, the current page is re-fetched.** That pulls the next quote up into the gap. The card stays (busy) until that response arrives, which also satisfies "remove only after the server confirms".

## 2. The agent's output (verbatim)

The full change is the branch diff. The files below are the standalone component plus the service and config it generated, copied as committed.

### Files changed

| File | Change |
|---|---|
| `src/app/features/quotes/pages/quotes-page/quotes-page.component.{ts,html}` | Loading, error, empty, no-results and list states via `@switch`; pagination; toasts; the add dialog waits for the server |
| `src/app/features/quotes/data/quote-store.ts` | Rewritten: API-backed state, paging, add/delete, stale-response guard, error messages |
| `src/app/features/quotes/data/quotes-api.ts` | **New.** Thin HttpClient wrapper over `/api/quotes`; normalises `createdAt` to UTC |
| `src/app/features/quotes/data/mock-quotes.ts` | **Deleted.** The API is now the source of truth |
| `src/app/core/toast/toast.service.ts`, `toast-container.component.*` | **New.** App-wide toast queue and its UI, in the cards' pastel palette |
| `src/app/features/quotes/components/quote-card/*` | New `busy` input: spinner and disabled button while a DELETE is in flight. Card colour transition kept in sync with the button |
| `src/app/app.config.ts` | `provideHttpClient()` |
| `src/app/app.ts`, `app.html` | Mounts `<app-toast-container />` |
| `proxy.conf.json`, `angular.json` | Dev-server proxy `/api` → `http://localhost:5139`; the API has no CORS and was not modified |

### `quotes-page.component.ts`

```ts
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
```

### `quotes-page.component.html`

```html
<div class="mx-auto max-w-[90rem] px-4 py-6 sm:px-8 sm:py-8 lg:px-14">
  <app-navbar (addQuote)="openAdd()" />

  <app-quote-search
    class="mx-auto mt-6 max-w-2xl sm:mt-7"
    [term]="store.searchTerm()"
    (termChange)="store.setSearchTerm($event)"
  />

  <main class="mt-10 sm:mt-16">
    @switch (viewState()) {
      @case ('loading') {
        <ul class="grid grid-cols-1 gap-6 sm:gap-8 md:grid-cols-2 lg:grid-cols-3" aria-label="Loading quotes" aria-busy="true">
          @for (i of skeletons; track i) {
            <li class="h-64 animate-pulse rounded-3xl border border-slate-200 bg-slate-50 p-8">
              <div class="h-9 w-14 rounded-lg bg-slate-200"></div>
              <div class="mt-8 h-5 w-11/12 rounded bg-slate-200"></div>
              <div class="mt-3 h-5 w-2/3 rounded bg-slate-200"></div>
              <div class="mt-8 h-4 w-1/3 rounded bg-slate-200"></div>
            </li>
          }
        </ul>
      }
      @case ('error') {
        <section class="mx-auto max-w-md rounded-3xl border border-blush-200 bg-blush-50 px-6 py-14 text-center" role="alert">
          <span class="mx-auto grid size-12 place-items-center rounded-xl bg-blush-100 text-blush-400">
            <svg viewBox="0 0 24 24" class="size-6" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" aria-hidden="true">
              <path d="M12 7v6M12 17h.01" />
            </svg>
          </span>
          <h2 class="mt-4 text-lg font-semibold text-slate-900">Couldn't load quotes</h2>
          <p class="mt-1 text-slate-600">{{ store.loadError() }}</p>
          <button
            type="button"
            (click)="store.retry()"
            class="mt-6 rounded-xl bg-indigo-600 px-4 py-2 font-medium text-white transition hover:bg-indigo-700"
          >
            Retry
          </button>
        </section>
      }
      @case ('list') {
        <ul
          class="grid grid-cols-1 gap-6 transition-opacity sm:gap-8 md:grid-cols-2 lg:grid-cols-3"
          [class.opacity-60]="isRefreshing()"
          [attr.aria-busy]="isRefreshing()"
          aria-label="Quotes"
        >
          @for (quote of store.filteredQuotes(); track quote.id; let i = $index) {
            <li>
              <app-quote-card
                class="h-full"
                [quote]="quote"
                [index]="i"
                [busy]="store.deletingIds().has(quote.id)"
                (remove)="deleteQuote($event)"
              />
            </li>
          }
        </ul>
      }
      @case ('no-results') {
        <section class="mx-auto max-w-md rounded-3xl border border-dashed border-slate-300 px-6 py-14 text-center">
          <svg viewBox="0 0 24 24" class="mx-auto size-10 text-slate-400" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" aria-hidden="true">
            <circle cx="11" cy="11" r="7" />
            <path d="m20 20-3.5-3.5M8.5 8.5l5 5M13.5 8.5l-5 5" />
          </svg>
          <h2 class="mt-4 text-lg font-semibold text-slate-900 break-words">No quotes match “{{ store.searchTerm().trim() }}”</h2>
          <p class="mt-1 text-slate-600">Search covers the quotes on page {{ store.page() }}. Try another word, or another page.</p>
          <button
            type="button"
            (click)="store.setSearchTerm('')"
            class="mt-6 rounded-xl border border-slate-200 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50"
          >
            Clear search
          </button>
        </section>
      }
      @case ('empty') {
        <section class="mx-auto max-w-md rounded-3xl border border-dashed border-indigo-200 bg-indigo-50/40 px-6 py-14 text-center">
          <svg viewBox="0 0 32 24" class="mx-auto h-9 w-12 text-indigo-300" fill="currentColor" aria-hidden="true">
            <path d="M12 0C5 2 0 8 0 17a7 7 0 1 0 7-7c.5-3.4 2.8-5.9 6-7.3Z" />
            <path d="M30 0c-7 2-12 8-12 17a7 7 0 1 0 7-7c.5-3.4 2.8-5.9 6-7.3Z" />
          </svg>
          <h2 class="mt-4 text-lg font-semibold text-slate-900">No quotes yet</h2>
          <p class="mt-1 text-slate-600">Add the first quote that keeps you going.</p>
          <button
            type="button"
            (click)="openAdd()"
            class="mt-6 rounded-xl bg-indigo-600 px-4 py-2 font-medium text-white transition hover:bg-indigo-700"
          >
            Add Quote
          </button>
        </section>
      }
    }

    @if (showPager() && (viewState() === 'list' || viewState() === 'no-results')) {
      <nav class="mt-10 flex items-center justify-center gap-3" aria-label="Pagination">
        <button
          type="button"
          (click)="store.previousPage()"
          [disabled]="!store.hasPreviousPage() || isRefreshing()"
          class="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40"
        >
          <svg viewBox="0 0 24 24" class="size-4" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
            <path d="m15 18-6-6 6-6" />
          </svg>
          Previous
        </button>
        <span class="min-w-20 text-center text-sm font-medium text-slate-600" aria-live="polite">Page {{ store.page() }}</span>
        <button
          type="button"
          (click)="store.nextPage()"
          [disabled]="!store.hasNextPage() || isRefreshing()"
          class="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40"
        >
          Next
          <svg viewBox="0 0 24 24" class="size-4" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
            <path d="m9 18 6-6-6-6" />
          </svg>
        </button>
      </nav>
    }
  </main>
</div>

@if (isAddOpen()) {
  <div
    class="fixed inset-0 z-50 grid place-items-center bg-slate-900/40 p-4 backdrop-blur-sm"
    (click)="closeAdd()"
    (keydown.escape)="closeAdd()"
  >
    <form
      role="dialog"
      aria-modal="true"
      aria-labelledby="add-quote-title"
      class="w-full max-w-lg rounded-3xl bg-white p-6 shadow-xl sm:p-8"
      (click)="$event.stopPropagation()"
      (submit)="saveQuote($event)"
    >
      <h2 id="add-quote-title" class="text-xl font-bold text-slate-900">Add a quote</h2>

      <fieldset [disabled]="store.saving()" class="contents">
        <label class="mt-5 block">
          <span class="text-sm font-medium text-slate-700">Quote</span>
          <textarea
            #quoteText
            rows="4"
            required
            [maxLength]="maxTextLength"
            [value]="draftText()"
            (input)="draftText.set(readValue($event))"
            placeholder="Dream big, work hard, stay focused."
            class="mt-1.5 w-full resize-none rounded-xl border border-slate-200 bg-slate-50/70 px-4 py-3 text-slate-900 placeholder:text-slate-400 focus:border-indigo-300 focus:bg-white focus:ring-4 focus:ring-indigo-100 focus:outline-none disabled:opacity-60"
          ></textarea>
          <span class="mt-1 block text-right text-xs text-slate-500">{{ draftText().length }}/{{ maxTextLength }}</span>
        </label>

        <label class="mt-2 block">
          <span class="text-sm font-medium text-slate-700">Author <span class="font-normal text-slate-500">(optional)</span></span>
          <input
            type="text"
            [maxLength]="maxAuthorLength"
            [value]="draftAuthor()"
            (input)="draftAuthor.set(readValue($event))"
            placeholder="Unknown"
            class="mt-1.5 w-full rounded-xl border border-slate-200 bg-slate-50/70 px-4 py-3 text-slate-900 placeholder:text-slate-400 focus:border-indigo-300 focus:bg-white focus:ring-4 focus:ring-indigo-100 focus:outline-none disabled:opacity-60"
          />
        </label>
      </fieldset>

      @if (addError()) {
        <p class="mt-4 rounded-xl border border-blush-200 bg-blush-50 px-4 py-3 text-sm text-slate-700" role="alert">
          {{ addError() }}
        </p>
      }

      <div class="mt-7 flex justify-end gap-3">
        <button
          type="button"
          (click)="closeAdd()"
          [disabled]="store.saving()"
          class="rounded-xl border border-slate-200 px-4 py-2.5 font-medium text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-50"
        >
          Cancel
        </button>
        <button
          type="submit"
          [disabled]="!canSave()"
          class="inline-flex items-center gap-2 rounded-xl bg-indigo-600 px-5 py-2.5 font-medium text-white transition hover:bg-indigo-700 disabled:cursor-not-allowed disabled:opacity-50"
        >
          @if (store.saving()) {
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
  </div>
}
```

### `quote-store.ts`

```ts
import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom, forkJoin } from 'rxjs';
import { NewQuote, Quote } from '../../../core/models/quote.model';
import { QuotesApi } from './quotes-api';

export const PAGE_SIZE = 6;
const SEARCH_STORAGE_KEY = 'quotehub.search';

export type LoadStatus = 'loading' | 'ready' | 'error';
export type AddResult = { ok: true } | { ok: false; message: string };
export type RemoveResult = { outcome: 'deleted' | 'already-gone' } | { outcome: 'failed'; message: string };

/**
 * Holds the current page of quotes from the API, the search term, and request state.
 * Components only read signals and call methods; they never touch HttpClient.
 */
@Injectable({ providedIn: 'root' })
export class QuoteStore {
  private readonly api = inject(QuotesApi);

  private readonly _quotes = signal<Quote[]>([]);
  private readonly _page = signal(1);
  private readonly _hasNextPage = signal(false);
  private readonly _status = signal<LoadStatus>('loading');
  private readonly _hasLoaded = signal(false);
  private readonly _loadError = signal('');
  private readonly _searchTerm = signal(readSavedSearch());
  private readonly _saving = signal(false);
  private readonly _deletingIds = signal<ReadonlySet<number>>(new Set());

  /** Quotes on the current page (at most PAGE_SIZE), newest first. */
  readonly quotes = this._quotes.asReadonly();
  readonly page = this._page.asReadonly();
  readonly hasNextPage = this._hasNextPage.asReadonly();
  readonly hasPreviousPage = computed(() => this._page() > 1);
  readonly status = this._status.asReadonly();
  /** True once any page has loaded, so later reloads keep the grid instead of flashing a skeleton. */
  readonly hasLoaded = this._hasLoaded.asReadonly();
  readonly loadError = this._loadError.asReadonly();
  readonly searchTerm = this._searchTerm.asReadonly();
  readonly saving = this._saving.asReadonly();
  readonly deletingIds = this._deletingIds.asReadonly();

  /**
   * Derived from two signals: re-evaluates when the page of quotes changes (load/add/delete)
   * or when the search term changes. The API has no search parameter, so this filters
   * the quotes on the current page only.
   */
  readonly filteredQuotes = computed<Quote[]>(() => {
    const term = this._searchTerm().trim().toLowerCase();
    const quotes = this._quotes();
    if (!term) return quotes;
    return quotes.filter(
      (q) => q.text.toLowerCase().includes(term) || q.author.toLowerCase().includes(term),
    );
  });

  /** Side effect: remember the search term across reloads. */
  private readonly persistSearch = effect(() => {
    const term = this._searchTerm();
    try {
      localStorage.setItem(SEARCH_STORAGE_KEY, term);
    } catch {
      // Storage blocked (private mode): search still works for this session.
    }
  });

  /** Incremented per load; a response whose number is no longer current is dropped. */
  private loadSequence = 0;
  private requestedPage = 1;

  async loadPage(page: number): Promise<void> {
    const sequence = ++this.loadSequence;
    this.requestedPage = page;
    this._status.set('loading');
    try {
      const [quotes, hasNextPage] = await firstValueFrom(
        forkJoin([this.api.getPage(page, PAGE_SIZE), this.api.hasQuoteAt(page * PAGE_SIZE)]),
      );
      if (sequence !== this.loadSequence) return; // a newer load started; ignore this one
      if (quotes.length === 0 && page > 1) {
        // The page emptied (e.g. its last quote was deleted): show the one before it.
        return this.loadPage(page - 1);
      }
      this._quotes.set(quotes);
      this._page.set(page);
      this._hasNextPage.set(hasNextPage);
      this._hasLoaded.set(true);
      this._status.set('ready');
    } catch (error) {
      if (sequence !== this.loadSequence) return;
      this._loadError.set(describeError(error));
      this._status.set('error');
    }
  }

  retry(): Promise<void> {
    return this.loadPage(this.requestedPage);
  }

  nextPage(): Promise<void> {
    return this.loadPage(this._page() + 1);
  }

  previousPage(): Promise<void> {
    return this.loadPage(Math.max(1, this._page() - 1));
  }

  setSearchTerm(term: string): void {
    this._searchTerm.set(term);
  }

  /** POST, then show page 1, where the API puts the newest quote. */
  async add(input: NewQuote): Promise<AddResult> {
    if (this._saving()) return { ok: false, message: 'A quote is already being saved.' };
    const text = input.text.trim();
    if (!text) return { ok: false, message: 'Quote text is required.' };
    const author = input.author.trim() || 'Unknown';

    this._saving.set(true);
    try {
      await firstValueFrom(this.api.create({ author, text }));
    } catch (error) {
      return { ok: false, message: describeError(error) };
    } finally {
      this._saving.set(false);
    }
    void this.loadPage(1);
    return { ok: true };
  }

  /** The card is removed only after the API confirms (204), by reloading the page. */
  async remove(id: number): Promise<RemoveResult> {
    if (this._deletingIds().has(id)) return { outcome: 'failed', message: 'Already deleting this quote.' };
    this.setDeleting(id, true);
    try {
      let result: RemoveResult;
      try {
        await firstValueFrom(this.api.delete(id));
        result = { outcome: 'deleted' };
      } catch (error) {
        if (!(error instanceof HttpErrorResponse && error.status === 404)) {
          return { outcome: 'failed', message: describeError(error) };
        }
        result = { outcome: 'already-gone' }; // deleted elsewhere: the goal is met
      }
      // Reload so the next quote moves up into the gap; the card stays (busy) until then.
      await this.loadPage(this._page());
      return result;
    } finally {
      this.setDeleting(id, false);
    }
  }

  private setDeleting(id: number, deleting: boolean): void {
    this._deletingIds.update((ids) => {
      const next = new Set(ids);
      if (deleting) next.add(id);
      else next.delete(id);
      return next;
    });
  }
}

function readSavedSearch(): string {
  try {
    return localStorage.getItem(SEARCH_STORAGE_KEY) ?? '';
  } catch {
    return '';
  }
}

/** Turns an HTTP failure into a sentence a user can act on. */
export function describeError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Something went wrong. Please try again.';
  if (isUnreachable(error)) return "Can't reach the Quotes API. Check that it's running, then try again.";
  if (error.status === 400 && isValidationProblem(error.error)) {
    return Object.values(error.error.errors).flat().join(' ');
  }
  if (error.status >= 500) return `The Quotes API failed (${error.status}). Please try again.`;
  return `Request failed (${error.status}).`;
}

/**
 * The API never answered. Direct calls report status 0; gateways report 502/503/504; the
 * Angular dev proxy reports a bare text/plain 500. The API's own 5xx errors always carry
 * an application/problem+json body (its ExceptionMiddleware), so those are not this case.
 */
function isUnreachable(error: HttpErrorResponse): boolean {
  if (error.status === 0 || error.status === 502 || error.status === 503 || error.status === 504) return true;
  const contentType = error.headers.get('Content-Type') ?? '';
  return error.status === 500 && !contentType.includes('application/problem+json');
}

interface ValidationProblem {
  errors: Record<string, string[]>;
}

function isValidationProblem(body: unknown): body is ValidationProblem {
  return (
    typeof body === 'object' &&
    body !== null &&
    'errors' in body &&
    typeof (body as { errors: unknown }).errors === 'object' &&
    (body as { errors: unknown }).errors !== null
  );
}
```

### `quotes-api.ts`

```ts
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { NewQuote, Quote } from '../../../core/models/quote.model';

/** Exact shape of QuoteResponse from the Week-1 API (day-1/piece2/QuotesApi). */
interface QuoteResponse {
  id: number;
  author: string;
  text: string;
  /** e.g. "2026-12-08T12:06:54.4627272": UTC, but serialized without a "Z". */
  createdAt: string;
}

/**
 * Thin HTTP layer over /api/quotes. No state here; QuoteStore owns that.
 * In development /api is proxied to http://localhost:5139 (proxy.conf.json).
 */
@Injectable({ providedIn: 'root' })
export class QuotesApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/quotes';

  /** GET /api/quotes?page&size, newest first. page ≥ 1, size 1–100. */
  getPage(page: number, size: number): Observable<Quote[]> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.http.get<QuoteResponse[]>(this.baseUrl, { params }).pipe(map((list) => list.map(toQuote)));
  }

  /**
   * The API returns no total count, so "is there a next page?" is answered by asking
   * for the single quote at that zero-based position (page = index + 1, size = 1).
   */
  hasQuoteAt(index: number): Observable<boolean> {
    const params = new HttpParams().set('page', index + 1).set('size', 1);
    return this.http.get<QuoteResponse[]>(this.baseUrl, { params }).pipe(map((list) => list.length > 0));
  }

  /** POST /api/quotes → 201 with the created quote; 400 ValidationProblem if invalid. */
  create(quote: NewQuote): Observable<Quote> {
    return this.http.post<QuoteResponse>(this.baseUrl, quote).pipe(map(toQuote));
  }

  /** DELETE /api/quotes/{id} → 204; 404 if the id doesn't exist (or is already deleted). */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}

function toQuote(response: QuoteResponse): Quote {
  return { ...response, createdAt: asUtc(response.createdAt) };
}

/**
 * The API stores DateTime.UtcNow but SQLite gives it back with Kind=Unspecified, so the
 * JSON has no offset. Without one, browsers parse it as *local* time (5h30m off in IST).
 */
function asUtc(timestamp: string): string {
  return /(?:Z|[+-]\d{2}:?\d{2})$/i.test(timestamp) ? timestamp : `${timestamp}Z`;
}
```

### `toast.service.ts`

```ts
import { Injectable, signal } from '@angular/core';

export type ToastKind = 'success' | 'error' | 'info';

export interface Toast {
  id: number;
  kind: ToastKind;
  title: string;
  message?: string;
}

const MAX_VISIBLE = 4;
const DURATION_MS: Record<ToastKind, number> = { success: 4000, info: 4000, error: 7000 };

/** App-wide toast queue. Anything can call success()/error(); <app-toast-container> renders it. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private readonly _toasts = signal<Toast[]>([]);
  readonly toasts = this._toasts.asReadonly();
  private nextId = 1;

  success(title: string, message?: string): void {
    this.show('success', title, message);
  }

  error(title: string, message?: string): void {
    this.show('error', title, message);
  }

  info(title: string, message?: string): void {
    this.show('info', title, message);
  }

  dismiss(id: number): void {
    this._toasts.update((toasts) => toasts.filter((t) => t.id !== id));
  }

  private show(kind: ToastKind, title: string, message?: string): void {
    const toast: Toast = { id: this.nextId++, kind, title, message };
    this._toasts.update((toasts) => [...toasts, toast].slice(-MAX_VISIBLE));
    // Zoneless: no zone notices this timer, but the signal write inside dismiss()
    // is what schedules change detection, so the toast still disappears.
    setTimeout(() => this.dismiss(toast.id), DURATION_MS[kind]);
  }
}
```

### `app.config.ts`

```ts
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';

import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideHttpClient(),
  ],
};
```

### `proxy.conf.json` and the `angular.json` change

```json
{
  "/api": {
    "target": "http://localhost:5139",
    "secure": false
  }
}
```

```diff
         "serve": {
           "builder": "@angular/build:dev-server",
+          "options": {
+            "proxyConfig": "proxy.conf.json"
+          },
```

## 3. Verification log

### Setup

- The API ran with `dotnet run`, in Development mode. Add and delete tests ran against a **copy** of `quotes.db`; the empty-database tests ran against a fresh database on port 5140. My real `quotes.db` was never written to.
- The UI was driven in headless Chrome through the DevTools Protocol, through the Angular dev server and its proxy. The driver was a small throwaway Node script (no extra packages), not committed. Its output is quoted below.
- `ng build`: no errors, no warnings. `ng test`: 1/1 passing.
- Rule check:
  - `grep` over `src/` for `NgModule`, `constructor(`, `*ngIf`, `*ngFor`, `@Input(`, `@Output(`, `zone.js`, `provideZoneChangeDetection` and `any` found nothing.
  - `package.json` has no `zone.js` dependency.
  - All three `@for` loops have a `track`: `quote.id`, `toast.id`, and the skeleton index.

### Contract checks (curl against the real API, through the proxy)

| Request | Result |
|---|---|
| `GET /api/quotes?page=1&size=6` | 200, array of `{ id, author, text, createdAt }`, newest first |
| `GET /api/quotes?page=7&size=1` (is there a quote at index 6?) | 1 item, so page 2 exists |
| `GET /api/quotes?page=13&size=1` (is there one at index 12?) | `[]`, so there's no page 3 |
| `POST /api/quotes` with `{"author":"","text":""}` | 400 `{"errors":{"Author":["Author is required."],"Text":["Quote text is required."]}}` |
| `DELETE /api/quotes/99999` | 404 |

### States and edges exercised in the browser

| # | What I did | Observed |
|---|---|---|
| 1 | Opened the app (8 quotes in the database) | 6 cards, "Page 1", Next enabled, Previous disabled |
| 2 | Next | "Page 2", 2 cards, Next disabled, Previous enabled. Network: exactly `page=2&size=6` and the probe `page=13&size=1` |
| 3 | **computed(), searchTerm changes on its own:** typed `TUSHAR`, `domain model`, `   tushar   `, `zzzz-nothing` | 2 cards by author (case-insensitive), 2 by text, 2 with spaces trimmed; for `zzzz-nothing` the **no-results** state, "No quotes match “zzzz-nothing”" |
| 3b | **effect():** reloaded the page with the search still typed | Search box and `localStorage['quotehub.search']` restored to `zzzz-nothing`. Clear search set both back to empty, with 6 cards |
| 4 | **computed(), quotes changes on its own:** added a quote with a search active, whitespace-only text first | Save disabled for whitespace. During the POST, Save shows "Saving…". Afterwards: dialog closed, search cleared, new quote first with author "Unknown", toast "Quote added". API count went from 8 to 9 |
| 5 | Deleted that quote | Card immediately `aria-busy` with a spinner and disabled button, and **stayed until the 204**. Then it was gone, the next quote moved up into the gap, toast "Quote deleted". API count back to 8 |
| 6 | Deleted quote id 12 outside the UI (204), then clicked its delete in the UI | 404 handled as "already gone": info toast "Quote was already deleted", list refreshed, the card is gone |
| 7 | `createdAt` time zone (see bug 1) | Raw `2026-12-08T05:45:12.519533` shows **Dec 8** in Asia/Kolkata and **Dec 7** in America/Los_Angeles, both correct |
| 8 | Stopped the API with the app open, then clicked delete | Error toast, **card kept** (6 cards), no card left busy |
| 9 | Add with the API stopped | Dialog stays open with an inline error; typed text kept; Save enabled again |
| 10 | Reloaded with the API stopped | **Error** state "Couldn't load quotes" with a Retry button |
| 11 | Restarted the API, clicked Retry | 6 cards, "Page 1" |
| 12 | Fresh, empty database | **Empty** state "No quotes yet", no pager. Typing a search keeps "empty" (no "no results" for an empty database) |
| 13 | Add from the empty state's button, author `"  Ada Lovelace  "` | 1 card, author trimmed to "Ada Lovelace" |
| 14 | 7 quotes; on page 2, deleted the only card | The page emptied, so the app fell back to page 1: 6 cards, pager hidden |
| 15 | API stopped, after the fix for bug 2 | Toast and error state now say "Can't reach the Quotes API. Check that it's running, then try again." |
| 16 | API back, Retry | 6 cards |

### Bugs and wrong assumptions caught and fixed

**1. Wrong assumption about the API's date format (field-contract bug).** The API stores `DateTime.UtcNow`, but SQLite returns it with `Kind=Unspecified`, so the JSON has no time-zone suffix: `"createdAt":"2026-12-08T05:45:12.519533"`. The browser parses a timestamp without an offset as **local** time. Measured in headless Chrome:

```text
Asia/Kolkata         raw string parsed as local: Tue Dec 08 2026 05:45:12 GMT+0530   ← 5h30m wrong
                     parsed as UTC (fix):        Tue Dec 08 2026 11:15:12 GMT+0530
America/Los_Angeles  raw string parsed as local: Tue Dec 08 2026 05:45:12 GMT-0800   ← wrong calendar day
                     parsed as UTC (fix):        Mon Dec 07 2026 21:45:12 GMT-0800
```

**Fix:** `QuotesApi.toQuote()` appends `Z` when the timestamp has no offset. It's done once, at the HTTP boundary, so no component needs to know about it.

**2. The agent assumed "API down" means HTTP status 0.** The first version of `describeError` treated only status 0 as "can't reach the API". Exercising the API-down state (row 8) showed that the Angular dev proxy answers **HTTP 500** with an empty `text/plain` body. Users would have seen "The Quotes API failed (500)" when the API simply wasn't running.

**Fix:** `isUnreachable()` treats status 0, 502/503/504, or a 500 **without** the API's `application/problem+json` body as unreachable. That body comes from the API's `ExceptionMiddleware`, so real server errors still say "failed (500)". Row 15 shows the corrected message.

**3. Card and delete-button colours briefly didn't match after an add.** Cards take their colour from their position, so adding a quote shifts every colour by one. The button's CSS `transition` animated its background while the card's background switched instantly. A screenshot caught a pink card with a cream button. Reading the computed styles confirmed the classes were right and only the transition was out of step.

**Fix:** the card uses `transition` too, so both animate together. Re-measured: each card's colour matches its button straight after an add.

### What would break if the API contract changed

| Change | Effect in this app | Caught at compile time? |
|---|---|---|
| A field renamed, e.g. `text` → `content` | Cards render an empty quote, and search on text silently matches nothing. `QuoteResponse` is a TypeScript interface, so it's erased at runtime and nothing validates the JSON | No. Only the UI shows it |
| List wrapped, e.g. `{ items, total }` | `list.map` throws, so every load shows the error state with "Something went wrong" | No |
| `createdAt` sent with `Z` or as a `DateTimeOffset` | Fine. `asUtc()` leaves values that already have an offset alone. **If the fix were removed**, dates would be off again on today's API | n/a |
| Max `size` lowered below 6 | Every page load returns 400, and the UI shows the error state | No |
| Paging made 0-based, or the default order changed | Wrong page contents, and the "has next page" probe (`page = index + 1, size = 1`) gives wrong answers | No |
| DELETE returns 200 instead of 204 | Fine, since any 2xx counts as success. A 404 meaning something other than "not found" would be wrongly shown as "already deleted" | n/a |
| Validation error shape changed | The add dialog falls back to "Request failed (400)" instead of the API's own messages | No |
| Author/text length limits changed | The client limits (`QUOTE_AUTHOR_MAX_LENGTH`, `QUOTE_TEXT_MAX_LENGTH` in `quote.model.ts`) drift. Either the user is blocked early, or the API rejects with a 400 that the dialog shows | No |
| Login added (as in the day-3 API) | Every call gets 401, so every view shows the error state. That's Day 15's interceptor work | No |

Every row is "not at compile time", which is the real lesson. The safety net is a single mapping point (`QuotesApi`) plus the error state. A runtime schema check at that boundary would turn silent rename bugs into visible errors, and is the next step if the contract starts moving.

### Known limitations (deliberate)

- **Search covers only the current page.** The API has no search parameter, and the API was out of scope. The no-results message says so: "Search covers the quotes on page N".
- **No total count from the API.** "Is there a next page?" costs one extra 1-row request per page load.
- **Colour follows position**, so colours shift when quotes are added or deleted.
- **Not exercised in the browser:** the inline 400 message in the add dialog. The client's limits match the API's, so the UI can't produce a 400; the 400 body shape was checked with curl instead. Also not tested on a real phone.

## 4. What zoneless changes about change detection

**With zone.js (the old default):**
- zone.js patched every async API: `setTimeout`, promises, XHR/fetch, DOM events.
- After *any* async callback finished, Angular ran change detection over the whole component tree, top to bottom, whether or not anything had changed.

**Zoneless (Angular 21's default; this app has no `zone.js` at all):**
- Nothing is patched. Angular re-renders only when something tells it to:
  - a **signal** read by a template is written,
  - a template **event listener** fires (`(click)`, `(input)`, …),
  - `markForCheck()` is called (the `async` pipe calls it).
- With `OnPush` on every component, only the views that read the changed signal are checked.

**Where this matters in this code:**
- **HTTP responses:** `QuoteStore` writes `_quotes`, `_status` and `_page` signals after `await firstValueFrom(...)`. Those writes are what schedule rendering. Assigning a plain class field after an `await` would leave the screen stale, because no zone notices the promise resolving.
- **The toast timer:** `setTimeout(() => this.dismiss(id), …)` runs outside any zone. The toast still disappears only because `dismiss()` writes the `_toasts` signal.
- **`computed()`:** `filteredQuotes` and `viewState` are recalculated only when one of the signals they read changes, and only views that read them re-render.
- **Unit tests:** `await fixture.whenStable()` is the way to wait for rendering; there's no zone to flush.

**What I'd watch for in review:** any state stored in a plain field and changed asynchronously. With zone.js it would still have rendered; zoneless, it won't. A grep for non-signal mutable state in components and stores is part of reading these diffs.

## Run it

```bash
# Terminal 1: the Week-1 API
cd day-1/piece2/QuotesApi
dotnet run --launch-profile http        # http://localhost:5139

# Terminal 2: the Angular app (restart it after pulling this branch: the proxy is read at startup)
cd day-13-to-17-angular/quotes-client
npm install
npx ng serve                            # http://localhost:4200
```
