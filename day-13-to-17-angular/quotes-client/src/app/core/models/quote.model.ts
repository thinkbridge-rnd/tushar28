export interface Quote {
  id: number;
  author: string;
  text: string;
  /** ISO 8601 timestamp. */
  createdAt: string;
}

/** What the add form hands to the store; id and createdAt are assigned there. */
export type NewQuote = Pick<Quote, 'author' | 'text'>;

/** Must match the API's Quote.AuthorMaxLength / Quote.TextMaxLength (day-1 QuotesApi). */
export const QUOTE_AUTHOR_MAX_LENGTH = 200;
export const QUOTE_TEXT_MAX_LENGTH = 1000;
