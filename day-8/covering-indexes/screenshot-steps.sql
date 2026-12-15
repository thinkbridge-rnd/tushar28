-- Day 8 covering indexes: two screenshots for the README.
-- Run in SSMS, connected to [IndexPerformanceDb].
--
-- How to use: select ONE step (from its "STEP" line down to the next one)
-- and press F5.

---------------------------------------------------------------------------
-- STEP 0: starting state. No screenshot.
-- Removes the covering index, so the query goes back to a Key Lookup.
---------------------------------------------------------------------------
DROP INDEX IF EXISTS [IX_Orders_CustomerId_Covering] ON [dbo].[Orders];
GO

---------------------------------------------------------------------------
-- STEP 1: BEFORE. Turn "Include Actual Execution Plan" ON (Ctrl+M).
--
-- SCREENSHOT -> screenshots/1-before-key-lookup.png
--               the Execution plan tab: Index Seek (IX_Orders_CustomerId)
--               + Key Lookup (CIX_Orders_OrderId) joined by Nested Loops
---------------------------------------------------------------------------
SET STATISTICS IO ON;
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [CustomerId] = 4242;
GO

---------------------------------------------------------------------------
-- STEP 2: create the covering index. No screenshot.
---------------------------------------------------------------------------
CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId_Covering]
    ON [dbo].[Orders] ([CustomerId])
    INCLUDE ([OrderDate], [Amount], [Status]);
GO

---------------------------------------------------------------------------
-- STEP 3: AFTER. Keep the actual plan ON.
--
-- SCREENSHOT -> screenshots/2-after-covering.png
--               the Execution plan tab: a single Index Seek
--               (IX_Orders_CustomerId_Covering), no Key Lookup
--
-- The Messages tab of steps 1 and 3 shows the logical-reads delta
-- (expect 63 before, 3 after).
---------------------------------------------------------------------------
SET STATISTICS IO ON;
SELECT [OrderId], [OrderDate], [Amount], [Status]
FROM [dbo].[Orders]
WHERE [CustomerId] = 4242;
GO
