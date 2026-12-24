import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { NewQuote, Quote } from '../../../core/models/quote.model';

/** Exact shape of QuoteResponse from the Quotes API (quote_backend); the same since Day 1. */
interface QuoteResponse {
  id: number;
  author: string;
  text: string;
  /** e.g. "2026-12-08T12:06:54.4627272": UTC, but serialized without a "Z". */
  createdAt: string;
}

/**
 * Thin HTTP layer over /api/quotes. No state here; QuoteStore owns that.
 * /api goes to quote_proxy: through Static Web Apps when deployed, proxy.conf.json in development.
 */
@Injectable({ providedIn: 'root' })
export class QuotesApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/quotes';

  /**
   * GET /api/quotes?page&size&search, newest first. page ≥ 1, size 1–100. The API searches every
   * quote's author and text, ignoring capitals, spaces and punctuation.
   */
  getPage(page: number, size: number, search = ''): Observable<Quote[]> {
    const params = listParams(page, size, search);
    return this.http.get<QuoteResponse[]>(this.baseUrl, { params }).pipe(map((list) => list.map(toQuote)));
  }

  /**
   * The API returns no total count, so "is there a next page?" is answered by asking
   * for the single quote at that zero-based position (page = index + 1, size = 1).
   */
  hasQuoteAt(index: number, search = ''): Observable<boolean> {
    const params = listParams(index + 1, 1, search);
    return this.http.get<QuoteResponse[]>(this.baseUrl, { params }).pipe(map((list) => list.length > 0));
  }

  /** GET /api/quotes/{id} → 200 QuoteResponse; 401 when signed out; 404 if unknown; 400 if id ≤ 0. */
  getById(id: number): Observable<Quote> {
    return this.http.get<QuoteResponse>(`${this.baseUrl}/${id}`).pipe(map(toQuote));
  }

  /** POST /api/quotes → 201 with the created quote; 400 ValidationProblem if invalid. */
  create(quote: NewQuote): Observable<Quote> {
    return this.http.post<QuoteResponse>(this.baseUrl, quote).pipe(map(toQuote));
  }

  /** DELETE /api/quotes/{id} → 204; 403 if someone else added it; 404 if the id doesn't exist (or is already deleted). */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}

function listParams(page: number, size: number, search: string): HttpParams {
  const params = new HttpParams().set('page', page).set('size', size);
  return search ? params.set('search', search) : params;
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
