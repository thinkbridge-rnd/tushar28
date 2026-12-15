-- Day 8: the three indexes, created one at a time (re-run 01-queries.sql after each).

-- 1. Clustered: the table itself becomes a B-tree ordered by OrderId.
--    Only one per table, because it IS the data. Unique, so SQL Server does
--    not add a hidden 4-byte uniquifier to each row.
CREATE UNIQUE CLUSTERED INDEX [CIX_Orders_OrderId]
    ON [dbo].[Orders] ([OrderId]);
GO

-- 2. Non-clustered on CustomerId: a separate, much smaller B-tree of
--    (CustomerId, OrderId). The clustered key (OrderId) in each leaf row is
--    the pointer a Key Lookup follows back to the table.
CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId]
    ON [dbo].[Orders] ([CustomerId]);
GO

-- 3. Non-clustered on OrderDate, covering: Amount and Status are copied into
--    the leaf level (INCLUDE), so Q3 is answered from this index alone.
CREATE NONCLUSTERED INDEX [IX_Orders_OrderDate]
    ON [dbo].[Orders] ([OrderDate])
    INCLUDE ([Amount], [Status]);
GO
