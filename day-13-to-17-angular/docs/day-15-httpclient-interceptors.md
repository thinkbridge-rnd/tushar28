# Day 15 — HttpClient + interceptors (directed, then verified)

**Exercise:** Direct Claude Code instead of hand-writing it. First a
**characterization test** that pins the real Week-1 API contract
(`GET /api/quotes?page=N&size=N` → `{id, author, text}`, and a real 4xx as
ProblemDetails / ValidationProblemDetails), green **before** any client change.
Then functional interceptors against that contract: **auth header**, **retry of
idempotent GETs with backoff**, and **ProblemDetails → a typed app error** that
shows a friendly message on a 4xx. Read the diff like a junior's PR, verify it
against the real API, and catch one thing the agent got wrong.

| Deliverable | Where |
| --- | --- |
| (1) Brief to the agent | [1. My brief to the agent](#1-my-brief-to-the-agent) |
| (2) Agent's output: characterization test | [2a](#2a-the-characterization-test-green-before-any-client-change) ([contract/quotes-api.contract.spec.ts](../quotes-client/contract/quotes-api.contract.spec.ts)) |
| (2) Agent's output: interceptors (auth, retry + backoff, error mapping) | [2b](#2b-the-functional-interceptors) ([core/http/interceptors.ts](../quotes-client/src/app/core/http/interceptors.ts)) |
| (2) Agent's output: typed error mapping | [2c](#2c-the-typed-error-apierror) ([core/http/api-error.ts](../quotes-client/src/app/core/http/api-error.ts)) |
| (3) Verification log: loading / error / empty / 4xx as a friendly message | [3. Verification log](#3-verification-log) |
| The bug I caught and made it fix | [Retries in lockstep (no jitter)](#the-bug-i-caught-retries-fire-in-lockstep) |
| What breaks if the API contract changes | [What breaks if the contract changes](#what-breaks-if-the-contract-changes) |
| Screenshots | [Evidence](#evidence): 4 new ([screenshots/day-15-httpclient-interceptors/](screenshots/day-15-httpclient-interceptors/)), the rest reused from Days 13–14 |
| Full diff | Branch `day-15-httpclient-interceptors` against `main` (commit 1 = test only, commit 2 = client) |

**What was built:** before this change, every component parsed `HttpErrorResponse` itself.
The store checked `status === 404`, sniffed `error.error.errors`, and guessed at "API down"
from headers. Nothing retried, and nothing attached auth. Now three **functional
interceptors** (`HttpInterceptorFn`, registered with `withInterceptors`) sit between
`HttpClient` and the backend. Every HTTP failure reaches the app as one typed
`ApiError { kind, status, message, fieldErrors, problem }`. Components switch on `kind`
and show `message`, which is already written for a user.

**The API:** the Week-1 Quotes API,
[`day-1/piece2/QuotesApi`](../../day-1/piece2/QuotesApi/) (ASP.NET Core minimal API,
SQLite, `http://localhost:5139`). It was **not modified**. It has **no auth**, so the
auth interceptor is verified on the wire (the header leaves the browser on every
`/api` request) but nothing on the server checks it. See [Not verified](#not-verified).

### The real contract (observed with curl, then pinned by the test)

| Request | Real response |
| --- | --- |
| `GET /api/quotes?page=1&size=2` | `200 application/json`: a **bare array** `[{"id":1,"author":"Kalpana Chawla","text":"The path from dreams to success does exist.","createdAt":"2026-12-22T03:05:28.2302547"}]`, newest first, **no total count**, `createdAt` **without** `Z` |
| `GET /api/quotes?page=1000000&size=100` | `200 []`: past the end is **empty**, not 404 |
| `GET /api/quotes?page=1&size=101` | `400 application/problem+json`: `{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"errors":{"size":["Size must be between 1 and 100."]}}` |
| `GET /api/quotes?page=0&size=2` | same shape, `errors.page: ["Page must be greater than 0."]` |
| `GET /api/quotes/0` | same shape, `errors.id: ["Quote ID must be greater than 0."]` |
| `GET /api/quotes/999999` | `404`, **`Content-Length: 0`**: **no ProblemDetails body at all** (`Results.NotFound()`, no `AddProblemDetails()`) |
| `POST /api/quotes {"author":""}` | `400` ValidationProblemDetails keyed **`Author`** (PascalCase: the C# property name, unlike `page`/`size`/`id`) |
| `POST /api/quotes` (valid) | `201`, `Location: /api/quotes/1`, body `createdAt` **with** `Z` (the same field as GET, serialized differently) |
| any unhandled exception | `500 application/problem+json` `{type,title,status,detail,instance,traceId}` from `ExceptionMiddleware` |
| API process stopped, via the dev proxy | `500 text/plain`, **empty body** (checked by stopping the API) |

The exercise text says "a real 4xx coming back as ProblemDetails". For this API that
is true of **400** only. **A 404 has no body**, so the typed error can't depend on one.

## Evidence

The interceptors don't add new screens. They change **which request is sent, how often,
and what message reaches the screens that already exist**. Where Day 13/14 already has a
screenshot of the same screen with the same text, it is reused. The **new** screenshots
below are only the states first seen in Day 15. The full proof is the
[browser run log](#browser-run-against-the-real-api-after-the-fix), which shows each request,
its attempt number and its `Authorization` header.

**New in Day 15** ([screenshots/day-15-httpclient-interceptors/](screenshots/day-15-httpclient-interceptors/)):

| | |
| --- | --- |
| ![Six pulsing skeleton cards while the list GETs are held](screenshots/day-15-httpclient-interceptors/02-loading.png) **Loading** (step 2): list GETs held 1.5 s; skeleton with `aria-busy="true"` | ![Couldn't load quotes. Size must be between 1 and 100. Retry](screenshots/day-15-httpclient-interceptors/06-list-400.png) **A real 4xx as a friendly message** (step 6): the real API's `400` ValidationProblemDetails → `kind: 'validation'`, 1 request, not retried |
| ![Couldn't load quotes. The Quotes API failed (500). Please try again. Retry](screenshots/day-15-httpclient-interceptors/05-server-500.png) **The API's own 500** (step 5): problem+json → `kind: 'server'`, 1 request, not retried | ![Six quote cards; toast: Quote was already deleted. The list has been refreshed.](screenshots/day-15-httpclient-interceptors/09-delete-404.png) **DELETE 404** (step 10): body-less 404 → `kind: 'not-found'` → info toast, not an error |

**Same screen and text as before** (reused):

| State in the Day 15 run | Earlier screenshot |
| --- | --- |
| Empty, real `200 []` (step 1) | [day-13/empty.png](screenshots/day-13/empty.png) |
| Unreachable after 3 attempts; API process really stopped (steps 4, 11) | [day-13/error-state-after-fix.png](screenshots/day-13/error-state-after-fix.png) |
| Real body-less 404 on the detail panel (step 7) | [day-13-list-detail/detail-not-found.png](screenshots/day-13-list-detail/detail-not-found.png) |
| Real POST 400 → message on the Author field (step 8) | [day-14-reactive-forms/07-server-400.png](screenshots/day-14-reactive-forms/07-server-400.png) |
| POST 503, not retried → "Can't reach the Quotes API…" in the form (step 9) | [day-14-reactive-forms/09-api-down.png](screenshots/day-14-reactive-forms/09-api-down.png) |

## 1. My brief to the agent

```text
Brief: Day 15 — HttpClient + functional interceptors on my real Week-1 Quotes API

Context
Angular 21 app at day-13-to-17-angular/quotes-client (standalone, zoneless, OnPush, signals).
HTTP goes through QuotesApi (features/quotes/data/quotes-api.ts); QuoteStore and QuoteDetail
parse HttpErrorResponse themselves today. API: day-1/piece2/QuotesApi, NOT to be modified.
No new npm packages. Don't change the UI's look; change only what this needs.

Step 1 — characterization test FIRST, green before you touch src/
- Before writing it, curl the running API and show me the real responses. Don't trust the C#
  or my memory; record what actually comes over the wire.
- Pin, against the LIVE API (plain fetch, separate from `ng test`, `npm run test:contract`):
  GET /api/quotes?page=N&size=N → status, content-type, bare array vs envelope, EXACT keys
  {id, author, text, createdAt}, newest-first order, paging math, what past-the-end returns;
  a real 4xx as ValidationProblemDetails (exact type/title/status/errors, key casing for
  GET params vs POST fields); GET /api/quotes/{unknown} 404 (does it have a ProblemDetails
  body? find out); DELETE unknown → 404.
- It must create its own data and clean up after itself. I'll run it on a throwaway DB.
- Commit it on its own, so the history shows it green before the client change.

Step 2 — functional interceptors (HttpInterceptorFn + withInterceptors, no classes)
- Auth: `Authorization: Bearer <token>` from an injectable token source (null → no header).
  Only for our own /api/ URLs — never leak the token to another origin.
- Retry: GET/HEAD only (a POST /api/quotes retried could create the quote twice).
  Only transient failures: no answer (status 0, 502/503/504, the dev proxy's text/plain 500),
  408, 429. NEVER a 4xx, never the API's own problem+json 500 (that's a bug, not a blip).
  Exponential backoff, capped, max 2 retries; configurable via an InjectionToken so tests
  don't wait for real time. Must stop when the caller unsubscribes (detail panel switchMap).
- Error mapping: every HttpErrorResponse → a typed ApiError with a `kind` the UI can switch
  on (validation / not-found / unauthorized / forbidden / client / server / unreachable),
  the status, a FRIENDLY message, field errors from ValidationProblemDetails (camelCased so
  "Author" matches the `author` we send), and the parsed ProblemDetails (keep traceId).
  It must cope with the body-less 404.
- Order matters — tell me the order you chose and why (retry must see the raw error;
  each retry should get a fresh auth header; mapping only the final failure).
- Move QuoteStore / QuoteDetail onto ApiError; delete the ad-hoc parsing. Behaviour the user
  sees must not regress (POST 400 → field errors; delete 404 → "already deleted").

Verification before you report done
- ng build: no warnings. ng test: unit tests for each interceptor with HttpTestingController
  and fake timers (exact backoff delays, attempt counts, no retry on 4xx/POST/problem 500).
- Real browser against the real API on a throwaway DB, network log with timestamps and the
  Authorization header for every /api request. Exercise: loading, empty, data, transient
  failure that recovers, unreachable for good, real API stopped, the API's 500, a REAL 4xx
  from the API surfacing as a friendly message (list 400, detail 404, POST 400), POST not
  retried, delete 404.
- List what breaks if the contract changes.
Report: files changed and why, what you ran with results, what you couldn't verify.
```

## 2. The agent's output

| File | Change |
| --- | --- |
| `contract/quotes-api.contract.spec.ts`, `contract/vitest.config.ts`, `package.json` (`test:contract`) | **New, commit 1.** The characterization test against the live API |
| `src/app/core/http/api-error.ts` | **New.** `ApiError`, `ProblemDetails`, `toApiError()`, `isUnreachable()` (moved here from the store) |
| `src/app/core/http/interceptors.ts` | **New.** `authInterceptor`, `retryInterceptor` (+ `RETRY_POLICY`, `backoffDelay`), `apiErrorInterceptor`, `API_INTERCEPTORS` (the order) |
| `src/app/core/http/interceptors.spec.ts` | **New.** 15 unit tests, run through the same `API_INTERCEPTORS` list the app registers |
| `src/app/app.config.ts` | `provideHttpClient(withInterceptors(API_INTERCEPTORS))` |
| `features/quotes/data/quote-store.ts` | `describeError` is now one line (`ApiError.message`); `splitAddError` reads `ApiError.fieldErrors`; delete's 404 check is `kind === 'not-found'`. About 30 lines of body/status sniffing removed (+12 −42) |
| `features/quotes/components/quote-detail/quote-detail.component.ts` | 404 check is `kind === 'not-found'` |

### 2a. The characterization test (green before any client change)

Commit `182cd66` contains **only** this test. It ran 12/12 green against the live
API before `src/` was touched.

```ts
/**
 * Characterization test: pins what the Week-1 Quotes API (day-1/piece2/QuotesApi) ACTUALLY
 * returns today, so the Angular client's assumptions fail loudly here when the API changes,
 * not silently in the UI.
 *
 * Runs against a live API (plain fetch, no Angular):
 *   QUOTES_API_URL=http://localhost:5139 npm run test:contract
 *
 * It POSTs two quotes of its own (and soft-deletes them afterwards), so point it at a
 * throwaway database, not the real quotes.db.
 */
import { afterAll, beforeAll, describe, expect, it } from 'vitest';

const BASE = process.env['QUOTES_API_URL'] ?? 'http://localhost:5139';
const QUOTE_KEYS = ['author', 'createdAt', 'id', 'text'];
/** ISO 8601 with no offset: how the API serializes CreatedAt on reads (SQLite drops DateTimeKind). */
const NO_OFFSET = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?$/;
const PROBLEM_JSON = 'application/problem+json';

type Json = Record<string, unknown>;

async function call(method: string, path: string, body?: unknown) {
  const response = await fetch(`${BASE}${path}`, {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  return {
    status: response.status,
    contentType: response.headers.get('content-type') ?? '',
    location: response.headers.get('location'),
    text,
    json: text ? (JSON.parse(text) as unknown) : undefined,
  };
}

/** The exact ValidationProblemDetails shape Results.ValidationProblem() writes: no detail, no traceId. */
function expectValidationProblem(
  res: Awaited<ReturnType<typeof call>>,
  field: string,
  message: string,
): void {
  expect(res.status).toBe(400);
  expect(res.contentType).toContain(PROBLEM_JSON);
  expect(res.json).toEqual({
    type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
    title: 'One or more validation errors occurred.',
    status: 400,
    errors: { [field]: [message] },
  });
}

function expectQuoteShape(value: unknown): void {
  const quote = value as Json;
  expect(Object.keys(quote).sort()).toEqual(QUOTE_KEYS);
  expect(quote['id']).toBeTypeOf('number');
  expect(quote['author']).toBeTypeOf('string');
  expect(quote['text']).toBeTypeOf('string');
  expect(quote['createdAt']).toBeTypeOf('string');
}

const seeded: Json[] = [];

beforeAll(async () => {
  // Two quotes, oldest first, so the newest-first order can be checked.
  for (const quote of [
    { author: 'Rabindranath Tagore', text: 'You can’t cross the sea merely by standing and staring at the water.' },
    { author: 'Swami Vivekananda', text: 'Arise, awake, and stop not till the goal is reached.' },
  ]) {
    const res = await call('POST', '/api/quotes', quote);
    if (res.status !== 201) throw new Error(`Seeding failed (${res.status}): is the API running at ${BASE}?`);
    seeded.push(res.json as Json);
  }
});

afterAll(async () => {
  for (const quote of seeded) await call('DELETE', `/api/quotes/${quote['id']}`);
});

describe('GET /api/quotes?page=N&size=N', () => {
  it('returns a bare JSON array of {id, author, text, createdAt}, newest first, no total count', async () => {
    const res = await call('GET', '/api/quotes?page=1&size=2');

    expect(res.status).toBe(200);
    expect(res.contentType).toContain('application/json');
    expect(Array.isArray(res.json)).toBe(true); // not { items, total }: the client can't know the page count
    const list = res.json as Json[];
    expect(list).toHaveLength(2);
    list.forEach(expectQuoteShape);
    expect(list.map((q) => q['id'])).toEqual([seeded[1]['id'], seeded[0]['id']]);
  });

  it('pages by (page - 1) * size', async () => {
    const res = await call('GET', '/api/quotes?page=2&size=1');
    expect((res.json as Json[])[0]['id']).toBe(seeded[0]['id']);
  });

  it('serializes createdAt WITHOUT an offset on reads (the client must treat it as UTC)', async () => {
    const res = await call('GET', '/api/quotes?page=1&size=1');
    expect((res.json as Json[])[0]['createdAt']).toMatch(NO_OFFSET);
  });

  it('answers 200 [] past the last page (not 404): that is the "empty" state', async () => {
    const res = await call('GET', '/api/quotes?page=1000000&size=100');
    expect(res.status).toBe(200);
    expect(res.json).toEqual([]);
  });

  it('rejects size > 100 with a ValidationProblemDetails keyed "size"', async () => {
    expectValidationProblem(await call('GET', '/api/quotes?page=1&size=101'), 'size', 'Size must be between 1 and 100.');
  });

  it('rejects page < 1 with a ValidationProblemDetails keyed "page"', async () => {
    expectValidationProblem(await call('GET', '/api/quotes?page=0&size=10'), 'page', 'Page must be greater than 0.');
  });
});

describe('GET /api/quotes/{id}', () => {
  it('returns one quote with the same four fields', async () => {
    const res = await call('GET', `/api/quotes/${seeded[0]['id']}`);
    expect(res.status).toBe(200);
    expectQuoteShape(res.json);
    expect(res.json).toMatchObject({ id: seeded[0]['id'], author: 'Rabindranath Tagore' });
  });

  it('answers an unknown id with 404 and an EMPTY body: no ProblemDetails', async () => {
    const res = await call('GET', '/api/quotes/2147483647');
    expect(res.status).toBe(404);
    expect(res.text).toBe('');
    expect(res.contentType).not.toContain(PROBLEM_JSON);
  });

  it('rejects id <= 0 with a ValidationProblemDetails keyed "id"', async () => {
    expectValidationProblem(await call('GET', '/api/quotes/0'), 'id', 'Quote ID must be greater than 0.');
  });
});

describe('POST /api/quotes', () => {
  it('201: Location header and the created quote; createdAt here DOES end in Z', () => {
    const created = seeded[1];
    expectQuoteShape(created);
    expect(created['createdAt']).toMatch(/Z$/); // the same field, serialized differently from GET
  });

  it('400: ValidationProblemDetails keyed by the C# property name (PascalCase "Author")', async () => {
    expectValidationProblem(
      await call('POST', '/api/quotes', { author: '', text: 'x' }),
      'Author',
      'Author is required.',
    );
  });
});

describe('DELETE /api/quotes/{id}', () => {
  it('answers an unknown id with 404 and an empty body', async () => {
    const res = await call('DELETE', '/api/quotes/2147483647');
    expect(res.status).toBe(404);
    expect(res.text).toBe('');
  });
});
```

### 2b. The functional interceptors

```ts
import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { InjectionToken, inject } from '@angular/core';
import { catchError, retry, throwError, timer } from 'rxjs';
import { toApiError, isUnreachable } from './api-error';

/*
 * Order (API_INTERCEPTORS, at the bottom): a request runs them first to last; a response or
 * error comes back last to first. So:
 * - auth is innermost: every retry attempt goes through it again and gets the current token;
 * - retry sees the raw HttpErrorResponse (status, headers) to decide whether to try again;
 * - apiError is outermost: it maps only the FINAL failure, after retries are used up.
 */

// ---------- auth header ----------

/**
 * Where the access token comes from. Returns null when signed out (no header is sent).
 * Default: sessionStorage['quotehub.accessToken']. The Week-1 API has no auth and ignores the
 * header; an Entra sign-in (MSAL) would provide this instead.
 */
export const ACCESS_TOKEN = new InjectionToken<() => string | null>('ACCESS_TOKEN', {
  providedIn: 'root',
  factory: () => () => {
    try {
      return sessionStorage.getItem('quotehub.accessToken');
    } catch {
      return null;
    }
  },
});

/** Our own API only: a bearer token must never go to another origin. */
const API_PREFIX = '/api/';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const token = inject(ACCESS_TOKEN)();
  if (!token || !req.url.startsWith(API_PREFIX) || req.headers.has('Authorization')) return next(req);
  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};

// ---------- retry with backoff ----------

export interface RetryPolicy {
  /** Retries after the first attempt (2 → at most 3 requests). */
  maxRetries: number;
  /** Backoff before retry n: min(maxDelayMs, baseDelayMs * 2^(n-1)), then jittered (backoffDelay). */
  baseDelayMs: number;
  maxDelayMs: number;
  /** A number in [0, 1). Math.random in the app; fixed in tests. */
  random: () => number;
}

export const RETRY_POLICY = new InjectionToken<RetryPolicy>('RETRY_POLICY', {
  providedIn: 'root',
  factory: () => ({ maxRetries: 2, baseDelayMs: 500, maxDelayMs: 4000, random: Math.random }),
});

/**
 * "Equal jitter": half the exponential delay, plus a random part of the other half
 * (retry 1: 250–500 ms, retry 2: 500–1000 ms). Without it, every request that failed together
 * (the page's two GETs, every open tab after an API restart) retries at the same instant.
 */
export function backoffDelay(policy: RetryPolicy, retryCount: number): number {
  const exponential = Math.min(policy.maxDelayMs, policy.baseDelayMs * 2 ** (retryCount - 1));
  return exponential / 2 + (exponential / 2) * policy.random();
}

/** Safe to send twice: reads only. POST /api/quotes is not retried (it could create the quote twice). */
const RETRYABLE_METHODS = new Set(['GET', 'HEAD']);

export const retryInterceptor: HttpInterceptorFn = (req, next) => {
  if (!RETRYABLE_METHODS.has(req.method)) return next(req);
  const policy = inject(RETRY_POLICY);
  return next(req).pipe(
    retry({
      count: policy.maxRetries,
      delay: (error: unknown, retryCount: number) =>
        isTransient(error)
          ? timer(backoffDelay(policy, retryCount))
          : throwError(() => error),
    }),
  );
};

/**
 * Worth another try: the API didn't answer, or said "not now" (408, 429).
 * A 4xx is the same answer next time, and the API's own 500 (problem+json) is a bug, not a blip.
 */
function isTransient(error: unknown): boolean {
  if (!(error instanceof HttpErrorResponse)) return false;
  return isUnreachable(error) || error.status === 408 || error.status === 429;
}

// ---------- ProblemDetails → ApiError ----------

/** Every HTTP failure leaves HttpClient as an ApiError (see api-error.ts). */
export const apiErrorInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(
    catchError((error: unknown) =>
      throwError(() => (error instanceof HttpErrorResponse ? toApiError(error) : error)),
    ),
  );

/** For withInterceptors() in app.config.ts. The order is part of the design: see the top of this file. */
export const API_INTERCEPTORS: HttpInterceptorFn[] = [apiErrorInterceptor, retryInterceptor, authInterceptor];
```

### 2c. The typed error: `ApiError`

```ts
import { HttpErrorResponse } from '@angular/common/http';

/**
 * RFC 9457 ProblemDetails as the Week-1 API writes it (pinned by contract/quotes-api.contract.spec.ts):
 * - 400: ValidationProblemDetails { type, title, status, errors } from Results.ValidationProblem()
 * - 500: ProblemDetails { type, title, status, detail, instance, traceId } from ExceptionMiddleware
 * - 404: NO body at all (Results.NotFound()), so a typed error can't depend on one.
 */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export type ApiErrorKind =
  | 'validation' // 400 with field errors
  | 'unauthorized' // 401
  | 'forbidden' // 403
  | 'not-found' // 404
  | 'client' // any other 4xx
  | 'server' // the API answered with a 5xx
  | 'unreachable'; // the API never answered (offline, stopped, gateway / dev-proxy error)

/**
 * The one error type the app sees from HTTP. apiErrorInterceptor turns every HttpErrorResponse
 * into this, so components switch on `kind` and show `message` without parsing response bodies.
 * `message` is always a sentence a user can act on.
 */
export class ApiError extends Error {
  override readonly name = 'ApiError';

  constructor(
    readonly kind: ApiErrorKind,
    /** HTTP status; 0 when there was no response. */
    readonly status: number,
    message: string,
    /** Server validation messages, keys camelCased to match the JSON we send ("Author" → "author"). */
    readonly fieldErrors: Readonly<Record<string, readonly string[]>> = {},
    /** The parsed body, when the API sent ProblemDetails. */
    readonly problem: ProblemDetails | null = null,
  ) {
    super(message);
  }

  /** ExceptionMiddleware's traceId, to quote in a bug report. */
  get traceId(): string | null {
    return this.problem?.traceId ?? null;
  }
}

const UNREACHABLE_MESSAGE = "Can't reach the Quotes API. Check that it's running, then try again.";

export function toApiError(error: HttpErrorResponse): ApiError {
  const status = error.status;
  if (isUnreachable(error)) return new ApiError('unreachable', status, UNREACHABLE_MESSAGE);

  const problem = asProblemDetails(error.error);
  const fieldErrors = camelCaseKeys(problem?.errors ?? {});
  const fieldMessages = Object.values(fieldErrors).flat();

  if (status === 400 && fieldMessages.length > 0) {
    return new ApiError('validation', status, fieldMessages.join(' '), fieldErrors, problem);
  }
  if (status === 401) {
    return new ApiError('unauthorized', status, 'Your session has expired. Sign in again.', {}, problem);
  }
  if (status === 403) {
    return new ApiError('forbidden', status, "You don't have permission to do that.", {}, problem);
  }
  if (status === 404) {
    return new ApiError('not-found', status, "We couldn't find that. It may have been deleted.", {}, problem);
  }
  if (status >= 400 && status < 500) {
    const message = problem?.detail ?? problem?.title ?? `The request was rejected (${status}).`;
    return new ApiError('client', status, message, fieldErrors, problem);
  }
  return new ApiError('server', status, `The Quotes API failed (${status}). Please try again.`, {}, problem);
}

/**
 * The API never answered. Direct calls report status 0; gateways report 502/503/504; the Angular
 * dev proxy reports a bare text/plain 500. The API's own 5xx always carries an
 * application/problem+json body (ExceptionMiddleware), so those are a real server error instead.
 */
export function isUnreachable(error: HttpErrorResponse): boolean {
  if (error.status === 0 || error.status === 502 || error.status === 503 || error.status === 504) return true;
  const contentType = error.headers.get('Content-Type') ?? '';
  return error.status === 500 && !contentType.includes('application/problem+json');
}

function asProblemDetails(body: unknown): ProblemDetails | null {
  if (typeof body !== 'object' || body === null) return null;
  const candidate = body as Record<string, unknown>;
  const looksLikeProblem = 'title' in candidate || 'status' in candidate || 'errors' in candidate;
  if (!looksLikeProblem) return null;
  const errors = candidate['errors'];
  return {
    ...(candidate as ProblemDetails),
    errors: isStringArrayRecord(errors) ? errors : undefined,
  };
}

function isStringArrayRecord(value: unknown): value is Record<string, string[]> {
  return (
    typeof value === 'object' &&
    value !== null &&
    Object.values(value).every((v) => Array.isArray(v) && v.every((m) => typeof m === 'string'))
  );
}

function camelCaseKeys(errors: Record<string, string[]>): Record<string, string[]> {
  const result: Record<string, string[]> = {};
  for (const [key, messages] of Object.entries(errors)) {
    const camel = key.charAt(0).toLowerCase() + key.slice(1);
    result[camel] = [...(result[camel] ?? []), ...messages];
  }
  return result;
}
```

How the app uses it (`quote-store.ts`, after):

```ts
export function describeError(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Please try again.';
}
// delete: a 404 means someone else already deleted it
if (!(error instanceof ApiError && error.kind === 'not-found')) { /* failed */ }
// POST 400: error.fieldErrors.author / .text go onto the form fields (Day 14)
```

## 3. Verification log

### Setup

- **API:** `dotnet run` with `ConnectionStrings__DefaultConnection` pointing at a
  **throwaway SQLite file**, so my real `quotes.db` was never written. For the browser run
  it was seeded with seven real quotes by Indian authors (Ambedkar, Kalpana Chawla, Gandhi,
  Sarojini Naidu, Tagore, Vivekananda, Kalam).
- **App:** `ng serve`, `/api` proxied to the API.
- **Browser:** headless Chrome over the DevTools Protocol (throwaway Node script, not
  committed). The `Fetch` domain logs every `/api` request (time, method, URL, attempt
  number, `Authorization`). It injects faults per step: hold, refuse the connection,
  answer with a canned body, or rewrite the URL/body so the **real** API returns a real 4xx.
- **Build and rule checks:** `ng build`: no errors, no warnings. `grep` over `src/` for `any`,
  `NgModule`, `*ngIf`, `*ngFor`, `@Input(`, `@Output(`, `zone.js`: nothing. `constructor(`:
  one hit, `ApiError`'s (a class extending `Error`, not DI). Injection is `inject()` everywhere.

### Contract test (`npm run test:contract`, live API)

```text
 ✓ GET /api/quotes?page=N&size=N > returns a bare JSON array of {id, author, text, createdAt}, newest first, no total count
 ✓ GET /api/quotes?page=N&size=N > pages by (page - 1) * size
 ✓ GET /api/quotes?page=N&size=N > serializes createdAt WITHOUT an offset on reads (the client must treat it as UTC)
 ✓ GET /api/quotes?page=N&size=N > answers 200 [] past the last page (not 404): that is the "empty" state
 ✓ GET /api/quotes?page=N&size=N > rejects size > 100 with a ValidationProblemDetails keyed "size"
 ✓ GET /api/quotes?page=N&size=N > rejects page < 1 with a ValidationProblemDetails keyed "page"
 ✓ GET /api/quotes/{id} > returns one quote with the same four fields
 ✓ GET /api/quotes/{id} > answers an unknown id with 404 and an EMPTY body: no ProblemDetails
 ✓ GET /api/quotes/{id} > rejects id <= 0 with a ValidationProblemDetails keyed "id"
 ✓ POST /api/quotes > 201: Location header and the created quote; createdAt here DOES end in Z
 ✓ POST /api/quotes > 400: ValidationProblemDetails keyed by the C# property name (PascalCase "Author")
 ✓ DELETE /api/quotes/{id} > answers an unknown id with 404 and an empty body
      Tests  12 passed (12)
```

### Unit tests (`ng test`)

```text
 ✓  auth header > adds Authorization: Bearer <token> to /api/ requests
 ✓  auth header > sends no Authorization header when signed out
 ✓  auth header > never sends the token to another origin
 ✓  retry with backoff (GET only) > retries a GET the API never answered, after 250 ms then 500 ms (jitter at 0), and succeeds
 ✓  retry with backoff (GET only) > gives up after 3 attempts with an "unreachable" ApiError
 ✓  retry with backoff (GET only) > treats the dev proxy’s text/plain 500 (API stopped) as unreachable and retries it
 ✓  retry with backoff (GET only) > jitters the backoff, so two GETs that failed together retry at different times
 ✓  retry with backoff (GET only) > does NOT retry a 4xx: the same request gets the same answer
 ✓  retry with backoff (GET only) > does NOT retry the API’s own 500 (problem+json): that is a bug, not a blip
 ✓  retry with backoff (GET only) > does NOT retry a POST, even on 503: it could create the quote twice
 ✓  retry with backoff (GET only) > stops retrying when the caller unsubscribes (switchMap in the detail panel)
 ✓  ProblemDetails → typed ApiError > maps a GET 400 ValidationProblemDetails to kind "validation" with the API’s message
 ✓  ProblemDetails → typed ApiError > camelCases the POST 400 keys ("Author" → "author") so they match the JSON we sent
 ✓  ProblemDetails → typed ApiError > maps the API’s body-less 404 to kind "not-found" with a friendly message
 ✓  ProblemDetails → typed ApiError > maps the API’s 500 ProblemDetails to kind "server" and keeps the traceId
 ✓  App > should create the app
      Tests  16 passed (16)
```

### Browser run against the real API (after the fix)

Each line under a step is one request as the browser sent it: time since the step started,
attempt number (`#2` = first retry), the `Authorization` header it carried, and what the
script did with it (`pass` = the real API answered).

```text
## 1. Empty (real API, no quotes)
  page shows: No quotes yet Add the first quote that keeps you going. Add Quote
    +  143 ms  GET /api/quotes?page=1&size=6  #1  Authorization: Bearer dev-token-day15  [pass]
    +  147 ms  GET /api/quotes?page=7&size=1  #1  Authorization: Bearer dev-token-day15  [pass]

## 2. Loading (list GETs held 1.5 s), then data
  while held: skeleton shown, aria-busy=true
  then: 6 cards; first: Dream, dream, dream. Dreams transform into thoughts and thoughts result in action.
    +  120 ms  GET /api/quotes?page=1&size=6  #1  Authorization: Bearer dev-token-day15  [hold]
    +  121 ms  GET /api/quotes?page=7&size=1  #1  Authorization: Bearer dev-token-day15  [hold]

## 3. Transient: first 2 attempts of each list GET refused, 3rd passes
  error panel shown: false | cards: 6
    +  130 ms  GET /api/quotes?page=1&size=6  #1  Authorization: Bearer dev-token-day15  [fail]
    +  131 ms  GET /api/quotes?page=7&size=1  #1  Authorization: Bearer dev-token-day15  [fail]
    +  449 ms  GET /api/quotes?page=1&size=6  #2  Authorization: Bearer dev-token-day15  [fail]
    +  463 ms  GET /api/quotes?page=7&size=1  #2  Authorization: Bearer dev-token-day15  [fail]
    + 1412 ms  GET /api/quotes?page=7&size=1  #3  Authorization: Bearer dev-token-day15  [pass]
    + 1450 ms  GET /api/quotes?page=1&size=6  #3  Authorization: Bearer dev-token-day15  [pass]

## 4. API unreachable for good: every list GET refused
  page shows: Couldn't load quotes Can't reach the Quotes API. Check that it's running, then try again. Retry
    +  104 ms  GET /api/quotes?page=1&size=6  #1  Authorization: Bearer dev-token-day15  [fail]
    +  106 ms  GET /api/quotes?page=7&size=1  #1  Authorization: Bearer dev-token-day15  [fail]
    +  538 ms  GET /api/quotes?page=7&size=1  #2  Authorization: Bearer dev-token-day15  [fail]
    +  559 ms  GET /api/quotes?page=1&size=6  #2  Authorization: Bearer dev-token-day15  [fail]
    + 1072 ms  GET /api/quotes?page=1&size=6  #3  Authorization: Bearer dev-token-day15  [fail]
  Retry with the API back: cards = 6

## 5. The API's own 500 (application/problem+json from ExceptionMiddleware)
  page shows: Couldn't load quotes The Quotes API failed (500). Please try again. Retry
    +  110 ms  GET /api/quotes?page=1&size=6  #1  Authorization: Bearer dev-token-day15  [fulfill]
    +  122 ms  GET /api/quotes?page=7&size=1  #1  Authorization: Bearer dev-token-day15  [fulfill]

## 6. Real 4xx on the list: request rewritten to size=101, the REAL API answers
  page shows: Couldn't load quotes Size must be between 1 and 100. Retry
    +  113 ms  GET /api/quotes?page=1&size=6  #1  Authorization: Bearer dev-token-day15  [continue]
    +  114 ms  GET /api/quotes?page=7&size=1  #1  Authorization: Bearer dev-token-day15  [continue]

## 7. Real 404 on the detail panel (?quote=2147483647)
  panel shows: Quote not found Quote 2147483647 doesn't exist or has been deleted. Back to quotes
    +  110 ms  GET /api/quotes/2147483647  #1  Authorization: Bearer dev-token-day15  [pass]

## 8. Real 400 on POST: author rewritten to 201 chars in flight
  author error: The field Author must be a string with a minimum length of 1 and a maximum length of 200. | aria-invalid: true
    + 1594 ms  POST /api/quotes  #1  Authorization: Bearer dev-token-day15  [continue]

## 9. POST gets 503: NOT retried
  form alert: Couldn't save the quote. Can't reach the Quotes API. Check that it's running, then try again.
    +    8 ms  POST /api/quotes  #1  Authorization: Bearer dev-token-day15  [fulfill]

## 10. DELETE 404: quote deleted behind the UI's back, then Delete clicked
  toast: Quote was already deleted The list has been refreshed.
    + 1532 ms  DELETE /api/quotes/17  #1  Authorization: Bearer dev-token-day15  [pass]

## 11. API process really stopped (dev proxy answers)
  page shows: Couldn't load quotes Can't reach the Quotes API. Check that it's running, then try again. Retry
    +812 ms  500 text/plain  /api/quotes?page=1&size=6
    +812 ms  500 text/plain  /api/quotes?page=7&size=1
    +1325 ms  500 text/plain  /api/quotes?page=1&size=6
    +1326 ms  500 text/plain  /api/quotes?page=7&size=1
    +2343 ms  500 text/plain  /api/quotes?page=1&size=6
    +2343 ms  500 text/plain  /api/quotes?page=7&size=1
```

(Step 11 was run before the jitter fix, which is why its retries still land in pairs. It is
here because it is the only step with the API process **really** stopped rather than
simulated. It proves the dev proxy's `500 text/plain` is classified as unreachable and retried.)

### States and edges covered

| State / edge | What happened | Step |
| --- | --- | --- |
| **Empty** | Real `200 []` → "No quotes yet", 1 request each, no retry | 1 |
| **Loading** | Skeleton with `aria-busy="true"` while held, then 6 cards | 2 |
| **Transient error that recovers** | Attempts 1 and 2 refused, attempt 3 succeeds; **the user never sees an error** | 3 |
| **Error: API unreachable** | 3 attempts, then "Can't reach the Quotes API…"; **Retry** button loads the list once the API is back | 4, 11 |
| **Error: the API's own 500** (problem+json) | **1** request (not retried), "The Quotes API failed (500). Please try again." | 5 |
| **4xx as a friendly message: list** | The **real** API's `400` ValidationProblemDetails (`errors.size`) → `kind: 'validation'` → "Size must be between 1 and 100.", **1** request | 6 |
| **4xx as a friendly message: detail** | The **real** body-less `404` → `kind: 'not-found'` → "Quote not found / doesn't exist or has been deleted", **1** request | 7 |
| **4xx as a friendly message: form** | The **real** `400` keyed `Author` → `fieldErrors.author` → message under the Author field, `aria-invalid="true"` (Day 14 behaviour kept) | 8 |
| POST not retried | `503` on POST → **1** POST, "Couldn't save the quote. Can't reach the Quotes API…" | 9 |
| DELETE 404 | Quote deleted behind the UI's back → "Quote was already deleted" (not an error) | 10 |
| Auth header | `Authorization: Bearer dev-token-day15` on **every** `/api` request, **retries included** (auth is innermost) | all |
| Retry cancelled on unsubscribe | Step 4: the `page=7` probe's 3rd attempt is never sent, because `forkJoin` unsubscribed it when the `page=1` GET gave up | 4 + unit test |

### The bug I caught: retries fire in lockstep

The first version computed the backoff as a pure `baseDelayMs * 2^(n-1)`: exactly 500 ms,
then 1000 ms, for every request. The unit tests passed (they asserted exactly those numbers),
and the code looked right in the diff. **The browser log** showed the problem. The page
always sends two GETs together (`getPage` + the `hasQuoteAt` probe), and they retried at the
**same millisecond**:

```text
## 3. Transient: first 2 attempts of each list GET refused, 3rd passes      (before the fix)
    +  871 ms  GET /api/quotes?page=1&size=6  #1  [fail]
    +  874 ms  GET /api/quotes?page=7&size=1  #1  [fail]
    + 1388 ms  GET /api/quotes?page=1&size=6  #2  [fail]
    + 1389 ms  GET /api/quotes?page=7&size=1  #2  [fail]
    + 2407 ms  GET /api/quotes?page=1&size=6  #3  [pass]
    + 2407 ms  GET /api/quotes?page=7&size=1  #3  [pass]
```

Two requests from one tab is harmless. The same thing across every open tab after an API
restart or a deploy is not. Every client that failed during the outage comes back at
exactly +500 ms, then exactly +1500 ms, so each retry wave is a synchronized spike at
the moment the API is least able to take it. Backoff without jitter only moves the thundering
herd later; it doesn't spread it out.

**Fix (asked of the agent):** "equal jitter". The delay is half the exponential value plus a
random part of the other half: retry 1 → 250–500 ms, retry 2 → 500–1000 ms (`backoffDelay`).
The random source is part of `RETRY_POLICY` (`Math.random` in the app, fixed in tests), so
the unit tests still assert exact delays. A new test fails on the old code:
*"jitters the backoff, so two GETs that failed together retry at different times"*.

Proof that the tests catch it: I put the old formula back temporarily. **4 tests failed**,
including the new jitter test (`Expected one matching request … found none`). With the fix
restored, 16/16 pass. After the fix the browser log is staggered: +449 / +463 ms, then
+1412 / +1450 ms (step 3 above).

Two things in the brief that also corrected wrong assumptions, before the build:

- **"A 4xx comes back as ProblemDetails" is only true for 400.** The real `404` has an empty
  body (contract test: *answers an unknown id with 404 and an EMPTY body*). A mapper that read
  `problem.title` for the friendly message would show nothing. `toApiError` maps by status
  first, and `problem` is `null` for the 404 (unit test: *body-less 404*).
- **Error keys are not consistently cased:** `page`/`size`/`id` on GET, but `Author`/`Text` on
  POST. `ApiError.fieldErrors` camelCases them once, so the form matches `author` and not
  whatever the C# property happens to be called.

### What breaks if the contract changes

The characterization test is the alarm: each row names the test that goes red.

| API change | Test that fails | What the client does | What to change |
| --- | --- | --- | --- |
| List wrapped in an envelope (`{items, total}`) | *returns a bare JSON array…* | `list.map` throws → caught as a non-`ApiError` → "Something went wrong" on every load. The list is dead | `QuotesApi.getPage`; `hasQuoteAt` can then use `total` instead of the extra probe GET |
| Field renamed (`text` → `content`) | *returns a bare JSON array…* (exact keys) | Cards render empty quotes, with no error at all: the worst case, silent | `QuoteResponse`, `Quote`, the form (Day 14) |
| Field added (`tags`) | exact-keys tests | Nothing breaks (ignored). The test goes red on purpose, so the addition is a decision, not an accident | Update the test, optionally the model |
| Past-the-end returns 404 instead of `[]` | *answers 200 [] past the last page* | The **empty** state becomes "We couldn't find that…" error; `hasQuoteAt` treats "no next page" as a failure, so **every** page load errors | `hasQuoteAt` / `loadPage` treat `not-found` as empty |
| Validation status 400 → 422 | `expectValidationProblem` (status) | `toApiError` keys `validation` on `status === 400`, so a 422 becomes `kind: 'client'` with the generic title "One or more validation errors occurred." **Field errors no longer reach the form fields** | One line in `toApiError`: treat any 4xx with `errors` as validation |
| 404 starts sending ProblemDetails (`AddProblemDetails()`) | *404 and an EMPTY body* | Still works: kind comes from the status; `problem` is just filled in | Update the test |
| Error keys camelCased (`author`) | *PascalCase "Author"* | Still works: `fieldErrors` keys are camelCased anyway | Update the test |
| Size limit changed (100 → 50) | *rejects size > 100* | `PAGE_SIZE` is 6, so nothing visible | — |
| `createdAt` gets a `Z` on GET too | *serializes createdAt WITHOUT an offset* | Still works: `asUtc()` only appends `Z` when there's no offset | Update the test |
| API adds real auth (Entra, like Day 3) | none (no auth contract to pin yet) | Without a token source → 401 → `kind: 'unauthorized'` → "Your session has expired. Sign in again." on every request; GETs are **not** retried (correct) | Provide `ACCESS_TOKEN` from MSAL; add a 401 case to the contract test |
| API moves to another origin (`https://…/api/…`) | — | `authInterceptor` matches only `/api/` paths, so **the token is silently not sent** → 401s | Match the configured API base URL instead of the `/api/` prefix |

### Not verified

- **The auth header against a server that checks it.** The Week-1 API has no auth. The run
  proves the header **leaves the browser** on every `/api` request (retries included), and the
  unit tests prove it is never sent to another origin. Nothing checks the token server-side.
  The Day 3 Entra API would.
- **`Retry-After`** on 429/503 is not honoured (the backoff is used instead). The Week-1 API
  never sends it.
- **A request timeout:** none is set. An API that accepts the connection and then hangs (e.g.
  a paused serverless Azure SQL waking up) keeps the skeleton up until the browser gives up.
  No retry fires, because nothing errored.
- **"JSON serialization + Patch"** (listed under "What this builds"): the Week-1 API has **no
  PATCH endpoint**, so there was nothing real to send a patch to. The serialization quirk that
  does exist is pinned instead: `createdAt` comes back **without** `Z` on GET and **with**
  `Z` on POST, and the client normalizes it in `asUtc()`.
