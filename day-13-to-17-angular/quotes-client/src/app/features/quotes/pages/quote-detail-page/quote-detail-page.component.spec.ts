import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ACCESS_TOKEN, API_INTERCEPTORS, RETRY_POLICY } from '../../../../core/http/interceptors';
import { Quote } from '../../../../core/models/quote.model';
import { QuoteStore } from '../../data/quote-store';
import { QuoteDetailPageComponent } from './quote-detail-page.component';

describe('QuoteDetailPageComponent', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors(API_INTERCEPTORS)),
        provideHttpClientTesting(),
        { provide: ACCESS_TOKEN, useValue: () => 'test-token' },
        { provide: RETRY_POLICY, useValue: { maxRetries: 0, baseDelayMs: 0, maxDelayMs: 0, random: () => 0 } },
        { provide: QuoteStore, useValue: { quotes: signal<Quote[]>([]), filteredQuotes: signal<Quote[]>([]) } },
      ],
    });
  });

  // Caught in the browser: the store's new "unauthorized" state had no template branch, so the
  // card went blank between the 401 and the redirect (the old component showed the skeleton).
  it('401: keeps the loading skeleton (not an empty card) and goes to /login?returnUrl=/quotes/12', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(QuoteDetailPageComponent);
    fixture.componentRef.setInput('id', '12');
    await fixture.whenStable();

    TestBed.inject(HttpTestingController)
      .expectOne('/api/quotes/12')
      .flush(null, { status: 401, statusText: 'Unauthorized' });
    await fixture.whenStable();

    const card: HTMLElement = fixture.nativeElement.querySelector('main section');
    expect(card.querySelector('[aria-label="Loading quote"]')).not.toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/quotes/12' } });
  });
});
