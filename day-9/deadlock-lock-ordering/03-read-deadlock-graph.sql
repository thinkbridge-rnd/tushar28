-- Day 9 deadlock: read the captured deadlock graphs from the ring buffer.
--
-- One row per deadlock, newest first. In SSMS, click the XML in
-- [DeadlockGraph] to open it, save it with a .xdl extension, and open the
-- .xdl file to see the graphical deadlock graph (the crossed-out process is
-- the victim).

WITH [buffer] AS (
    SELECT CAST(t.[target_data] AS xml) AS [data]
    FROM sys.dm_xe_database_session_targets AS t
    JOIN sys.dm_xe_database_sessions AS s ON s.[address] = t.[event_session_address]
    WHERE s.[name] = N'day9_deadlocks' AND t.[target_name] = N'ring_buffer'
)
SELECT e.x.value('@timestamp', 'datetime2(3)')                  AS [CapturedAtUtc],
       e.x.query('(data[@name="xml_report"]/value/deadlock)[1]') AS [DeadlockGraph]
FROM [buffer]
CROSS APPLY [buffer].[data].nodes('RingBufferTarget/event[@name="database_xml_deadlock_report"]') AS e(x)
ORDER BY [CapturedAtUtc] DESC;
GO
