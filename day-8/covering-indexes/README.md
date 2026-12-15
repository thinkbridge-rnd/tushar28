# Day 8 — Covering indexes + included columns

**Exercise:** a covering index serves a query entirely from the index,
avoiding the key lookup. Take a query doing a key lookup, add an index with
INCLUDEd columns to eliminate it, and prove it from the plan. Paste the before
plan (showing the key lookup), the index with INCLUDE, the after plan (lookup
gone), and the logical-reads delta.

| Deliverable | Where |
| --- | --- |
| Before plan (key lookup) | [1. Before: the key lookup](#1-before-the-key-lookup) ([plans/before.sqlplan](plans/before.sqlplan)) |
| Index with INCLUDE | [2. The covering index](#2-the-covering-index) ([02-covering-index.sql](02-covering-index.sql)) |
| After plan (lookup gone) | [3. After: lookup gone](#3-after-lookup-gone) ([plans/after.sqlplan](plans/after.sqlplan)) |
| Logical-reads delta | [4. Logical-reads delta](#4-logical-reads-delta) |
| Screenshot steps (SSMS) | [screenshot-steps.sql](screenshot-steps.sql) |

**Database:** Azure SQL `IndexPerformanceDb`, the same `dbo.Orders` table as
[clustered-vs-nonclustered](../clustered-vs-nonclustered/): 1,000,000 orders,
50,000 customers with about 20 orders each. The starting indexes are the
clustered index `CIX_Orders_OrderId` and the narrow non-clustered index
`IX_Orders_CustomerId` (`CustomerId` only)
([00-prerequisites.sql](00-prerequisites.sql)).

## 1. Before: the key lookup

The query asks for one customer's orders, with three columns that the
`CustomerId` index doesn't hold:

```sql
SET STATISTICS IO ON;

SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [CustomerId] = 4242;
```

![Before: actual plan with Index Seek on IX_Orders_CustomerId and a Key Lookup on CIX_Orders_OrderId, joined by Nested Loops](screenshots/1-before-key-lookup.png)

Actual plan, run against Azure SQL `IndexPerformanceDb` on 2026-12-15. The
per-operator numbers are the plan's own runtime counters:

| Operator | Index | Actual rows | Executions | Logical reads |
| --- | --- | ---: | ---: | ---: |
| Nested Loops (Inner Join) | | 20 | 1 | |
| Index Seek | `IX_Orders_CustomerId` | 20 | 1 | 3 |
| **Key Lookup (Clustered)** | `CIX_Orders_OrderId` | 20 | **20** | **60** |

How it works:

- **The Index Seek** finds the customer's 20 rows in `IX_Orders_CustomerId`.
  Its rows hold only `CustomerId` and the clustered key `OrderId`.
- **The Key Lookup** then goes back to the clustered index once for each row
  to fetch `OrderDate`, `Amount` and `Status`. It runs 20 times, and each run
  walks the 3-level clustered B-tree, so 20 × 3 = 60 reads.
- **The Nested Loops** joins the two: for every row from the seek, it does one
  lookup. The lookup is 95% of the plan's estimated cost, and 60 of the
  query's 63 reads.

## 2. The covering index

```sql
CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId_Covering]
    ON [dbo].[Orders] ([CustomerId])
    INCLUDE ([OrderDate], [Amount], [Status]);
```

How it works:

- **Same key, extra columns.** `CustomerId` is still the only key column, so
  the seek works exactly as before. `INCLUDE` adds `OrderDate`, `Amount` and
  `Status` to the leaf level only. They aren't part of the key, so they don't
  change the sort order or count towards the key's 900-byte limit.
- **`OrderId` isn't listed** because it's the clustered key, which every
  non-clustered index row already carries. Every column the query selects is
  now in the index, so the index *covers* the query.
- **Why `INCLUDE` and not more key columns:** the query filters only on
  `CustomerId`. Putting the other columns in the key would make the upper
  levels of the B-tree wider for no benefit, because nothing seeks or sorts
  on them.
- In production you would widen the existing index in place with
  `WITH (DROP_EXISTING = ON)` rather than keep two indexes with the same key.
  Here the narrow index is kept so the before state can be re-run (see
  [02-covering-index.sql](02-covering-index.sql)).

## 3. After: lookup gone

Same query, with the covering index in place:

![After: actual plan with a single Index Seek on IX_Orders_CustomerId_Covering and no Key Lookup](screenshots/2-after-covering.png)

| Operator | Index | Actual rows | Executions | Logical reads |
| --- | --- | ---: | ---: | ---: |
| Index Seek | `IX_Orders_CustomerId_Covering` | 20 | 1 | 4 |

What to look for:

- **The Key Lookup and the Nested Loops are gone.** The plan is one Index Seek
  feeding the SELECT. The optimizer chose the covering index on its own,
  without a hint, because it answers the query without going back to the
  table.
- **4 reads, not 3.** The seek walks the 3 B-tree levels, and the customer's
  20 rows continue onto a second leaf page, which costs 1 more read.

## 4. Logical-reads delta

From `SET STATISTICS IO ON` (table `[dbo].[Orders]`):

| | Plan | Logical reads |
| --- | --- | ---: |
| Before | Index Seek + Key Lookup × 20 | 63 |
| After | Index Seek only | **4** |
| **Delta** | | **−59 (−94%)** |

What to look for:

- **The saving is the lookups.** Before, it took 3 reads to find the rows and
  60 to fetch their columns. The covering index fetches the columns during
  the seek.
- **The saving grows with the rows returned.** Each matching row costs about
  3 lookup reads without the covering index, and almost nothing with it. With
  a few hundred matches, a lookup plan would cost more than scanning all
  5,587 pages, and the optimizer would switch to a full scan. A covering index
  keeps it a seek.
- **The cost is size and writes.** The covering index has 5,199 leaf pages
  (40 bytes per row), against 2,228 (16 bytes per row) for the narrow
  `CustomerId` index. That's 2.3× the size, nearly as big as the clustered
  index (5,587 pages). Every insert, and every update to `OrderDate`, `Amount`
  or `Status`, now also writes to this index. So include only the columns
  that hot queries actually select.
