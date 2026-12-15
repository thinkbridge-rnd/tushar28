-- Day 8 covering indexes: starting state.
--
-- Uses dbo.Orders in Azure SQL [IndexPerformanceDb] (1,000,000 rows) from
-- day-8/clustered-vs-nonclustered. The key-lookup query needs:
--   - the clustered index on OrderId (the lookup target), and
--   - the narrow non-clustered index on CustomerId (the seek).
-- Creates them only if missing, and removes the covering index so the
-- query starts out doing a Key Lookup. Safe to re-run.

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Orders') AND [name] = N'CIX_Orders_OrderId')
    CREATE UNIQUE CLUSTERED INDEX [CIX_Orders_OrderId] ON [dbo].[Orders] ([OrderId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'dbo.Orders') AND [name] = N'IX_Orders_CustomerId')
    CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId] ON [dbo].[Orders] ([CustomerId]);

DROP INDEX IF EXISTS [IX_Orders_CustomerId_Covering] ON [dbo].[Orders];
GO
