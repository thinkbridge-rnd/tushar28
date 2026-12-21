import { Injectable, computed, effect, signal } from '@angular/core';
import { NewQuote, Quote } from '../../../core/models/quote.model';
import { MOCK_QUOTES } from './mock-quotes';

const STORAGE_KEY = 'quotehub.quotes';

/**
 * Holds the quote list and search term, and all logic that changes them.
 * Components only read signals and call methods; they never mutate state directly.
 */
@Injectable({ providedIn: 'root' })
export class QuoteStore {
  private readonly _quotes = signal<Quote[]>(loadQuotes());
  private readonly _searchTerm = signal('');

  readonly quotes = this._quotes.asReadonly();
  readonly searchTerm = this._searchTerm.asReadonly();

  /** Derived from both signals: re-evaluates only when quotes or searchTerm change. */
  readonly filteredQuotes = computed<Quote[]>(() => {
    const term = this._searchTerm().trim().toLowerCase();
    const quotes = this._quotes();
    if (!term) return quotes;
    return quotes.filter(
      (q) => q.text.toLowerCase().includes(term) || q.author.toLowerCase().includes(term),
    );
  });

  /** Side effect: persist the list whenever it changes (runs once on start, then after every add/delete). */
  private readonly persist = effect(() => {
    const quotes = this._quotes();
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(quotes));
    } catch {
      // Storage full or blocked (private mode): the in-memory list still works.
    }
  });

  setSearchTerm(term: string): void {
    this._searchTerm.set(term);
  }

  add(input: NewQuote): void {
    const text = input.text.trim();
    if (!text) return;
    const author = input.author.trim() || 'Unknown';
    this._quotes.update((quotes) => {
      const nextId = quotes.reduce((max, q) => Math.max(max, q.id), 0) + 1;
      const quote: Quote = { id: nextId, author, text, createdAt: new Date().toISOString() };
      return [quote, ...quotes];
    });
  }

  remove(id: number): void {
    this._quotes.update((quotes) => quotes.filter((q) => q.id !== id));
  }
}

function loadQuotes(): Quote[] {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (raw !== null) {
      const parsed: unknown = JSON.parse(raw);
      if (Array.isArray(parsed) && parsed.every(isQuote)) return parsed;
    }
  } catch {
    // Corrupt JSON or storage unavailable: fall back to mock data.
  }
  return [...MOCK_QUOTES];
}

function isQuote(value: unknown): value is Quote {
  if (typeof value !== 'object' || value === null) return false;
  const v = value as Record<string, unknown>;
  return (
    typeof v['id'] === 'number' &&
    typeof v['author'] === 'string' &&
    typeof v['text'] === 'string' &&
    typeof v['createdAt'] === 'string'
  );
}
