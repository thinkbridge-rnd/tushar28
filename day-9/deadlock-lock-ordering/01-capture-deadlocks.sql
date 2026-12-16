-- Day 9 deadlock: capture deadlock graphs with Extended Events.
--
-- Trace flag 1222 (deadlock details to the error log) isn't available in
-- Azure SQL Database, so this uses a database-scoped Extended Events session
-- instead. It records the database_xml_deadlock_report event, the full
-- deadlock graph as XML, into an in-memory ring buffer.
-- Safe to re-run: it recreates the session, which also empties the buffer.

IF EXISTS (SELECT 1 FROM sys.database_event_sessions WHERE [name] = N'day9_deadlocks')
    DROP EVENT SESSION [day9_deadlocks] ON DATABASE;
GO

CREATE EVENT SESSION [day9_deadlocks] ON DATABASE
    ADD EVENT sqlserver.database_xml_deadlock_report
    ADD TARGET package0.ring_buffer (SET max_events_limit = 20)
    WITH (STARTUP_STATE = OFF);
GO

ALTER EVENT SESSION [day9_deadlocks] ON DATABASE STATE = START;
GO
