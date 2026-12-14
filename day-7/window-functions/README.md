# Day 7 — Window functions

**Exercise:** write a query that returns, per author, each quote with a
running count and the gap in days since their previous quote (LAG). Paste the
SQL and sample rows.

| Deliverable | Where |
| --- | --- |
| SQL | [1. The query](#1-the-query) ([author-quote-timeline.sql](author-quote-timeline.sql)) |
| Sample rows | [2. Sample rows](#2-sample-rows) |
| Seed data (optional) | [seed-more-quotes.sql](seed-more-quotes.sql) |

**Database:** Azure SQL `quotesdb`, with the same schema as the Quotes API's EF
Core migration `20261209124118_InitialCreate`. The `Quotes` table holds 26
quotes by 12 Indian authors, and 6 of those authors have 2 or more quotes.

## 1. The query

```sql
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
```

How it works:

- **`PARTITION BY Author`** restarts every window for each author, so the
  counts and gaps never run across from one author to the next.
- **`ORDER BY CreatedAt, Id`** puts each author's quotes in time order. `Id`
  breaks a tie when two quotes have the same `CreatedAt`, so the order is
  always the same.
- **Running count:** `COUNT(*) OVER (... ROWS UNBOUNDED PRECEDING)` counts the
  current row and every earlier row for that author. `ROWS` is set on
  purpose. Without it, SQL Server uses `RANGE`, which counts tied rows
  together, so two quotes with the same timestamp would both show the higher
  count. It is also faster, because `RANGE` uses an on-disk worktable.
- **Gap:** `LAG(CreatedAt)` returns the author's previous quote date, and
  `DATEDIFF(DAY, previous, current)` turns that into days. An author's first
  quote has no previous quote, so `PreviousQuoteAt` and `GapDays` are `NULL`
  there.

## 2. Sample rows

Run against Azure SQL `quotesdb` on 2026-12-14. These are the authors with
more than one quote (the full result is 26 rows):

| Author | Id | CreatedAt | RunningCount | PreviousQuoteAt | GapDays | Text |
| --- | ---: | --- | ---: | --- | ---: | --- |
| A. P. J. Abdul Kalam | 1 | 2026-09-03 09:15 | 1 | NULL | NULL | Dream, dream, dream. Dreams transform into thoughts and thoughts result in action. |
| A. P. J. Abdul Kalam | 5 | 2026-09-21 13:00 | 2 | 2026-09-03 09:15 | 18 | All of us do not have equal talent. But, all of us have an equal opportunity to develop our talents. |
| A. P. J. Abdul Kalam | 3 | 2026-10-12 07:05 | 3 | 2026-09-21 13:00 | 21 | You have to dream before your dreams can come true. |
| A. P. J. Abdul Kalam | 4 | 2026-11-02 21:30 | 4 | 2026-10-12 07:05 | 21 | Excellence is a continuous process and not an accident. |
| A. P. J. Abdul Kalam | 2 | 2026-11-28 18:40 | 5 | 2026-11-02 21:30 | 26 | If you want to shine like a sun, first burn like a sun. |
| A. P. J. Abdul Kalam | 21 | 2026-12-08 09:30 | 6 | 2026-11-28 18:40 | 10 | Don't take rest after your first victory because if you fail in second, more lips are waiting to say that your first victory was just luck. |
| Atal Bihari Vajpayee | 7 | 2026-09-14 16:45 | 1 | NULL | NULL | Victory and defeat are a part of life, which are to be seen with equanimity. |
| Atal Bihari Vajpayee | 6 | 2026-10-25 11:20 | 2 | 2026-09-14 16:45 | 41 | You can change friends but not neighbours. |
| Atal Bihari Vajpayee | 22 | 2026-11-24 15:00 | 3 | 2026-10-25 11:20 | 30 | Global interdependence today means that economic disasters in developing countries could create a backlash on developed countries. |
| Jawaharlal Nehru | 14 | 2026-08-15 00:00 | 1 | NULL | NULL | A moment comes, which comes but rarely in history, when we step out from the old to the new. |
| Jawaharlal Nehru | 26 | 2026-11-14 10:00 | 2 | 2026-08-15 00:00 | 91 | Life is like a game of cards. The hand you are dealt is determinism; the way you play it is free will. |
| Mahatma Gandhi | 8 | 2026-09-08 10:00 | 1 | NULL | NULL | Be the change that you wish to see in the world. |
| Mahatma Gandhi | 23 | 2026-10-02 07:00 | 2 | 2026-09-08 10:00 | 24 | Strength does not come from physical capacity. It comes from an indomitable will. |
| Mahatma Gandhi | 9 | 2026-11-19 08:10 | 3 | 2026-10-02 07:00 | 48 | The weak can never forgive. Forgiveness is the attribute of the strong. |
| Rabindranath Tagore | 12 | 2026-09-27 12:00 | 1 | NULL | NULL | You can't cross the sea merely by standing and staring at the water. |
| Rabindranath Tagore | 13 | 2026-11-11 22:15 | 2 | 2026-09-27 12:00 | 45 | Faith is the bird that feels the light when the dawn is still dark. |
| Rabindranath Tagore | 24 | 2026-12-05 20:45 | 3 | 2026-11-11 22:15 | 24 | Let your life lightly dance on the edges of Time like dew on the tip of a leaf. |
| Swami Vivekananda | 11 | 2026-10-03 06:30 | 1 | NULL | NULL | Take up one idea. Make that one idea your life. |
| Swami Vivekananda | 25 | 2026-10-18 06:15 | 2 | 2026-10-03 06:30 | 15 | You cannot believe in God until you believe in yourself. |
| Swami Vivekananda | 10 | 2026-11-30 19:55 | 3 | 2026-10-18 06:15 | 43 | Arise, awake, and stop not till the goal is reached. |

The other 6 authors have one quote each, so each has a single row with
`RunningCount = 1` and a `NULL` gap.

What to look for:

- **The order is by date, not by Id.** Kalam's quotes come out as Ids
  1, 5, 3, 4, 2, 21. Ordering by `Id` would have given the wrong running
  count and the wrong gaps.
- **Each author starts fresh.** `RunningCount` goes back to 1 and `GapDays`
  goes back to `NULL` at every new author.
- **`DATEDIFF(DAY, ...)` counts midnights crossed, not full 24-hour periods.**
  For example, Vivekananda's gap of 15 days (2026-10-03 06:30 to 2026-10-18
  06:15) is 14 days and 23 hours. For exact gaps, use
  `DATEDIFF(HOUR, ...) / 24.0`.