# Day 7 — Joins and CTEs at depth

**Exercise:** build a query that, in one statement, returns each author with
their quote count and their most recent quote, using a CTE rather than a
correlated subquery in the SELECT. Paste the SQL, the result set (top 10
rows), and one line on why a CTE fits here better than a correlated subquery.

| Deliverable | Where |
| --- | --- |
| SQL | [1. The query](#1-the-query) ([author-latest-quote.sql](author-latest-quote.sql)) |
| Result set (top 10) | [2. Result](#2-result-top-10-rows) |
| Why a CTE | [3. Why a CTE over a correlated subquery](#3-why-a-cte-over-a-correlated-subquery) |

**Database:** Azure SQL `quotesdb`, with the same schema as the Quotes API's EF
Core migration `20261209124118_InitialCreate`. The `Quotes` table holds 20
quotes by 12 Indian authors.

## 1. The query

```sql
WITH AuthorCounts AS (
    -- one row per author: how many quotes they have
    SELECT
        q.[Author],
        COUNT(*) AS QuoteCount
    FROM [Quotes] AS q
    GROUP BY q.[Author]
),
RankedQuotes AS (
    -- number each author's quotes, newest first (Id breaks ties on CreatedAt)
    SELECT
        q.[Author],
        q.[Id],
        q.[Text],
        q.[CreatedAt],
        ROW_NUMBER() OVER (
            PARTITION BY q.[Author]
            ORDER BY q.[CreatedAt] DESC, q.[Id] DESC
        ) AS rn
    FROM [Quotes] AS q
)
SELECT TOP (10)
    ac.[Author],
    ac.QuoteCount,
    rq.[Id]        AS LatestQuoteId,
    rq.[CreatedAt] AS LatestQuoteAt,
    rq.[Text]      AS LatestQuote
FROM AuthorCounts AS ac
INNER JOIN RankedQuotes AS rq
    ON rq.[Author] = ac.[Author]
   AND rq.rn = 1
ORDER BY ac.QuoteCount DESC, rq.[CreatedAt] DESC;
```

How it works:

- **`AuthorCounts`** groups the quotes by author and counts them, giving one
  row per author.
- **`RankedQuotes`** numbers each author's quotes from newest to oldest with
  `ROW_NUMBER()`, so `rn = 1` is the latest quote. `Id DESC` breaks a tie when
  two quotes have the same `CreatedAt`, so the result is always the same.
- **The `INNER JOIN`** on `Author` with `rn = 1` gives exactly one row per
  author. An inner join is safe here because every author in `AuthorCounts`
  has at least one quote, so every author has an `rn = 1` row.

## 2. Result (top 10 rows)

Run against Azure SQL `quotesdb` on 2026-12-14, in SSMS:

![SSMS running the CTE query against Azure SQL quotesdb: 10 rows returned](query-output.png)

The same rows as text:

| Author | QuoteCount | LatestQuoteId | LatestQuoteAt | LatestQuote |
| --- | ---: | ---: | --- | --- |
| A. P. J. Abdul Kalam | 5 | 2 | 2026-11-28 18:40:00 | If you want to shine like a sun, first burn like a sun. |
| Swami Vivekananda | 2 | 10 | 2026-11-30 19:55:00 | Arise, awake, and stop not till the goal is reached. |
| Mahatma Gandhi | 2 | 9 | 2026-11-19 08:10:00 | The weak can never forgive. Forgiveness is the attribute of the strong. |
| Rabindranath Tagore | 2 | 13 | 2026-11-11 22:15:00 | Faith is the bird that feels the light when the dawn is still dark. |
| Atal Bihari Vajpayee | 2 | 6 | 2026-10-25 11:20:00 | You can change friends but not neighbours. |
| Ratan Tata | 1 | 19 | 2026-12-01 14:20:00 | I don't believe in taking right decisions. I take decisions and then make them right. |
| B. R. Ambedkar | 1 | 17 | 2026-11-26 10:00:00 | Cultivation of mind should be the ultimate aim of human existence. |
| Sardar Vallabhbhai Patel | 1 | 18 | 2026-10-31 09:00:00 | Every citizen of India must remember that he is an Indian and he has every right in this country but with certain duties. |
| Subhas Chandra Bose | 1 | 16 | 2026-10-21 17:00:00 | Give me blood, and I shall give you freedom. |
| Lal Bahadur Shastri | 1 | 20 | 2026-10-02 08:00:00 | Jai Jawan, Jai Kisan. |

10 rows, out of 12 authors.

The result picks the latest quote by date, not by Id. Kalam's latest quote is
Id 2 even though his quotes run from Id 1 to 5, and Vajpayee's is Id 6, not 7.

## 3. Why a CTE over a correlated subquery

A correlated subquery in the SELECT runs again for every author row, and it
needs a separate subquery for each column of the latest quote (text, date,
Id). The CTE counts and ranks all the quotes in one set-based pass, and
`ROW_NUMBER()` returns the whole latest row, with the tie-break written in one
place.

