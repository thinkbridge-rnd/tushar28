import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_INTERCEPTORS } from '../../../core/http/interceptors';
import { QuoteStore, SEARCH_DELAY_MS } from './quote-store';

const QUOTE = { id: 1, author: 'A. P. J. Abdul Kalam', text: 'Dream, dream, dream.', createdAt: '2026-09-03T09:15:00' };

describe('QuoteStore search', () => {
  let store: QuoteStore;
  let backend: HttpTestingController;

  /** Answers the pair of requests loadPage sends: the page, and "is there a next one?". */
  async function answer(search: string | null, quotes: unknown[]) {
    const requests = backend.match((r) => r.url === '/api/quotes' && r.params.get('search') === search);
    expect(requests.map((r) => r.request.params.get('page'))).toEqual(['1', '7']);
    requests[0].flush(quotes);
    requests[1].flush([]);
    await vi.advanceTimersByTimeAsync(0);
  }

  beforeEach(() => {
    vi.useFakeTimers();
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors(API_INTERCEPTORS)), provideHttpClientTesting()],
    });
    store = TestBed.inject(QuoteStore);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    backend.verify();
    vi.useRealTimers();
  });

  it('asks the API once, after a pause in typing, not once per key', async () => {
    store.setSearchTerm('dre');
    vi.advanceTimersByTime(SEARCH_DELAY_MS - 1);
    store.setSearchTerm('dream dream');
    vi.advanceTimersByTime(SEARCH_DELAY_MS - 1);
    backend.expectNone(() => true);
    vi.advanceTimersByTime(1);

    await answer('dream dream', [QUOTE]);
    expect(store.quotes().map((q) => q.id)).toEqual([1]);
    expect(store.appliedSearch()).toBe('dream dream');
  });

  it('clearing the box loads the full list, with no search parameter', async () => {
    store.setSearchTerm('dream');
    vi.advanceTimersByTime(SEARCH_DELAY_MS);
    await answer('dream', []);

    store.setSearchTerm('');
    vi.advanceTimersByTime(0);
    await answer(null, [QUOTE]);
    expect(store.appliedSearch()).toBe('');
  });

  it('drops a slow answer to an older search', async () => {
    store.setSearchTerm('dream');
    vi.advanceTimersByTime(SEARCH_DELAY_MS);
    const old = backend.match((r) => r.params.get('search') === 'dream');
    store.setSearchTerm('kalam');
    vi.advanceTimersByTime(SEARCH_DELAY_MS);
    await answer('kalam', [QUOTE]);

    old[0].flush([]);
    old[1].flush([]);
    await vi.advanceTimersByTimeAsync(0);
    expect(store.quotes().map((q) => q.id)).toEqual([1]);
    expect(store.appliedSearch()).toBe('kalam');
  });
});
