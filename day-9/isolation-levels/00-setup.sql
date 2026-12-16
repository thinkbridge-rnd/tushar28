-- Day 9 isolation levels: the test table. Also resets the data, so run it
-- before each demo. Safe to re-run (close or commit both sessions first).
--
-- Database: Azure SQL [IndexPerformanceDb]. The table lives in its own
-- [isolation] schema, so dbo.Orders from Day 8 is untouched.
--
-- IX_Accounts_Branch gives SERIALIZABLE a key range to lock on Branch, which
-- is what stops the phantom insert in 03-phantom-read-*.

IF SCHEMA_ID(N'isolation') IS NULL EXEC (N'CREATE SCHEMA [isolation]');
GO

DROP TABLE IF EXISTS [isolation].[Accounts];

CREATE TABLE [isolation].[Accounts] (
    [AccountId] int           NOT NULL CONSTRAINT [PK_Accounts] PRIMARY KEY CLUSTERED,
    [Owner]     nvarchar(50)  NOT NULL,
    [Branch]    nvarchar(20)  NOT NULL,
    [Balance]   decimal(12,2) NOT NULL
);

CREATE NONCLUSTERED INDEX [IX_Accounts_Branch]
    ON [isolation].[Accounts] ([Branch]) INCLUDE ([Balance]);

INSERT INTO [isolation].[Accounts] ([AccountId], [Owner], [Branch], [Balance])
VALUES (1, N'Asha',  N'Pune',   1000.00),
       (2, N'Ravi',  N'Pune',   2500.00),
       (3, N'Meera', N'Mumbai', 1800.00),
       (4, N'Kabir', N'Mumbai', 3200.00);
GO
