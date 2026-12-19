# Day 12 — When to reach for Dapper

**Exercise:** EF is the default; Dapper earns its place on hot read paths.
Reimplement your fastest-needed read query with Dapper, compare the SQL +
timing to the EF version, and write the rule you'd give a teammate for when to
drop to Dapper. Paste both implementations, the timing comparison, and your
one-paragraph rule for Dapper vs EF.

| Deliverable | Where |
| --- | --- |
| EF Core implementation | [1. EF Core implementation](#1-ef-core-implementation) ([GetAuthorCards.cs](../read-models-cqrs-lite/QuotesApi/Features/Authors/GetAuthorCards.cs)) |
| Dapper implementation | [2. Dapper implementation](#2-dapper-implementation) ([GetAuthorCardsDapper.cs](../read-models-cqrs-lite/QuotesApi/Features/Authors/GetAuthorCardsDapper.cs)) |
| SQL comparison | [3. SQL comparison](#3-sql-comparison) |
| Timing comparison | [4. Timing comparison](#4-timing-comparison) ([results/](results/)) |
| Rule for Dapper vs EF | [5. The rule](#5-the-rule-dapper-vs-ef) |
| Evidence screenshot | [Evidence](#evidence) ([ef-vs-dapper.png](screenshots/ef-vs-dapper.png)) |
| Load-test script | [run-load-test.ps1](run-load-test.ps1) |

**Where the code is:** in the same API as
[read-models-cqrs-lite](../read-models-cqrs-lite/), with that exercise left as
it was. This exercise adds only one handler,
[GetAuthorCardsDapper.cs](../read-models-cqrs-lite/QuotesApi/Features/Authors/GetAuthorCardsDapper.cs),
and one endpoint in [Program.cs](../read-models-cqrs-lite/QuotesApi/Program.cs).
It also adds the `Dapper` 2.1.100 package. This folder holds only the README,
the load-test script and the results.

**The query:** the authors screen, `GetAuthorCardsQuery`, the most-hit read.
It returns one `AuthorCard` per author: the author, the quote count and the
latest 3 quotes.

| | EF Core | Dapper |
| --- | --- | --- |
| Endpoint | `GET /api/authors/cards` | `GET /api/authors/cards-dapper` |
| MediatR request | `GetAuthorCardsQuery` | `GetAuthorCardsDapperQuery` |
| Returns | `AuthorCard` | the same `AuthorCard` |

Both endpoints return **byte-identical** JSON (13,156 bytes, compared with
`-ceq`). Because the read sits behind its own MediatR handler, the Dapper
version touched nothing else. The endpoint shape, the read model and the write
side are unchanged.

**Database:** the same Azure SQL `QuotesPerfDb` on `sql-quotes-dev-77042e`
(serverless General Purpose, 1 vCore): 25 authors, ~100,000 quotes, and
`IX_Quotes_AuthorId_CreatedAt`.

## Evidence

![EF Core vs Dapper: bombardier output for both endpoints at 1 and 10 connections](screenshots/ef-vs-dapper.png)

*Round 1 of each run, rendered from the saved bombardier output in
[results/](results/). Left: EF Core (2 round trips). Right: Dapper (1 round
trip). Top: one connection, where Dapper is 30% faster per request. Bottom: 10
connections, where both are the same because the database is the bottleneck.
Full numbers in [4. Timing comparison](#4-timing-comparison).*

## 1. EF Core implementation

```csharp
public class GetAuthorCardsHandler(AppDbContext db)
    : IRequestHandler<GetAuthorCardsQuery, IReadOnlyList<AuthorCard>>
{
    public async Task<IReadOnlyList<AuthorCard>> Handle(GetAuthorCardsQuery query, CancellationToken ct)
    {
        // 1. Authors and their counts.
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

        // 2. Latest N per author, as CROSS APPLY (SELECT TOP(N) ...).
        var latest = await db.Authors
            .SelectMany(a => db.Quotes
                .Where(q => q.AuthorId == a.Id)
                .OrderByDescending(q => q.CreatedAt)
                .Take(query.LatestPerAuthor)
                .Select(q => new { AuthorId = a.Id, Quote = new AuthorCardQuote(q.Id, q.Text, q.CreatedAt) }))
            .ToListAsync(ct);

        var latestByAuthor = latest.ToLookup(x => x.AuthorId, x => x.Quote);

        return authors
            .Select(a => new AuthorCard(
                a.Id, a.Name, a.KnownFor, a.QuoteCount,
                latestByAuthor[a.Id].OrderByDescending(q => q.CreatedAt).ToList()))
            .ToList();
    }
}
```

## 2. Dapper implementation

```csharp
public class GetAuthorCardsDapperHandler(AppDbContext db)
    : IRequestHandler<GetAuthorCardsDapperQuery, IReadOnlyList<AuthorCard>>
{
    // The same two statements EF Core generates, written by hand and sent as
    // one batch: one round trip instead of two.
    private const string Sql = """
        SELECT a.Id, a.Name, a.KnownFor,
               (SELECT COUNT(*) FROM dbo.Quotes AS q WHERE q.AuthorId = a.Id) AS QuoteCount
        FROM dbo.Authors AS a
        ORDER BY a.Name;

        SELECT a.Id AS AuthorId, q.Id, q.Text, q.CreatedAt
        FROM dbo.Authors AS a
        CROSS APPLY (
            SELECT TOP (@LatestPerAuthor) q.Id, q.Text, q.CreatedAt
            FROM dbo.Quotes AS q
            WHERE q.AuthorId = a.Id
            ORDER BY q.CreatedAt DESC
        ) AS q
        ORDER BY a.Id, q.CreatedAt DESC;
        """;

    public async Task<IReadOnlyList<AuthorCard>> Handle(GetAuthorCardsDapperQuery query, CancellationToken ct)
    {
        // EF Core's connection: same connection string, Entra auth and pool.
        var connection = db.Database.GetDbConnection();

        using var results = await connection.QueryMultipleAsync(new CommandDefinition(
            Sql, new { query.LatestPerAuthor }, cancellationToken: ct));

        var authors = (await results.ReadAsync<AuthorRow>()).AsList();
        var latestByAuthor = (await results.ReadAsync<QuoteRow>())
            .ToLookup(r => r.AuthorId, r => new AuthorCardQuote(r.Id, r.Text, r.CreatedAt));

        var cards = new List<AuthorCard>(authors.Count);
        foreach (var a in authors)
            cards.Add(new AuthorCard(a.Id, a.Name, a.KnownFor, a.QuoteCount, latestByAuthor[a.Id].ToList()));

        return cards;
    }

    private sealed record AuthorRow(int Id, string Name, string KnownFor, int QuoteCount);

    private sealed record QuoteRow(int AuthorId, int Id, string Text, DateTime CreatedAt);
}
```

## 3. SQL comparison

**EF Core** generates two commands, sent as **two round trips** (from the EF
Core command log):

```sql
-- Round trip 1
SELECT [a].[Id], [a].[Name], [a].[KnownFor], (
    SELECT COUNT(*)
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]) AS [QuoteCount]
FROM [Authors] AS [a]
ORDER BY [a].[Name]

-- Round trip 2
SELECT [q0].[Id], [q0].[Id0], [q0].[Text], [q0].[CreatedAt]
FROM [Authors] AS [a]
CROSS APPLY (
    SELECT TOP(@query_LatestPerAuthor) [a].[Id], [q].[Id] AS [Id0], [q].[Text], [q].[CreatedAt]
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]
    ORDER BY [q].[CreatedAt] DESC
) AS [q0]
```

**Dapper** sends the SQL in section 2 as **one batch, one round trip**, and
reads both result sets with `QueryMultiple`.

| | EF Core | Dapper |
| --- | --- | --- |
| Statements | 2 | 2 (the same shape) |
| Round trips | **2** | **1** |
| Columns read | only the card's | only the card's |
| Index use | seek on `IX_Quotes_AuthorId_CreatedAt` | the same |
| Who writes the SQL | EF, from LINQ (tuned on Day 11) | hand-written, a string with no compile-time checks |

The database does the same work either way. EF's SQL was already as good as
hand-written SQL, because Day 11 tuned the LINQ that generates it. The only
structural difference is the batch: EF Core cannot send two separate `SELECT`
queries in one round trip, and Dapper's `QueryMultiple` can.

## 4. Timing comparison

`run-load-test.ps1`: Release build, logging at Warning, 20 warm-up requests per
endpoint, then `bombardier -d 30s` against each endpoint in turn (EF, Dapper,
EF, Dapper), so drift in the serverless database hits both equally. All runs on
2026-12-19. The [screenshot](#evidence) shows round 1 of both runs side by side.

### Under load: 10 connections (the same load as Day 11)

| Run | p50 | p99 | Avg | Requests in 30 s | Output |
| --- | --- | --- | --- | --- | --- |
| EF, round 1 | 329.22 ms | 576.20 ms | 344.70 ms | 873 | [ef-c10-1](results/bombardier-ef-c10-1.txt) |
| Dapper, round 1 | 333.53 ms | 541.12 ms | 342.44 ms | 879 | [dapper-c10-1](results/bombardier-dapper-c10-1.txt) |
| EF, round 2 | 336.79 ms | 526.35 ms | 344.69 ms | 874 | [ef-c10-2](results/bombardier-ef-c10-2.txt) |
| Dapper, round 2 | 332.36 ms | 546.08 ms | 347.28 ms | 865 | [dapper-c10-2](results/bombardier-dapper-c10-2.txt) |

**No difference.** Both get about 32 requests/s at a p50 of about 333 ms. The
1-vCore database is the bottleneck: requests queue there, so saving a round
trip or some mapping time in .NET doesn't show up.

### One request at a time: 1 connection

| Run | p50 | p99 | Avg | Requests in 30 s | Output |
| --- | --- | --- | --- | --- | --- |
| EF, round 1 | 35.51 ms | 63.90 ms | 36.73 ms | 790 | [ef-c1-1](results/bombardier-ef-c1-1.txt) |
| Dapper, round 1 | **24.83 ms** | 59.70 ms | 25.65 ms | **1,134** | [dapper-c1-1](results/bombardier-dapper-c1-1.txt) |
| EF, round 2 | 35.64 ms | 68.26 ms | 37.94 ms | 787 | [ef-c1-2](results/bombardier-ef-c1-2.txt) |
| Dapper, round 2 | **25.33 ms** | 56.17 ms | 27.05 ms | **1,101** | [dapper-c1-2](results/bombardier-dapper-c1-2.txt) |

**Dapper is ~10.5 ms (30%) faster per request** when the database is not
saturated, and serves ~42% more requests on one connection.

**Where the 10.5 ms comes from:** one round trip to this database costs
**8.2 ms** at p50 (100 × `SELECT 1` on an open connection: p50 8.2 ms, p90
10.1 ms). So about **8 ms is the round trip** that the batch saves, and only
about **2 ms is EF Core's own overhead** (LINQ pipeline, materialization)
compared with Dapper's mapping.

### Summary

| | EF Core | Dapper | Difference |
| --- | --- | --- | --- |
| p50, 1 connection | 35.6 ms | 25.1 ms | −10.5 ms (−30%) |
| …of which the saved round trip | | | ~8 ms |
| …of which EF overhead | | | ~2 ms |
| p50, 10 connections | 333 ms | 333 ms | none (database-bound) |
| Requests/s, 10 connections | 31.6 | 32.0 | none |

## 5. The rule: Dapper vs EF

Default to EF Core for everything, and for reads, project with `Select` into a
DTO so it reads only the columns you need and tracks nothing. Drop to Dapper
for a read only when **profiling** shows that path is hot, and the cost is in
something EF can't give you:
- round trips you could batch into one (`QueryMultiple`)
- SQL EF can't express or generates badly (hints, window functions, recursive
  CTEs, TVPs)
- EF's materialization overhead showing up at high request rates

Check where the time actually goes first. Here, EF's SQL was already optimal,
the gain was a saved 8 ms round trip plus ~2 ms of EF overhead, and under
load the database was the bottleneck, so both were equally fast. If the
database is the bottleneck, fix the query or the index, not the ORM. When you
do drop to Dapper, keep it behind the same query handler and read model so the
change stays local. Pin its result shape with a test, because hand-written SQL
has no compile-time checks. Leave writes on EF Core (validation, change
tracking, transactions).

## Run it

```powershell
az login
cd day-12/dapper-vs-ef
.\run-load-test.ps1                    # 10 connections, 30 s, 2 rounds
.\run-load-test.ps1 -Connections 1     # one request at a time
```
