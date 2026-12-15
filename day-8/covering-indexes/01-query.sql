-- Day 8 covering indexes: the query under test. One customer's orders.
--
-- Before: IX_Orders_CustomerId holds only (CustomerId, OrderId), so after the
-- Index Seek, SQL Server does a Key Lookup into the clustered index for each
-- row to fetch OrderDate, Amount and Status.
-- After: IX_Orders_CustomerId_Covering carries those columns, so the Index
-- Seek alone answers the query.

SET STATISTICS IO ON;
GO

SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [CustomerId] = 4242;
GO
