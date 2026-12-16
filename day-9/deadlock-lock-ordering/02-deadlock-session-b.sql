-- Day 9 deadlock repro: Session B transfers 50 from account 2 to account 1,
-- locking in the OPPOSITE order to Session A. See 02-deadlock-session-a.sql.

-- Step 2 (B): start the transfer, debit account 2 (B now holds account 2)
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 50 WHERE [AccountId] = 2;
GO

-- Step 4 (B): credit account 1 (waits: A holds account 1, so a cycle)
-- Within about 5 seconds SQL Server's deadlock monitor kills one session
-- with error 1205 and rolls its transaction back. The other one carries on.
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 50 WHERE [AccountId] = 1;
GO

-- Step 6 (B): finish the transfer (if B was the victim, there's nothing to commit)
IF @@TRANCOUNT > 0 COMMIT TRANSACTION;
GO
