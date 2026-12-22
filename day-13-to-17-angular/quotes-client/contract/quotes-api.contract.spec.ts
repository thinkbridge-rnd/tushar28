/**
 * Characterization test: pins what the Week-1 Quotes API (day-1/piece2/QuotesApi) ACTUALLY
 * returns today, so the Angular client's assumptions fail loudly here when the API changes,
 * not silently in the UI.
 *
 * Runs against a live API (plain fetch, no Angular):
 *   QUOTES_API_URL=http://localhost:5139 npm run test:contract
 *
 * It POSTs two quotes of its own (and soft-deletes them afterwards), so point it at a
 * throwaway database, not the real quotes.db.
 */
import { afterAll, beforeAll, describe, expect, it } from 'vitest';

const BASE = process.env['QUOTES_API_URL'] ?? 'http://localhost:5139';
const QUOTE_KEYS = ['author', 'createdAt', 'id', 'text'];
/** ISO 8601 with no offset: how the API serializes CreatedAt on reads (SQLite drops DateTimeKind). */
const NO_OFFSET = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?$/;
const PROBLEM_JSON = 'application/problem+json';

type Json = Record<string, unknown>;

async function call(method: string, path: string, body?: unknown) {
  const response = await fetch(`${BASE}${path}`, {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  return {
    status: response.status,
    contentType: response.headers.get('content-type') ?? '',
    location: response.headers.get('location'),
    text,
    json: text ? (JSON.parse(text) as unknown) : undefined,
  };
}

/** The exact ValidationProblemDetails shape Results.ValidationProblem() writes: no detail, no traceId. */
function expectValidationProblem(
  res: Awaited<ReturnType<typeof call>>,
  field: string,
  message: string,
): void {
  expect(res.status).toBe(400);
  expect(res.contentType).toContain(PROBLEM_JSON);
  expect(res.json).toEqual({
    type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
    title: 'One or more validation errors occurred.',
    status: 400,
    errors: { [field]: [message] },
  });
}

function expectQuoteShape(value: unknown): void {
  const quote = value as Json;
  expect(Object.keys(quote).sort()).toEqual(QUOTE_KEYS);
  expect(quote['id']).toBeTypeOf('number');
  expect(quote['author']).toBeTypeOf('string');
  expect(quote['text']).toBeTypeOf('string');
  expect(quote['createdAt']).toBeTypeOf('string');
}

const seeded: Json[] = [];

beforeAll(async () => {
  // Two quotes, oldest first, so the newest-first order can be checked.
  for (const quote of [
    { author: 'Rabindranath Tagore', text: 'You can’t cross the sea merely by standing and staring at the water.' },
    { author: 'Swami Vivekananda', text: 'Arise, awake, and stop not till the goal is reached.' },
  ]) {
    const res = await call('POST', '/api/quotes', quote);
    if (res.status !== 201) throw new Error(`Seeding failed (${res.status}): is the API running at ${BASE}?`);
    seeded.push(res.json as Json);
  }
});

afterAll(async () => {
  for (const quote of seeded) await call('DELETE', `/api/quotes/${quote['id']}`);
});

describe('GET /api/quotes?page=N&size=N', () => {
  it('returns a bare JSON array of {id, author, text, createdAt}, newest first, no total count', async () => {
    const res = await call('GET', '/api/quotes?page=1&size=2');

    expect(res.status).toBe(200);
    expect(res.contentType).toContain('application/json');
    expect(Array.isArray(res.json)).toBe(true); // not { items, total }: the client can't know the page count
    const list = res.json as Json[];
    expect(list).toHaveLength(2);
    list.forEach(expectQuoteShape);
    expect(list.map((q) => q['id'])).toEqual([seeded[1]['id'], seeded[0]['id']]);
  });

  it('pages by (page - 1) * size', async () => {
    const res = await call('GET', '/api/quotes?page=2&size=1');
    expect((res.json as Json[])[0]['id']).toBe(seeded[0]['id']);
  });

  it('serializes createdAt WITHOUT an offset on reads (the client must treat it as UTC)', async () => {
    const res = await call('GET', '/api/quotes?page=1&size=1');
    expect((res.json as Json[])[0]['createdAt']).toMatch(NO_OFFSET);
  });

  it('answers 200 [] past the last page (not 404): that is the "empty" state', async () => {
    const res = await call('GET', '/api/quotes?page=1000000&size=100');
    expect(res.status).toBe(200);
    expect(res.json).toEqual([]);
  });

  it('rejects size > 100 with a ValidationProblemDetails keyed "size"', async () => {
    expectValidationProblem(await call('GET', '/api/quotes?page=1&size=101'), 'size', 'Size must be between 1 and 100.');
  });

  it('rejects page < 1 with a ValidationProblemDetails keyed "page"', async () => {
    expectValidationProblem(await call('GET', '/api/quotes?page=0&size=10'), 'page', 'Page must be greater than 0.');
  });
});

describe('GET /api/quotes/{id}', () => {
  it('returns one quote with the same four fields', async () => {
    const res = await call('GET', `/api/quotes/${seeded[0]['id']}`);
    expect(res.status).toBe(200);
    expectQuoteShape(res.json);
    expect(res.json).toMatchObject({ id: seeded[0]['id'], author: 'Rabindranath Tagore' });
  });

  it('answers an unknown id with 404 and an EMPTY body: no ProblemDetails', async () => {
    const res = await call('GET', '/api/quotes/2147483647');
    expect(res.status).toBe(404);
    expect(res.text).toBe('');
    expect(res.contentType).not.toContain(PROBLEM_JSON);
  });

  it('rejects id <= 0 with a ValidationProblemDetails keyed "id"', async () => {
    expectValidationProblem(await call('GET', '/api/quotes/0'), 'id', 'Quote ID must be greater than 0.');
  });
});

describe('POST /api/quotes', () => {
  it('201: Location header and the created quote; createdAt here DOES end in Z', () => {
    const created = seeded[1];
    expectQuoteShape(created);
    expect(created['createdAt']).toMatch(/Z$/); // the same field, serialized differently from GET
  });

  it('400: ValidationProblemDetails keyed by the C# property name (PascalCase "Author")', async () => {
    expectValidationProblem(
      await call('POST', '/api/quotes', { author: '', text: 'x' }),
      'Author',
      'Author is required.',
    );
  });
});

describe('DELETE /api/quotes/{id}', () => {
  it('answers an unknown id with 404 and an empty body', async () => {
    const res = await call('DELETE', '/api/quotes/2147483647');
    expect(res.status).toBe(404);
    expect(res.text).toBe('');
  });
});
