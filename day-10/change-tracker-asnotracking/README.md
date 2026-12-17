# Day 10 — EF Core change tracker + AsNoTracking

**Exercise:** understand what the change tracker does for every entity you
load, and what it costs. Read the same rows with a tracking query and with
`AsNoTracking()`, and measure the difference. Paste the two query variants,
the timing/allocation difference, and one line on when you would NOT use
`AsNoTracking`.

| Deliverable | Where |
| --- | --- |
| The two query variants | [1. The two query variants](#1-the-two-query-variants) ([Program.cs](Program.cs)) |
| Timing/allocation difference | [Summary](#summary) and [2. Timing and allocation difference](#2-timing-and-allocation-difference) |
| When NOT to use `AsNoTracking` | [3. When I would NOT use AsNoTracking](#3-when-i-would-not-use-asnotracking) |
| Evidence screenshot | [Evidence](#evidence) ([program output](screenshots/output.png)) |
| Program that reproduces all of it | [Program.cs](Program.cs), [ChangeTrackerDemo.csproj](ChangeTrackerDemo.csproj) |

**Database:** Azure SQL `IndexPerformanceDb`, the same database as Day 8 and
Day 9. The program reads `dbo.Orders`, the 1,000,000-row table seeded on
Day 8, and maps it as is (`OrderId`, `CustomerId`, `OrderDate`, `Amount`,
`Status`). Nothing is written to the database.

**The setup:** an EF Core 10 console app. Each measured run uses a new
`DbContext`, so every run starts with an empty change tracker.

## Summary

Reading 10,000 rows, median of 10 runs each, after a warm-up:

| Variant | Median time | Allocated | Tracked entries |
| --- | --- | --- | --- |
| Tracking (default) | 95.4 ms | 8.93 MB | 10,000 |
| `AsNoTracking()` | 48.3 ms | 3.09 MB | 0 |
| **Difference** | **49% faster** | **65% less** | |

**When NOT to use it:** when I load entities in order to change them and
call `SaveChanges()`, because untracked entities are `Detached` and EF
silently drops the edits.

## Evidence

The output of one `dotnet run -c Release` against Azure SQL
`IndexPerformanceDb` on 2026-12-17. All the numbers in this README come from
this run.

![dotnet run output: the tracking query returns the same instance for the same key and reports Modified after an edit; AsNoTracking returns new instances, 0 tracked entries and Detached; reading 10,000 rows takes 95.4 ms / 8.93 MB tracked vs 48.3 ms / 3.09 MB with AsNoTracking](screenshots/output.png)

What to look for:

- **Section 1 (tracking):** `same instance: True` twice. The second query
  and `Find()` both hand back the object already in the tracker. After the
  edit, the state is **Modified**.
- **Section 2 (no tracking):** `same instance: False`, **0** tracked entries,
  and the state after the edit is **Detached**. A projection to an anonymous
  type is not tracked either.
- **Section 3 (10,000 rows):** 10,000 tracked entries against 0, and about
  half the time and a third of the allocations with `AsNoTracking()`.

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

How it works:

- **Identity resolution:** a tracking context keeps one instance per key.
  When a query returns a row that's already tracked, EF hands back the
  existing object instead of building a new one.
- **Snapshots:** for each tracked entity, EF also stores a copy of its
  original values. `SaveChanges()` compares the two to find what changed and
  writes an UPDATE for each `Modified` entity.
- **`AsNoTracking()`** skips both: every row becomes a new object, and EF
  forgets about it as soon as the query returns.

## 2. Timing and allocation difference

Each variant ran 10 times after a warm-up, alternating between the two so
network drift affects both equally. Allocations were measured with
`GC.GetAllocatedBytesForCurrentThread()`.

```text
== 3. Read 10,000 rows, 10 runs each (after warm-up) ==
Tracking       median    95.4 ms   min    70.4 ms   allocated   8.93 MB   tracked entries 10,000
AsNoTracking   median    48.3 ms   min    37.6 ms   allocated   3.09 MB   tracked entries 0
AsNoTracking: 49% less time, 65% less allocated
```

- **The extra 5.8 MB** is the change tracker's work: 10,000 entries, one
  original-values snapshot each, and the identity map that indexes them by
  key.
- **The times** include the network round trip to Azure SQL, so they vary
  from run to run. The allocation figures are the same on every run.

## 3. When I would NOT use AsNoTracking

I would not use `AsNoTracking()` when I load entities in order to change them
and call `SaveChanges()`: untracked entities are `Detached`, so EF silently
drops the edits, unless I `Attach` or `Update` each one again.

## How to reproduce

```powershell
az login
cd day-10/change-tracker-asnotracking
dotnet run -c Release
```

The program signs in with Microsoft Entra through the Azure CLI. To use
another server, pass it as an argument:
`dotnet run -c Release -- <server>.database.windows.net`.
