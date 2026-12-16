-- Day 9 deadlock: the test table. Also resets the data, so run it before
-- each demo. Safe to re-run (close or commit both sessions first).
--
-- Database: Azure SQL [IndexPerformanceDb]. The table lives in its own
-- [deadlock] schema, away from dbo.Orders and isolation.Accounts.
-- Two accounts are all a two-resource deadlock needs.

IF SCHEMA_ID(N'deadlock') IS NULL EXEC (N'CREATE SCHEMA [deadlock]');
GO

DROP TABLE IF EXISTS [deadlock].[Accounts];

CREATE TABLE [deadlock].[Accounts] (
    [AccountId] int           NOT NULL CONSTRAINT [PK_DeadlockAccounts] PRIMARY KEY CLUSTERED,
    [Owner]     nvarchar(50)  NOT NULL,
    [Balance]   decimal(12,2) NOT NULL
);

INSERT INTO [deadlock].[Accounts] ([AccountId], [Owner], [Balance])
VALUES (1, N'Asha', 1000.00),
       (2, N'Ravi', 1000.00);
GO
