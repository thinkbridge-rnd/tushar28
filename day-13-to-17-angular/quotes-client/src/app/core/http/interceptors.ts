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
 * Default: sessionStorage['quotehub.accessToken']. Since Day 16 app.config.ts overrides this with
 * AuthService.token(), the JWT from POST /api/auth/login (Day-2 API).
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
