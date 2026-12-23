import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ACCESS_TOKEN, API_INTERCEPTORS, RETRY_POLICY } from '../../../core/http/interceptors';
import { Quote } from '../../../core/models/quote.model';
import { QuoteDetailStore } from './quote-detail-store';
import { QuoteStore } from './quote-store';

// QuoteResponse exactly as GET /api/quotes/{id} sends it: createdAt has no "Z".
const RESPONSE_12 = { id: 12, author: 'APJ Abdul Kalam', text: 'Dream, dream, dream.', createdAt: '2026-12-08T12:06:54.4627272' };
const QUOTE_12: Quote = { ...RESPONSE_12, createdAt: '2026-12-08T12:06:54.4627272Z' };
const QUOTE_13: Quote = { id: 13, author: 'Rabindranath Tagore', text: 'Let your life lightly dance.', createdAt: '2026-12-09T10:00:00Z' };
const QUOTE_14: Quote = { id: 14, author: 'Kabir', text: 'Wherever you are is the entry point.', createdAt: '2026-12-10T10:00:00Z' };
const SERVER_500 = { title: 'An unexpected error occurred.', status: 500 };

describe('QuoteDetailStore', () => {
  let store: QuoteDetailStore;
  let backend: HttpTestingController;
  /** Stand-in for the list store: only the two signals the detail store reads. */
  const list = { quotes: signal<Quote[]>([]), filteredQuotes: signal<Quote[]>([]) };

  beforeEach(() => {
    list.quotes.set([]);
    list.filteredQuotes.set([]);
    TestBed.configureTestingModule({
      providers: [
        // The app's real chain, so failures reach the store as ApiError (no retries, no timers).
        provideHttpClient(withInterceptors(API_INTERCEPTORS)),
        provideHttpClientTesting(),
        { provide: ACCESS_TOKEN, useValue: () => 'test-token' },
        { provide: RETRY_POLICY, useValue: { maxRetries: 0, baseDelayMs: 0, maxDelayMs: 0, random: () => 0 } },
        { provide: QuoteStore, useValue: list },
        QuoteDetailStore,
      ],
    });
    store = TestBed.inject(QuoteDetailStore);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  it('loading → ready with the quote from GET /api/quotes/{id}', () => {
    store.select('12');
    expect(store.status()).toBe('loading');

    backend.expectOne('/api/quotes/12').flush(RESPONSE_12);
    expect(store.status()).toBe('ready');
    expect(store.quote()).toEqual(QUOTE_12);
  });

  it('404 (no body) → not-found, with the id still marked valid', () => {
    store.select('999');
    backend.expectOne('/api/quotes/999').flush(null, { status: 404, statusText: 'Not Found' });

    expect(store.status()).toBe('not-found');
    expect(store.validId()).toBe(true);
  });

  it('5xx → error with a message; retry → ready', () => {
    store.select('12');
    backend.expectOne('/api/quotes/12').flush(SERVER_500, { status: 500, statusText: 'Server Error' });
    expect(store.status()).toBe('error');
    expect(store.error()).toBeTruthy();

    store.retry();
    expect(store.status()).toBe('loading');
    backend.expectOne('/api/quotes/12').flush(RESPONSE_12);
    expect(store.quote()).toEqual(QUOTE_12);
  });

  it('401 → unauthorized (the component, not the store, goes to /login)', () => {
    store.select('12');
    backend.expectOne('/api/quotes/12').flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(store.status()).toBe('unauthorized');
  });

  it.each(['abc', '0', '-3', '1.5', '1e3', ' 7', '2147483648', ''])(
    'invalid id %j → not-found without a request',
    (raw) => {
      store.select(raw);
      expect(store.status()).toBe('not-found');
      expect(store.validId()).toBe(false);
      backend.expectNone(() => true);
    },
  );

  it('id already on the list → ready at once, then replaced by the API copy', () => {
    const stale = { ...QUOTE_12, text: 'old text' };
    list.quotes.set([stale]);

    store.select('12');
    expect(store.quote()).toEqual(stale);

    backend.expectOne('/api/quotes/12').flush(RESPONSE_12);
    expect(store.quote()).toEqual(QUOTE_12);
  });

  it('concurrent: selecting a new id cancels the old request, so a late answer cannot land', () => {
    store.select('12');
    const first = backend.expectOne('/api/quotes/12');
    store.select('13');
    const second = backend.expectOne('/api/quotes/13');

    expect(first.cancelled).toBe(true);
    second.flush({ ...QUOTE_13 });
    expect(store.quote()?.id).toBe(13);
  });

  it('previousId / nextId follow the visible (filtered) list, null at the ends or off-list', () => {
    list.filteredQuotes.set([QUOTE_12, QUOTE_13, QUOTE_14]);

    store.select('13');
    backend.expectOne('/api/quotes/13').flush({ ...QUOTE_13 });
    expect([store.previousId(), store.nextId()]).toEqual([12, 14]);

    store.select('12');
    backend.expectOne('/api/quotes/12').flush(RESPONSE_12);
    expect([store.previousId(), store.nextId()]).toEqual([null, 13]);

    store.select('99');
    backend.expectOne('/api/quotes/99').flush(null, { status: 404, statusText: 'Not Found' });
    expect([store.previousId(), store.nextId()]).toEqual([null, null]);
  });

  it('destroying the store (leaving the page) cancels the request in flight', () => {
    store.select('12');
    const req = backend.expectOne('/api/quotes/12');
    TestBed.resetTestingModule();
    expect(req.cancelled).toBe(true);
  });
});
