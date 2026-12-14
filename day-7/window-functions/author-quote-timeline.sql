-- Day 7: per author, each quote with a running count and the gap in days
-- since that author's previous quote (LAG).

SELECT
    q.[Author],
    q.[Id],
    q.[CreatedAt],
    -- running count: how many quotes this author has posted up to and including this one
    COUNT(*) OVER (
        PARTITION BY q.[Author]
        ORDER BY q.[CreatedAt], q.[Id]
        ROWS UNBOUNDED PRECEDING
    ) AS RunningCount,
    -- the author's previous quote date (NULL for their first quote)
    LAG(q.[CreatedAt]) OVER (
        PARTITION BY q.[Author]
        ORDER BY q.[CreatedAt], q.[Id]
    ) AS PreviousQuoteAt,
    -- gap in days since that previous quote (NULL for their first quote)
    DATEDIFF(DAY,
        LAG(q.[CreatedAt]) OVER (
            PARTITION BY q.[Author]
            ORDER BY q.[CreatedAt], q.[Id]
        ),
        q.[CreatedAt]
    ) AS GapDays,
    q.[Text]
FROM [Quotes] AS q
ORDER BY q.[Author], q.[CreatedAt], q.[Id];
