# Day 16 — State management, signals first (directed, then verified)

**Exercise:** Direct Claude Code to model a small feature's state with **signals + a service**
against the real Week-1 API, then verify and defend what it built. State, in my own words, the
threshold at which I would move to signal-store / NgRx.

| Deliverable | Where |
| --- | --- |
| (1) Brief to the agent | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| (2) Signal-based store service | [2a. The store](#2a-the-store) |
| (2) When to adopt signal-store / NgRx | [2b. The rule](#2b-when-to-move-to-signal-store--ngrx) |
| (3) Verification log: states and edges exercised | [3. Verification log](#states-and-edges-exercised-live-app-real-api) |
| (3) The bug caught and fixed | [Blank card on 401](#the-bug-caught-and-fixed-a-blank-card-on-401) |
| (3) What breaks if the API contract changes | [Contract changes](#what-breaks-if-the-week-1-api-contract-changes) |
| Full diff | Branch `day-16-signals-state` against `main` |

## 1. My brief to the agent

> **Feature:** the quote detail page, `/quotes/:id` (Day 16 routing). Today its state lives inside
> `QuoteDetailPageComponent`: a `DetailState` signal fed by an RxJS `switchMap` over
> `toObservable(...)`, plus Previous/Next ids derived from the list store. Move that state into a
> **signal-based service**, `QuoteDetailStore`, in `features/quotes/data/quote-detail-store.ts`.
> Signals + a plain `@Injectable` only. Do **not** add `@ngrx/store` or `@ngrx/signals`.
>
> **The API it talks to** is the Week-1 Quotes API (`day-2/jwt-authentication/QuotesApi`, proxied
> at `/api`), through the existing `QuotesApi.getById(id)`:
> - `GET /api/quotes/{id:int}` → **200** `QuoteResponse { id: number, author: string, text: string, createdAt: string }`.
>   `createdAt` arrives without a `Z`. `QuotesApi` already fixes that, so don't parse it again.
> - **401** with no token or an expired one (this endpoint has `RequireAuthorization()`).
> - **404** with **no body** if the id doesn't exist or was deleted.
> - **400** if id ≤ 0. The route is `{id:int}`, so an id above 2,147,483,647 or `"abc"` never matches it.
> - Every failure reaches the store as an `ApiError` with a `kind` (`apiErrorInterceptor`).
>   Switch on `kind`, never on status codes.
>
> **State to model:** one discriminated union, so impossible combinations can't exist:
> `loading` | `ready { quote }` | `not-found` | `error { message }` | `unauthorized`.
> - `select(rawId: string)` takes the raw `:id` route param. Anything that isn't a positive whole
>   number ≤ int32 max becomes `not-found` **without a request**.
> - `retry()` fetches the same id again.
> - If `QuoteStore.quotes()` already holds that id (the user came from a card), show it at once as
>   `ready`, then refresh it from the API. The View Transition needs a real quote to morph into.
> - `previousId` / `nextId` are derived from `QuoteStore.filteredQuotes()`. They are `null` at the
>   ends, or when the quote isn't on the current list page.
>
> **Edges that must hold:**
> - **Concurrent updates:** when Previous/Next is clicked quickly, a slow response for an earlier
>   id must never overwrite the current one. Cancel the old request; don't just ignore its answer.
> - **Lifetime:** one store per detail-page visit, provided by the component and destroyed with it.
>   Opening another quote later must not flash the previous one or keep its error.
> - 401 sets `unauthorized`. The **component** then navigates to `/login?returnUrl=/quotes/{id}`.
>   The store holds state and doesn't navigate.
>
> **Component after the change:** it reads signals and calls `select` / `retry`. It never touches
> `QuotesApi` or `HttpClient`. The template output stays the same.
>
> **Prove it:** add Vitest unit tests (`HttpTestingController`) for loading → ready, 404, 5xx →
> error → retry → ready, invalid ids making no request, the cached-quote-first path, and an
> out-of-order response for an old id. Then draft a rule, in plain words, for when this app should
> move from signal services to `@ngrx/signals` signal-store or classic NgRx. I'll edit it and
> stand behind it.

## 2a. The store

**Files:**
- [data/quote-detail-store.ts](../quotes-client/src/app/features/quotes/data/quote-detail-store.ts): the new store.
- [quote-detail-page.component.ts](../quotes-client/src/app/features/quotes/pages/quote-detail-page/quote-detail-page.component.ts): the component, now 67 lines, down from 133. It wires the route to the store and does navigation, nothing else.
- [quote-detail-store.spec.ts](../quotes-client/src/app/features/quotes/data/quote-detail-store.spec.ts) (16 tests) and [quote-detail-page.component.spec.ts](../quotes-client/src/app/features/quotes/pages/quote-detail-page/quote-detail-page.component.spec.ts) (1 test, for the bug below).

The template is unchanged. No new dependency: `@ngrx/*` is not installed.

**Shape:**

| Piece | What it is |
| --- | --- |
| `_state` | **One** `signal<DetailState>`. `DetailState` is `loading` \| `ready { quote }` \| `not-found` \| `error { message }` \| `unauthorized`. "Error with a quote" or "loading with an old quote" can't be written. |
| `_quoteId` | The parsed `:id`, or `NaN` when it can't be a `{id:int}`. |
| `loading`, `quote`, `error`, `notFound`, `unauthorized`, `validId` | `computed` reads of those two signals, for the template. |
| `previousId`, `nextId` | `computed` from `QuoteStore.filteredQuotes()` (the list store). |
| `select(rawId)`, `retry()` | The only writers. Both go through `fetch(id)`. |
| Lifetime | `@Injectable()` (not `providedIn: 'root'`), listed in the component's `providers`. One store per visit; `DestroyRef` cancels the in-flight request. |

The core of it:

```ts
private fetch(id: number): void {
  this.inFlight?.unsubscribe(); // a newer id (or a retry) wins: the old answer can't land
  this.inFlight = null;
  this._quoteId.set(id);

  if (Number.isNaN(id)) {
    this._state.set({ status: 'not-found' });
    return;
  }

  // Came from a card: show the list's copy now, then refresh it from the API.
  const cached = this.list.quotes().find((q) => q.id === id);
  this._state.set(cached ? { status: 'ready', quote: cached } : { status: 'loading' });

  this.inFlight = this.api.getById(id).subscribe({
    next: (quote) => this._state.set({ status: 'ready', quote }),
    error: (err: unknown) => this._state.set(toFailedState(err)), // ApiError.kind → state
  });
}
```

In the component, an `effect(() => store.select(this.id()))` feeds the route param in. `select`
runs inside `untracked`, so the effect depends only on `id()`. Without that, the store's read of
`list.quotes()` would become a dependency of the effect, and every list reload would refetch the
detail.

**Why this design:**
- **Signals, not an RxJS pipeline.** The old component turned a signal into an Observable
  (`toObservable` → `switchMap`) only to turn it back into a signal. Now the store holds signals,
  and RxJS is used only where `HttpClient` returns an Observable. Cancelling is still real:
  `unsubscribe()` aborts the HTTP call.
- **Component-scoped, not root.** Root would outlive the page: the next visit would start with the
  previous quote, or its error, on screen until `select` ran.
- **The store doesn't navigate.** A 401 becomes `unauthorized`; the component decides that means
  `/login?returnUrl=…`. The store can be tested without a router.

## 2b. When to move to signal-store / NgRx

**My rule:** stay with a signal service while a feature's state has **one owner**. Move up when
**several features write the same data** or **react to the same event**.

1. **Signal service (now).** State belongs to one feature or page. One store writes it; others at
   most read it, the way the detail store reads the list's quotes. Derived state fits in
   `computed`. Async is one request per user action. QuoteHub is here: the list store and the
   detail store each own their own state.
2. **`@ngrx/signals` signal-store**, when either of these happens:
   - Two features must **write the same entities and stay in sync**. In this app the trigger
     would be "edit a quote on the detail page and the list card updates without a reload". At
     that point the list and detail need one shared, normalized collection (`withEntities`), not
     two copies.
   - I'm writing the same status-union / `loading` / `error` / `retry` code in a third store.
     Then `signalStore` features remove the copy-paste. Two stores (list + detail) is not
     enough to justify the dependency.
3. **Classic NgRx (actions, reducers, effects)**, when **many features react to one event**. For
   example, "quote deleted" must update the list, the detail page, a count and a notification
   feed. NgRx also earns its cost when I need an auditable history of what happened (DevTools
   time travel, undo, optimistic updates with rollback across features), or when several teams
   change the same state and need actions as a contract.

**Not reasons to switch:** "the app is getting big", "NgRx is the standard", or one complicated
page. A complicated page is still one owner, so it stays a signal service.

## 3. Verification log

### Setup

- **API:** `day-2/jwt-authentication/QuotesApi` (`dotnet run --launch-profile http`, port 5139),
  pointed at a **throwaway SQLite file** (`ConnectionStrings__DefaultConnection`), so the real
  `quotes.db` was never touched. Seeded with 7 quotes through `POST /api/quotes`.
- **App:** `ng serve`, `/api` proxied to the API.
- **Browser:** headless Chrome over the DevTools Protocol (a throwaway Node script, not
  committed). It logs every `GET /api/quotes/{id}` (sent / status / cancelled). It also records
  every state the detail card renders, in order, with a `MutationObserver`. To hold back or fail
  one response, it pauses the request with the DevTools `Fetch` domain. The API itself was not
  changed.
- **Unit tests:** `npm test`, 43 passed: 26 before this change, plus 16 store tests and 1
  component test.

### States and edges exercised (live app, real API)

From the final run, after the fix. "ready #N" is the quote the card is showing, and the path is
the URL at that moment.

| # | Edge | `GET /api/quotes/{id}` | Card states, in order | Result |
| --- | --- | --- | --- | --- |
| 1 | **Loading**: cold load `/quotes/7`, list store empty | `→ /7`, `← 200` | skeleton → `ready #7` | ✅ |
| 2 | Opened from a card (quote already in `QuoteStore`) | `→ /7`, `← 200` (refresh) | `ready #7` straight away, **no skeleton** | ✅ |
| 3 | **Concurrent updates**: Next ×3 in 200 ms; responses for 6 and 5 held back 1.5 s | `→ /6`, `→ /5`, **`✕ /6 cancelled`**, `→ /2`, **`✕ /5 cancelled`**, `← 200 /2` | `/quotes/6 #7` → `#6` → `/quotes/5 #6` → `#5` → `/quotes/2 #5` → `#2` | ✅ Old requests are aborted, not just ignored. The card always ends on the URL's quote. |
| 4 | **Empty / not found**: `/quotes/2147483647` (valid int, no such row) | `→`, `← 404` (empty body) | skeleton → "Quote 2147483647 doesn't exist or has been deleted." | ✅ |
| 5 | Invalid id `/quotes/abc` | **none** | "“abc” isn't a valid quote id." | ✅ No request made |
| 6 | **Error**: `GET /api/quotes/6` answers 500, then **Retry** with the API healthy | `← 500` … `→`, `← 200` | skeleton → "The Quotes API failed (500). Please try again." → skeleton → `ready #6` | ✅ |
| 7 | Deleted elsewhere: quote 2 deleted via the API while the list still shows its card; card clicked | `→ /2`, `← 404` | `ready #2` (list copy) → "Quote 2 doesn't exist or has been deleted." | ✅ The stale copy is replaced |
| 8 | Leave mid-request: Esc while the response is held back | `→ /7`, **`✕ cancelled`** | skeleton → `/` | ✅ The request dies with the store |
| 9 | Token rejected mid-visit (signature tampered, `exp` still valid, so the guard passes) | `→ /7`, `← 401` | skeleton → `/login?returnUrl=%2Fquotes%2F7` | ✅ after the fix below |

In every navigation, the recorder catches one empty-card frame before the first state, while the
View Transition swaps the pages. **I ran the same script against `main`'s component and it
shows the same frame**, so this change didn't cause it.

### The bug caught and fixed: a blank card on 401

**What the agent did:** it added `unauthorized` to the `DetailState` union, as briefed. It also
wired the component to redirect on it. But **it didn't update the template**, which only has
branches for loading / error / not-found / ready. The unit tests passed (the store test only checks
`status() === 'unauthorized'`), and so did the build, so the change looked finished.

**How it was caught:** scenario 9 in the browser. The first run recorded:

```text
/quotes/7  loading skeleton
/quotes/7  BLANK CARD (nothing rendered)      ← the 401 has landed; redirect not done yet
/login?returnUrl=%2Fquotes%2F7
```

The same scenario on `main` went skeleton → `/login` with no blank card, because the old component
mapped a 401 to `loading`. So this was a **regression introduced by the agent**, not old
behaviour.

**The fix (component, not store):** the store keeps reporting the truth (`unauthorized`). The
page decides what to show during the redirect:

```ts
protected readonly loading = computed(() => this.store.loading() || this.store.unauthorized());
```

**Proof:** [quote-detail-page.component.spec.ts](../quotes-client/src/app/features/quotes/pages/quote-detail-page/quote-detail-page.component.spec.ts)
renders the page, answers `GET /api/quotes/12` with 401, and expects the skeleton and
`navigate(['/login'], { queryParams: { returnUrl: '/quotes/12' } })`. **With the fix removed it
fails** (`AssertionError: expected null not to be null`, meaning no skeleton). With the fix it passes. The
browser re-run shows skeleton → `/login` (row 9 above).

**Lesson for reviewing agent output:** a test that checks the store's state doesn't prove the
user sees anything. Adding a state to a union needs a check in every consumer of that union.

### What breaks if the Week-1 API contract changes

The store depends on these exact parts of `GET /api/quotes/{id}`. The contract test
(`npm run test:contract`, Day 15/16) pins each of them, so it should fail before the UI does.

| Contract change | What breaks in the detail store |
| --- | --- |
| `id` stops being an `int` (e.g. a GUID) | `parseQuoteId` accepts only digits ≤ 2,147,483,647, because the route is `{id:int}`. Every real id would show "isn't a valid quote id" **without any request**. It fails silently: nothing in the network log. |
| `text` / `author` / `createdAt` renamed, or the quote wrapped (`{ data: {...} }`) | `QuoteResponse` is a TypeScript type with no runtime check, so `ready` holds a quote with `undefined` fields and the card renders an empty quote. Worse, opened from a card it first shows the list's copy, then the refresh **blanks it**. |
| `createdAt` format changes | `QuotesApi.asUtc` adds a `Z` only when there's no offset. ISO with or without `Z` is fine. A non-ISO string would make the `date` pipe throw. |
| Unknown id answered with something other than 404 (e.g. 410 for soft delete, or 400) | `ApiError.kind` becomes `client`, so the user sees **"Couldn't load this quote" + Retry** (which can never succeed) instead of "not found". |
| Expired token answered with 403 instead of 401 | `kind` is `forbidden`, not `unauthorized`: no redirect to `/login`, just an error card with a useless Retry. `sessionExpiredInterceptor` also wouldn't sign out. |
| `RequireAuthorization()` removed from `GET /api/quotes/{id}` | Nothing breaks; `unauthorized` just never happens. (The guard would still require sign-in, which is then a UX choice, not security.) |
| `GET /api/quotes` (list) changes shape or order | Previous / Next (`previousId` / `nextId`) walk `QuoteStore.filteredQuotes()`, so they'd point at the wrong neighbours. The cached-first quote would come from a broken list. |

## Screenshots

None new. The detail page renders the same screens as in Day 16 routing
([screenshots/day-16-routing-guards/](screenshots/day-16-routing-guards/)): this change moved
where the state lives, not what the user sees. The one visible difference (no blank card on
401) is a single frame before a redirect; the state log above records it.
