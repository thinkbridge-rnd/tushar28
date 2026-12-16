-- Day 9 phantom read: Session A, the READER. Open this in one SSMS window
-- and 03-phantom-read-session-b.sql in a second window. Run the steps in
-- number order.
--
-- The anomaly: inside one transaction, A runs the same range query twice and
-- a new row appears in the range, because B inserted it in between. No row A
-- already read was changed, so REPEATABLE READ does not stop this.
-- Change the level in Step 0 to see which levels prevent it.

-- Step 0 (A): choose the isolation level for this session
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;
GO

-- Step 1 (A): start a transaction and total up the Pune branch
BEGIN TRANSACTION;
SELECT COUNT(*) AS [Accounts], SUM([Balance]) AS [Total]
FROM [isolation].[Accounts] WHERE [Branch] = N'Pune';
GO

-- Step 3 (A): run the same range query again, in the same transaction
SELECT COUNT(*) AS [Accounts], SUM([Balance]) AS [Total]
FROM [isolation].[Accounts] WHERE [Branch] = N'Pune';
GO

-- Step 4 (A): end the transaction
COMMIT TRANSACTION;
GO
