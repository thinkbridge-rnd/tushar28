-- Day 9 non-repeatable read: Session B, the WRITER. Runs at the default
-- level; only Session A's level matters. See 02-non-repeatable-read-session-a.sql.

-- Step 2 (B): deposit 500 and commit it (autocommit)
-- Under REPEATABLE READ and SERIALIZABLE this waits until A commits in Step 4.
UPDATE [isolation].[Accounts] SET [Balance] = [Balance] + 500 WHERE [AccountId] = 1;
GO
