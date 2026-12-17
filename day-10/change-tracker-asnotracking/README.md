# Day 10 — EF Core change tracker + AsNoTracking

**Exercise:** paste the two query variants, the timing/allocation difference,
and one line on when you would NOT use `AsNoTracking`.

**Setup:** EF Core 10 console app ([Program.cs](Program.cs)) reading
`dbo.Orders` in Azure SQL `IndexPerformanceDb`, the table seeded on Day 8.
Run it with `az login`, then `dotnet run -c Release`.

## 1. The two query variants

```csharp
// Tracking (the default)
db.Orders.OrderBy(o => o.OrderId).Take(10_000).ToList();

// No tracking
db.Orders.AsNoTracking().OrderBy(o => o.OrderId).Take(10_000).ToList();
```

Both send the same SQL. The only difference is what EF does with each row
after it is read. In the tracking query, every row is added to the change
tracker: an entry with a snapshot of its original values, indexed by key.

What the program prints about tracking (sections 1 and 2):

```text
== 1. Tracking query: identity resolution ==
same instance (a, b): True        <- same key, same context = same object
same instance (a, Find): True     <- Find() answered from the tracker, no SQL
tracked entries: 1
state after edit: Modified        <- SaveChanges would UPDATE it

== 2. AsNoTracking / projections: not tracked ==
same instance (a, b): False       <- a new object for every row read
tracked entries: 0
state after edit: Detached        <- SaveChanges ignores it
tracked entries after projection: 0   <- Select(new { ... }) is never tracked
```

## 2. Timing and allocation difference

Reading 10,000 rows, with a new `DbContext` for each run. After a warm-up,
each variant ran 10 times, alternating between the two. Allocations were
measured with `GC.GetAllocatedBytesForCurrentThread()`.

| Variant | Median time | Allocated | Tracked entries |
| --- | --- | --- | --- |
| Tracking | 95.4 ms | 8.93 MB | 10,000 |
| `AsNoTracking()` | 48.3 ms | 3.09 MB | 0 |
| **Difference** | **49% faster** | **65% less** | |

Raw output:

```text
== 3. Read 10,000 rows, 10 runs each (after warm-up) ==
Tracking       median    95.4 ms   min    70.4 ms   allocated   8.93 MB   tracked entries 10,000
AsNoTracking   median    48.3 ms   min    37.6 ms   allocated   3.09 MB   tracked entries 0
AsNoTracking: 49% less time, 65% less allocated
```

![Program output](screenshots/output.png)

Both times include the network round trip to Azure SQL, so the time saved
varies from run to run. The allocation figures are the same on every run.

## 3. When I would NOT use AsNoTracking

I would not use `AsNoTracking()` when I load entities in order to change them
and call `SaveChanges()`: untracked entities are `Detached`, so EF silently
drops the edits, unless I `Attach` or `Update` each one again.
