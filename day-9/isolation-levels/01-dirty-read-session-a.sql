-- Day 9 dirty read: Session A, the READER. Open this in one SSMS window and
-- 01-dirty-read-session-b.sql in a second window. Run the steps in number
-- order, switching windows as the numbers say.
--
-- The anomaly: A reads a value that B has written but not committed. B then
-- rolls back, so A has seen a balance that never existed.
-- Change the level in Step 0 to see which levels prevent it.

-- Step 0 (A): choose the isolation level for this session
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
GO

-- Step 2 (A): read the balance while B's update is still uncommitted
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO

-- Step 4 (A): read it again after B rolled back
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO
