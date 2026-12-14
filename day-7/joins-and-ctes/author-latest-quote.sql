-- Day 7: each author with their quote count and their most recent quote.
-- One statement, two non-recursive CTEs, joined. No correlated subquery.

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
