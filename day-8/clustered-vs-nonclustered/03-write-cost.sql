-- Day 8: the write-side tax. Insert the same 10,000 new orders into
--   (a) a heap copy of Orders with no indexes, and
--   (b) dbo.Orders with all three indexes,
-- and compare logical reads, CPU time and transaction-log bytes.
-- Each insert runs in a transaction that is rolled back, so dbo.Orders stays
-- at 1,000,000 rows and the script can be re-run. Run after 02-indexes.sql.

DROP TABLE IF EXISTS [dbo].[Orders_NoIndex];
SELECT * INTO [dbo].[Orders_NoIndex] FROM [dbo].[Orders];   -- heap copy, 1M rows
GO

DROP TABLE IF EXISTS #NewOrders;
WITH [n] AS (
    SELECT TOP (10000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS [n]
    FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b
)
SELECT
    CAST((([n] * 7919) % 50000) + 1 AS int)                    AS [CustomerId],
    DATEADD(DAY, -CAST([n] % 1825 AS int), CAST('2026-12-15' AS date)) AS [OrderDate],
    CAST((([n] * 37) % 100000) / 100.0 AS decimal(10,2))       AS [Amount],
    CAST(CHOOSE(([n] % 4) + 1, 'Pending', 'Shipped', 'Completed', 'Cancelled') AS varchar(20)) AS [Status]
INTO #NewOrders
FROM [n];
GO

SET STATISTICS IO, TIME ON;
GO

-- (a) heap, no indexes
BEGIN TRAN;
INSERT INTO [dbo].[Orders_NoIndex] ([CustomerId], [OrderDate], [Amount], [Status])
SELECT [CustomerId], [OrderDate], [Amount], [Status] FROM #NewOrders;
SELECT 'heap, no indexes' AS [Target], [database_transaction_log_bytes_used] AS [LogBytes]
FROM sys.dm_tran_database_transactions
WHERE [transaction_id] = CURRENT_TRANSACTION_ID() AND [database_id] = DB_ID();
ROLLBACK;
GO

-- (b) clustered + 2 non-clustered
BEGIN TRAN;
INSERT INTO [dbo].[Orders] ([CustomerId], [OrderDate], [Amount], [Status])
SELECT [CustomerId], [OrderDate], [Amount], [Status] FROM #NewOrders;
SELECT 'clustered + 2 non-clustered' AS [Target], [database_transaction_log_bytes_used] AS [LogBytes]
FROM sys.dm_tran_database_transactions
WHERE [transaction_id] = CURRENT_TRANSACTION_ID() AND [database_id] = DB_ID();
ROLLBACK;
GO

SET STATISTICS IO, TIME OFF;
GO

-- Storage cost: pages per index (the heap copy is just the data).
SELECT OBJECT_NAME(ps.[object_id]) AS [Table], ISNULL(i.[name], '(heap)') AS [Index],
       i.[type_desc] AS [Type], ps.[used_page_count] AS [Pages],
       CAST(ps.[used_page_count] * 8 / 1024.0 AS decimal(6,1)) AS [MB]
FROM sys.dm_db_partition_stats AS ps
JOIN sys.indexes AS i ON i.[object_id] = ps.[object_id] AND i.[index_id] = ps.[index_id]
WHERE ps.[object_id] IN (OBJECT_ID(N'dbo.Orders'), OBJECT_ID(N'dbo.Orders_NoIndex'))
ORDER BY ps.[object_id], i.[index_id];

DROP TABLE [dbo].[Orders_NoIndex];
GO

-- Page splits: ROLLBACK removes the rows but not the splits they caused.
-- The clustered index (ever-increasing IDENTITY key) only appends at the end;
-- the non-clustered indexes take inserts in the middle of full pages.
SELECT i.[name] AS [Index], s.[page_count] AS [LeafPages],
       CAST(s.[avg_page_space_used_in_percent] AS decimal(5,1)) AS [PctFull],
       CAST(s.[avg_fragmentation_in_percent] AS decimal(5,1)) AS [PctFragmented]
FROM sys.dm_db_index_physical_stats(DB_ID(), OBJECT_ID(N'dbo.Orders'), NULL, NULL, 'DETAILED') AS s
JOIN sys.indexes AS i ON i.[object_id] = s.[object_id] AND i.[index_id] = s.[index_id]
WHERE s.[index_level] = 0;

-- Put the non-clustered indexes back to full, unfragmented pages.
ALTER INDEX [IX_Orders_CustomerId] ON [dbo].[Orders] REBUILD;
ALTER INDEX [IX_Orders_OrderDate]  ON [dbo].[Orders] REBUILD;
GO
