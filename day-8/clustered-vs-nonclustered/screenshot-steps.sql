-- Day 8: two screenshots for the README. Run in SSMS, connected to [IndexPerformanceDb].
--
-- How to use: select ONE step (from its "STEP" line down to the next one) and press F5.

---------------------------------------------------------------------------
-- STEP 1: logical reads before and after each index.
-- Make sure "Include Actual Execution Plan" is OFF (Ctrl+M toggles it).
-- Takes about 1 minute: it resets the table to a heap and creates the
-- three indexes one at a time, running each query just before and just
-- after its index.
--
-- SCREENSHOT -> screenshots/1-logical-reads-before-after.png
--               the Messages tab. Expect:
--               Q1 before 7300 / after 3, Q2 before 5601 / after 63,
--               Q3 before 5601 / after 7
---------------------------------------------------------------------------
SET NOCOUNT ON;
SET STATISTICS IO OFF;
DROP INDEX IF EXISTS [IX_Orders_OrderDate]  ON [dbo].[Orders];
DROP INDEX IF EXISTS [IX_Orders_CustomerId] ON [dbo].[Orders];
DROP INDEX IF EXISTS [CIX_Orders_OrderId]   ON [dbo].[Orders];

PRINT '=== 1. CIX_Orders_OrderId (clustered) ===';
PRINT 'Q1 BEFORE (heap):';
SET STATISTICS IO ON;
SELECT [OrderId], [CustomerId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [OrderId] BETWEEN 500000 AND 500099;
SET STATISTICS IO OFF;

CREATE UNIQUE CLUSTERED INDEX [CIX_Orders_OrderId] ON [dbo].[Orders] ([OrderId]);

PRINT 'Q1 AFTER:';
SET STATISTICS IO ON;
SELECT [OrderId], [CustomerId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [OrderId] BETWEEN 500000 AND 500099;
SET STATISTICS IO OFF;

PRINT '';
PRINT '=== 2. IX_Orders_CustomerId (non-clustered) ===';
PRINT 'Q2 BEFORE:';
SET STATISTICS IO ON;
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [CustomerId] = 4242;
SET STATISTICS IO OFF;

CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId] ON [dbo].[Orders] ([CustomerId]);

PRINT 'Q2 AFTER:';
SET STATISTICS IO ON;
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [CustomerId] = 4242;
SET STATISTICS IO OFF;

PRINT '';
PRINT '=== 3. IX_Orders_OrderDate INCLUDE (Amount, Status) (non-clustered, covering) ===';
PRINT 'Q3 BEFORE:';
SET STATISTICS IO ON;
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [OrderDate] = CAST('2026-06-01' AS date);
SET STATISTICS IO OFF;

CREATE NONCLUSTERED INDEX [IX_Orders_OrderDate] ON [dbo].[Orders] ([OrderDate])
    INCLUDE ([Amount], [Status]);

PRINT 'Q3 AFTER:';
SET STATISTICS IO ON;
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [OrderDate] = CAST('2026-06-01' AS date);
SET STATISTICS IO OFF;
SET NOCOUNT OFF;
GO

---------------------------------------------------------------------------
-- STEP 2: actual execution plans with all three indexes in place.
-- Turn "Include Actual Execution Plan" ON (Ctrl+M), then run this step.
--
-- SCREENSHOT -> screenshots/2-actual-execution-plans.png
--               the Execution plan tab, showing all three queries:
--               Query 1: Clustered Index Seek  (CIX_Orders_OrderId)
--               Query 2: Index Seek (IX_Orders_CustomerId) + Key Lookup
--               Query 3: Index Seek (IX_Orders_OrderDate), no Key Lookup
---------------------------------------------------------------------------
SELECT [OrderId], [CustomerId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [OrderId] BETWEEN 500000 AND 500099;

SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [CustomerId] = 4242;

SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders] WHERE [OrderDate] = CAST('2026-06-01' AS date);
GO
