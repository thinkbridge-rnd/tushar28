# Day 9 — Reproduce and resolve a deadlock

**Exercise:** deadlocks are a design smell you must be able to diagnose.
Force a classic two-resource deadlock across two sessions, capture the
deadlock graph (Extended Events or trace flag 1222), then fix it with
consistent lock ordering. Paste the repro scripts, the deadlock graph (or
victim message), and the fix with one line on why it works.

| Deliverable | Where |
| --- | --- |
| Repro scripts (two sessions) | [1. The repro](#1-the-repro) ([session A](02-deadlock-session-a.sql), [session B](02-deadlock-session-b.sql)) |
| Victim message | [2. The victim message](#2-the-victim-message) |
| Deadlock graph | [3. The deadlock graph](#3-the-deadlock-graph) ([deadlock-graph.xdl](deadlock-graph.xdl), [01-capture-deadlocks.sql](01-capture-deadlocks.sql), [03-read-deadlock-graph.sql](03-read-deadlock-graph.sql)) |
| The fix + why it works | [4. The fix: consistent lock ordering](#4-the-fix-consistent-lock-ordering) ([session A](04-fixed-session-a.sql), [session B](04-fixed-session-b.sql)) |
| Evidence screenshots | [Evidence](#evidence) ([run output](screenshots/run-demo-deadlock-and-fix.png)) and [3. The deadlock graph](#3-the-deadlock-graph) ([SSMS graph](screenshots/deadlock-graph-ssms.png)) |
| Runner that reproduces all of it | [run-demo.ps1](run-demo.ps1) |
| Table and seed data | [00-setup.sql](00-setup.sql) |

**Database:** Azure SQL `IndexPerformanceDb`, the same database as Day 8 and
[isolation-levels](../isolation-levels/). The demo has its own two-row table,
`deadlock.Accounts`: Asha (account 1) and Ravi (account 2), with 1000.00
each ([00-setup.sql](00-setup.sql)).

**The scenario:** two money transfers run at the same time.

- Session A moves 100 from account 1 to account 2.
- Session B moves 50 from account 2 to account 1.

Each transfer is one transaction with two UPDATEs: debit one account, credit
the other. Both run at the default level, READ COMMITTED.

## Summary

| | Lock order | Result |
| --- | --- | --- |
| **Repro** | A: 1 → 2, B: 2 → 1 (each debits its own source account first) | Deadlock. B is killed with error 1205 and its transfer is rolled back |
| **Fix** | A: 1 → 2, B: **1 → 2** (both touch the lower AccountId first) | No deadlock. B waits about a second for A, then both transfers commit |

**Why the fix works:** a deadlock is a cycle of waits. If every transaction
takes its locks in the same order, the one that comes second waits before it
holds anything, so a cycle can't form. The worst case is that one transaction
waits for the other to finish.

## Evidence

The output of one [run-demo.ps1](run-demo.ps1) run against Azure SQL
`IndexPerformanceDb` on 2026-12-16, rendered as an image from the console
text. All the numbers in this README come from this run.

![run-demo.ps1 output: the repro ends with ERROR 1205 for Session B; the captured deadlock graph names B as the victim with two xactlocks forming a cycle; the fixed run has B blocked until A commits, balances 950/1050, and 0 deadlocks captured](screenshots/run-demo-deadlock-and-fix.png)

What to look for:

- **REPRO (red):** Session B's Step 4 fails with **ERROR 1205**, the deadlock
  victim message. A's Step 3 finishes at the same moment, because B's
  rollback released account 2.
- **Deadlock graph:** the Extended Events capture names B as the **VICTIM**.
  Its two `xactlock` lines show the cycle: each session holds the account the
  other wants.
- **FIX (green):** B is **BLOCKED** at Step 2 only until A commits at Step 4.
  Both transfers commit (950.00 / 1050.00, total still 2000), and **0**
  deadlocks were captured.

## 1. The repro

[02-deadlock-session-a.sql](02-deadlock-session-a.sql): Session A, 100 from 1 → 2

```sql
-- Step 1 (A): start the transfer, debit account 1 (A now holds account 1)
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 100 WHERE [AccountId] = 1;
GO

-- Step 3 (A): credit account 2 (waits: B holds account 2)
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 100 WHERE [AccountId] = 2;
GO

-- Step 5 (A): finish the transfer (if A was the victim, there's nothing to commit)
IF @@TRANCOUNT > 0 COMMIT TRANSACTION;
GO
```

[02-deadlock-session-b.sql](02-deadlock-session-b.sql): Session B, 50 from 2 → 1, opposite lock order

```sql
-- Step 2 (B): start the transfer, debit account 2 (B now holds account 2)
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 50 WHERE [AccountId] = 2;
GO

-- Step 4 (B): credit account 1 (waits: A holds account 1, so a cycle)
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 50 WHERE [AccountId] = 1;
GO

-- Step 6 (B): finish the transfer (if B was the victim, there's nothing to commit)
IF @@TRANCOUNT > 0 COMMIT TRANSACTION;
GO
```

What happened, from [run-demo.ps1](run-demo.ps1) against Azure SQL on
2026-12-16:

| Time | Step | Session | Result |
| ---: | --- | --- | --- |
| 0.0 s | 1: debit account 1 | A | 1 row affected. **A holds account 1** |
| 0.1 s | 2: debit account 2 | B | 1 row affected. **B holds account 2** |
| 2.1 s | 3: credit account 2 | A | **blocked**: waiting for B's lock on account 2 |
| 4.1 s | 4: credit account 1 | B | **blocked**: waiting for A's lock on account 1. That makes a cycle |
| 5.7 s | 4 | B | **Error 1205, deadlock victim.** B's transaction is rolled back |
| 5.7 s | 3 | A | 1 row affected: B's rollback released account 2 |
| 5.7 s | 5 / 6 | A / B | A commits. B has nothing left to commit |

Balances afterwards: Asha 900.00, Ravi 1100.00. A's transfer went through,
B's transfer was lost, and the total is still 2000.00.

How it works:

- After Steps 1 and 2, each session holds an exclusive lock on its own source
  account, and neither has finished its transaction.
- At Step 3, A needs account 2 and waits for B. At Step 4, B needs account 1
  and waits for A. Each is waiting for the other, and neither will ever give
  way: that's the cycle.
- SQL Server's **lock monitor** looks for cycles every few seconds. When it
  finds one, it picks a **victim**, rolls back that session's whole
  transaction, and returns error 1205. The victim is the session that's
  cheaper to roll back, unless `SET DEADLOCK_PRIORITY` says otherwise. Here
  both sessions had done one UPDATE, but B had written less to the
  transaction log (276 bytes against A's 380, see the graph), so B was picked
  in every run. With a different workload, A could be the victim instead.

## 2. The victim message

Session B, Step 4:

```text
Msg 1205, Level 13
Transaction (Process ID 55) was deadlocked on lock resources with another
process and has been chosen as the deadlock victim. Rerun the transaction.
```

## 3. The deadlock graph

**Captured with Extended Events.** Trace flag 1222 writes deadlocks to the
SQL Server error log, but Azure SQL Database doesn't allow trace flags and
has no error log you can read. So
[01-capture-deadlocks.sql](01-capture-deadlocks.sql) creates a
**database-scoped event session** that records the
`database_xml_deadlock_report` event into a ring buffer in memory:

```sql
CREATE EVENT SESSION [day9_deadlocks] ON DATABASE
    ADD EVENT sqlserver.database_xml_deadlock_report
    ADD TARGET package0.ring_buffer (SET max_events_limit = 20)
    WITH (STARTUP_STATE = OFF);

ALTER EVENT SESSION [day9_deadlocks] ON DATABASE STATE = START;
```

[03-read-deadlock-graph.sql](03-read-deadlock-graph.sql) reads it back. The
graph is saved as [deadlock-graph.xdl](deadlock-graph.xdl). In the saved
file, the login name and host name are redacted and the native stack frames
are removed.

**In SSMS** (File → Open → `deadlock-graph.xdl`):

![SSMS deadlock graph: two process ovals, spid 53 and spid 55; spid 55 is crossed out with a blue X as the deadlock victim](screenshots/deadlock-graph-ssms.png)

- **Each oval is one session.** Server process Id 53 is Session A and 55 is
  Session B.
- **The blue X marks the victim:** spid 55, Session B, the session that got
  error 1205. Owner Id 72632 and Log Used 276 match the victim's `ownerId`
  and `logused` in the XML. With equal deadlock priority, SQL Server rolls
  back the transaction that's cheapest to undo, and B had used less log
  (276 bytes against A's 380).
- **Where are the lock boxes and arrows?** Normally SSMS also draws one
  rectangle per locked resource, with arrows between them and the ovals
  showing who owns what and who waits for what. Here the resources are
  `xactlock`s, from Azure's optimized locking (explained below). This SSMS
  version doesn't draw that newer resource type, so only the ovals appear.
  The cycle is still all there in the XML's `<resource-list>`.

**The XML**, trimmed to the attributes that matter:

```xml
<deadlock>
  <victim-list>
    <victimProcess id="process2110e39a408" />
  </victim-list>
  <process-list>
    <!-- Session B: the victim -->
    <process id="process2110e39a408" spid="55" lockMode="S" waittime="3556"
             waitresource="XACT: 6:44270:0 KEY: 6:72057594055426048 (8194443284a0)"
             isolationlevel="read committed (2)" trancount="2">
      <inputbuf>
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 50 WHERE [AccountId] = 1;
      </inputbuf>
    </process>
    <!-- Session A: the survivor -->
    <process id="process2110e396c08" spid="53" lockMode="S" waittime="5563"
             waitresource="XACT: 6:44271:0 KEY: 6:72057594055426048 (61a06abd401c)"
             isolationlevel="read committed (2)" trancount="2">
      <inputbuf>
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 100 WHERE [AccountId] = 2;
      </inputbuf>
    </process>
  </process-list>
  <resource-list>
    <!-- account 1: held by A, wanted by B -->
    <xactlock xdesIdLow="44270" mode="X">
      <UnderlyingResource>
        <keylock objectname="...deadlock.Accounts" indexname="PK_DeadlockAccounts" />
      </UnderlyingResource>
      <owner-list><owner id="process2110e396c08" mode="X" /></owner-list>
      <waiter-list><waiter id="process2110e39a408" mode="S" requestType="wait" /></waiter-list>
    </xactlock>
    <!-- account 2: held by B, wanted by A -->
    <xactlock xdesIdLow="44271" mode="X">
      <UnderlyingResource>
        <keylock objectname="...deadlock.Accounts" indexname="PK_DeadlockAccounts" />
      </UnderlyingResource>
      <owner-list><owner id="process2110e39a408" mode="X" /></owner-list>
      <waiter-list><waiter id="process2110e396c08" mode="S" requestType="wait" /></waiter-list>
    </xactlock>
  </resource-list>
</deadlock>
```

How to read it:

- **victim-list** names the process that was killed: spid 55, Session B.
- **process-list** shows what each session was running when it got stuck
  (`inputbuf`) and what it was waiting for (`waitresource`). Key hash
  `8194443284a0` is account 1 and `61a06abd401c` is account 2.
- **resource-list** shows the cycle. Account 1 is held by A and wanted by B.
  Account 2 is held by B and wanted by A. Each owner is the other one's
  waiter.
- **Why `xactlock` and not `keylock`:** Azure SQL has *optimized locking*
  turned on. A writer doesn't keep an X lock on each row it changed until it
  commits. It keeps one X lock on its own transaction id (XACT), and stamps
  each row it changed with that id. Another writer that reaches a stamped row
  waits by asking for an S lock on that transaction. The cycle is the same;
  only the resource names change. On SQL Server without optimized locking,
  the same deadlock shows two `keylock` resources with X owners and X
  waiters.

## 4. The fix: consistent lock ordering

**Rule:** every transfer updates the account with the **lower AccountId
first**, whichever direction the money moves. A already did that, so
[04-fixed-session-a.sql](04-fixed-session-a.sql) is the same transfer.
Only B changes: it now credits account 1 before it debits account 2.

[04-fixed-session-b.sql](04-fixed-session-b.sql): Session B, 50 from 2 → 1, now locking 1 first

```sql
-- Step 2 (B): start the transfer, credit account 1 first (waits for A)
-- B waits here while holding nothing, so A can never be waiting on B.
BEGIN TRANSACTION;
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] + 50 WHERE [AccountId] = 1;
GO

-- Step 5 (B): debit account 2
UPDATE [deadlock].[Accounts] SET [Balance] = [Balance] - 50 WHERE [AccountId] = 2;
GO

-- Step 6 (B): commit
COMMIT TRANSACTION;
GO
```

[04-fixed-session-a.sql](04-fixed-session-a.sql): Session A, unchanged order

```sql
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
```

What happened:

| Time | Step | Session | Result |
| ---: | --- | --- | --- |
| 0.0 s | 1: debit account 1 | A | 1 row affected. **A holds account 1** |
| 2.0 s | 2: credit account 1 | B | **blocked** on account 1, *holding nothing* |
| 2.0 s | 3: credit account 2 | A | 1 row affected. Nobody holds account 2 |
| 3.1 s | 4: commit | A | A's transfer is done, and account 1 is released |
| 3.1 s | 2 | B | 1 row affected: released by A's commit |
| 3.1 s | 5, 6 | B | debit account 2, commit |

Balances afterwards: Asha 950.00, Ravi 1050.00 (−100 + 50 and +100 − 50).
**Both** transfers went through, and the Extended Events session captured
**0** new deadlocks.

**Why it works, in one line:** both sessions lock account 1 before account 2,
so whichever comes second waits *before* it holds anything. It can never be
holding a lock the other session needs, so no cycle can form.

Notes:

- **The fix turns a deadlock into ordinary blocking.** B still waits, but
  only until A commits, and nothing gets rolled back. Short transactions keep
  that wait short.
- **In application code**, put the ordering in one place, for example
  `TransferAsync(from, to)` always updating `Math.Min(from, to)` first. Then
  every caller follows the rule automatically. A single statement such as
  `UPDATE ... SET Balance = CASE ... END WHERE AccountId IN (@from, @to)`
  works too: it locks both rows in index order within one statement.
- **Still handle 1205.** Lock ordering removes *this* deadlock. Other access
  paths (other tables, indexes, escalation) can still produce new ones.
  Deadlock victims are safe to retry because their transaction was rolled
  back completely, so production code should catch 1205 and retry a few
  times.

## How to reproduce

**By hand in SSMS (two windows):**

1. Run [00-setup.sql](00-setup.sql) and
   [01-capture-deadlocks.sql](01-capture-deadlocks.sql).
2. Open [02-deadlock-session-a.sql](02-deadlock-session-a.sql) and
   [02-deadlock-session-b.sql](02-deadlock-session-b.sql) in two query
   windows. Set the database dropdown to `IndexPerformanceDb` in both.
3. Highlight one step at a time and press F5, in step-number order: 1 (A),
   2 (B), 3 (A), 4 (B).
   - After Step 3, A keeps spinning.
   - After Step 4, within about 5 seconds one window gets **Msg 1205** and
     the other window's query completes.
4. Run Steps 5 and 6, then run
   [03-read-deadlock-graph.sql](03-read-deadlock-graph.sql). Click the XML,
   save it as `.xdl`, and open it to see the graph.
5. Run [00-setup.sql](00-setup.sql) again. Then run the steps of
   [04-fixed-session-a.sql](04-fixed-session-a.sql) and
   [04-fixed-session-b.sql](04-fixed-session-b.sql) the same way, 1 to 6.
   - B spins at Step 2 until A commits at Step 4.
   - There's no 1205, and
     [03-read-deadlock-graph.sql](03-read-deadlock-graph.sql) shows no new
     graph.

**Everything automatically:**

```powershell
az login
powershell -File run-demo.ps1
```

The runner prints the step timeline for both runs, the victim, a summary of
the graph, and the final balances. It also rewrites
[deadlock-graph.xdl](deadlock-graph.xdl) with the new capture.
