-- Day 9 deadlock repro: Session A transfers 100 from account 1 to account 2.
-- Open this in one SSMS window and 02-deadlock-session-b.sql in a second
-- window. Run the steps in number order, switching windows as the numbers say.
--
-- A locks account 1 first, then account 2. B does the opposite: it locks
-- account 2 first, then account 1. Each ends up waiting for the row the
-- other holds, so neither can ever finish: a deadlock.

-- Step 1 (A): start the transfer, debit account 1 (A now holds account 1)
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 100 WHERE [AccountId] = 1;
GO

-- Step 3 (A): credit account 2 (waits: B holds account 2)
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 100 WHERE [AccountId] = 2;
GO

-- Step 5 (A): finish the transfer (if A was the victim, there's nothing to commit)
IF @@TRANCOUNT > 0 COMMIT TRANSACTION;
GO
