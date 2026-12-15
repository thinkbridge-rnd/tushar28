-- Day 8 covering indexes: the fix.
--
-- Same key as IX_Orders_CustomerId, plus the three columns the query selects
-- as INCLUDEd columns. INCLUDE columns live only at the leaf level: they are
-- not part of the key, so they don't affect sort order or the key size limit,
-- but a query can read them without going back to the table.
-- OrderId does not need to be listed: as the clustered key it is already in
-- every non-clustered index row.

CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId_Covering]
    ON [dbo].[Orders] ([CustomerId])
    INCLUDE ([OrderDate], [Amount], [Status]);
GO

-- In production you would widen the existing index in place instead of
-- keeping two indexes with the same key (the narrow one becomes redundant):
--
-- CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId]
--     ON [dbo].[Orders] ([CustomerId])
--     INCLUDE ([OrderDate], [Amount], [Status])
--     WITH (DROP_EXISTING = ON);
