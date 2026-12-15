-- Day 8: one query per index. Run each with SET STATISTICS IO ON and the
-- actual execution plan (SSMS: Ctrl+M) before and after its index exists.

SET STATISTICS IO ON;
GO

-- Q1 -> CIX_Orders_OrderId (clustered). 100 consecutive orders.
SELECT [OrderId], [CustomerId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [OrderId] BETWEEN 500000 AND 500099;
GO

-- Q2 -> IX_Orders_CustomerId (non-clustered, NOT covering). One customer's
-- ~20 orders: the index finds the rows, a Key Lookup fetches the other columns.
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [CustomerId] = 4242;
GO

-- Q3 -> IX_Orders_OrderDate (non-clustered, covering via INCLUDE). One day of
-- orders (~550 rows): every column it needs is in the index, so no lookups.
-- The CAST matches the column's type, so the plan is a plain Index Seek.
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [OrderDate] = CAST('2026-06-01' AS date);
GO
