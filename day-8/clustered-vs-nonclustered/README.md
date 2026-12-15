# Day 8 — Clustered vs non-clustered indexes

**Exercise:** indexes are the single biggest lever on read performance, and a
tax on writes. Create a clustered index and two non-clustered indexes on a
table with ~100k rows (generate the data). Use `SET STATISTICS IO ON` and the
actual execution plan. Paste the index DDL, a query that uses each, and the
logical reads before and after each index, plus one line on the write-side
cost you observed.

| Deliverable | Where |
| --- | --- |
| Index DDL | [1. Index DDL](#1-index-ddl) ([02-indexes.sql](02-indexes.sql)) |
| A query that uses each index | [2. A query that uses each index](#2-a-query-that-uses-each-index) ([01-queries.sql](01-queries.sql)) |
| Logical reads before and after | [3. Logical reads before and after](#3-logical-reads-before-and-after) |
| Write-side cost | [4. Write-side cost](#4-write-side-cost) ([03-write-cost.sql](03-write-cost.sql)) |
| Screenshots (SSMS script) | [screenshot-steps.sql](screenshot-steps.sql) |

**Database:** Azure SQL `IndexPerformanceDb`. The `dbo.Orders` table
(`OrderId`, `CustomerId`, `OrderDate`, `Amount`, `Status`) holds 1,000,000
generated orders from 50,000 customers, about 20 orders each. Its order dates
run over 5 years, about 550 orders a day. It starts as a **heap**: no primary
key and no indexes, 7,300 pages. Schema and data checks:
[00-schema.sql](00-schema.sql).

## 1. Index DDL

```sql
-- Clustered: the table itself becomes a B-tree sorted by OrderId
CREATE UNIQUE CLUSTERED INDEX [CIX_Orders_OrderId]
    ON [dbo].[Orders] ([OrderId]);

-- Non-clustered: a separate B-tree of CustomerId -> OrderId
CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId]
    ON [dbo].[Orders] ([CustomerId]);

-- Non-clustered, covering: Amount and Status copied into the leaf level
CREATE NONCLUSTERED INDEX [IX_Orders_OrderDate]
    ON [dbo].[Orders] ([OrderDate])
    INCLUDE ([Amount], [Status]);
```

How it works:

- **`CIX_Orders_OrderId`** stores the rows themselves in `OrderId` order.
  A table can only have one clustered index, because the index *is* the
  table. `UNIQUE` saves SQL Server from adding a hidden 4-byte uniquifier to
  each row, and an ever-increasing `IDENTITY` key means new rows always go at
  the end.
- **`IX_Orders_CustomerId`** is a separate, smaller structure holding only
  `CustomerId` and the clustered key `OrderId`. The `OrderId` is the pointer
  that a **Key Lookup** follows back to the table for any other column.
- **`IX_Orders_OrderDate`** also copies `Amount` and `Status` into its leaf
  level with `INCLUDE`. A query that needs only those columns is answered from
  the index alone, with no Key Lookup. This is called a *covering* index.

## 2. A query that uses each index

```sql
SET STATISTICS IO ON;

-- Q1 -> CIX_Orders_OrderId: 100 consecutive orders
SELECT [OrderId], [CustomerId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [OrderId] BETWEEN 500000 AND 500099;

-- Q2 -> IX_Orders_CustomerId: one customer's orders (20 rows)
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [CustomerId] = 4242;

-- Q3 -> IX_Orders_OrderDate: one day's orders (548 rows)
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [OrderDate] = CAST('2026-06-01' AS date);
```

How it works:

- Each query filters on the key of one index, so the optimizer can **seek**
  straight to the matching rows instead of scanning all of them.
- Q2 selects `OrderDate`, `Amount` and `Status`, which `IX_Orders_CustomerId`
  doesn't have, so it needs a Key Lookup per row. Q3 selects the same columns,
  but `IX_Orders_OrderDate` covers them.
- The `CAST(... AS date)` in Q3 matches the column's type. With a bare string,
  SQL Server parameterizes it as `varchar` and wraps the seek in extra
  conversion operators, which give the same reads but a noisier plan.

## 3. Logical reads before and after

Run against Azure SQL `IndexPerformanceDb` on 2026-12-15. The indexes were
created one at a time, with all three queries re-run after each one.

| Index | Query | Logical reads before | Logical reads after | Actual plan before → after |
| --- | --- | ---: | ---: | --- |
| `CIX_Orders_OrderId` | Q1 | 7,300 | **3** | Table Scan → Clustered Index Seek |
| `IX_Orders_CustomerId` | Q2 | 5,601 | **63** | Clustered Index Scan → Index Seek + Key Lookup |
| `IX_Orders_OrderDate` | Q3 | 5,601 | **7** | Clustered Index Scan → Index Seek |

Logical reads from `SET STATISTICS IO ON`, with each query run just before and
just after its index is created ([screenshot-steps.sql](screenshot-steps.sql), step 1):

![SSMS Messages tab: logical reads for Q1, Q2 and Q3 before and after each index](screenshots/1-logical-reads-before-after.png)

Actual execution plans with all three indexes in place (step 2). Q3's plan
(a single Index Seek on `IX_Orders_OrderDate`) is below the visible area. It
is saved as [q3-after-3-plus-ix-orderdate.sqlplan](plans/q3-after-3-plus-ix-orderdate.sqlplan):

![SSMS actual execution plans: Clustered Index Seek for Q1, Index Seek plus Key Lookup for Q2](screenshots/2-actual-execution-plans.png)

What to look for:

- **"Before" is the state just before that index was created.** Q2 and Q3
  start at 5,601, not 7,300, because by then the clustered index had repacked
  the heap's 7,300 pages into about 5,600 full ones. They still read every
  page, as a Clustered Index Scan.
- **Q1: 7,300 → 3.** On a heap the rows are in no order, so finding 100 ids
  means reading every page. With the clustered index, the seek walks the
  B-tree (root, intermediate level, leaf) and the 100 rows sit on one leaf
  page.
- **Q2: 5,601 → 63.** The seek finds the customer's 20 entries in 3 reads,
  then each of the 20 rows needs a Key Lookup into the clustered index at
  3 reads each: 3 + 20 × 3 = 63. That's cheap for 20 rows. For a few thousand
  matching rows, the lookups would cost more than a scan and the optimizer
  would scan instead.
- **Q3: 5,601 → 7, for 548 rows.** Because the index covers the query, there
  is no Key Lookup. Without `INCLUDE`, the same query would need 548 lookups,
  about 1,650 reads, and the optimizer would most likely go back to scanning.

## 4. Write-side cost

**Inserting the same 10,000 rows took 9× the logical reads (10,073 → 90,660),
20× the transaction log (1.3 MB → 27.3 MB) and 43× the CPU (16 → 688 ms) with
the three indexes than into a heap with none.**

| Insert 10,000 rows into | Logical reads | Log bytes | CPU time |
| --- | ---: | ---: | ---: |
| Heap copy, no indexes | 10,073 | 1,343,188 | 16 ms |
| `dbo.Orders`, clustered + 2 non-clustered | 90,660 (+ 20,445 worktable) | 27,338,668 | 688 ms |

What to look for:

- **Every row is written three times,** once into each index. The plan also
  sorts the new rows once per non-clustered key, which accounts for the
  `Worktable` reads.
- **Page splits cause most of the 27 MB of log.** The clustered key only ever
  increases, so new rows are appended at the end. `CustomerId` and
  `OrderDate` values land in the middle of full pages, and each insert splits
  a page in half and logs the split. After the insert,
  `IX_Orders_CustomerId` was 99% fragmented with pages half full, and its
  size had doubled from 2,228 to 4,455 leaf pages, for only 1% more rows.
- **`ROLLBACK` removes the rows but not the splits.** The test rolls both
  inserts back, so `dbo.Orders` stays at 1,000,000 rows, then rebuilds the
  two non-clustered indexes to undo the splits.
