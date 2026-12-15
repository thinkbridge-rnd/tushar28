-- Day 8: the table under test, in Azure SQL database [IndexPerformanceDb]
-- (logical server sql-quotes-dev-77042e, serverless General Purpose, 1 vCore).
--
-- Created and seeded with 1,000,000 rows in SSMS before these scripts. This is
-- its definition as read back from sys.columns. It starts as a HEAP: no
-- primary key and no indexes of any kind.

CREATE TABLE [dbo].[Orders] (
    [OrderId]    bigint IDENTITY NOT NULL,
    [CustomerId] int             NOT NULL,
    [OrderDate]  date            NOT NULL,
    [Amount]     decimal(10,2)   NOT NULL,
    [Status]     varchar(20)     NOT NULL
);

-- Data shape (checked with the queries below):
--   1,000,000 rows, OrderId 1..1,000,000, 7,301 pages (HEAP)
--   50,000 customers, ~20 orders each
--   OrderDate 2021-12-17 .. 2026-12-15, ~550 orders per day
--   Status: Pending / Shipped / Completed / Cancelled, 250,000 each
SELECT COUNT_BIG(*) AS [Rows], COUNT(DISTINCT [CustomerId]) AS [Customers],
       MIN([OrderDate]) AS [FirstOrder], MAX([OrderDate]) AS [LastOrder]
FROM [dbo].[Orders];

SELECT [Status], COUNT(*) AS [Orders] FROM [dbo].[Orders] GROUP BY [Status];

SELECT i.[type_desc], SUM(ps.[used_page_count]) AS [Pages]
FROM sys.dm_db_partition_stats AS ps
JOIN sys.indexes AS i ON i.[object_id] = ps.[object_id] AND i.[index_id] = ps.[index_id]
WHERE ps.[object_id] = OBJECT_ID(N'dbo.Orders')
GROUP BY i.[type_desc];
