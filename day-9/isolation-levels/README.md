# Day 9 — Isolation levels + the read anomalies

**Exercise:** open two sessions and reproduce a dirty read, a non-repeatable
read and a phantom read. Then show which isolation level prevents each, from
READ UNCOMMITTED up to SERIALIZABLE. Paste the two-session scripts for each
anomaly and a short table: anomaly → lowest isolation level that prevents it.

| Deliverable | Where |
| --- | --- |
| Anomaly → lowest level that prevents it | [Summary](#summary) |
| Dirty read: two-session scripts | [1. Dirty read](#1-dirty-read) ([session A](01-dirty-read-session-a.sql), [session B](01-dirty-read-session-b.sql)) |
| Non-repeatable read: two-session scripts | [2. Non-repeatable read](#2-non-repeatable-read) ([session A](02-non-repeatable-read-session-a.sql), [session B](02-non-repeatable-read-session-b.sql)) |
| Phantom read: two-session scripts | [3. Phantom read](#3-phantom-read) ([session A](03-phantom-read-session-a.sql), [session B](03-phantom-read-session-b.sql)) |
| Every anomaly at every level (runner) | [run-demo.ps1](run-demo.ps1) |
| Locks at the moment of the wait | [4. The locks behind the waits](#4-the-locks-behind-the-waits) ([04-show-locks.sql](04-show-locks.sql)) |
| Table and seed data | [00-setup.sql](00-setup.sql) |

**Database:** Azure SQL `IndexPerformanceDb`, the same database as Day 8. The
demo uses its own small table, `isolation.Accounts`, so `dbo.Orders` is
untouched ([00-setup.sql](00-setup.sql)):

| AccountId | Owner | Branch | Balance |
| ---: | --- | --- | ---: |
| 1 | Asha | Pune | 1000.00 |
| 2 | Ravi | Pune | 2500.00 |
| 3 | Meera | Mumbai | 1800.00 |
| 4 | Kabir | Mumbai | 3200.00 |

There's also a non-clustered index on `Branch` (INCLUDE `Balance`). It gives
SERIALIZABLE a key range to lock for the phantom-read demo.

**The setup in every demo:** Session A is the **reader**, and it's the only
session whose isolation level changes. Session B is the **writer** and always
runs at the default level. The steps are numbered across both scripts:
Step 1 might be in B, Step 2 in A, and so on.

## Summary

| Anomaly | What goes wrong | Lowest level that prevents it |
| --- | --- | --- |
| Dirty read | A reads B's **uncommitted** change, which B then rolls back | **READ COMMITTED** |
| Non-repeatable read | A reads the **same row** twice in one transaction and gets two committed values | **REPEATABLE READ** |
| Phantom read | A runs the **same range query** twice in one transaction and a new row appears | **SERIALIZABLE** |

Observed results: all 18 cases (3 anomalies × 6 levels) were run with
[run-demo.ps1](run-demo.ps1) against Azure SQL on 2026-12-16:

| Anomaly | READ UNCOMMITTED | READ COMMITTED (RCSI) | READ COMMITTED (locking) | REPEATABLE READ | SERIALIZABLE | SNAPSHOT |
| --- | --- | --- | --- | --- | --- | --- |
| Dirty read | ❌ occurs | ✅ versions | ✅ waits | ✅ waits | ✅ waits | ✅ versions |
| Non-repeatable read | ❌ occurs | ❌ occurs | ❌ occurs | ✅ waits | ✅ waits | ✅ versions |
| Phantom read | ❌ occurs | ❌ occurs | ❌ occurs | ❌ occurs | ✅ waits | ✅ versions |

- **✅ waits:** prevented by locking. One session is blocked until the other
  commits or rolls back.
- **✅ versions:** prevented by row versioning. Nobody waits, because the
  reader is given the last committed version of the row.

Two things about Azure SQL that the table shows:

- **READ COMMITTED doesn't block in Azure.** Azure SQL Database turns on
  `READ_COMMITTED_SNAPSHOT` (RCSI) by default. So plain READ COMMITTED reads
  the last committed version of a row instead of waiting for the writer's
  lock. That's the "RCSI" column. The "locking" column shows classic READ
  COMMITTED, as it works by default in on-premises SQL Server. The runner
  gets it by adding the `WITH (READCOMMITTEDLOCK)` table hint to Session A's
  reads. Both versions stop dirty reads, and neither stops the other two
  anomalies.
- **SNAPSHOT is the bonus column.** `ALLOW_SNAPSHOT_ISOLATION` is also on by
  default in Azure. SNAPSHOT isn't part of the four ANSI levels, but it
  prevents all three anomalies without blocking anyone. The whole transaction
  reads the data as it was when the transaction started. The cost is version
  storage, plus update conflicts (error 3960) if two snapshot transactions
  change the same row.

## 1. Dirty read

[01-dirty-read-session-a.sql](01-dirty-read-session-a.sql): the reader

```sql
-- Step 0 (A): choose the isolation level for this session
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
GO

-- Step 2 (A): read the balance while B's update is still uncommitted
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO

-- Step 4 (A): read it again after B rolled back
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO
```

[01-dirty-read-session-b.sql](01-dirty-read-session-b.sql): the writer

```sql
-- Step 1 (B): withdraw 600 inside a transaction and leave it open
BEGIN TRANSACTION;
UPDATE [isolation].[Accounts] SET [Balance] = [Balance] - 600 WHERE [AccountId] = 1;
GO

-- Step 3 (B): change of mind: roll the withdrawal back
ROLLBACK TRANSACTION;
GO
```

What Session A saw at each level:

| Session A level | Step 2: read during B's open update | Step 4: read after B's rollback | Result |
| --- | --- | --- | --- |
| READ UNCOMMITTED | **400.00** (immediately) | 1000.00 | ❌ Dirty read |
| READ COMMITTED (RCSI) | 1000.00 (immediately) | 1000.00 | ✅ Prevented |
| READ COMMITTED (locking) | blocked → 1000.00 after Step 3 | 1000.00 | ✅ Prevented |
| REPEATABLE READ | blocked → 1000.00 after Step 3 | 1000.00 | ✅ Prevented |
| SERIALIZABLE | blocked → 1000.00 after Step 3 | 1000.00 | ✅ Prevented |
| SNAPSHOT | 1000.00 (immediately) | 1000.00 | ✅ Prevented |

How it works:

- **READ UNCOMMITTED takes no shared locks** and ignores other sessions'
  locks. Step 2 sees B's in-progress balance of 400.00. B then rolls back, so
  A has read a balance that was never committed. If A had acted on it (for
  example by declining a payment for lack of funds), it would have acted on
  data that never existed.
- **READ COMMITTED (locking)** asks for a shared lock on the row. B's
  uncommitted update holds an exclusive lock on it, so A waits. As soon as B
  rolls back, A gets the lock and reads 1000.00.
- **READ COMMITTED (RCSI) and SNAPSHOT** don't wait. They read the last
  committed version of the row from the version store, which is 1000.00.
- **Lowest level that prevents it: READ COMMITTED.**

## 2. Non-repeatable read

[02-non-repeatable-read-session-a.sql](02-non-repeatable-read-session-a.sql): the reader

```sql
-- Step 0 (A): choose the isolation level for this session
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
GO

-- Step 1 (A): start a transaction and read the balance
BEGIN TRANSACTION;
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO

-- Step 3 (A): read the same row again, in the same transaction
SELECT [Balance] FROM [isolation].[Accounts] WHERE [AccountId] = 1;
GO

-- Step 4 (A): end the transaction
COMMIT TRANSACTION;
GO
```

[02-non-repeatable-read-session-b.sql](02-non-repeatable-read-session-b.sql): the writer

```sql
-- Step 2 (B): deposit 500 and commit it (autocommit)
-- Under REPEATABLE READ and SERIALIZABLE this waits until A commits in Step 4.
UPDATE [isolation].[Accounts] SET [Balance] = [Balance] + 500 WHERE [AccountId] = 1;
GO
```

What happened at each level:

| Session A level | Step 1: first read | Step 2: B's update | Step 3: second read | Result |
| --- | --- | --- | --- | --- |
| READ UNCOMMITTED | 1000.00 | commits immediately | **1500.00** | ❌ Non-repeatable read |
| READ COMMITTED (RCSI) | 1000.00 | commits immediately | **1500.00** | ❌ Non-repeatable read |
| READ COMMITTED (locking) | 1000.00 | commits immediately | **1500.00** | ❌ Non-repeatable read |
| REPEATABLE READ | 1000.00 | **blocked** until A's COMMIT (Step 4) | 1000.00 | ✅ Prevented |
| SERIALIZABLE | 1000.00 | **blocked** until A's COMMIT (Step 4) | 1000.00 | ✅ Prevented |
| SNAPSHOT | 1000.00 | commits immediately | 1000.00 | ✅ Prevented |

How it works:

- **READ COMMITTED releases its shared lock as soon as the read finishes**,
  not at the end of the transaction. Between A's two reads, nothing protects
  the row, so B commits a new balance and A's second read returns it. Both
  values were committed, so this isn't a dirty read. A just can't rely on
  reading the same value twice in one transaction.
- **REPEATABLE READ holds the shared lock until the transaction ends.** B's
  update needs an exclusive lock on that row, so it waits until A commits.
  A's second read returns 1000.00 again, and B's deposit lands after A has
  finished.
- **SNAPSHOT lets B commit straight away**, but A keeps reading the version
  that was current when its transaction started.
- **Lowest level that prevents it: REPEATABLE READ.**

## 3. Phantom read

[03-phantom-read-session-a.sql](03-phantom-read-session-a.sql): the reader

```sql
-- Step 0 (A): choose the isolation level for this session
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;
GO

-- Step 1 (A): start a transaction and total up the Pune branch
BEGIN TRANSACTION;
SELECT COUNT(*) AS [Accounts], SUM([Balance]) AS [Total]
FROM [isolation].[Accounts] WHERE [Branch] = N'Pune';
GO

-- Step 3 (A): run the same range query again, in the same transaction
SELECT COUNT(*) AS [Accounts], SUM([Balance]) AS [Total]
FROM [isolation].[Accounts] WHERE [Branch] = N'Pune';
GO

-- Step 4 (A): end the transaction
COMMIT TRANSACTION;
GO
```

[03-phantom-read-session-b.sql](03-phantom-read-session-b.sql): the writer

```sql
-- Step 2 (B): open a new Pune account and commit it (autocommit)
-- Under SERIALIZABLE this waits until A commits in Step 4.
INSERT INTO [isolation].[Accounts] ([AccountId], [Owner], [Branch], [Balance])
VALUES (5, N'Neha', N'Pune', 700.00);
GO
```

What happened at each level:

| Session A level | Step 1: first count | Step 2: B's insert | Step 3: second count | Result |
| --- | --- | --- | --- | --- |
| READ UNCOMMITTED | 2 accounts, 3500.00 | commits immediately | **3 accounts, 4200.00** | ❌ Phantom |
| READ COMMITTED (RCSI) | 2 accounts, 3500.00 | commits immediately | **3 accounts, 4200.00** | ❌ Phantom |
| READ COMMITTED (locking) | 2 accounts, 3500.00 | commits immediately | **3 accounts, 4200.00** | ❌ Phantom |
| REPEATABLE READ | 2 accounts, 3500.00 | commits immediately | **3 accounts, 4200.00** | ❌ Phantom |
| SERIALIZABLE | 2 accounts, 3500.00 | **blocked** until A's COMMIT (Step 4) | 2 accounts, 3500.00 | ✅ Prevented |
| SNAPSHOT | 2 accounts, 3500.00 | commits immediately | 2 accounts, 3500.00 | ✅ Prevented |

How it works:

- **REPEATABLE READ locks only the rows it has already read.** It holds
  shared locks on Asha's and Ravi's index keys, so nobody can change *them*.
  Neha's row is new, so there's no existing lock for B's insert to wait on.
  The insert commits, and A's second count finds a "phantom" third account.
- **SERIALIZABLE locks the range, not just the rows.** It takes key-range
  locks (`RangeS-S`) over the `Branch = 'Pune'` part of `IX_Accounts_Branch`,
  up to and including the next key. Any insert into that range has to wait
  until A commits, so A's two counts agree.
- **The index matters.** Without an index on `Branch`, SERIALIZABLE has no
  narrow range to lock. It would lock the whole scanned range of the
  clustered index instead, which blocks far more inserts than necessary.
- **Lowest level that prevents it: SERIALIZABLE.**

## 4. The locks behind the waits

Captured from `sys.dm_tran_locks` while the blocked step was waiting (run
[04-show-locks.sql](04-show-locks.sql) in a third window to see the same).
Database, metadata and object-level intent locks are left out.

**Dirty read, A at READ COMMITTED (locking), A waiting at Step 2:**

| Session | Resource | Description | Mode | Status |
| --- | --- | --- | --- | --- |
| A | XACT | `[XACT: 6:43799:0] KEY(8194443284a0)` on `PK_Accounts` | S | **WAIT** |
| B | XACT | `XACT: 6:43799:0` | X | GRANT |

The database has **optimized locking** on (`IsOptimizedLockingOn = 1`, the
default in Azure SQL). B doesn't keep an exclusive lock on the row until it
commits. It keeps one lock on its own transaction id (XACT), and the row is
stamped with that id. A's locking read sees the stamp and waits on B's
transaction.

**Non-repeatable read, A at REPEATABLE READ, B waiting at Step 2:**

| Session | Resource | Index | Description | Mode | Status |
| --- | --- | --- | --- | --- | --- |
| A | KEY | PK_Accounts | `(8194443284a0)` (account 1) | S | GRANT |
| B | KEY | PK_Accounts | `(8194443284a0)` (account 1) | X | **WAIT** |

A is still holding its shared lock on account 1 after the read. That's what
REPEATABLE READ adds, and it blocks B's exclusive lock.

**Phantom read, A at REPEATABLE READ (no wait, for comparison):**

| Session | Resource | Index | Description | Mode | Status |
| --- | --- | --- | --- | --- | --- |
| A | KEY | IX_Accounts_Branch | `(eb98e8a9c15a)` (one Pune key) | S | GRANT |
| A | KEY | IX_Accounts_Branch | `(0bacc62605e6)` (the other Pune key) | S | GRANT |

Plain `S` locks on the two existing keys only. Nothing covers the gap where a
new Pune row would go.

**Phantom read, A at SERIALIZABLE, B waiting at Step 2:**

| Session | Resource | Index | Description | Mode | Status |
| --- | --- | --- | --- | --- | --- |
| A | KEY | IX_Accounts_Branch | `(eb98e8a9c15a)` | RangeS-S | GRANT |
| A | KEY | IX_Accounts_Branch | `(0bacc62605e6)` | RangeS-S | GRANT |
| A | KEY | IX_Accounts_Branch | `(ffffffffffff)` (end of index) | RangeS-S | GRANT |
| B | KEY | IX_Accounts_Branch | `(ffffffffffff)` (end of index) | RangeI-N | **WAIT** |

The `RangeS-S` locks cover each Pune key *and the gap before it*, plus the
gap up to the end of the index (`ffffffffffff`). 'Pune' sorts after
'Mumbai', so the Pune keys are the last in the index. B's insert needs a
`RangeI-N` (insert range) lock on that last gap, which conflicts with A's
`RangeS-S`, so B waits.

## How to reproduce

**By hand in SSMS (two windows):**

1. Run [00-setup.sql](00-setup.sql). It resets the table, so run it again
   before each demo.
2. Open the anomaly's `session-a.sql` in one query window and its
   `session-b.sql` in a second window. They're separate connections, so
   they're separate sessions.
3. Select and execute one step at a time, in step-number order, switching
   windows as the numbers say. A step that "spins" in SSMS is blocked. Go on
   to the next step in the other window and it will finish.
4. Change the level in Session A's Step 0 and run it again. Close both
   windows (or commit) before running 00-setup.sql again.

**All 18 cases automatically:**

```powershell
az login
powershell -File run-demo.ps1
```

The runner opens two real connections and runs the steps of both scripts in
order. It treats a step as blocked if it hasn't finished after 3 seconds,
continues with the other session, and reports which step released it. It
then prints the summary table above.
