# Day 16 — Routing, lazy loading, guards (directed, then verified)

**Exercise:** Direct Claude Code to build, against the real Week-1 API, **lazy-loaded routes**,
a **functional auth guard**, a **route param**, and a **View Transition** between the quotes
list and a quote detail. Then verify it instead of taking the agent's word: guard pass vs
redirect, the detail chunk really lazy-loading, and a missing or invalid route param.

| Deliverable | Where |
| --- | --- |
| (1) Brief to the agent | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| (2) Route config | [2a](#2a-route-config) ([app.routes.ts](../quotes-client/src/app/app.routes.ts), [app.config.ts](../quotes-client/src/app/app.config.ts)) |
| (2) Guard | [2b](#2b-the-functional-guard) ([core/auth/auth.guard.ts](../quotes-client/src/app/core/auth/auth.guard.ts)) |
| (2) Detail route | [2c](#2c-the-detail-route-quotesid) ([pages/quote-detail-page/](../quotes-client/src/app/features/quotes/pages/quote-detail-page/)) |
| (3) Verification log: guard pass / redirect, lazy chunk, invalid param | [3. Verification log](#3-verification-log) |
| Wrong assumption caught and fixed | [The wrong assumption](#the-wrong-assumption-caught-reusing-day-13s-number-parse-for-id) |
| What breaks if the detail route or id field changes | [What breaks](#what-breaks-if-the-detail-route-or-id-field-changes) |
| Screenshots | [Screenshots](#screenshots): 8 new ([screenshots/day-16-routing-guards/](screenshots/day-16-routing-guards/)); the unchanged screens are on Days 13–15 |
| Full diff | Branch `day-16-routing-guards` against `main` |

**What was built:** before this change the app had one route (`/`). A quote's detail was a
slide-over panel on the list page, opened with `?quote=<id>`, with no auth at all. Now:

| URL | Lazy chunk | Guard | What it does |
| --- | --- | --- | --- |
| `/` | `QuotesPageComponent` | none (public) | List, search, add, delete (Days 13–15) |
| `/quotes/:id` | `QuoteDetailPageComponent` | `authGuard` | One quote: `GET /api/quotes/{id}` with the JWT |
| `/login` | `LoginPageComponent` | none | `POST /api/auth/login`, then back to `?returnUrl=` |
| anything else | — | — | redirects to `/` |

The navbar shows the signed-in email (cut with `…` when it doesn't fit, full address in the
tooltip) and a **Logout** button, or **Sign in** when signed out.

**The API:** switched from the no-auth Day-1 API to the Week-1 **Day-2 JWT API**,
[`day-2/jwt-authentication/QuotesApi`](../../day-2/jwt-authentication/QuotesApi/)
(ASP.NET Core minimal API, SQLite, JWT bearer, `http://localhost:5139`). It has the same quote
endpoints and the same `QuoteResponse { id: int, author, text, createdAt }`, plus
`POST /api/auth/login`. **One change to the API:** `GET /api/quotes/{id:int}` was public, so
it got `.RequireAuthorization()`. Without that, the client guard would only hide a page whose
data anyone could still `curl`. The guard is for the user's experience; the API enforces the rule.

### The real contract (observed with curl, then pinned by the contract test)

| Request | Real response |
| --- | --- |
| `POST /api/auth/login {email, password}` | `200 { access_token, refresh_token, expires_in: 900 }`: **snake_case**, from `[JsonPropertyName]` |
| same, wrong password | `401`, **empty body** |
| access token payload | `sub, email, jti, nbf, exp, iss, aud`; `exp` = now + 900 s, validated with `ClockSkew = 0` |
| `GET /api/quotes?page&size` | `200`, public (no token needed) |
| `GET /api/quotes/{id}` no token | `401`, empty body |
| `GET /api/quotes/{id}` with token | `200 QuoteResponse`; unknown id → `404` empty body; `id ≤ 0` → `400` ValidationProblem |
| `POST` / `DELETE /api/quotes…` no token | `401` |
| `POST /api/quotes` validation | Author 2–100 chars, **Text 5–1000** (Day 1 had no minimum, and Author up to 200) |

---

## 1. My brief to the agent

> Day 16: routing, lazy loading, guards, against the Day-2 JWT API
> (`day-2/jwt-authentication/QuotesApi`, `http://localhost:5139`, already proxied as `/api`).
>
> **API:** add `.RequireAuthorization()` to `GET /api/quotes/{id:int}` so the API protects
> the same thing the guard protects. Nothing else changes on the server.
>
> **Routes (all `loadComponent`, nothing eager):**
> - `/`: the existing quotes list. Stays **public**.
> - `/quotes/:id`: a new detail **page** replacing the `?quote=` slide-over panel. `:id` is
>   `QuoteResponse.id`, a C# **int**, fetched with `GET /api/quotes/{id}`. Protected by a
>   functional guard.
> - `/login`: a login page (Reactive Forms, like Day 14) calling `POST /api/auth/login`.
> - `**` → `/`.
>
> **Auth facts the agent will get wrong if it guesses:**
> - The login response keys are **snake_case**: `access_token`, `refresh_token`, `expires_in`.
> - Tokens live 15 minutes, `ClockSkew = 0`. The guard must check the token's `exp`, not
>   just that a token exists. A 401 → sign out. Only the detail page then goes to `/login`
>   (and back after); Add / Delete on the public list show a "sign in to …" message instead.
> - A wrong password is a bare `401`. Day 15 maps 401 to a "session" message: wrong on the
>   login page, which must say "Wrong email or password".
> - Keep the token where Day 15's `authInterceptor` already reads it (`ACCESS_TOKEN`), so the
>   interceptor itself doesn't change. No refresh flow; there is no logout endpoint either.
> - Day 2's validation differs from Day 1: Author max 100 (the client constant says 200).
>
> **Guard:** `CanActivateFn`. Signed out or expired → `/login?returnUrl=<url>` as a
> `UrlTree`. `returnUrl` must be an in-app path (no open redirect to `//evil.com`).
>
> **Detail route:** the router doesn't validate `:id`; the page must handle `abc`, `0`,
> `1.5`, and an id over int32 **without calling the API**, and the API's 404 as "not found".
>
> **View Transition:** `withViewTransitions()`, and the quote text morphs from its card to
> the detail page (shared `view-transition-name`). Respect `prefers-reduced-motion`.
>
> **Navbar:** signed-in email (truncate long ones with `…`, full address in a tooltip),
> a Logout button; "Sign in" when signed out.
>
> **Prove it:** the detail chunk must not download while the guard is redirecting, and must
> download after login. Update the Day 15 contract test for the new API. Don't add a refresh
> flow, a register page, or a route-level preloading strategy (preloading would make the
> network-tab check meaningless).

---

## 2. The agent's output

### 2a. Route config

[`app.routes.ts`](../quotes-client/src/app/app.routes.ts):

```ts
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Quotes · QuoteHub',
    loadComponent: () =>
      import('./features/quotes/pages/quotes-page/quotes-page.component').then((m) => m.QuotesPageComponent),
  },
  {
    // :id is QuoteResponse.id from the Day-2 API: an int, fetched with GET /api/quotes/{id:int}.
    // The router does not validate it; the page treats anything but a positive integer as "not found".
    path: 'quotes/:id',
    title: 'Quote · QuoteHub',
    // Guards run before loadComponent: signed out, the detail chunk is never downloaded.
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/quotes/pages/quote-detail-page/quote-detail-page.component').then(
        (m) => m.QuoteDetailPageComponent,
      ),
  },
  {
    path: 'login',
    title: 'Sign in · QuoteHub',
    loadComponent: () => import('./features/auth/login-page/login-page.component').then((m) => m.LoginPageComponent),
  },
  { path: '**', redirectTo: '' },
];
```

[`app.config.ts`](../quotes-client/src/app/app.config.ts) (router and auth part):

```ts
provideRouter(
  routes,
  withComponentInputBinding(), // /quotes/:id → the page's `id` input; ?returnUrl → login's input
  withViewTransitions(),       // every navigation runs inside document.startViewTransition()
),
// Day 15's authInterceptor attaches whatever this returns; now it's the signed-in JWT.
{ provide: ACCESS_TOKEN, useFactory: () => { const auth = inject(AuthService); return () => auth.token(); } },
// 401 → sign out and go to /login (outermost), then Day 15's auth header, retry, ProblemDetails → ApiError.
provideHttpClient(withInterceptors([sessionExpiredInterceptor, ...API_INTERCEPTORS])),
```

`ng build` output: each page is its own lazy chunk.

```text
Lazy chunk files    | Names                       |  Raw size | Estimated transfer size
chunk-PF7EAYQ7.js   | quotes-page-component       |  63.12 kB |                15.22 kB
chunk-XXVJTXKJ.js   | quote-detail-page-component |   6.73 kB |                 2.52 kB
chunk-XECU7QRJ.js   | login-page-component        |   5.19 kB |                 1.90 kB
```

### 2b. The functional guard

[`core/auth/auth.guard.ts`](../quotes-client/src/app/core/auth/auth.guard.ts):

```ts
export const authGuard: CanActivateFn = (_route, state) => {
  if (inject(AuthService).isAuthenticated()) return true;
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** Only an in-app path is a safe place to go after login ("//evil.com" would leave the app). */
export function safeReturnUrl(value: string | null | undefined): string {
  return value && value.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\') ? value : '/';
}
```

`isAuthenticated()` ([auth.service.ts](../quotes-client/src/app/core/auth/auth.service.ts))
checks that the stored JWT decodes **and** that its `exp` is in the future. If the token has
expired it signs out, so the navbar stops showing the email. The guard calls a method, not a
signal, because a computed signal can't notice the clock moving past `exp`.

A guard only runs when navigation starts, so three more pieces cover the gaps:

- **[`session-expired.interceptor.ts`](../quotes-client/src/app/core/auth/session-expired.interceptor.ts):**
  any 401 from a quotes call (forged, revoked, or expired-mid-page token) → sign out, so the
  navbar stops showing a dead session. It does **not** navigate; each caller decides.
  `/api/auth/*` is skipped: a 401 there means "wrong password".
- **Only the detail page redirects.** On a 401 from `GET /api/quotes/{id}` it goes to
  `/login?returnUrl=/quotes/<id>`. **Add** and **Delete** on the public list stay on the list
  and say why: "Sign in to add quotes." in the dialog (which stays open, input kept), and
  "Sign in to delete quotes." as a toast. A signed-out visitor browsing the list shouldn't be
  pulled off it for trying a button.
- **Logout on `/quotes/:id`** navigates to `/`, because the guard won't re-run on its own and
  the protected page would otherwise stay on screen.

### 2c. The detail route (`/quotes/:id`)

[`quote-detail-page.component.ts`](../quotes-client/src/app/features/quotes/pages/quote-detail-page/quote-detail-page.component.ts), the parts that matter:

```ts
/** The :id route param, bound by withComponentInputBinding(). Raw text: may be "abc", "0", "1.5". */
readonly id = input.required<string>();
protected readonly quoteId = computed(() => parseQuoteId(this.id()));

private readonly subscription = toObservable(this.request)          // { id, attempt }
  .pipe(switchMap(({ id }) => this.load(id)), takeUntilDestroyed())  // new :id cancels the old GET
  .subscribe((state) => this.state.set(state));

private load(id: number): Observable<DetailState> {
  if (Number.isNaN(id)) return of({ status: 'not-found' });          // junk in the URL: no request
  const cached = this.store.quotes().find((q) => q.id === id);
  return this.api.getById(id).pipe(                                  // GET /api/quotes/{id}
    map((quote): DetailState => ({ status: 'ready', quote })),
    catchError((err: unknown) => of<DetailState>(
      err instanceof ApiError && err.kind === 'not-found' ? { status: 'not-found' }
                                                          : { status: 'error', message: describeError(err) })),
    startWith<DetailState>(cached ? { status: 'ready', quote: cached } : { status: 'loading' }),
  );
}

/** "12" → 12. "abc", "0", "-3", "1.5", "1e3", " 7", "99999999999" → NaN (no request is made). */
function parseQuoteId(raw: string): number {
  if (!/^\d+$/.test(raw)) return NaN;
  const id = Number(raw);
  return id > 0 && id <= MAX_INT32 ? id : NaN;
}
```

**View Transition.** The card's quote text and the detail page's quote text both have
`view-transition-name: quote-<id>`, so the browser morphs one into the other. Everything else
cross-fades (280 ms, turned off by `prefers-reduced-motion`). There's one subtle part.
`withViewTransitions()` takes the "after" snapshot as soon as the new route has rendered,
**before** `GET /api/quotes/{id}` returns. A page that showed a skeleton first would have
nothing named `quote-<id>` to morph into. So the page starts from the quote the list already
holds (`startWith(cached …)`), then replaces it with the API's answer. Opened from a bare link
there is no cached quote: it shows the skeleton and a plain cross-fade.

**Two consequences of making the detail a separate route,** both fixed:

- **Back to the list reset to page 1.** The list page is destroyed and re-created on every
  visit, and its `ngOnInit` always called `loadPage(1)`. Open a quote from page 3, go back,
  and you were on page 1. `QuoteStore` is app-wide, so the page now reloads
  `store.page()` when it has loaded before.
- **Previous / Next** (and ← → keys) walk the cards the user was looking at, with
  `replaceUrl`, so Back returns to the list, not through every quote. Esc goes to the list.

---

## 3. Verification log

### Setup

- **API:** `dotnet run` in `day-2/jwt-authentication/QuotesApi` (Development, seed user from
  user secrets, its own dev `quotes.db`).
- **App:** `ng serve`, `/api` proxied to the API.
- **Browser:** headless Chrome over the DevTools Protocol (a throwaway Node script, not
  committed). It logs every `/api` request (method, URL, whether `Authorization` was sent,
  status) and every app JS chunk as it is **requested over the network**. It names the
  component each new chunk contains by reading the chunk. It also wraps
  `document.startViewTransition` to record the `view-transition-name`s on each side of a
  route change. Credentials came from environment variables, not from the script.

### Contract test (`npm run test:contract`, live Day-2 API)

Updated for the new API: signs in once in `beforeAll` (`QUOTES_API_EMAIL` /
`QUOTES_API_PASSWORD`), sends the token, and pins the auth behaviour the client depends on.

```text
 ✓ POST /api/auth/login > 200: snake_case keys access_token / refresh_token / expires_in, NOT camelCase
 ✓ POST /api/auth/login > the access token is a JWT whose payload has the email and exp the client reads
 ✓ POST /api/auth/login > wrong password → 401 with an EMPTY body (the login page words this itself)
 ✓ GET /api/quotes?page=N&size=N > is public: 200 without a token
 ✓ GET /api/quotes?page=N&size=N > (the 6 Day 15 list tests, unchanged)
 ✓ GET /api/quotes/{id} > needs a token (RequireAuthorization, Day 16): 401 with an empty body without one
 ✓ GET /api/quotes/{id} > returns one quote with the same four fields
 ✓ GET /api/quotes/{id} > answers an unknown id with 404 and an EMPTY body: no ProblemDetails
 ✓ GET /api/quotes/{id} > rejects id <= 0 with a ValidationProblemDetails keyed "id"
 ✓ POST /api/quotes > 201: Location header and the created quote; createdAt here DOES end in Z
 ✓ POST /api/quotes > 400: ValidationProblemDetails keyed by the C# property name (PascalCase "Author")
 ✓ POST /api/quotes > 400: Text needs at least 5 characters in the Day-2 API (Day-1 had no minimum)
 ✓ POST /api/quotes > 401 without a token
 ✓ DELETE /api/quotes/{id} > answers an unknown id with 404 and an empty body
      Tests  19 passed (19)
```

The first run against the Day-2 API had **1 failure**. The Day 15 test posted
`{ author: '', text: 'x' }` and expected only an `Author` error. Day 2 also rejects the
1-character `Text` (minimum 5), a rule Day 1 didn't have. That's the contract test doing its
job: it caught an API difference before the UI did. The test now posts a valid text, and the
new rule has its own test.

### Unit tests (`ng test`)

```text
 ✓ authGuard > lets a signed-in user through
 ✓ authGuard > redirects a signed-out user to /login, remembering where they were going
 ✓ safeReturnUrl > keeps in-app paths
 ✓ safeReturnUrl > falls back to the list for undefined / null / '' / https://evil.example / //evil.example / /\evil.example / quotes/7
 ✓ (Day 15 interceptor tests and App, unchanged)
      Tests  26 passed (26)
```

### Browser run against the real API

`<seed-email>` replaces the seed user's address in this log.

```text
## 1. Signed out, open the list (/)
    JS chunk /chunk-SGMLY77N.js  (QuotesPageComponent)
    GET /api/quotes?page=1&size=6  Authorization: none  → 200
    GET /api/quotes?page=7&size=1  Authorization: none  → 200
  url: /; navbar: "Sign in Add Quote"
  cards: 5; first card id: 10

## 2. Signed out, click the card for quote 10 → guard redirects
    JS chunk /chunk-X2H636ZZ.js  (LoginPageComponent)
  url: /login?returnUrl=%2Fquotes%2F10
  detail chunk downloaded so far? no

## 3. Wrong password
    POST /api/auth/login  Authorization: none  → 401
  message: "Wrong email or password."; still on /login?returnUrl=%2Fquotes%2F10

## 4. Correct password → back to returnUrl, detail chunk loads now
    POST /api/auth/login  Authorization: none  → 200
    JS chunk /chunk-JGHODA7E.js  (QuoteDetailPageComponent)
    GET /api/quotes/10  Authorization: Bearer …  → 200
  url: /quotes/10; navbar: "Signed in as <seed-email> Logout"

## 5. Back to the list, then open the card again (View Transition both ways)
  back: /quotes/10 → /; names on both sides: quote-10
  forward: / → /quotes/10; names on both sides: quote-10
    GET /api/quotes?page=1&size=6  Authorization: Bearer …  → 200
    GET /api/quotes?page=7&size=1  Authorization: Bearer …  → 200
    GET /api/quotes/10  Authorization: Bearer …  → 200      (no chunk this time: already loaded)

## 6. Next → (arrow key) then Esc
    GET /api/quotes/7  Authorization: Bearer …  → 200
  ArrowRight → /quotes/7
  Escape → /

## 7a–d. Deep links /quotes/abc, /quotes/0, /quotes/1.5, /quotes/99999999999
  page: "Quote not found “abc” isn't a valid quote id. Back to quotes"   (same for 0, 1.5, 99999999999)
  (no /api request in any of the four)

## 7e. Deep link /quotes/2147483647 (valid int, no such quote)
    GET /api/quotes/2147483647  Authorization: Bearer …  → 404
  page: "Quote not found Quote 2147483647 doesn't exist or has been deleted. Back to quotes"

## 8. Logout on the detail page
  url: /; navbar: "Sign in Add Quote"; token in sessionStorage: removed
    GET /api/quotes?page=1&size=6  Authorization: none  → 200

## 9. Signed out, deep link /quotes/10 typed in the address bar
  url: /login?returnUrl=%2Fquotes%2F10

## 10. Guard passes but the API refuses: forged token (future exp, bad signature)
    GET /api/quotes/10  Authorization: Bearer …  → 401
  url: /login?returnUrl=%2Fquotes%2F10; token in sessionStorage: removed

## 11. Open redirect attempt: /login?returnUrl=//evil.example
    POST /api/auth/login  Authorization: none  → 200
  landed on: http://localhost:4200/

## 12. Narrow screen (390 px): long email cut with "…"
  email span clipped: true; title tooltip: "Signed in as …@example.com"
```

Second run, after the change "Add / Delete signed out: show a message, don't redirect; only
the detail page redirects":

```text
## A. Signed out: Add Quote → submit a valid quote
    POST /api/quotes  Authorization: none  → 401
  url: /; dialog still open: true; message: "Couldn't save the quote. Sign in to add quotes."

## B. Signed out: Delete a quote
    DELETE /api/quotes/10  Authorization: none  → 401
  url: /; toast: "Couldn't delete quote Sign in to delete quotes."; cards before/after: 4/4

## C. Signed out: open a card → still redirects to /login
  url: /login?returnUrl=%2Fquotes%2F10

## D. Dead token (forged), Add Quote → message, no redirect, navbar signs out
  navbar before: "Signed in as forged@example.com Logout Add Quote"
    POST /api/quotes  Authorization: Bearer …  → 401
  url: /; message: "Couldn't save the quote. Sign in to add quotes."; navbar after: "Sign in Add Quote"

## E. Dead token (forged), open /quotes/{id} → guard passes, API 401 → /login
    GET /api/quotes/10  Authorization: Bearer …  → 401
  url: /login?returnUrl=%2Fquotes%2F10
```

### States and edges covered

| Edge | Step | Result |
| --- | --- | --- |
| Guard **redirect** (click from list, signed out) | 2 | `/login?returnUrl=%2Fquotes%2F10`; **detail chunk not downloaded** |
| Guard **redirect** (deep link typed in the address bar) | 9 | same |
| Guard **pass** (after login) | 4, 5 | detail renders; `GET /api/quotes/10` carries `Bearer …` → 200 |
| **Lazy chunk** loads only when the route is first visited | 1, 2, 4, 5 | list chunk at `/`, login chunk at `/login`, detail chunk only after login, not again on the second visit |
| Wrong password | 3 | bare 401 shown as "Wrong email or password.", not Day 15's session message |
| Login returns to where you were going | 4 | `/quotes/10` |
| **Invalid route param** `abc`, `0`, `1.5`, `99999999999` | 7a–d | "isn't a valid quote id", **no API call** |
| **Missing** quote (valid id, real API 404) | 7e | "Quote 2147483647 doesn't exist or has been deleted" |
| Route param changes on the same component | 6 | `/quotes/10 → /quotes/7`; switchMap fetches 7 |
| View Transition both ways | 5 | `quote-10` exists on both sides of each route change, so it morphs |
| Logout on a protected page | 8 | back to `/`, token removed, requests stop carrying `Authorization` |
| Guard passes, API refuses (forged/revoked token) | 10, E | 401 → signed out → `/login?returnUrl=…` |
| Add while signed out | A | `POST` → 401; dialog stays open with "Sign in to add quotes."; **no redirect** |
| Delete while signed out | B | `DELETE` → 401; toast "Sign in to delete quotes."; card stays; **no redirect** |
| Detail still redirects after those | C | `/login?returnUrl=%2Fquotes%2F10` |
| Add with a dead token (navbar showed an email) | D | 401 → message, no redirect, navbar switches to "Sign in" |
| Open redirect via `returnUrl` | 11 | ignored, lands on `/` |
| Long email | 12 | cut with `…`; full address in the tooltip |

### Screenshots

Taken on a separate run against a **throwaway SQLite database** seeded through the real
`POST /api/quotes` with seven quotes by Indian authors (Ambedkar, Kalpana Chawla, Gandhi,
Sarojini Naidu, Tagore, Vivekananda, Kalam), so ids are 1–7 here, not the 10 / 7 in the log
above. Only screens that are **new in Day 16**. The list, search, add dialog, loading, error
and empty states are unchanged and already captured on Days 13–15.

| # | Screen | Shows |
| --- | --- | --- |
| 01 | ![Login page reached by clicking a quote while signed out](screenshots/day-16-routing-guards/01-guard-redirect-login.png) | Guard redirect: `/login?returnUrl=%2Fquotes%2F7` |
| 02 | ![Login page with "Wrong email or password."](screenshots/day-16-routing-guards/02-login-wrong-password.png) | Bare 401 from login worded by the page |
| 03 | ![Detail page for quote 7 with the email and Logout in the navbar](screenshots/day-16-routing-guards/03-detail-signed-in.png) | Guard pass: `/quotes/7`, navbar shows the signed-in email + Logout |
| 04 | ![Mid-transition: Vivekananda's quote text morphing from its card to the detail page](screenshots/day-16-routing-guards/04-view-transition-mid-morph.png) | View Transition, caught mid-morph (slowed to 4 s for the picture only) |
| 05 | ![Detail page: “abc” isn't a valid quote id](screenshots/day-16-routing-guards/05-invalid-id.png) | Invalid route param, no API call |
| 06 | ![Detail page: Quote 2147483647 doesn't exist](screenshots/day-16-routing-guards/06-unknown-id-404.png) | Valid id, real API 404 |
| 07 | ![Add dialog: "Couldn't save the quote. Sign in to add quotes."](screenshots/day-16-routing-guards/07-add-signed-out.png) | Signed-out Add: message, dialog stays, no redirect |
| 08 | ![List with toast "Couldn't delete quote — Sign in to delete quotes."](screenshots/day-16-routing-guards/08-delete-signed-out.png) | Signed-out Delete: toast, card stays, no redirect |

### The wrong assumption caught: reusing Day 13's `Number()` parse for `:id`

The Day 13 panel turned `?quote=` into an id with `Number(raw)` and accepted any positive
integer. Carried over to `/quotes/:id`, that assumes "anything `Number()` accepts is the
API's id". It isn't. `QuoteResponse.id` is a C# `int`, and the endpoint is
`GET /api/quotes/{id:int}`:

| URL | `Number(raw)` | What the old parse did |
| --- | --- | --- |
| `/quotes/1e1` | `10` | fetched quote 10 under a URL that isn't quote 10's: two URLs for one quote |
| `/quotes/0x10` | `16` | fetched quote 16 |
| `/quotes/%2010` (`" 10"`) | `10` | same |
| `/quotes/99999999999` | integer | sent the request; the API's `{id:int}` route can't match a number that big, so it answered 404, and the page blamed the quote, not the link |

**Fix:** `parseQuoteId` accepts only digits, `> 0`, `≤ 2,147,483,647` (int32). Everything else
is "isn't a valid quote id" and **no request is made** (steps 7a–d show no `/api` line).

### What breaks if the detail route or id field changes

The contract test is the alarm; each row names what goes red first.

| API change | Contract test that fails | What the client does | What to change |
| --- | --- | --- | --- |
| Detail route moves (`/api/quotes/{id}` → `/api/v2/quotes/{id}`) | *returns one quote with the same four fields* | `GET` hits a route that doesn't exist → bare 404 → **every** detail page says "Quote N doesn't exist or has been deleted". Wrong, and it looks like data loss, not a bug | `QuotesApi.getById` (one URL) |
| `id` becomes a GUID / string | *exact keys / id is a number* | `parseQuoteId` rejects every id → **every** detail page says "isn't a valid quote id", and no request is ever made. Previous / Next compare numbers to strings → disabled | `Quote.id` type, `parseQuoteId` (route param rule), the `MAX_INT32` limit |
| `id` field renamed (`id` → `quoteId`) | *exact keys* | `quote.id` is `undefined`: cards navigate to `/quotes/undefined` ("isn't a valid quote id"); the list's `track quote.id` sees duplicates; Delete sends `/api/quotes/undefined` | `QuoteResponse` mapping in `QuotesApi` (`toQuote`), one place |
| Detail made public again (`RequireAuthorization` removed) | *needs a token … 401* | Nothing visible: the guard still redirects. But the data is public again, and the guard is now only cosmetic | Decide; update the test |
| Expired token answered with 403, not 401 | — (add a test) | `sessionExpiredInterceptor` only handles `unauthorized` → user sees "You don't have permission" and stays stuck on the page | Treat 403-for-expired as unauthorized, or fix the API |
| Login keys camelCased (`accessToken`) | *snake_case keys* | `response.access_token` is `undefined` → "The API returned an unreadable access token." Nobody can sign in | `LoginResponse` in `AuthService` |
| `email` claim renamed (e.g. the long `ClaimTypes.Email` URI) | *payload has the email and exp* | `decodeClaims` returns null → login fails as above; the navbar can't show the user | `decodeClaims` |
| Token lifetime changes (15 → 60 min) | `expires_in` check | Nothing: the client reads `exp` from the token, not a hard-coded 15 minutes | Update the test |

### Not verified

- **The View Transition's look.** The run proves the API is called and that `quote-<id>`
  exists on both sides, so the browser has a pair to morph. Headless screenshots can't show the
  animation itself. To see it: open a card in Chrome and watch the text move into place
  (DevTools → Animations panel, slowed to 10%, makes it obvious).
- **Token expiry by waiting 15 minutes.** The expiry path was exercised by a forged token the
  API rejects (step 10), plus the `exp` check in `isAuthenticated()`. The auto-logout timer
  was not waited out.
- **Refresh tokens.** Not used, on purpose (out of scope). After 15 minutes the user signs in
  again. The API's `/api/auth/refresh` is untouched.
- **Add / Delete buttons stay visible to signed-out users.** They answer with a "sign in to …"
  message (steps A, B) rather than being hidden. Hiding them would be a product decision, not
  part of this exercise.
