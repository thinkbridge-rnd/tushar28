-- Day 9 deadlock FIX: Session A, same transfer as before (100 from 1 to 2).
-- Open this and 04-fixed-session-b.sql in two windows and run the steps in
-- number order.
--
-- The fix is consistent lock ordering: every transfer touches the LOWER
-- AccountId first, whichever direction the money moves. A already did, so
-- its script is unchanged. Only B's order changes.

-- Step 1 (A): start the transfer, debit account 1 (lower id first)
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 100 WHERE [AccountId] = 1;
GO

-- Step 3 (A): credit account 2 (nobody holds it, so no wait)
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 100 WHERE [AccountId] = 2;
GO

-- Step 4 (A): commit, which releases account 1 and lets B carry on
COMMIT TRANSACTION;
GO
