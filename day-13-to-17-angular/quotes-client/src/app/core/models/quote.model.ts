export interface Quote {
  id: number;
  author: string;
  text: string;
  /** ISO 8601 timestamp. */
  createdAt: string;
}

/** What the add form hands to the store; id and createdAt are assigned there. */
export type NewQuote = Pick<Quote, 'author' | 'text'>;

/** Must match CreateQuoteRequest's [StringLength] in the Day-2 JWT API: Author 2–100, Text 5–1000. */
export const QUOTE_AUTHOR_MAX_LENGTH = 100;
export const QUOTE_TEXT_MAX_LENGTH = 1000;
