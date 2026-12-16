-- Day 9 phantom read: Session B, the WRITER. Runs at the default level;
-- only Session A's level matters. See 03-phantom-read-session-a.sql.

-- Step 2 (B): open a new Pune account and commit it (autocommit)
-- Under SERIALIZABLE this waits until A commits in Step 4.
INSERT INTO [isolation].[Accounts] ([AccountId], [Owner], [Branch], [Balance])
VALUES (5, N'Neha', N'Pune', 700.00);
GO
