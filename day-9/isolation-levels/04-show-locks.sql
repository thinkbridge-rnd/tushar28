-- Day 9 isolation levels: who holds what lock, and who is waiting.
--
-- Run this in a THIRD SSMS window while one session is stuck on a step (for
-- example Step 2 of the phantom read with Session A at SERIALIZABLE). It
-- lists every lock in this database except this window's own.
--
-- What to look for:
--   request_status = WAIT   the blocked session, and the lock it wants
--   RangeS-S                SERIALIZABLE's key-range locks (stop phantoms)
--   S on KEY, GRANT         REPEATABLE READ's held shared locks
--   XACT                    optimized locking (on in Azure SQL): a writer
--                           holds one lock on its transaction id, and a
--                           locking reader waits on that instead of a row lock

SELECT l.[request_session_id]          AS [Session],
       l.[resource_type]               AS [Resource],
       COALESCE(i.[name], N'')         AS [Index],
       RTRIM(l.[resource_description]) AS [Description],
       l.[request_mode]                AS [Mode],
       l.[request_status]              AS [Status]
FROM sys.dm_tran_locks AS l
LEFT JOIN sys.partitions AS p ON p.[hobt_id] = l.[resource_associated_entity_id]
LEFT JOIN sys.indexes    AS i ON i.[object_id] = p.[object_id] AND i.[index_id] = p.[index_id]
WHERE l.[resource_database_id] = DB_ID()
  AND l.[request_session_id] <> @@SPID
  AND l.[resource_type] NOT IN (N'DATABASE', N'METADATA')
ORDER BY [Session], [Resource], [Index];
GO
