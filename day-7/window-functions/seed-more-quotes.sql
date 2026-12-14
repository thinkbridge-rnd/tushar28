-- Day 7 window functions: optional extra seed.
-- Adds 6 quotes with explicit CreatedAt so more authors have 3+ quotes,
-- which makes the running count and LAG gaps more interesting.
-- Assumes the 20 base quotes and day-7/joins-and-ctes/seed-created-at.sql
-- have already been run. Skips any quote whose text already exists, so it
-- is safe to re-run.

INSERT INTO [Quotes] ([Text], [Author], [CreatedAt], [OwnerId])
SELECT v.[Text], v.[Author], v.[CreatedAt], N'demo-owner'
FROM (VALUES
    (N'Don''t take rest after your first victory because if you fail in second, more lips are waiting to say that your first victory was just luck.',
        N'A. P. J. Abdul Kalam', CAST('2026-12-08T09:30:00' AS datetime2)),
    (N'Global interdependence today means that economic disasters in developing countries could create a backlash on developed countries.',
        N'Atal Bihari Vajpayee', CAST('2026-11-24T15:00:00' AS datetime2)),
    (N'Strength does not come from physical capacity. It comes from an indomitable will.',
        N'Mahatma Gandhi', CAST('2026-10-02T07:00:00' AS datetime2)),
    (N'Let your life lightly dance on the edges of Time like dew on the tip of a leaf.',
        N'Rabindranath Tagore', CAST('2026-12-05T20:45:00' AS datetime2)),
    (N'You cannot believe in God until you believe in yourself.',
        N'Swami Vivekananda', CAST('2026-10-18T06:15:00' AS datetime2)),
    (N'Life is like a game of cards. The hand you are dealt is determinism; the way you play it is free will.',
        N'Jawaharlal Nehru', CAST('2026-11-14T10:00:00' AS datetime2))
) AS v([Text], [Author], [CreatedAt])
WHERE NOT EXISTS (
    SELECT 1 FROM [Quotes] AS q
    WHERE CAST(q.[Text] AS nvarchar(4000)) = v.[Text]
);

SELECT [Author], COUNT(*) AS QuoteCount
FROM [Quotes]
GROUP BY [Author]
ORDER BY QuoteCount DESC, [Author];
