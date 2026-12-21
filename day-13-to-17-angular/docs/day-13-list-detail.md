# Day 13 — A real component from a spec (list + detail)

**Exercise:** Build a quotes list + detail component against the real Week-1
API with an agent (Claude Code): signals for loading/error/data, `inject()` for
the service, the model typed (no `any`). Write the brief with the real
endpoints and fields, let the agent build it, and read the diff like a
colleague's PR. Verify it before standing behind it: exercise loading, error
and empty, plus a stale-response race if list and detail can interleave.
Catch at least one thing the agent got wrong and make it fix it. Submit the
brief, the agent's output (component + service), and a verification log:
states and edges exercised, the bug caught, and what breaks if the Week-1 API
contract changes.

| Deliverable | Where |
| --- | --- |
| Brief to the agent | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| Agent's output (component + service) | [2. The agent's output](#2-the-agents-output-verbatim) ([quote-detail.component.ts](../quotes-client/src/app/features/quotes/components/quote-detail/quote-detail.component.ts), [quotes-api.ts](../quotes-client/src/app/features/quotes/data/quotes-api.ts)) |
| States and edges exercised (loading / error / empty / race) | [3. Verification log](#3-verification-log) |
| Bugs the agent got wrong, and the fixes | [Bugs caught in the agent's first version](#bugs-caught-in-the-agents-first-version) |
| What breaks if the API contract changes | [What breaks if the Week-1 API contract changes](#what-breaks-if-the-week-1-api-contract-changes) |
| Evidence screenshots | [Evidence](#evidence) ([screenshots/day-13-list-detail/](screenshots/day-13-list-detail/)) |
| Full diff | Branch `day-13-list-detail` against `main` (which already holds the Day 13 signals + zoneless list) |

**What was built:** the QuoteHub list (from the previous assignment) now has a
**detail panel**. Clicking a card opens `?quote={id}`, and the panel fetches
`GET /api/quotes/{id}` itself. It has its own loading, error, not-found and
ready states, plus Previous/Next (buttons or ← →) through the cards on screen.
The URL is the single source of the selection, so a detail can be linked to,
and Back closes the panel.

**The API:** the Week-1 Quotes API,
[`day-1/piece2/QuotesApi`](../../day-1/piece2/QuotesApi/) (ASP.NET Core
minimal API, SQLite, no auth, `http://localhost:5139`). It was not modified.
The Angular dev server proxies `/api` to it.

| Endpoint | Used by | Response |
| --- | --- | --- |
| `GET /api/quotes?page&size` | list (unchanged) | 200 `QuoteResponse[]`, newest first |
| `GET /api/quotes/{id:int}` | **detail (new)** | 200 `QuoteResponse`; **404** if unknown **or soft-deleted**; **400** ValidationProblem if `id ≤ 0`; 404 for a non-integer (route constraint) |

`QuoteResponse` is `{ id: int, author: string, text: string, createdAt: DateTime }`,
serialised as `{ "id", "author", "text", "createdAt" }`. `createdAt` has no
time-zone suffix (see the previous assignment's bug 1); `toQuote()` normalises
it, and now does so for the detail endpoint too.

## Evidence

| | |
| --- | --- |
| ![Detail panel for quote #14 "Dream big, Think Wise", author Tushar, added Dec 21 2026 9:34:29 AM; the card is outlined in the list behind](screenshots/day-13-list-detail/detail-ready.png) **Ready:** quote #14; its card is outlined behind the panel | ![Detail panel showing grey skeleton bars](screenshots/day-13-list-detail/detail-loading.png) **Loading:** the GET held 1.2 s |
| ![Couldn't load this quote: The Quotes API failed (500), Retry button](screenshots/day-13-list-detail/detail-error.png) **Error:** the API answered 500, with Retry | ![Couldn't load this quote: Can't reach the Quotes API](screenshots/day-13-list-detail/detail-api-down.png) **API stopped:** detail and list both say so |
| ![Quote not found: Quote 1 doesn't exist or has been deleted](screenshots/day-13-list-detail/detail-not-found.png) **404:** quote 1 is soft-deleted | ![Quote not found: This link doesn't point to a valid quote](screenshots/day-13-list-detail/detail-invalid-id.png) **`?quote=abc`** after the fix for bug 1 (it said "Quote NaN") |
| ![Empty list "No quotes yet" behind a not-found panel](screenshots/day-13-list-detail/detail-empty-db.png) **Empty database:** list empty, deep link is not found | ![Detail for #11 after the race](screenshots/day-13-list-detail/race-final.png) **After the race:** #11 shown, #14's late response never applied |

## 1. My brief to the agent

```text
Brief: Day 13 — quotes list + detail from a spec, on my real Week-1 Quotes API

Context
Angular 21 app at day-13-to-17-angular/quotes-client (standalone, zoneless, OnPush,
Tailwind v4). The list already works against the API (QuoteStore + QuotesApi, 6 per page,
search, add, delete, toasts). Add a DETAIL view. Keep the existing UI style and structure;
change only what this needs. Don't touch the API project. No new npm packages.

The endpoint (day-1/piece2/QuotesApi, read QuoteEndpointExtensions.cs, don't guess)
- GET /api/quotes/{id:int}
    200 → QuoteResponse { id: int, author: string, text: string, createdAt: DateTime }
          JSON fields: "id", "author", "text", "createdAt"; createdAt has NO "Z"
    404 → unknown id, and also a soft-deleted quote (repository filters !IsDeleted)
    400 → ValidationProblem when id <= 0
    non-integer id → 404 (route constraint), never reaches the handler
- Reuse the existing Quote model and the toQuote()/asUtc() mapping in quotes-api.ts.

What to build
- QuotesApi.getById(id): Observable<Quote>. Typed, no `any`, no state in the service.
- QuoteDetailComponent (standalone, OnPush):
  - inject() for QuotesApi. No constructor injection.
  - input.required<number>() for the id; output() for close and navigate.
  - Request state as signals: loading, error (message), data (Quote), plus not-found
    as its own state: 404 is not an error the user can Retry.
  - Retry on error refetches the same id.
- Selection lives in the URL: ?quote={id}, bound with withComponentInputBinding(),
  so a detail can be linked to and Back closes it.
- Click a card → open its detail. Esc / backdrop / close button → close.
  Previous / Next (and ← →) step through the cards currently shown.

States and edges you must handle and show me
- loading, error (API down AND API 5xx), not-found (unknown id, soft-deleted id),
  empty database, and junk in the URL (?quote=abc, 0, -5).
- Stale-response race: the user opens quote A, then moves to B before A answers.
  A's late response must never be shown. Prove it with a slow A and a fast B.
- List and detail in flight together (deep link while the list is still loading),
  in both orders: neither may overwrite the other.

Verification before you report done
- ng build with no warnings, ng test passing, grep for any/NgModule/constructor(/*ngIf.
- Run against the real API (on a COPY of quotes.db) in a real browser; hold
  responses back to create the race; quote the network log.
- List what breaks if the API contract changes, for this endpoint specifically.

Report: files changed and why, what you actually ran with results, and anything
you couldn't verify.
```

## 2. The agent's output (verbatim)

The full change is the branch diff. The new component and the service are
copied below as committed, after the fixes in [section 3](#bugs-caught-in-the-agents-first-version).

### Files changed

| File | Change |
|---|---|
| `features/quotes/components/quote-detail/quote-detail.component.{ts,html,css}` | **New.** The detail panel: `GET /api/quotes/{id}`, request state as signals, Retry, Previous/Next, Esc |
| `features/quotes/data/quotes-api.ts` | **New method** `getById(id)`. It reuses `toQuote()`, so `createdAt` is normalised to UTC like the list |
| `features/quotes/pages/quotes-page/quotes-page.component.{ts,html}` | `?quote=` bound to a signal `input()`. Derives `selectedId`, `previousId` and `nextId` with `computed()`. Opens, steps through and closes the panel via the router |
| `features/quotes/components/quote-card/quote-card.component.{ts,html}` | New `open` output (the whole card is a button) and `selected` input (outline ring) |
| `app.config.ts` | `withComponentInputBinding()` so query params reach component inputs |

### `quote-detail.component.ts`

```ts
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Observable, catchError, map, of, startWith, switchMap } from 'rxjs';
import { Quote } from '../../../../core/models/quote.model';
import { describeError } from '../../data/quote-store';
import { QuotesApi } from '../../data/quotes-api';

/** One value per request. A union, so "loading with an old quote" or "error with data" can't exist. */
type DetailState =
  | { status: 'loading' }
  | { status: 'ready'; quote: Quote }
  | { status: 'not-found' }
  | { status: 'error'; message: string };

/**
 * Detail panel for one quote: GET /api/quotes/{id}.
 * Owns its request state (loading / error / data) as signals. The id comes from the parent
 * (the ?quote= query param); when it changes, the previous request is cancelled by switchMap,
 * so a slow response for an earlier quote can never overwrite the current one.
 */
@Component({
  selector: 'app-quote-detail',
  imports: [DatePipe],
  templateUrl: './quote-detail.component.html',
  styleUrl: './quote-detail.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown.escape)': 'closed.emit()',
  },
})
export class QuoteDetailComponent {
  private readonly api = inject(QuotesApi);

  /** The quote to show. Not validated by the router, so it may be NaN or ≤ 0. */
  readonly quoteId = input.required<number>();
  /** Neighbours in the list the user is looking at, for Previous / Next. null at either end. */
  readonly previousId = input<number | null>(null);
  readonly nextId = input<number | null>(null);

  readonly closed = output<void>();
  readonly navigate = output<number>();

  /** Bumped by Retry so the same id is fetched again. */
  private readonly attempt = signal(0);
  private readonly state = signal<DetailState>({ status: 'loading' });

  // The three signals the template reads: loading, error, data.
  protected readonly loading = computed(() => this.state().status === 'loading');
  protected readonly notFound = computed(() => this.state().status === 'not-found');
  protected readonly error = computed(() => {
    const s = this.state();
    return s.status === 'error' ? s.message : null;
  });
  protected readonly quote = computed(() => {
    const s = this.state();
    return s.status === 'ready' ? s.quote : null;
  });

  /** False for junk in the URL (?quote=abc → NaN, 0, -5, 1.5): no request is made for those. */
  protected readonly validId = computed(() => isValidId(this.quoteId()));

  private readonly closeButton = viewChild<ElementRef<HTMLButtonElement>>('closeButton');

  /** A new id or a Retry starts a new request; switchMap unsubscribes (aborts) the old one. */
  private readonly request = computed(() => ({ id: this.quoteId(), attempt: this.attempt() }));
  private readonly subscription = toObservable(this.request)
    .pipe(
      switchMap(({ id }) => this.load(id)),
      takeUntilDestroyed(),
    )
    .subscribe((state) => this.state.set(state));

  private readonly focusOnOpen = afterNextRender(() => this.closeButton()?.nativeElement.focus());

  protected retry(): void {
    this.attempt.update((n) => n + 1);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const target = event.key === 'ArrowLeft' ? this.previousId() : event.key === 'ArrowRight' ? this.nextId() : null;
    if (target !== null) {
      event.preventDefault();
      this.navigate.emit(target);
    }
  }

  private load(id: number): Observable<DetailState> {
    if (!isValidId(id)) return of({ status: 'not-found' });
    return this.api.getById(id).pipe(
      map((quote): DetailState => ({ status: 'ready', quote })),
      catchError((err: unknown) =>
        of<DetailState>(
          err instanceof HttpErrorResponse && err.status === 404
            ? { status: 'not-found' }
            : { status: 'error', message: describeError(err) },
        ),
      ),
      startWith<DetailState>({ status: 'loading' }),
    );
  }
}

/** The API's route is {id:int} and it rejects id ≤ 0 with a 400, so only positive integers are worth asking for. */
function isValidId(id: number): boolean {
  return Number.isInteger(id) && id > 0;
}
```

### `quote-detail.component.html`

```html
<div class="fixed inset-0 z-40 bg-slate-900/30 backdrop-blur-[2px]" (click)="closed.emit()" aria-hidden="true"></div>

<aside
  role="dialog"
  aria-modal="true"
  aria-labelledby="quote-detail-title"
  class="fixed inset-y-0 right-0 z-50 flex w-full max-w-lg flex-col bg-white shadow-2xl shadow-slate-900/20"
  (keydown)="onKeydown($event)"
>
  <header class="flex items-center justify-between gap-4 border-b border-slate-100 px-6 py-5 sm:px-8">
    <h2 id="quote-detail-title" class="text-lg font-semibold text-slate-900">
      Quote
      @if (quote(); as q) {
        <span class="font-normal text-slate-500">#{{ q.id }}</span>
      }
    </h2>
    <button
      #closeButton
      type="button"
      (click)="closed.emit()"
      class="grid size-10 place-items-center rounded-xl text-slate-500 transition hover:bg-slate-100 hover:text-slate-800 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
      aria-label="Close quote details"
    >
      <svg viewBox="0 0 24 24" class="size-5" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true">
        <path d="M6 6l12 12M18 6 6 18" />
      </svg>
    </button>
  </header>

  <div class="flex-1 overflow-y-auto px-6 py-8 sm:px-8" [attr.aria-busy]="loading()">
    @if (loading()) {
      <div class="animate-pulse" aria-label="Loading quote">
        <div class="h-9 w-14 rounded-lg bg-slate-200"></div>
        <div class="mt-8 h-6 w-11/12 rounded bg-slate-200"></div>
        <div class="mt-3 h-6 w-4/5 rounded bg-slate-200"></div>
        <div class="mt-3 h-6 w-2/3 rounded bg-slate-200"></div>
        <div class="mt-10 h-5 w-1/3 rounded bg-slate-200"></div>
        <div class="mt-3 h-4 w-1/2 rounded bg-slate-200"></div>
      </div>
    } @else if (error(); as message) {
      <section class="rounded-3xl border border-blush-200 bg-blush-50 px-6 py-12 text-center" role="alert">
        <h3 class="text-lg font-semibold text-slate-900">Couldn't load this quote</h3>
        <p class="mt-1 text-slate-600">{{ message }}</p>
        <button
          type="button"
          (click)="retry()"
          class="mt-6 rounded-xl bg-indigo-600 px-4 py-2 font-medium text-white transition hover:bg-indigo-700"
        >
          Retry
        </button>
      </section>
    } @else if (notFound()) {
      <section class="rounded-3xl border border-dashed border-slate-300 px-6 py-12 text-center">
        <h3 class="text-lg font-semibold text-slate-900">Quote not found</h3>
        @if (validId()) {
          <p class="mt-1 text-slate-600">Quote {{ quoteId() }} doesn't exist or has been deleted.</p>
        } @else {
          <p class="mt-1 text-slate-600">This link doesn't point to a valid quote.</p>
        }
        <button
          type="button"
          (click)="closed.emit()"
          class="mt-6 rounded-xl border border-slate-200 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50"
        >
          Back to quotes
        </button>
      </section>
    } @else if (quote(); as q) {
      <article>
        <svg viewBox="0 0 32 24" class="h-11 w-15 text-indigo-300" fill="currentColor" aria-hidden="true">
          <path d="M12 0C5 2 0 8 0 17a7 7 0 1 0 7-7c.5-3.4 2.8-5.9 6-7.3Z" />
          <path d="M30 0c-7 2-12 8-12 17a7 7 0 1 0 7-7c.5-3.4 2.8-5.9 6-7.3Z" />
        </svg>
        <blockquote class="mt-7 text-2xl leading-snug font-medium break-words text-slate-900 sm:text-3xl">
          {{ q.text }}
        </blockquote>
        <dl class="mt-10 grid grid-cols-[auto_1fr] gap-x-6 gap-y-3 text-slate-600">
          <dt class="text-sm font-medium text-slate-500">Author</dt>
          <dd class="min-w-0 break-words text-slate-900">{{ q.author }}</dd>
          <dt class="text-sm font-medium text-slate-500">Added</dt>
          <dd>
            <time [attr.datetime]="q.createdAt">{{ q.createdAt | date: 'medium' }}</time>
          </dd>
        </dl>
      </article>
    }
  </div>

  <footer class="flex items-center justify-between gap-3 border-t border-slate-100 px-6 py-4 sm:px-8">
    <button
      type="button"
      (click)="navigate.emit(previousId()!)"
      [disabled]="previousId() === null"
      class="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40"
    >
      <svg viewBox="0 0 24 24" class="size-4" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d="m15 18-6-6 6-6" />
      </svg>
      Previous
    </button>
    <span class="hidden text-xs text-slate-400 sm:block">← → to move, Esc to close</span>
    <button
      type="button"
      (click)="navigate.emit(nextId()!)"
      [disabled]="nextId() === null"
      class="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-4 py-2 font-medium text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40"
    >
      Next
      <svg viewBox="0 0 24 24" class="size-4" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d="m9 18 6-6-6-6" />
      </svg>
    </button>
  </footer>
</aside>
```

### `quotes-api.ts` (the service)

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

  /** GET /api/quotes/{id} → 200 QuoteResponse; 404 if unknown or soft-deleted; 400 if id ≤ 0. */
  getById(id: number): Observable<Quote> {
    return this.http.get<QuoteResponse>(`${this.baseUrl}/${id}`).pipe(map(toQuote));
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

### Changes to the page, card and config (diff against `main`)

```diff
diff --git a/day-13-to-17-angular/quotes-client/src/app/app.config.ts b/day-13-to-17-angular/quotes-client/src/app/app.config.ts
index 3660a5e..3a362eb 100644
--- a/day-13-to-17-angular/quotes-client/src/app/app.config.ts
+++ b/day-13-to-17-angular/quotes-client/src/app/app.config.ts
@@ -1,13 +1,14 @@
 import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
 import { provideHttpClient } from '@angular/common/http';
-import { provideRouter } from '@angular/router';
+import { provideRouter, withComponentInputBinding } from '@angular/router';
 
 import { routes } from './app.routes';
 
 export const appConfig: ApplicationConfig = {
   providers: [
     provideBrowserGlobalErrorListeners(),
-    provideRouter(routes),
+    // Binds the ?quote= query param to QuotesPageComponent's `quote` input.
+    provideRouter(routes, withComponentInputBinding()),
     provideHttpClient(),
   ],
 };
diff --git a/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.html b/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.html
index b3fa891..dcc2321 100644
--- a/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.html
+++ b/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.html
@@ -2,13 +2,24 @@
   class="relative flex h-full flex-col rounded-3xl border p-7 transition sm:p-8"
   [class]="theme().card"
   [class.opacity-60]="busy()"
+  [class.ring-4]="selected()"
+  [class.ring-indigo-200]="selected()"
   [attr.aria-busy]="busy()"
 >
+  <!-- Stretched over the whole card, under the Delete button (z-10). -->
+  <button
+    type="button"
+    (click)="open.emit(quote().id)"
+    [disabled]="busy()"
+    class="absolute inset-0 cursor-pointer rounded-3xl focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 disabled:cursor-wait"
+    [attr.aria-label]="'View quote by ' + quote().author"
+  ></button>
+
   <button
     type="button"
     (click)="remove.emit(quote().id)"
     [disabled]="busy()"
-    class="absolute top-5 right-5 grid size-12 place-items-center rounded-xl text-slate-700 transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-slate-400 disabled:cursor-wait"
+    class="absolute top-5 right-5 z-10 grid size-12 place-items-center rounded-xl text-slate-700 transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-slate-400 disabled:cursor-wait"
     [class]="theme().button"
     [attr.aria-label]="(busy() ? 'Deleting quote by ' : 'Delete quote by ') + quote().author"
   >
diff --git a/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.ts b/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.ts
index b9d3fa6..63abd41 100644
--- a/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.ts
+++ b/day-13-to-17-angular/quotes-client/src/app/features/quotes/components/quote-card/quote-card.component.ts
@@ -30,7 +30,11 @@ export class QuoteCardComponent {
   readonly index = input<number>(0);
   /** True while this quote's DELETE is in flight: disables the button and shows a spinner. */
   readonly busy = input<boolean>(false);
+  /** True while this quote is open in the detail panel. */
+  readonly selected = input<boolean>(false);
   readonly remove = output<number>();
+  /** Clicking anywhere on the card except Delete opens its detail. */
+  readonly open = output<number>();
 
   protected readonly theme = computed(() => THEMES[this.index() % THEMES.length]);
 }
diff --git a/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.html b/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.html
index 767816c..47c5981 100644
--- a/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.html
+++ b/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.html
@@ -53,7 +53,9 @@
                 [quote]="quote"
                 [index]="i"
                 [busy]="store.deletingIds().has(quote.id)"
+                [selected]="quote.id === selectedId()"
                 (remove)="deleteQuote($event)"
+                (open)="openDetail($event)"
               />
             </li>
           }
@@ -125,6 +127,17 @@
   </main>
 </div>
 
+@let detailId = selectedId();
+@if (detailId !== null) {
+  <app-quote-detail
+    [quoteId]="detailId"
+    [previousId]="previousId()"
+    [nextId]="nextId()"
+    (closed)="closeDetail()"
+    (navigate)="stepDetail($event)"
+  />
+}
+
 @if (isAddOpen()) {
   <div
     class="fixed inset-0 z-50 grid place-items-center bg-slate-900/40 p-4 backdrop-blur-sm"
diff --git a/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.ts b/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.ts
index 5b76dd0..ff2dc8c 100644
--- a/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.ts
+++ b/day-13-to-17-angular/quotes-client/src/app/features/quotes/pages/quotes-page/quotes-page.component.ts
@@ -1,3 +1,4 @@
+import { Location } from '@angular/common';
 import {
   ChangeDetectionStrategy,
   Component,
@@ -7,13 +8,16 @@ import {
   afterNextRender,
   computed,
   inject,
+  input,
   signal,
   viewChild,
 } from '@angular/core';
+import { ActivatedRoute, Router } from '@angular/router';
 import { QUOTE_AUTHOR_MAX_LENGTH, QUOTE_TEXT_MAX_LENGTH } from '../../../../core/models/quote.model';
 import { ToastService } from '../../../../core/toast/toast.service';
 import { NavbarComponent } from '../../components/navbar/navbar.component';
 import { QuoteCardComponent } from '../../components/quote-card/quote-card.component';
+import { QuoteDetailComponent } from '../../components/quote-detail/quote-detail.component';
 import { QuoteSearchComponent } from '../../components/quote-search/quote-search.component';
 import { PAGE_SIZE, QuoteStore } from '../../data/quote-store';
 
@@ -21,7 +25,7 @@ type ViewState = 'loading' | 'error' | 'empty' | 'no-results' | 'list';
 
 @Component({
   selector: 'app-quotes-page',
-  imports: [NavbarComponent, QuoteSearchComponent, QuoteCardComponent],
+  imports: [NavbarComponent, QuoteSearchComponent, QuoteCardComponent, QuoteDetailComponent],
   templateUrl: './quotes-page.component.html',
   styleUrl: './quotes-page.component.css',
   changeDetection: ChangeDetectionStrategy.OnPush,
@@ -30,6 +34,34 @@ export class QuotesPageComponent implements OnInit {
   protected readonly store = inject(QuoteStore);
   private readonly toast = inject(ToastService);
   private readonly injector = inject(Injector);
+  private readonly router = inject(Router);
+  private readonly route = inject(ActivatedRoute);
+  private readonly location = inject(Location);
+  /** True when the open panel's history entry was pushed by openDetail(). Not rendered, so not a signal. */
+  private openedInApp = false;
+
+  /** The ?quote= query param, bound by withComponentInputBinding(). Raw string: may be anything. */
+  readonly quoteParam = input<string | undefined>(undefined, { alias: 'quote' });
+
+  /** null = no detail open. Otherwise the parsed id (NaN for junk; the detail shows "not found"). */
+  protected readonly selectedId = computed<number | null>(() => {
+    const raw = this.quoteParam();
+    return raw === undefined || raw === '' ? null : Number(raw);
+  });
+
+  /** Previous / Next in the detail walk the cards the user can see (after search). */
+  private readonly selectedIndex = computed(() =>
+    this.store.filteredQuotes().findIndex((q) => q.id === this.selectedId()),
+  );
+  protected readonly previousId = computed(() => {
+    const i = this.selectedIndex();
+    return i > 0 ? this.store.filteredQuotes()[i - 1].id : null;
+  });
+  protected readonly nextId = computed(() => {
+    const i = this.selectedIndex();
+    const list = this.store.filteredQuotes();
+    return i >= 0 && i < list.length - 1 ? list[i + 1].id : null;
+  });
 
   protected readonly maxTextLength = QUOTE_TEXT_MAX_LENGTH;
   protected readonly maxAuthorLength = QUOTE_AUTHOR_MAX_LENGTH;
@@ -103,6 +135,30 @@ export class QuotesPageComponent implements OnInit {
     }
   }
 
+  /** Opening pushes a history entry, so Back closes the panel. */
+  protected openDetail(id: number): void {
+    this.openedInApp = true;
+    void this.router.navigate([], { relativeTo: this.route, queryParams: { quote: id } });
+  }
+
+  /** Stepping with Previous / Next replaces the entry instead of filling history. */
+  protected stepDetail(id: number): void {
+    void this.router.navigate([], { relativeTo: this.route, queryParams: { quote: id }, replaceUrl: true });
+  }
+
+  /**
+   * Opened from a card: undo that history entry, so Back doesn't re-open what was just closed.
+   * Opened from a link (nothing of ours to go back to): replace ?quote= with the plain list.
+   */
+  protected closeDetail(): void {
+    if (this.openedInApp) {
+      this.openedInApp = false;
+      this.location.back();
+    } else {
+      void this.router.navigate([], { relativeTo: this.route, queryParams: { quote: null }, replaceUrl: true });
+    }
+  }
+
   protected readValue(event: Event): string {
     return (event.target as HTMLInputElement | HTMLTextAreaElement).value;
   }
```

## 3. Verification log

### Setup

- **API:** `dotnet run` on a **copy** of `quotes.db`, so my real database was
  never written to. The empty-database run used a fresh database file.
- **App:** `ng serve`, with `/api` proxied to the API.
- **Browser:** headless Chrome, driven through the DevTools Protocol by a
  throwaway Node script (no packages; not committed). The script used the
  `Fetch` domain to hold chosen responses back and to answer with a 500 on
  purpose. Its output is quoted below.
- **Build, tests, rule checks:**
  - `ng build`: no errors, no warnings. `ng test`: 1/1 passing.
  - `grep` over `src/` for `NgModule`, `constructor(`, `*ngIf`, `*ngFor`,
    `@Input(`, `@Output(`, `zone.js`, `provideZoneChangeDetection` and any
    form of `any` (`: any`, `<any>`, `as any`, `any[]`) found nothing.
  - `package.json` has no `zone.js`.
  - The catch in `load()` types the error as `unknown` and narrows it with
    `instanceof HttpErrorResponse`.

### Contract checks (curl through the proxy)

| Request | Result |
|---|---|
| `GET /api/quotes?page=1&size=6` | ids 14, 11, 10, 7, 6, 5 |
| `GET /api/quotes/14` | 200 `{"id":14,"author":"Tushar","text":"Dream big, Think Wise","createdAt":"2026-12-21T04:04:29.0822477"}` |
| `GET /api/quotes/1` | **404** (quote 1 exists in the table but is soft-deleted) |
| `GET /api/quotes/99999` | 404 |
| `GET /api/quotes/0` | **400** `application/problem+json`, `{"errors":{"id":["Quote ID must be greater than 0."]}}` |
| `GET /api/quotes/abc` | 404 (the `{id:int}` route constraint) |

### States and edges exercised in the browser

| # | State / edge | What I did | Observed |
|---|---|---|---|
| 1 | **Loading** | Clicked card #14 with its GET held 1200 ms | URL `/?quote=14`. Skeleton in the panel. Focus on the close button. Card #14 outlined |
| 2 | **Ready** | Same request, after it answered | Text, author, "Dec 21, 2026, 9:34:29 AM": the raw `04:04:29` UTC shown correctly in IST. Previous disabled (first card), Next enabled |
| 3 | Close | Esc, the X button, the backdrop | Panel closed, URL `/`. After the fix for bug 2, Back doesn't re-open it |
| 4 | **Error (5xx)** | `GET /api/quotes/14` answered with 500 problem+json | "Couldn't load this quote: The Quotes API failed (500)". Retry: loading, then ready |
| 5 | **Error (API down)** | Stopped the API, opened `/?quote=14` | Detail and list both: "Can't reach the Quotes API. Check that it's running, then try again." |
| 6 | **Not found** | `/?quote=1` (soft-deleted), `/?quote=99999` | "Quote 1 doesn't exist or has been deleted." Not shown as an error, and no Retry |
| 7 | Junk ids | `?quote=abc`, `0`, `-5`, `1.5` | **No request made.** After the fix for bug 1: "This link doesn't point to a valid quote." |
| 8 | **Empty** | Fresh empty database: `/`, then `/?quote=14` | List "No quotes yet". Panel shows not found, Previous and Next both disabled |
| 9 | **Race** | Opened #14 with its response held 2000 ms, then → to #11 after 150 ms | See below. Only #11 was ever shown |
| 10 | Rapid stepping | #14 → → ← within 350 ms, each response held 600 ms | Three requests cancelled. Final #11 matches the URL |
| 11 | **List and detail interleaved** | Deep link `/?quote=11` with the list held 1500 ms, then with the detail held 1500 ms | Same correct end state in both orders. See below |

**Race (row 9), network log from the driver:**

```text
states seen, in order:            (sampled every 25 ms; #14's content never appears)
   loading
   ready: #11 "A rich domain model protects business rules."
network:
  +   0ms  request      /api/quotes/14
  + 162ms  request      /api/quotes/11
  + 175ms  CANCELLED    /api/quotes/14      ← switchMap unsubscribed; HttpClient aborted the XHR
  + 175ms  response 200 /api/quotes/11
final url: /?quote=11
```

The guard is structural, not a sequence-number check that someone has to
remember. A new id changes the `request` signal, `toObservable` emits, and
`switchMap` unsubscribes from the previous `getById`. Angular's `HttpClient`
aborts the XHR on unsubscribe, so #14's response is never delivered at all,
rather than delivered and then ignored.

**Rapid stepping (row 10):**

```text
  +   0ms  request      /api/quotes/14
  + 107ms  request      /api/quotes/11
  + 108ms  CANCELLED    /api/quotes/14
  + 223ms  request      /api/quotes/10
  + 223ms  CANCELLED    /api/quotes/11
  + 340ms  request      /api/quotes/11
  + 340ms  CANCELLED    /api/quotes/10
  + 961ms  response 200 /api/quotes/11      states seen: loading → ready #11
```

**List and detail interleaved (row 11).** They share no request state; the
detail only reads the list to work out Previous/Next. Driver output, with the
quote text shortened:

```text
list slow (1500 ms), detail fast: deep link /?quote=11
    cards=0 detail=loading                 prev=off next=off
    cards=0 detail="A rich domain model…"  prev=off next=off   ← detail first; no neighbours yet
    cards=6 detail="A rich domain model…"  prev=on  next=on    ← list lands; detail untouched, card #11 outlined

detail slow (1500 ms), list fast: deep link /?quote=11
    cards=0 detail=loading                 prev=off next=off
    cards=6 detail=loading                 prev=on  next=on
    cards=6 detail="A rich domain model…"  prev=on  next=on
```

### Bugs caught in the agent's first version

I read the diff, then ran the scenarios above. Two things in the first
version were wrong, and the agent fixed both.

**1. A junk id leaked into the UI as "Quote NaN".** The page turns `?quote=`
into a number with `Number(raw)`. The agent's guard correctly skipped the
request for invalid ids. But the not-found message rendered the parsed value,
so a hand-edited or truncated link showed this (driver output, first version):

```text
?quote=abc    -> not-found: Quote NaN doesn't exist or has been deleted.  | requests: none
?quote=1.5    -> not-found: Quote 1.5 doesn't exist or has been deleted.  | requests: none
```

"Quote 1.5 doesn't exist or has been deleted" is also wrong: that id can't
exist, so it was never deleted. **Fix:** one `isValidId()` (a positive integer:
the API's route is `{id:int}` and it rejects `≤ 0` with a 400) now drives both
the "don't call the API" guard and the message. A valid id that isn't in the
database still says "Quote 1 doesn't exist or has been deleted". An invalid one
says "This link doesn't point to a valid quote."

**2. Closing the panel added a history entry, so Back re-opened the quote just
closed.** The first `closeDetail()` called `router.navigate` with
`{ quote: null }`, which pushes `/` on top of `/?quote=14`. Measured:

```text
after open                   : open ?quote=14 | history.length 3
after Close (X) button       : closed /       | history.length 4
then browser Back            : open ?quote=14          ← re-opened what the user closed
```

**Fix:** when the panel was opened from a card, close calls `location.back()`,
which undoes the entry the open pushed. When it was opened from a link, there
is no entry of ours to undo, so close replaces `?quote=` with `replaceUrl:
true` instead of navigating out of the app. Re-measured for all three ways of
closing:

```text
Close (X) button  closed: / | history 2->3 | Forward: open ?quote=14 | Back: closed /
Esc               closed: / | history 3->3 | Forward: open ?quote=14 | Back: closed /
backdrop click    closed: / | history 3->3 | Forward: open ?quote=14 | Back: closed /
deep link ?quote=11 then X -> closed / | history 3->3
```

**What I checked and found right:**
- Field names: `getById` reuses the same `QuoteResponse` interface and
  `toQuote()` as the list, so there is no second, guessed copy of the shape.
- 404 is not swallowed into a generic error. It has its own not-found state,
  without a pointless Retry.
- No `any`. The error is caught as `unknown` and narrowed.

### What breaks if the Week-1 API contract changes

| Change to `GET /api/quotes/{id}` | Effect in this app | Caught at compile time? |
|---|---|---|
| A field renamed, e.g. `text` → `content` | The panel shows an empty quote. `QuoteResponse` is a TypeScript interface, erased at runtime, so nothing checks the JSON | No |
| Response wrapped, e.g. `{ data: QuoteResponse }` | `toQuote()` spreads the wrapper, so `q.text` is `undefined` and the panel renders blank with no error | No |
| `id` becomes a GUID | `isValidId()` rejects every id, so **every** detail link says "This link doesn't point to a valid quote" and no request is made. `Quote.id: number` and `Number(raw)` are wrong throughout | Partly: changing `Quote.id` to `string` makes the compiler flag the `number` uses |
| Soft-deleted quotes return 200 with an `isDeleted` flag instead of 404 | A deleted quote shows as a normal quote. The client never reads the flag | No |
| Unknown id returns 200 `null` or 204 instead of 404 | `toQuote(null)` throws, so the user sees "Something went wrong" instead of "not found" | No |
| `createdAt` sent with `Z`, or as `DateTimeOffset` | Fine. `asUtc()` leaves values that already carry an offset alone | n/a |
| The route moves, e.g. `/api/v2/quotes/{id}` | Every detail shows not found (404), which looks like data loss rather than a broken client | No |
| Auth added, as in the day-3 API | 401 is not 404, so the panel shows the error state "Request failed (401)" with a Retry that can't help. Day 15's interceptor is the place to handle it | No |
| The `id ≤ 0` rule loosened | Nothing: the client never sends those ids | n/a |

The pattern is the same as for the list: **nothing in the contract is
checked at compile time**. The protection is that there is one mapping point
(`QuotesApi` + `toQuote`), plus states that say honestly what happened. Two
rows in the table are the dangerous ones, because they don't look like
failures: a renamed field renders blank, and a moved route says "not found".
A runtime schema check in `toQuote()` would turn both into a visible error.

### Known limitations (deliberate)

- **Previous/Next stay within the current page** (the 6 cards on screen,
  after search). At the last card Next is disabled, even if page 2 exists.
  The list has no total count, and crossing pages from inside the panel
  wasn't in scope.
- **`?quote=` doesn't record the list page.** Reloading `/?quote=5` opens #5
  over page 1. If #5 isn't on page 1, Previous/Next are disabled.
- **No focus trap.** Focus moves to the close button on open and Esc closes
  the panel, but Tab can still reach the blurred list behind it.
- **The whole card is a button**, so quote text in the list can't be selected
  with the mouse. It can be in the panel.
- **The detail refetches even though the list already holds the quote.**
  This is on purpose: the panel then shows the server's current state, which
  is how a deleted quote shows up as not found.

## Run it

```bash
# Terminal 1: the Week-1 API
cd day-1/piece2/QuotesApi
dotnet run --launch-profile http        # http://localhost:5139

# Terminal 2: the Angular app
cd day-13-to-17-angular/quotes-client
npm install
npx ng serve                            # http://localhost:4200, then click any card
```
