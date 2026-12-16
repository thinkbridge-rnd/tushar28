-- Day 9 non-repeatable read: Session A, the READER. Open this in one SSMS
-- window and 02-non-repeatable-read-session-b.sql in a second window. Run
-- the steps in number order.
--
-- The anomaly: inside one transaction, A reads the same row twice and gets
-- two different committed values, because B updated it in between.
-- Change the level in Step 0 to see which levels prevent it.

-- Step 0 (A): choose the isolation level for this session
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
GO

-- Step 1 (A): start a transaction and read the balance
BEGIN TRANSACTION;
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO

-- Step 3 (A): read the same row again, in the same transaction
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO

-- Step 4 (A): end the transaction
COMMIT TRANSACTION;
GO
