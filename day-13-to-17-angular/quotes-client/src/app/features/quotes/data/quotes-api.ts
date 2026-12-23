import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { NewQuote, Quote } from '../../../core/models/quote.model';

/** Exact shape of QuoteResponse from the Day-2 JWT API (day-2/jwt-authentication/QuotesApi); same as Day 1. */
interface QuoteResponse {
  id: number;
  author: string;
  text: string;
  /** e.g. "2026-12-08T12:06:54.4627272": UTC, but serialized without a "Z". */
  createdAt: string;
}

/**
 * Thin HTTP layer over /api/quotes. No state here; QuoteStore owns that.
 * In development /api is proxied to http://localhost:5139 (proxy.conf.json).
 */
@Injectable({ providedIn: 'root' })
export class QuotesApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/quotes';

  /** GET /api/quotes?page&size, newest first. page ≥ 1, size 1–100. */
  getPage(page: number, size: number): Observable<Quote[]> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.http.get<QuoteResponse[]>(this.baseUrl, { params }).pipe(map((list) => list.map(toQuote)));
  }

  /**
   * The API returns no total count, so "is there a next page?" is answered by asking
   * for the single quote at that zero-based position (page = index + 1, size = 1).
   */
  hasQuoteAt(index: number): Observable<boolean> {
    const params = new HttpParams().set('page', index + 1).set('size', 1);
    return this.http.get<QuoteResponse[]>(this.baseUrl, { params }).pipe(map((list) => list.length > 0));
  }

  /** GET /api/quotes/{id} → 200 QuoteResponse; 401 without a valid token; 404 if unknown; 400 if id ≤ 0. */
  getById(id: number): Observable<Quote> {
    return this.http.get<QuoteResponse>(`${this.baseUrl}/${id}`).pipe(map(toQuote));
  }

  /** POST /api/quotes → 201 with the created quote; 400 ValidationProblem if invalid. */
  create(quote: NewQuote): Observable<Quote> {
    return this.http.post<QuoteResponse>(this.baseUrl, quote).pipe(map(toQuote));
  }

  /** DELETE /api/quotes/{id} → 204; 404 if the id doesn't exist (or is already deleted). */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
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
