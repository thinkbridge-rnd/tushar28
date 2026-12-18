# Day 11 — Drop p99 by 10×

**Exercise:** fix the slow endpoint from
[slow-endpoint-profiling](../slow-endpoint-profiling/). Eliminate the N+1
(projection or Include with split queries), add the right index, and
re-measure under the same load. Document the before/after plans. Paste the
before/after p99 (target ≥10× improvement), the changes you made, and the
before/after execution plans.

| Deliverable | Where |
| --- | --- |
| Before/after p99 | [Summary](#summary) and [1. Before/after under the same load](#1-beforeafter-under-the-same-load) ([results/](profiling/results/)) |
| Changes made | [2. The changes](#2-the-changes) |
| Before/after execution plans | [3. Before/after execution plans](#3-beforeafter-execution-plans) ([before](../slow-endpoint-profiling/profiling/plans/), [after](profiling/plans/), [after screenshot](screenshots/drop-p99-10x.png)) |
| Fixed endpoint | [Program.cs](../slow-endpoint-profiling/QuotesApi/Program.cs) (`GET /api/v2/authors/with-quotes`) |
| Index | [AppDbContext.cs](../slow-endpoint-profiling/QuotesApi/AppDbContext.cs), [migration](../slow-endpoint-profiling/QuotesApi/Migrations/20261218042420_AddQuotesAuthorIdCreatedAtIndex.cs) |

**Where the code is:** the fix lives in the same API as the profiling
exercise, [QuotesApi](../slow-endpoint-profiling/QuotesApi/). The slow
endpoint, `GET /api/authors/with-quotes`, is left exactly as it was, and the
fix is added next to it as `GET /api/v2/authors/with-quotes`, so both can be
measured against the same database. This folder holds only this exercise's
README, results, plans and the plan-capture script.

**Database:** the same Azure SQL `QuotesPerfDb` on `sql-quotes-dev-77042e`
(serverless General Purpose, 1 vCore): 25 authors, 100,000 quotes.

## Summary

Same load as the baseline: `bombardier -c 10 -d 30s`, Release build, logging
at Warning, 5 warm-up requests. All runs on 2026-12-18.

| | Before | After | Improvement |
| --- | --- | --- | --- |
| **p99** | **33.09 s** | **643 ms** | **51×** |
| p50 | 24.08 s | 348 ms | 69× |
| Requests completed in 30 s | 16 | 839 | 52× |
| SQL round trips per request | 51 | 2 | |
| Page reads per request | ~125,000 | 568 | 220× fewer |
| One request on its own | ~1.7 s | ~44 ms | |

"Before" was re-measured in the same session as "after", just before the
index was added. The Day 11 profiling run measured a p99 of 41.76 s for the
same endpoint, which makes the improvement **65×**.

## 1. Before/after under the same load

`run-load-test.ps1 -Connections 10 -Duration 30s` from
[slow-endpoint-profiling/profiling](../slow-endpoint-profiling/profiling/run-load-test.ps1),
with `-Path` set to the endpoint under test.

| Metric | Before: `/api/authors/with-quotes`, no index | After: `/api/v2/authors/with-quotes` + index |
| --- | --- | --- |
| p50 | 24.08 s | 348.17 ms |
| p75 | 29.59 s | 432.36 ms |
| p90 | 31.79 s | 493.45 ms |
| p95 | 32.92 s | 523.29 ms |
| **p99** | **33.09 s** | **643.03 ms** |
| Average latency | 24.41 s | 359.03 ms |
| Requests completed (all 200 OK) | 16 | 839 |
| Output | [bombardier-1-before-v1-no-index.txt](profiling/results/bombardier-1-before-v1-no-index.txt) | [bombardier-3-after.txt](profiling/results/bombardier-3-after.txt) |

**What each fix contributes.** I also measured each fix on its own, under the
same load:

| Run | p50 | p99 | Requests | Output |
| --- | --- | --- | --- | --- |
| Before: N+1, no index | 24.08 s | 33.09 s | 16 | [1](profiling/results/bombardier-1-before-v1-no-index.txt) |
| N+1 fixed only (v2, no index) | 10.85 s | 14.93 s | 36 | [2](profiling/results/bombardier-2-v2-no-index.txt) |
| Index only (old endpoint + index) | 580 ms | 1.07 s | 489 | [4](profiling/results/bombardier-4-v1-with-index.txt) |
| **Both (after)** | **348 ms** | **643 ms** | **839** | [3](profiling/results/bombardier-3-after.txt) |

- **Fixing the N+1 alone gave only 2.2×.** Without an index, the single
  query still scanned the whole table twice and sorted all 100,000 quotes, and
  each request asked for a 340 MB memory grant. Ten of those at once do not fit
  in the database's 1 GB grant pool, so requests queued for **253 s** of
  `RESOURCE_SEMAPHORE` waits during the 30 s run.
- **The index alone gave 31×.** It turned every per-author scan into a seek,
  but the old endpoint still makes 51 round trips per request.
- **Both together gave 51×.**

## 2. The changes

### 1. N+1 → two projections ([Program.cs](../slow-endpoint-profiling/QuotesApi/Program.cs))

The old endpoint loaded the authors, then ran two queries per author (2N + 1).
The new one returns the same JSON (checked byte for byte against the old
endpoint) from two queries, however many authors there are:

```csharp
// 1. Authors and their counts: COUNT(*) becomes a correlated subquery.
var authors = await db.Authors
    .OrderBy(a => a.Name)
    .Select(a => new
    {
        a.Id,
        a.Name,
        a.KnownFor,
        QuoteCount = db.Quotes.Count(q => q.AuthorId == a.Id),
    })
    .ToListAsync(ct);

// 2. Latest three per author: CROSS APPLY (SELECT TOP(3) ...).
var latest = await db.Authors
    .SelectMany(a => db.Quotes
        .Where(q => q.AuthorId == a.Id)
        .OrderByDescending(q => q.CreatedAt)
        .Take(3)
        .Select(q => new { AuthorId = a.Id, Quote = new AuthorQuote(q.Id, q.Text, q.CreatedAt) }))
    .ToListAsync(ct);

var latestByAuthor = latest.ToLookup(x => x.AuthorId, x => x.Quote);
// ...then build AuthorWithQuotes for each author in memory.
```

The SQL EF Core sends for one request
([sql-log-one-request-after.txt](profiling/results/sql-log-one-request-after.txt)):

```sql
SELECT [a].[Id], [a].[Name], [a].[KnownFor], (
    SELECT COUNT(*)
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]) AS [QuoteCount]
FROM [Authors] AS [a]
ORDER BY [a].[Name]

SELECT [q0].[Id], [q0].[Id0], [q0].[Text], [q0].[CreatedAt]
FROM [Authors] AS [a]
CROSS APPLY (
    SELECT TOP(3) [a].[Id], [q].[Id] AS [Id0], [q].[Text], [q].[CreatedAt]
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]
    ORDER BY [q].[CreatedAt] DESC
) AS [q0]
```

**Why the query has this shape.** Two other versions gave the same JSON but
much worse SQL:

1. **One projection with `.Take(3)` inside `Select`** (my first attempt):
   EF Core translates the latest three as `ROW_NUMBER() OVER (PARTITION BY
   AuthorId ORDER BY CreatedAt DESC)` over **every** quote, joined back and
   filtered to `row <= 3`. It is one round trip, but SQL Server numbers all
   100,000 rows to keep 75. With the index, it reads the whole index and does a
   **key lookup for each of the 100,000 rows** to fetch `Text` before filtering:
   306,879 page reads, worse than before
   ([plan](profiling/plans/v2-row-number-with-index-single-query.sqlplan)).
2. **`SelectMany(...Take(3))` returning the quote itself:** EF Core rewrites
   it into the same `ROW_NUMBER()` join.

Selecting `a.Id` inside the subquery refers to the outer row, so EF Core cannot
lift it into a join and keeps it as `CROSS APPLY (SELECT TOP(3) ...)`. SQL
Server then seeks each author's first three index rows and stops.

**Why not `Include` with split queries:** the model has no navigation between
`Author` and `Quote`, and the response needs only a count and three quotes,
not every quote. A filtered `Include(a => a.Quotes.OrderByDescending(...).Take(3))`
also becomes the same `ROW_NUMBER()` query, and the count would need its own
query anyway. A projection returns only the columns the response uses.

### 2. The index ([AppDbContext.cs](../slow-endpoint-profiling/QuotesApi/AppDbContext.cs), [migration](../slow-endpoint-profiling/QuotesApi/Migrations/20261218042420_AddQuotesAuthorIdCreatedAtIndex.cs))

```csharp
modelBuilder.Entity<Quote>()
    .HasIndex(x => new { x.AuthorId, x.CreatedAt }, "IX_Quotes_AuthorId_CreatedAt")
    .IsDescending(false, true);
```

```sql
CREATE INDEX [IX_Quotes_AuthorId_CreatedAt] ON [Quotes] ([AuthorId], [CreatedAt] DESC);
```

- `AuthorId` first: both queries filter on it, so it is a seek.
- `CreatedAt DESC` second: within one author, the rows are already newest
  first, so `TOP(3)` reads 3 rows and needs no sort and no memory grant.
- No `INCLUDE (Text)`: `Text` is `nvarchar(max)`. Leaving it out keeps the
  index narrow (274 pages against 2,506 for the table), which is what makes the
  count cheap. Fetching `Text` costs only 75 key lookups.
- It replaces the `IX_Quotes_AuthorId` index that EF Core would have created
  for the foreign key, because an index that starts with `AuthorId` already
  covers it.

The generated migration also had `DropIndex("IX_Quotes_AuthorId")`. That
index was never created (the baseline migration removed it on purpose), so I
deleted that line and its opposite in `Down`. The migration now only creates
the new index.

### 3. Measuring tools

- [run-load-test.ps1](../slow-endpoint-profiling/profiling/run-load-test.ps1)
  got two optional parameters, `-Path` (endpoint to load) and `-ResultsDir`.
  The defaults keep its old behaviour, so the baseline is measured the same
  way.
- [capture-plan.ps1](profiling/capture-plan.ps1) (new) captures the actual
  plans and `STATISTICS IO/TIME` for the v2 SQL.

## 3. Before/after execution plans

Actual plans, captured with `SET STATISTICS XML, IO, TIME ON` and EF's exact
SQL. Open the `.sqlplan` files in SSMS to see the graphical plans.

### Before: 51 statements per request

From the profiling exercise
([plans](../slow-endpoint-profiling/profiling/plans/),
[SSMS screenshot](../slow-endpoint-profiling/screenshots/execution-plan.png)).
Each of these runs **25 times per request**, once per author (shown for
author 1, 9,378 quotes):

**Latest 3 quotes** ([2-latest-quotes-per-author.sqlplan](../slow-endpoint-profiling/profiling/plans/2-latest-quotes-per-author.sqlplan)):

```
Top (3)                          actual rows 3
└─ Sort (CreatedAt DESC)         actual rows 3        memory grant: requested 56,664 KB, used 2,280 KB
   └─ Clustered Index Scan       rows read 100,000    actual rows 9,378
      PK_Quotes                  predicate: AuthorId = @author_Id
                                 logical reads 2,506
```

**Count** ([3-count-quotes-per-author.sqlplan](../slow-endpoint-profiling/profiling/plans/3-count-quotes-per-author.sqlplan)):

```
Compute Scalar
└─ Stream Aggregate (COUNT)      actual rows 1
   └─ Clustered Index Scan       rows read 100,000    actual rows 9,378
      PK_Quotes                  predicate: AuthorId = @author_Id
                                 logical reads 2,506
```

**Per request:** 50 full scans × 2,506 pages ≈ **125,000 page reads**, plus
25 sorts with 55 MB memory grants.

### After: 2 statements per request

**Authors with counts** ([after-1-authors-with-counts.sqlplan](profiling/plans/after-1-authors-with-counts.sqlplan)):

```
Sort (Name)                                    actual rows 25
└─ Merge Join (Authors.Id = Quotes.AuthorId)   actual rows 25
   ├─ Stream Aggregate (COUNT per AuthorId)    actual rows 25
   │  └─ Index Scan                            rows read 100,000 (ordered by AuthorId)
   │     IX_Quotes_AuthorId_CreatedAt          logical reads 274
   └─ Clustered Index Scan PK_Authors          actual rows 25, logical reads 3
memory grant: requested 1,024 KB, used 16 KB
```

All 25 counts come from **one ordered pass over the narrow index** (274
pages), not 25 scans of the table (25 × 2,506 pages). The index is already in
`AuthorId` order, so SQL Server counts with a Stream Aggregate and merges with
the authors without a hash or sort on the quotes.

**Latest 3 per author** ([after-2-latest-3-per-author.sqlplan](profiling/plans/after-2-latest-3-per-author.sqlplan)):

![Actual execution plan in SSMS: Clustered Index Scan on PK_Authors (25 rows) driving a Nested Loops into Top (3) over an Index Seek on IX_Quotes_AuthorId_CreatedAt and a Key Lookup on PK_Quotes, 75 rows each, no Sort](screenshots/drop-p99-10x.png)

This is the actual plan in SSMS on Azure SQL `QuotesPerfDb`. Compare it with
the [before screenshot](../slow-endpoint-profiling/screenshots/execution-plan.png):
the Clustered Index Scan of `PK_Quotes` (75% of the cost) and the Sort are
gone. Each author gets an **Index Seek** on `IX_Quotes_AuthorId_CreatedAt`
that returns 3 rows, and a **Key Lookup** that fetches their `Text`: 75 rows
in total. The lookup shows 100% of the cost only because everything else
costs almost nothing. There is no memory-grant warning on SELECT.

```
Nested Loops                                   actual rows 75
├─ Clustered Index Scan PK_Authors             actual rows 25, logical reads 3
└─ Top (3)                                     executions 25, actual rows 75
   └─ Nested Loops
      ├─ Index Seek                            executions 25, rows read 75
      │  IX_Quotes_AuthorId_CreatedAt          seek: AuthorId = Authors.Id
      └─ Clustered Index Seek PK_Quotes        executions 75 (key lookup for Text)
logical reads (Quotes): 288                    no Sort, no memory grant
```

For each author, SQL Server seeks to that author in the index, reads the first
3 rows (already newest first), fetches their `Text` and stops: **75 rows read
instead of 2.5 million** (25 × 100,000). The Sort is gone, and so is the
oversized memory grant.

**Per request:** 274 + 288 + 6 = **568 page reads**, against about 125,000.
`STATISTICS IO/TIME`: [after-statistics.txt](profiling/plans/after-statistics.txt).

| | Before | After |
| --- | --- | --- |
| Statements per request | 51 | 2 |
| Access to `Quotes` | 50 clustered index scans | 1 index scan (narrow) + 25 index seeks |
| Rows read from `Quotes` | ~5,000,000 | ~100,075 |
| Page reads | ~125,000 | 568 |
| Sorts | 25, 55 MB grant each | none on `Quotes` |

### First attempt (not used): one query with ROW_NUMBER()

[v2-row-number-with-index-single-query.sqlplan](profiling/plans/v2-row-number-with-index-single-query.sqlplan),
[statistics](profiling/plans/v2-row-number-with-index-statistics.txt):

```
Filter (row <= 3)                              actual rows 75
└─ Sequence Project (ROW_NUMBER)               actual rows 100,000
   └─ Segment
      └─ Nested Loops                          actual rows 100,000
         ├─ Index Scan IX_Quotes_AuthorId_CreatedAt   rows read 100,000
         └─ Clustered Index Seek PK_Quotes            executions 100,000 (key lookup for Text)
logical reads (Quotes): 306,879
```

Before the index, the same query scanned `PK_Quotes` twice (5,012 reads),
sorted all 100,000 rows and requested a 340 MB memory grant (24 MB used).
That is the "N+1 fixed only" run in section 1. Those figures come from that
run's output. I did not keep its plan file.

## What's left

Under load, the database is now the limit again: CPU was 38–88% during the
after run. Most of that is the count, which still reads every index row
(100,000) on every request. If this endpoint needed to go further, the counts
could come from an indexed view (`COUNT_BIG(*)` grouped by `AuthorId`) or a
stored count column, so each count is one row read.

## Reproduce

Prerequisites as in [slow-endpoint-profiling](../slow-endpoint-profiling/README.md#reproduce)
(`az login`, .NET 10 SDK, `dotnet-ef`, bombardier), with `QuotesPerfDb`
created and seeded.

```powershell
cd ..\slow-endpoint-profiling\profiling
$r = "..\..\drop-p99-10x\profiling\results"

# Before: baseline schema (no AuthorId index)
cd ..\QuotesApi
$env:AZURE_TOKEN_CREDENTIALS = "dev"
dotnet ef database update 20261218033455_InitialCreate
cd ..\profiling
.\run-load-test.ps1 -Connections 10 -Duration 30s -Label 1-before-v1-no-index -ResultsDir $r
.\run-load-test.ps1 -Connections 10 -Duration 30s -Label 2-v2-no-index -Path /api/v2/authors/with-quotes -ResultsDir $r

# After: add IX_Quotes_AuthorId_CreatedAt
cd ..\QuotesApi
dotnet ef database update                # AddQuotesAuthorIdCreatedAtIndex
cd ..\profiling
.\run-load-test.ps1 -Connections 10 -Duration 30s -Label 3-after -Path /api/v2/authors/with-quotes -ResultsDir $r
.\run-load-test.ps1 -Connections 10 -Duration 30s -Label 4-v1-with-index -ResultsDir $r

# Plans
cd ..\..\drop-p99-10x\profiling
.\capture-plan.ps1 -Label after -Shape final
.\capture-plan.ps1 -Label v2-row-number-with-index -Shape row-number
```

To see the SQL, run the API (`dotnet run` in `QuotesApi`) and call
`http://localhost:5139/api/v2/authors/with-quotes`. Each statement is logged
to the console.
