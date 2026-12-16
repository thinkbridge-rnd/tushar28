-- Day 9 deadlock FIX: Session B, same transfer as before (50 from 2 to 1),
-- but it now touches the LOWER AccountId first: it credits account 1 before
-- debiting account 2. See 04-fixed-session-a.sql.

-- Step 2 (B): start the transfer, credit account 1 first (waits for A)
-- B waits here while holding nothing, so A can never be waiting on B.
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 50 WHERE [AccountId] = 1;
GO

-- Step 5 (B): debit account 2
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 50 WHERE [AccountId] = 2;
GO

-- Step 6 (B): commit
COMMIT TRANSACTION;
GO
