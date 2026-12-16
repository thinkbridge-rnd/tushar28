-- Day 9 dirty read: Session B, the WRITER. Runs at the default level; only
-- Session A's level matters. See 01-dirty-read-session-a.sql.

-- Step 1 (B): withdraw 600 inside a transaction and leave it open
BEGIN TRANSACTION;
UPDATE [isolation].[Accounts] SET [Balance] = [Balance] - 600 WHERE [AccountId] = 1;
GO

-- Step 3 (B): change of mind: roll the withdrawal back
ROLLBACK TRANSACTION;
GO
