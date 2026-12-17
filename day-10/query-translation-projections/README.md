# Day 10 — Query translation + projections

**Exercise:** know what EF sends to the DB. Log the generated SQL
(`LogTo`/`EnableSensitiveDataLogging` in dev). Take a query that pulls whole
entities and rewrite it to `.Select(x => new Dto{...})` so the SQL only
fetches needed columns. Catch one accidental client-side evaluation. Paste
the original SQL EF generated, the projected query and its leaner SQL, and
the client-eval you caught and fixed.

| Deliverable | Where |
| --- | --- |
| SQL logging setup | [Logging the generated SQL](#logging-the-generated-sql) ([Program.cs](Program.cs)) |
| Original SQL EF generated | [1. The original query and its SQL](#1-the-original-query-and-its-sql) |
| Projected query + its leaner SQL | [2. The projected query and its leaner SQL](#2-the-projected-query-and-its-leaner-sql) |
| Client-eval caught and fixed | [3. The client-side evaluation I caught and fixed](#3-the-client-side-evaluation-i-caught-and-fixed) |
| Evidence screenshot | [Evidence](#evidence) ([SQL log](screenshots/sql-log-projection-and-client-eval.png)) |
| Program that reproduces all of it | [Program.cs](Program.cs), [QueryTranslationDemo.csproj](QueryTranslationDemo.csproj) |

**Database:** Azure SQL `IndexPerformanceDb`, the same database as Day 8,
Day 9 and [change-tracker-asnotracking](../change-tracker-asnotracking/).
The program reads `dbo.Orders`, the 1,000,000-row table seeded on Day 8.
Nothing is written to the database.

**The scenario:** a screen lists one day's orders (2026-06-01, 548 rows) and
shows only `OrderId`, `Amount` and `Status`. A second view lists only that
day's large orders, 900.00 or more. Each query result is mapped to this DTO:

```csharp
record OrderSummary(long OrderId, decimal Amount, string Status);
```

## Summary

| Query | Columns in `SELECT` | Filter in SQL | Rows sent by SQL | Rows used | Tracked |
| --- | --- | --- | --- | --- | --- |
| 1. Whole entities | 5 | date | 548 | 548 | 548 |
| 2. Projection with `Select` | **3** | date | 548 | 548 | **0** |
| 3b. Client eval (`AsEnumerable()` + C# filter) | 5 | date only | **548** | 55 | 548 |
| 3c. Fixed: filter translated to SQL | **3** | date **and amount** | **55** | 55 | 0 |

- **Projection:** `Select` before `ToList()` becomes part of the SQL, so
  `CustomerId` and `OrderDate` are never read or sent over the network.
- **Client eval:** a C# method in `Where` can't be translated. Working around
  it with `AsEnumerable()` runs without an error, but the database sends all
  548 rows and C# throws 493 away. Writing the condition as an expression EF
  can translate puts it back in the `WHERE` clause.

## Evidence

The output of one `dotnet run` against Azure SQL `IndexPerformanceDb` on
2026-12-17, rendered as an image from the console text. All the SQL and row
counts in this README come from this run.

![dotnet run output: EF logs each SQL command; whole entities select 5 columns, the projection selects 3; the C# method in Where throws "could not be translated"; the AsEnumerable version selects 5 columns with no amount filter and keeps 55 of 548 rows; the fixed query has Amount >= 900.0 in the WHERE clause and returns 55 rows](screenshots/sql-log-projection-and-client-eval.png)

What to look for:

- **1 vs 2:** the same `WHERE`, but the `SELECT` list drops from 5 columns to
  3, and tracked entities drop from 548 to 0.
- **3a (red):** EF refuses to translate `OrderRules.IsLargeOrder` and
  suggests `AsEnumerable` as one way out.
- **3b (red):** the SQL is the same as the query in step 1. There's no amount
  filter and no projection, so 548 rows come back to keep 55.
- **3c (green):** `[o].[Amount] >= 900.0` is in the `WHERE` clause, and only
  3 columns of 55 rows come back.

## Logging the generated SQL

```csharp
options
    .UseSqlServer(connectionString)
    // Log only the SQL commands, one per query (dev only).
    .LogTo(Console.WriteLine, [DbLoggerCategory.Database.Command.Name], LogLevel.Information)
    // Show parameter values in the log. Dev only: they can hold user data.
    .EnableSensitiveDataLogging();
```

- **`LogTo`** with the `Database.Command` category keeps only the
  `Executed DbCommand` entries: the SQL text, the parameters and the time
  each command took.
- **`EnableSensitiveDataLogging()`** shows parameter values, so the log says
  `@day='06/01/2026'` instead of `@day='?'`. Parameter values can be personal
  data, so this belongs in development only.

## 1. The original query and its SQL

The screen needs only `OrderId`, `Amount` and `Status`, but the query loads
whole entities and picks out those three fields in memory:

```csharp
var entities = db.Orders
    .Where(o => o.OrderDate == day)
    .ToList();
var before = entities.Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status)).ToList();
```

```sql
-- Executed DbCommand (40ms) [Parameters=[@day='06/01/2026' (DbType = Date)]]
SELECT [o].[OrderId], [o].[Amount], [o].[CustomerId], [o].[OrderDate], [o].[Status]
FROM [dbo].[Orders] AS [o]
WHERE [o].[OrderDate] = @day
-- 548 rows, all 5 columns read, 548 entities tracked
```

`ToList()` ends the part EF translates. The `Select` after it is ordinary
LINQ to Objects, so EF has to fetch every mapped column to build full
`Order` entities, and it tracks all 548 of them.

## 2. The projected query and its leaner SQL

Moving the `Select` before `ToList()` makes it part of the query, so EF
translates it to SQL:

```csharp
var after = db.Orders
    .Where(o => o.OrderDate == day)
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
```

```sql
-- Executed DbCommand (12ms) [Parameters=[@day='06/01/2026' (DbType = Date)]]
SELECT [o].[OrderId], [o].[Amount], [o].[Status]
FROM [dbo].[Orders] AS [o]
WHERE [o].[OrderDate] = @day
-- 548 rows, 3 columns read, 0 entities tracked
```

- **Only the needed columns:** `CustomerId` and `OrderDate` are no longer
  read or sent over the network.
- **No tracking:** `OrderSummary` is not an entity, so the change tracker
  has nothing to track. There's no need for `AsNoTracking()`.
- The times in the logs are single runs over the network to Azure SQL, so
  they aren't a benchmark. The gain that holds every time is the shorter
  column list and the 0 tracked entities.

## 3. The client-side evaluation I caught and fixed

The large-orders view started out using a helper method:

```csharp
public static bool IsLargeOrder(decimal amount) => amount >= LargeOrderAmount;   // 900m
```

**a. EF refuses to translate the method.** EF can't see inside a compiled C#
method, so it throws instead of guessing:

```csharp
db.Orders
    .Where(o => o.OrderDate == day && IsLargeOrder(o.Amount))
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
```

```text
The LINQ expression 'DbSet<Order>()
    .Where(o => o.OrderDate == @day && OrderRules.IsLargeOrder(o.Amount))' could not be
translated. Additional information: Translation of method 'OrderRules.IsLargeOrder'
failed. ... Either rewrite the query in a form that can be translated, or switch to
client evaluation explicitly by inserting a call to 'AsEnumerable', 'AsAsyncEnumerable',
'ToList', or 'ToListAsync'.
```

**b. The accidental client-side evaluation.** The quick way to make the error
go away is the second option it offers, `AsEnumerable()`. The query now
runs, but everything after `AsEnumerable()` runs in .NET, not in SQL:

```csharp
var clientSide = db.Orders
    .Where(o => o.OrderDate == day)
    .AsEnumerable()                        // everything after this runs in .NET
    .Where(o => IsLargeOrder(o.Amount))
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
```

```sql
-- Executed DbCommand (11ms) [Parameters=[@day='06/01/2026' (DbType = Date)]]
SELECT [o].[OrderId], [o].[Amount], [o].[CustomerId], [o].[OrderDate], [o].[Status]
FROM [dbo].[Orders] AS [o]
WHERE [o].[OrderDate] = @day
-- SQL returned all 548 orders of the day as full entities; C# kept 55
```

How I caught it: the result is correct and there's no error or warning. The
SQL log gives it away, because the amount filter and the projection are both
missing. The database sends 548 full rows, EF builds and tracks 548
entities, and C# keeps 55. Here that's 10× the rows needed. On a query
without the date filter, it would be all 1,000,000 rows.

**c. The fix.** Write the condition as an expression EF can translate, and
keep `Where` and `Select` before `ToList()`:

```csharp
var serverSide = db.Orders
    .Where(o => o.OrderDate == day && o.Amount >= LargeOrderAmount)
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
```

```sql
-- Executed DbCommand (12ms) [Parameters=[@day='06/01/2026' (DbType = Date)]]
SELECT [o].[OrderId], [o].[Amount], [o].[Status]
FROM [dbo].[Orders] AS [o]
WHERE [o].[OrderDate] = @day AND [o].[Amount] >= 900.0
-- SQL returned only the 55 matching rows, 3 columns each
```

Notes:

- **Reusing the rule:** to keep the rule in one place without breaking
  translation, it can be an expression instead of a method, for example
  `Expression<Func<Order, bool>> IsLarge = o => o.Amount >= 900m;` used as
  `.Where(IsLarge)`. EF can read an expression tree, but not a compiled
  method.
- **`const` vs variable:** `LargeOrderAmount` is a `const`, so EF writes it
  into the SQL as the literal `900.0`. A local variable would be sent as a
  parameter instead, like `@day`.
- **EF Core 3.0 and later** throw when a `Where` can't be translated, instead
  of quietly filtering in memory. Client-side evaluation now happens only
  where code asks for it: in the final `Select`, or after `AsEnumerable()` /
  `ToList()`. That's why the SQL log is the place to catch it.

## How to reproduce

```powershell
az login
cd day-10/query-translation-projections
dotnet run
```

The program signs in with Microsoft Entra through the Azure CLI and prints
each section header, the SQL EF logged and the row counts. To use another
server, pass it as an argument: `dotnet run -- <server>.database.windows.net`.
