# Day 5 — Diagnose a slow endpoint using your traces

**Exercise:** paste the before/after trace screenshots, your diagnosis note,
and the fix commit.

| Deliverable | Where |
| --- | --- |
| Before trace screenshot | [1. Before: N+1](#1-before-trace-n1) |
| Diagnosis note | [2. Diagnosis note](#2-diagnosis-note) |
| Fix commit | [3. Fix commit](#3-fix-commit-7f0b9fb) ([`7f0b9fb`](https://github.com/thinkbridge-rnd/tushar28/commit/7f0b9fb)) |
| After trace screenshot | [4. After: one query](#4-after-trace-one-query) |

This builds on [configuration-options](../../day-4/configuration-options/README.md),
which already exports OpenTelemetry traces (see
[opentelemetry-tracing](../../day-4/opentelemetry-tracing/README.md)). The aim
is to show that those traces are good enough to find and prove a real
performance bug:

1. **Add the bug** ([`8d8a4e3`](https://github.com/thinkbridge-rnd/tushar28/commit/8d8a4e3)):
   a new `GET /api/collections/{id}` that returns a collection with the text
   of every quote in it. It loads each quote in its own query (N+1).
2. **Find it in Jaeger**: the before trace.
3. **Fix it** ([`7f0b9fb`](https://github.com/thinkbridge-rnd/tushar28/commit/7f0b9fb)):
   load all the quotes in one query.
4. **Confirm it in Jaeger**: the after trace.

## Result at a glance

Request: `GET /api/collections/1` on the 50-quote demo collection.

|                           | Before | After |
| ------------------------- | -----: | ----: |
| Request duration          |  67 ms | 14 ms |
| `load-collection-quotes`  |  61 ms |  5 ms |
| EF Core queries           |     51 |     2 |
| Spans in the trace        |     53 |     4 |

Both traces are the 5th warm request after startup, against local SQLite.
SQLite runs in-process, so each round trip is cheap. Against Azure SQL, each
of the 50 round trips would add network latency (often 1–5 ms), so the gap
would be much wider.

## 1. Before trace: N+1

Jaeger trace `5ca5533`: **66.8 ms, 53 spans**.

![Jaeger trace before the fix: 50 sequential EF Core queries under load-collection-quotes](docs/before-n-plus-1.png)

```
GET /api/collections/{id:int}     ASP.NET Core   66.8 ms
├── main                          EF Core         0.5 ms   SELECT Collections + CollectionItems
└── load-collection-quotes        QuotesApi      61.2 ms   collection.item_count=50
    ├── main                      EF Core         0.3 ms   SELECT ... FROM "Quotes" WHERE "Id" = @id
    ├── main                      EF Core         0.3 ms   SELECT ... FROM "Quotes" WHERE "Id" = @id
    │   ... 47 more, one after another ...
    └── main                      EF Core         0.5 ms   SELECT ... FROM "Quotes" WHERE "Id" = @id
```

What gave it away was the staircase: the number of child spans equals
`collection.item_count`, they all have the same `db.statement`, and each one
starts after the previous one ends.

## 2. Diagnosis note

> This trace showed the slow span was `load-collection-quotes` (61 ms of the
> request's 67 ms) because it ran 50 sequential EF Core queries,
> `SELECT … FROM "Quotes" WHERE "Id" = @id`, one per collection item: an N+1.
> No single query was slow (0.25–1.2 ms each). The cost was 50 round trips
> run one after another, each paying for command setup, execution and
> materialization, so the latency grows with the size of the collection. I'd
> fix it by loading all the quotes in one query, `WHERE "Id" IN (…)`, and
> matching them to the items in memory. That makes 2 queries per request,
> whatever the collection size.

## 3. Fix commit: [`7f0b9fb`](https://github.com/thinkbridge-rnd/tushar28/commit/7f0b9fb)

*Fix N+1 in GET /api/collections/{id}: load quotes in one query*

`QuotesApi/Repositories/QuoteRepository.cs` gets a new method:

```csharp
public async Task<List<Quote>> GetByIdsAsync(
    IReadOnlyCollection<int> ids,
    CancellationToken cancellationToken)
{
    // One round trip: WHERE "Id" IN (...), however many ids there are.
    return await _context.Quotes
        .AsNoTracking()
        .Where(q => ids.Contains(q.Id))
        .ToListAsync(cancellationToken);
}
```

`QuotesApi/Extensions/CollectionEndpointExtensions.cs` uses it:

```diff
-            var quotes = new List<CollectionQuoteResponse>();
-
-            foreach (var item in collection.Items.OrderBy(x => x.AddedAt))
-            {
-                var quote = await quoteRepository.GetByIdAsync(
-                    item.QuoteId,
-                    cancellationToken
-                );
-
-                if (quote is null)
-                    continue;
-
-                quotes.Add(new CollectionQuoteResponse(
-                    quote.Id, quote.Author, quote.Text, item.AddedAt));
-            }
+            var quoteIds = collection.Items
+                .Select(x => x.QuoteId)
+                .ToList();
+
+            var quotesById = (await quoteRepository.GetByIdsAsync(
+                    quoteIds,
+                    cancellationToken
+                ))
+                .ToDictionary(x => x.Id);
+
+            var quotes = collection.Items
+                .OrderBy(x => x.AddedAt)
+                .Where(item => quotesById.ContainsKey(item.QuoteId))
+                .Select(item =>
+                {
+                    var quote = quotesById[item.QuoteId];
+
+                    return new CollectionQuoteResponse(
+                        quote.Id, quote.Author, quote.Text, item.AddedAt);
+                })
+                .ToList();
```

The response does not change: same quotes, in the same order (the order they
were added).

### A test that keeps it fixed

`Quotes.Tests.Integration/Tracing/CollectionQueryCountTests.cs` checks the
same evidence the trace gave. For a 20-item collection, there must be exactly
**one** EF Core span directly under `load-collection-quotes`. On the old code
it finds 20 and fails.

The test counts only direct children. Each test host running in parallel has
its own EF Core instrumentation, and each one records the same query again,
nested under the first span. A total count would change from run to run.

## 4. After trace: one query

Same request, same collection. Jaeger trace `b1ecff4`: **14.4 ms, 4 spans**.

![Jaeger trace after the fix: one EF Core query under load-collection-quotes](docs/after-single-query.png)

```
GET /api/collections/{id:int}     ASP.NET Core   14.4 ms
├── main                          EF Core         1.3 ms   SELECT Collections + CollectionItems
└── load-collection-quotes        QuotesApi       5.2 ms   collection.item_count=50
    └── main                      EF Core         2.5 ms   SELECT ... FROM "Quotes" WHERE "Id" IN (@ids1, ..., @ids50)
```

The 50-step staircase is now a single span, and `load-collection-quotes`
drops from 61 ms to 5 ms.

## Bonus: KQL to find similar slow endpoints in App Insights

**Slow endpoints**: p95 duration per route over the last 24 h. This uses the
same `requests` table as the Day 4 alert.

```kusto
requests
| where timestamp > ago(24h)
| summarize
    calls = count(),
    p50_ms = percentile(duration, 50),
    p95_ms = percentile(duration, 95)
    by operation_Name
| where p95_ms > 500
| order by p95_ms desc
```

**Likely N+1s**: routes that make many database calls per request. This
finds the bug above even when it isn't slow *yet*. With 50 items on local
SQLite it was only 67 ms, but 51 queries.

```kusto
let window = ago(24h);
requests
| where timestamp > window
| project operation_Id, operation_Name, request_ms = duration
| join kind=inner (
    dependencies
    | where timestamp > window
    // SQL Server shows up as "SQL". Run `dependencies | distinct type`
    // to see what your provider is called.
    | where type in~ ("SQL", "sqlite")
    | summarize db_calls = count(), db_ms = sum(duration) by operation_Id
  ) on operation_Id
| summarize
    calls = count(),
    avg_db_calls = avg(db_calls),
    max_db_calls = max(db_calls),
    p95_ms = percentile(request_ms, 95)
    by operation_Name
| where avg_db_calls > 10
| order by avg_db_calls desc
```

Before the fix, `GET /api/collections/{id:int}` would show `max_db_calls = 51`
for the demo collection. After it, the route drops out of the results (2 calls).

### Testing the KQL without an Azure subscription

[`docs/kql-test.kql`](docs/kql-test.kql) holds the real Jaeger traces from
this exercise, shaped like the App Insights `requests` and `dependencies`
tables, with both queries above below them unchanged. Paste it into
[Azure Data Explorer](https://dataexplorer.azure.com) (free, Microsoft account
only), select all and run it. Set `fix_applied` to `false` or `true` to choose
the data:

| `fix_applied`     | Slow endpoints (p95 > 500 ms)     | Likely N+1s (> 10 DB calls)             |
| ----------------- | --------------------------------- | --------------------------------------- |
| `false` (before)  | collection endpoint, p95 ≈ 900 ms | collection endpoint, `max_db_calls = 51` |
| `true` (after)    | still listed (cold start)         | no rows                                 |

The "after" run is only 3 requests, and one of them is the 1.1 s cold start,
which sets the p95. That is why the per-request DB call count is the better
N+1 detector: it doesn't depend on how warm the app is.

## Run it locally

```bash
# Jaeger: UI at http://localhost:16686, OTLP on 4317
docker run --rm -p 16686:16686 -p 4317:4317 jaegertracing/all-in-one

cd QuotesApi
dotnet user-secrets set Jwt:SigningKey "<base64 key, 256 bits or more>"   # once
dotnet run --launch-profile http

# Hit the endpoint a few times
for i in 1 2 3 4 5; do curl -s -o /dev/null -w "%{time_total}s\n" localhost:5139/api/collections/1; done
```

In Development, startup seeds a collection called **Day 5 demo** that holds
50 quotes (`DbSeeder.SeedDemoCollectionAsync`). It is collection 1 in a fresh
database. In Jaeger, pick service `QuotesApi` and operation
`GET /api/collections/{id:int}`.

To see the "before" trace again:

```bash
git checkout 8d8a4e3 -- QuotesApi/Extensions/CollectionEndpointExtensions.cs
```

## Tests

```bash
dotnet test SlowEndpointDiagnosis.slnx
```

New in Day 5:

- `Collections/CollectionEndpointTests`: `GET /api/collections/{id}` returns
  the quotes in the order they were added, and gives 404 for an unknown id.
- `Tracing/CollectionQueryCountTests`: the N+1 regression test above.
