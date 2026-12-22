import { HttpClient, HttpHeaders, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiError } from './api-error';
import { ACCESS_TOKEN, API_INTERCEPTORS, RETRY_POLICY } from './interceptors';

// Bodies copied from the real API (see contract/quotes-api.contract.spec.ts).
const PAGE_400 = {
  type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
  title: 'One or more validation errors occurred.',
  status: 400,
  errors: { size: ['Size must be between 1 and 100.'] },
};
const AUTHOR_400 = { ...PAGE_400, errors: { Author: ['Author is required.'] } };
const SERVER_500 = {
  type: 'https://tools.ietf.org/html/rfc9110#section-15.6.1',
  title: 'An unexpected error occurred.',
  status: 500,
  detail: 'An unexpected error occurred while processing your request.',
  instance: '/api/quotes',
  traceId: '0HN8:00000001',
};
const PROBLEM_JSON = new HttpHeaders({ 'Content-Type': 'application/problem+json' });
const LIST_URL = '/api/quotes?page=1&size=6';

describe('HTTP interceptors (API_INTERCEPTORS, in app.config order)', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let token: string | null;
  /** RETRY_POLICY.random: 0 = the shortest jittered delay (half the exponential one). */
  let randoms: number[];

  beforeEach(() => {
    vi.useFakeTimers();
    token = 'test-token';
    randoms = [];
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors(API_INTERCEPTORS)),
        provideHttpClientTesting(),
        { provide: ACCESS_TOKEN, useValue: () => token },
        { provide: RETRY_POLICY, useValue: { maxRetries: 2, baseDelayMs: 500, maxDelayMs: 4000, random: () => randoms.shift() ?? 0 } },
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    backend.verify();
    vi.useRealTimers();
  });

  /** Subscribes and records the outcome, so the test can drive the fake backend and timers. */
  function get(url: string) {
    const result: { value?: unknown; error?: unknown } = {};
    http.get(url).subscribe({ next: (v) => (result.value = v), error: (e) => (result.error = e) });
    return result;
  }

  describe('auth header', () => {
    it('adds Authorization: Bearer <token> to /api/ requests', () => {
      get(LIST_URL);
      expect(backend.expectOne(LIST_URL).request.headers.get('Authorization')).toBe('Bearer test-token');
    });

    it('sends no Authorization header when signed out', () => {
      token = null;
      get(LIST_URL);
      expect(backend.expectOne(LIST_URL).request.headers.has('Authorization')).toBe(false);
    });

    it('never sends the token to another origin', () => {
      get('https://example.com/api/quotes');
      expect(backend.expectOne('https://example.com/api/quotes').request.headers.has('Authorization')).toBe(false);
    });
  });

  describe('retry with backoff (GET only)', () => {
    it('retries a GET the API never answered, after 250 ms then 500 ms (jitter at 0), and succeeds', () => {
      const result = get(LIST_URL);

      backend.expectOne(LIST_URL).error(new ProgressEvent('error'), { status: 0 });
      vi.advanceTimersByTime(249);
      backend.expectNone(LIST_URL); // not before the backoff
      vi.advanceTimersByTime(1);
      backend.expectOne(LIST_URL).flush(null, { status: 503, statusText: 'Service Unavailable' });
      vi.advanceTimersByTime(499);
      backend.expectNone(LIST_URL);
      vi.advanceTimersByTime(1);
      const third = backend.expectOne(LIST_URL);
      expect(third.request.headers.get('Authorization')).toBe('Bearer test-token'); // auth runs per attempt
      third.flush([]);

      expect(result.value).toEqual([]);
      expect(result.error).toBeUndefined();
    });

    it('gives up after 3 attempts with an "unreachable" ApiError', () => {
      const result = get(LIST_URL);
      backend.expectOne(LIST_URL).error(new ProgressEvent('error'), { status: 0 });
      vi.advanceTimersByTime(250);
      backend.expectOne(LIST_URL).error(new ProgressEvent('error'), { status: 0 });
      vi.advanceTimersByTime(500);
      backend.expectOne(LIST_URL).error(new ProgressEvent('error'), { status: 0 });
      vi.advanceTimersByTime(10_000);
      backend.expectNone(LIST_URL);

      expect(result.error).toBeInstanceOf(ApiError);
      expect((result.error as ApiError).kind).toBe('unreachable');
      expect((result.error as ApiError).message).toBe(
        "Can't reach the Quotes API. Check that it's running, then try again.",
      );
    });

    it('treats the dev proxy’s text/plain 500 (API stopped) as unreachable and retries it', () => {
      const result = get(LIST_URL);
      backend.expectOne(LIST_URL).flush('Error occurred while trying to proxy', { status: 500, statusText: 'Internal Server Error' });
      vi.advanceTimersByTime(250);
      backend.expectOne(LIST_URL).flush([]);
      expect(result.value).toEqual([]);
    });

    it('jitters the backoff, so two GETs that failed together retry at different times', () => {
      const probeUrl = '/api/quotes?page=7&size=1'; // QuoteStore.loadPage sends both at once
      randoms = [0, 0.8]; // first retry of each: 250 + 250 * random → 250 ms and 450 ms
      get(LIST_URL);
      get(probeUrl);
      backend.expectOne(LIST_URL).error(new ProgressEvent('error'), { status: 0 });
      backend.expectOne(probeUrl).error(new ProgressEvent('error'), { status: 0 });

      vi.advanceTimersByTime(250);
      backend.expectOne(LIST_URL).flush([]);
      backend.expectNone(probeUrl); // still waiting: not in lockstep
      vi.advanceTimersByTime(200);
      backend.expectOne(probeUrl).flush([]);
    });

    it('does NOT retry a 4xx: the same request gets the same answer', () => {
      get('/api/quotes?page=1&size=101');
      backend.expectOne('/api/quotes?page=1&size=101').flush(PAGE_400, { status: 400, statusText: 'Bad Request', headers: PROBLEM_JSON });
      vi.advanceTimersByTime(10_000);
      backend.expectNone('/api/quotes?page=1&size=101');
    });

    it('does NOT retry the API’s own 500 (problem+json): that is a bug, not a blip', () => {
      get(LIST_URL);
      backend.expectOne(LIST_URL).flush(SERVER_500, { status: 500, statusText: 'Internal Server Error', headers: PROBLEM_JSON });
      vi.advanceTimersByTime(10_000);
      backend.expectNone(LIST_URL);
    });

    it('does NOT retry a POST, even on 503: it could create the quote twice', () => {
      const result: { error?: unknown } = {};
      http.post('/api/quotes', { author: 'A', text: 'B' }).subscribe({ error: (e) => (result.error = e) });
      backend.expectOne('/api/quotes').flush(null, { status: 503, statusText: 'Service Unavailable' });
      vi.advanceTimersByTime(10_000);
      backend.expectNone('/api/quotes');
      expect((result.error as ApiError).kind).toBe('unreachable');
    });

    it('stops retrying when the caller unsubscribes (switchMap in the detail panel)', () => {
      const subscription = http.get(LIST_URL).subscribe({ error: () => undefined });
      backend.expectOne(LIST_URL).error(new ProgressEvent('error'), { status: 0 });
      subscription.unsubscribe();
      vi.advanceTimersByTime(10_000);
      backend.expectNone(LIST_URL);
    });
  });

  describe('ProblemDetails → typed ApiError', () => {
    it('maps a GET 400 ValidationProblemDetails to kind "validation" with the API’s message', () => {
      const result = get('/api/quotes?page=1&size=101');
      backend.expectOne('/api/quotes?page=1&size=101').flush(PAGE_400, { status: 400, statusText: 'Bad Request', headers: PROBLEM_JSON });

      const error = result.error as ApiError;
      expect(error).toBeInstanceOf(ApiError);
      expect(error.kind).toBe('validation');
      expect(error.status).toBe(400);
      expect(error.message).toBe('Size must be between 1 and 100.');
      expect(error.fieldErrors).toEqual({ size: ['Size must be between 1 and 100.'] });
      expect(error.problem?.title).toBe('One or more validation errors occurred.');
    });

    it('camelCases the POST 400 keys ("Author" → "author") so they match the JSON we sent', () => {
      const result: { error?: unknown } = {};
      http.post('/api/quotes', { author: '', text: 'x' }).subscribe({ error: (e) => (result.error = e) });
      backend.expectOne('/api/quotes').flush(AUTHOR_400, { status: 400, statusText: 'Bad Request', headers: PROBLEM_JSON });
      expect((result.error as ApiError).fieldErrors).toEqual({ author: ['Author is required.'] });
    });

    it('maps the API’s body-less 404 to kind "not-found" with a friendly message', () => {
      const result = get('/api/quotes/2147483647');
      backend.expectOne('/api/quotes/2147483647').flush(null, { status: 404, statusText: 'Not Found' });

      const error = result.error as ApiError;
      expect(error.kind).toBe('not-found');
      expect(error.message).toBe("We couldn't find that. It may have been deleted.");
      expect(error.problem).toBeNull();
    });

    it('maps the API’s 500 ProblemDetails to kind "server" and keeps the traceId', () => {
      const result = get(LIST_URL);
      backend.expectOne(LIST_URL).flush(SERVER_500, { status: 500, statusText: 'Internal Server Error', headers: PROBLEM_JSON });

      const error = result.error as ApiError;
      expect(error.kind).toBe('server');
      expect(error.message).toBe('The Quotes API failed (500). Please try again.');
      expect(error.traceId).toBe('0HN8:00000001');
    });
  });
});
