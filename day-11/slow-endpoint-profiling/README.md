# Day 11 — Profile a slow endpoint

**Exercise:** add a deliberately slow endpoint to the Week-1 API (an N+1 over
authors→quotes plus a missing index). Profile it: capture p50/p99 under load
(bombardier or k6), the SQL it emits, and the execution plan. Paste the
baseline p50/p99, the offending SQL, and the plan. State the two biggest
problems found.

| Deliverable | Where |
| --- | --- |
| Baseline p50/p99 | [1. Baseline under load](#1-baseline-under-load) ([bombardier output](profiling/results/bombardier-baseline.txt)) |
| Offending SQL | [2. The SQL it emits](#2-the-sql-it-emits) ([full log of one request](profiling/results/sql-log-one-request.txt)) |
| Execution plan | [3. The execution plan](#3-the-execution-plan) ([screenshot](screenshots/execution-plan.png), [plans/](profiling/plans/)) |
| Two biggest problems | [4. The two biggest problems](#4-the-two-biggest-problems) |
| Slow endpoint | [Program.cs](QuotesApi/Program.cs) |

## Setup

- **API:** a minimal ASP.NET Core API, [QuotesApi](QuotesApi/), with only
  what this exercise needs: `Author`, `Quote`, EF Core and one endpoint,
  `GET /api/authors/with-quotes`. It returns every author with their quote
  count and three latest quotes.
- **Database:** a separate Azure SQL database, `QuotesPerfDb`, on
  `sql-quotes-dev-77042e` (serverless General Purpose, 1 vCore, auto-pause
  after 60 min). It was created by [00-create-database.ps1](profiling/00-create-database.ps1)
  and its schema comes from the API's EF Core migration.
- **Data:** 25 Indian authors (A. P. J. Abdul Kalam, Atal Bihari Vajpayee,
  Mahatma Gandhi, Rabindranath Tagore, Bhagat Singh, B. R. Ambedkar, Ratan Tata
  and others) and 64 of their widely quoted lines, two of them in Hindi. Each
  line is repeated with different dates to make **100,000 quotes**: 9,378 for
  Kalam, 6,252 each for Vajpayee, Gandhi and Tagore. Seeded by
  [01-seed-authors-quotes.sql](profiling/01-seed-authors-quotes.sql).

**The two planted problems:**

1. **N+1:** the endpoint loads the authors, then runs two queries per author:
   the latest 3 quotes and the quote count.
   ```csharp
   foreach (var author in authors)
   {
       var latest = await db.Quotes.AsNoTracking()
           .Where(q => q.AuthorId == author.Id)
           .OrderByDescending(q => q.CreatedAt)
           .Take(3)
           .Select(q => new AuthorQuote(q.Id, q.Text, q.CreatedAt))
           .ToListAsync(ct);

       var count = await db.Quotes.CountAsync(q => q.AuthorId == author.Id, ct);
       ...
   }
   ```
2. **Missing index:** EF Core indexes every foreign key by default, so it
   generated `IX_Quotes_AuthorId`. I deleted it from the
   [migration](QuotesApi/Migrations/20261218033455_InitialCreate.cs), so
   `Quotes` has only its clustered primary key on `Id`.

## 1. Baseline under load

`bombardier -c 10 -d 30s -l -t 120s http://localhost:5139/api/authors/with-quotes`,
run by [run-load-test.ps1](profiling/run-load-test.ps1). The API was a Release
build with logging set to Warning, warmed up with 5 requests first.

| Metric | Value |
| --- | --- |
| **p50** | **17.16 s** |
| p75 | 35.92 s |
| p90 | 39.48 s |
| p95 | 40.91 s |
| **p99** | **41.76 s** |
| Average latency | 24.97 s |
| Requests completed in 30 s | 16, all 200 OK |

With 10 concurrent connections, the API answered about one request every two
seconds. One request on its own takes **about 1.76 s**.

The database CPU was saturated during the run. Data IO stayed near zero,
because the whole table is in memory. From `sys.dm_db_resource_stats`:

| Window end (UTC) | CPU % | Data IO % |
| --- | --- | --- |
| 03:38:32 | 87.96 | 3.62 |
| 03:38:47 | 99.78 | 0.00 |
| 03:39:02 | 99.69 | 0.72 |

Only 16 requests finished, so p99 here is close to the slowest request. A
longer run would give a steadier tail.

## 2. The SQL it emits

Logged by EF Core (`Microsoft.EntityFrameworkCore.Database.Command` at
Information, in [appsettings.json](QuotesApi/appsettings.json)). One request
sends **51 commands**:

```sql
-- 1 time
SELECT [a].[Id], [a].[KnownFor], [a].[Name]
FROM [Authors] AS [a]
ORDER BY [a].[Name]

-- 25 times, once per author
SELECT TOP(@p) [q].[Id], [q].[Text], [q].[CreatedAt]
FROM [Quotes] AS [q]
WHERE [q].[AuthorId] = @author_Id
ORDER BY [q].[CreatedAt] DESC

-- 25 times, once per author
SELECT COUNT(*)
FROM [Quotes] AS [q]
WHERE [q].[AuthorId] = @author_Id
```

Time per statement in one request, as measured by EF Core:

| Statement | Count | Total | Average |
| --- | --- | --- | --- |
| Authors | 1 | 10 ms | 10 ms |
| Latest 3 quotes | 25 | 985 ms | 39 ms |
| Count | 25 | 718 ms | 29 ms |
| **All** | **51** | **1,713 ms** | |

The request took about 1.76 s in total, so **97% of it is spent in these
queries**.

## 3. The execution plan

These are actual plans, captured by [capture-plans.ps1](profiling/capture-plans.ps1)
with `SET STATISTICS XML, IO, TIME ON`. They are for author 1 (Kalam, 9,378
quotes), with EF's exact SQL and parameters. Open the `.sqlplan` files in SSMS
to see the graphical plans.

**Latest 3 quotes** ([2-latest-quotes-per-author.sqlplan](profiling/plans/2-latest-quotes-per-author.sqlplan)):

![Actual execution plan in SSMS: Clustered Index Scan on PK_Quotes (75%) feeding a Sort (25%) and Top](screenshots/execution-plan.png)

This is the actual plan in SSMS on Azure SQL `QuotesPerfDb`, for EF's exact
statement with author 1. Most of the cost (75%) is the clustered index scan of
`PK_Quotes`, with no seek on `AuthorId`. The Sort that follows is there only
because no index gives the rows in `CreatedAt` order. The warning on SELECT is
SQL Server flagging the oversized memory grant.

```
Top (3)                          actual rows 3
└─ Sort (CreatedAt DESC)         actual rows 3        memory grant: requested 56,664 KB, used 2,280 KB
   └─ Clustered Index Scan       rows read 100,000    actual rows 9,378
      PK_Quotes                  predicate: AuthorId = @author_Id
                                 logical reads 2,506
```

**Count** ([3-count-quotes-per-author.sqlplan](profiling/plans/3-count-quotes-per-author.sqlplan)):

```
Compute Scalar
└─ Stream Aggregate (COUNT)      actual rows 1
   └─ Clustered Index Scan       rows read 100,000    actual rows 9,378
      PK_Quotes                  predicate: AuthorId = @author_Id
                                 logical reads 2,506
```

The authors query ([1-authors.sqlplan](profiling/plans/1-authors.sqlplan))
reads 3 pages and costs almost nothing.

**Per request:** 50 per-author queries × 2,506 pages ≈ **125,000 page reads**
(about 1 GB of pages touched) to return 25 authors and 75 quotes.

## 4. The two biggest problems

**1. N+1 queries: 51 round trips for one response.**
The endpoint loops over the authors and runs two queries for each, so the cost
grows with the number of authors: 2N + 1. Each round trip to Azure SQL adds
latency, even when the query itself is fast, and the database does the same
kind of work 50 times. One query with a `GROUP BY` for the counts, plus one
windowed query (`ROW_NUMBER() OVER (PARTITION BY AuthorId ORDER BY CreatedAt
DESC)`) for the latest three, would return the same data in 2 round trips.

**2. Missing index on `Quotes.AuthorId`: every query scans the whole table.**
With no index on `AuthorId`, SQL Server can only scan the clustered index.
That means reading all **100,000 rows (2,506 pages)** to find one author's
quotes, 50 times per request. The scan is CPU-bound work, which is why the
1-vCore database sat at about 100% CPU under load and p99 climbed to 41.8 s.

The missing index also forces a **sort**. To find the latest 3, SQL Server
sorts the author's 9,378 rows by `CreatedAt`. `Text` is `nvarchar(max)`, so
the optimizer assumes large rows and asks for a **56 MB memory grant** for a
sort that uses **2.3 MB**. Under load, these oversized grants compete for
query memory. In this run the database had 1 GB of grant memory, so nothing
had to wait, but on a smaller server they would queue. An index on
`(AuthorId, CreatedAt DESC)` would
replace the scan with a seek, return the rows already ordered (no sort, no
grant) and make the counts cheap too.

## Reproduce

Prerequisites: `az login` with access to `sql-quotes-dev-77042e`, the .NET 10
SDK, `dotnet-ef`, and [bombardier](https://github.com/codesenberg/bombardier/releases)
on PATH or at `%USERPROFILE%\tools\bombardier.exe`.

```powershell
cd profiling
.\00-create-database.ps1                 # only once: creates QuotesPerfDb
cd ..\QuotesApi
$env:AZURE_TOKEN_CREDENTIALS = "dev"
dotnet ef database update 20261218033455_InitialCreate   # Authors + Quotes, no AuthorId index
                                         # (the next migration is the Day 11 fix, see ..\drop-p99-10x)
cd ..\profiling
.\01-seed.ps1                            # 25 authors, 100,000 quotes
.\capture-plans.ps1                      # plans\*.sqlplan, plans\statistics.txt
.\run-load-test.ps1 -Connections 10 -Duration 30s -Label baseline
```

To see the SQL, run the API (`dotnet run` in `QuotesApi`) and call
`http://localhost:5139/api/authors/with-quotes`. Each statement is logged to
the console.

`AZURE_TOKEN_CREDENTIALS=dev` makes `Authentication=Active Directory Default`
use only developer sign-ins (`az login`). Without it, connections from this
machine timed out while the credential chain probed for a managed identity.
The launch profile and the load-test script both set it.
