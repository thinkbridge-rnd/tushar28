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
