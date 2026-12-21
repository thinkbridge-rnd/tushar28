import { Quote } from '../../../core/models/quote.model';

export const MOCK_QUOTES: readonly Quote[] = [
  { id: 1, author: 'Unknown', text: 'Dream big, work hard, stay focused.', createdAt: '2026-12-01T09:00:00.000Z' },
  { id: 2, author: 'Steve Jobs', text: 'The only way to do great work is to love what you do.', createdAt: '2026-12-02T09:00:00.000Z' },
  { id: 3, author: 'Theodore Roosevelt', text: "Believe you can and you're halfway there.", createdAt: '2026-12-03T09:00:00.000Z' },
  {
    id: 4,
    author: 'Winston Churchill',
    text: 'Success is not final, failure is not fatal: it is the courage to continue that counts.',
    createdAt: '2026-12-04T09:00:00.000Z',
  },
  {
    id: 5,
    author: 'Eleanor Roosevelt',
    text: 'The future belongs to those who believe in the beauty of their dreams.',
    createdAt: '2026-12-05T09:00:00.000Z',
  },
  { id: 6, author: 'John Lennon', text: "Life is what happens when you're busy making other plans.", createdAt: '2026-12-06T09:00:00.000Z' },
];
