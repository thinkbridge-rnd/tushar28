# Day 9 isolation levels runner: reproduces every result in the README.
#
# For each anomaly (01 dirty read, 02 non-repeatable read, 03 phantom read)
# and each isolation level, it:
#   1. resets the table with 00-setup.sql,
#   2. opens two connections, Session A and Session B,
#   3. runs the "-- Step N (A|B)" batches of the two session scripts in step
#      order, the way you would by switching between two SSMS windows.
#
# Session A's level is swapped into its "Step 0" SET statement. Every step
# runs asynchronously: if it hasn't finished after -BlockedAfterMs it is
# reported as BLOCKED, the next step runs on the other session, and the
# report says which step released it.
#
# The anomaly is detected from Session A's own reads: the first and last
# result differ = the anomaly happened.
#
# Auth: Microsoft Entra via the Azure CLI (run `az login` first).
# Usage: powershell -File run-demo.ps1

param(
    [string]$Server   = 'sql-quotes-dev-77042e.database.windows.net',
    [string]$Database = 'IndexPerformanceDb',
    [int]$BlockedAfterMs = 3000
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot

$token = az account get-access-token --resource https://database.windows.net/ --query accessToken -o tsv
if (-not $token) { throw 'No Entra token: run az login first.' }

function New-Session {
    $c = New-Object System.Data.SqlClient.SqlConnection "Server=tcp:$Server,1433;Database=$Database;Encrypt=True;Connect Timeout=120;Pooling=False;Application Name=day9-isolation"
    $c.AccessToken = $token
    $c.Open()
    return $c
}

function Split-Batches([string]$path) {
    (Get-Content -Raw $path) -split '(?m)^\s*GO\s*$' | Where-Object { $_.Trim() }
}

# Each batch of a session script starts with "-- Step N (A|B): title".
function Get-Steps([string]$path) {
    foreach ($batch in Split-Batches $path) {
        if ($batch -match '(?m)^-- Step (\d+) \(([AB])\): (.+)$') {
            [pscustomobject]@{ Step = [int]$Matches[1]; Session = $Matches[2]; Title = $Matches[3].Trim(); Sql = $batch }
        }
    }
}

$levels = @(
    [pscustomobject]@{ Name = 'READ UNCOMMITTED';        Level = 'READ UNCOMMITTED'; Hint = $false }
    [pscustomobject]@{ Name = 'READ COMMITTED (RCSI)';   Level = 'READ COMMITTED';   Hint = $false }
    [pscustomobject]@{ Name = 'READ COMMITTED (locking)'; Level = 'READ COMMITTED';  Hint = $true }
    [pscustomobject]@{ Name = 'REPEATABLE READ';         Level = 'REPEATABLE READ';  Hint = $false }
    [pscustomobject]@{ Name = 'SERIALIZABLE';            Level = 'SERIALIZABLE';     Hint = $false }
    [pscustomobject]@{ Name = 'SNAPSHOT';                Level = 'SNAPSHOT';         Hint = $false }
)

$scenarios = @(
    [pscustomobject]@{ Name = 'Dirty read';          Prefix = '01-dirty-read' }
    [pscustomobject]@{ Name = 'Non-repeatable read'; Prefix = '02-non-repeatable-read' }
    [pscustomobject]@{ Name = 'Phantom read';        Prefix = '03-phantom-read' }
)

# Session A's script with the level under test. "locking" adds the
# READCOMMITTEDLOCK hint, which makes READ COMMITTED take shared locks
# even though the database has READ_COMMITTED_SNAPSHOT ON.
function Set-Level([string]$sql, $level) {
    $sql = $sql -replace 'ISOLATION LEVEL [A-Z ]+;', "ISOLATION LEVEL $($level.Level);"
    if ($level.Hint) { $sql = $sql -replace 'FROM \[isolation\]\.\[Accounts\]', 'FROM [isolation].[Accounts] WITH (READCOMMITTEDLOCK)' }
    return $sql
}

# Waits up to $ms for a step; $true once it has finished (or failed).
function Wait-Step($run, [int]$ms) {
    try { return $run.Task.Wait($ms) } catch { return $true }
}

# Reads a finished step's output: the first row of its result, or the error.
function Complete-Step($run) {
    if ($run.Task.IsFaulted) {
        $err = $run.Task.Exception.InnerException
        return "ERROR $($err.Number): $($err.Message)"
    }
    $reader = $run.Task.Result
    $out = 'done'
    do {
        if ($reader.FieldCount -gt 0 -and $reader.Read()) {
            $cols = for ($i = 0; $i -lt $reader.FieldCount; $i++) { "$($reader.GetName($i))=$($reader.GetValue($i))" }
            $out = $cols -join ', '
        }
    } while ($reader.NextResult())
    $reader.Close()
    return $out
}

function Invoke-Case($scenario, $level) {
    $setup = New-Session
    foreach ($b in Split-Batches (Join-Path $here '00-setup.sql')) {
        $cmd = $setup.CreateCommand(); $cmd.CommandText = $b; $cmd.ExecuteNonQuery() | Out-Null
    }
    $setup.Close()

    $steps = @(Get-Steps (Join-Path $here "$($scenario.Prefix)-session-a.sql")) + @(Get-Steps (Join-Path $here "$($scenario.Prefix)-session-b.sql")) |
        Sort-Object Step
    $sessions = @{ A = New-Session; B = New-Session }
    $pending = @{}
    $log = New-Object System.Collections.Generic.List[object]

    function Add-Result($run, [string]$note) {
        $log.Add([pscustomobject]@{ Step = $run.Step.Step; Session = $run.Step.Session; Title = $run.Step.Title; Result = (Complete-Step $run); Note = $note })
    }

    foreach ($step in $steps) {
        # One statement at a time per session: finish this session's blocked step first.
        if ($pending.ContainsKey($step.Session)) {
            $run = $pending[$step.Session]; $pending.Remove($step.Session)
            if (-not (Wait-Step $run 60000)) { throw "Step $($run.Step.Step) never finished" }
            Add-Result $run 'finished late'
        }
        $sql = if ($step.Session -eq 'A') { Set-Level $step.Sql $level } else { $step.Sql }
        $cmd = $sessions[$step.Session].CreateCommand()
        $cmd.CommandText = $sql
        $cmd.CommandTimeout = 120
        $run = [pscustomobject]@{ Step = $step; Task = $cmd.ExecuteReaderAsync() }

        if (Wait-Step $run $BlockedAfterMs) {
            Add-Result $run ''
        } else {
            $pending[$step.Session] = $run
            $log.Add([pscustomobject]@{ Step = $step.Step; Session = $step.Session; Title = $step.Title; Result = 'BLOCKED'; Note = 'waiting for a lock' })
        }

        # Did this step release a step blocked on the other session?
        foreach ($s in @($pending.Keys)) {
            if ($s -ne $step.Session -and (Wait-Step $pending[$s] 1000)) {
                $run = $pending[$s]; $pending.Remove($s)
                Add-Result $run "released by step $($step.Step)"
            }
        }
    }
    foreach ($s in @($pending.Keys)) { if (Wait-Step $pending[$s] 60000) { Add-Result $pending[$s] 'finished late' } }
    $sessions.A.Close(); $sessions.B.Close()

    $reads = @($log | Where-Object { $_.Session -eq 'A' -and $_.Result -match '=' })
    $happened = $reads.Count -ge 2 -and $reads[0].Result -ne $reads[-1].Result
    $blocked = @($log | Where-Object { $_.Result -eq 'BLOCKED' }).Count -gt 0
    [pscustomobject]@{
        Log     = $log
        Verdict = if ($happened) { 'OCCURS' } elseif ($blocked) { 'prevented (waits)' } else { 'prevented (versions)' }
    }
}

$matrix = foreach ($scenario in $scenarios) {
    $row = [ordered]@{ Anomaly = $scenario.Name }
    foreach ($level in $levels) {
        $case = Invoke-Case $scenario $level
        Write-Host "== $($scenario.Name) | Session A at $($level.Name) => $($case.Verdict) =="
        foreach ($l in $case.Log) {
            $note = if ($l.Note) { "   [$($l.Note)]" } else { '' }
            Write-Host ("   Step {0} ({1}) {2,-62} -> {3}{4}" -f $l.Step, $l.Session, $l.Title, $l.Result, $note)
        }
        $row[$level.Name] = $case.Verdict
    }
    [pscustomobject]$row
}

Write-Host ''
Write-Host '== Summary: does the anomaly occur when Session A runs at each level? =='
foreach ($r in $matrix) {
    Write-Host $r.Anomaly
    foreach ($level in $levels) { Write-Host ("   {0,-26} {1}" -f $level.Name, $r.($level.Name)) }
}
