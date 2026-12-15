-- Day 8: put dbo.Orders back to the no-index HEAP baseline, so the whole
-- exercise can be run again from scratch. Dropping the clustered index turns
-- the table back into a heap; the rows are kept.

DROP INDEX IF EXISTS [IX_Orders_OrderDate]  ON [dbo].[Orders];
DROP INDEX IF EXISTS [IX_Orders_CustomerId] ON [dbo].[Orders];
DROP INDEX IF EXISTS [CIX_Orders_OrderId]   ON [dbo].[Orders];
DROP TABLE IF EXISTS [dbo].[Orders_NoIndex];
GO
