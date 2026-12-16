# Day 9 deadlock runner: reproduces every result in the README.
#
#   1. 00-setup.sql             -> reset the two accounts
#   2. 01-capture-deadlocks.sql -> (re)start the Extended Events session
#   3. 02-deadlock-session-a/b  -> REPRO: opposite lock order, one victim (1205)
#   4. 03-read-deadlock-graph   -> save the graph to deadlock-graph.xdl
#   5. 00-setup.sql + 04-fixed-session-a/b -> FIX: same lock order, no deadlock
#
# The "-- Step N (A|B)" batches of the two session scripts run in step order
# on two real connections, the way you'd switch between two SSMS windows.
# Each step runs asynchronously: if it hasn't finished after -BlockedAfterMs
# it's reported as BLOCKED, the next step runs, and the report says what
# released it.
#
# Auth: Microsoft Entra via the Azure CLI (run `az login` first).
# Usage: powershell -File run-demo.ps1

param(
    [string]$Server   = 'sql-quotes-dev-77042e.database.windows.net',
    [string]$Database = 'IndexPerformanceDb',
    [int]$BlockedAfterMs = 2000
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot

$token = az account get-access-token --resource https://database.windows.net/ --query accessToken -o tsv
if (-not $token) { throw 'No Entra token: run az login first.' }

function New-Session {
    $c = New-Object System.Data.SqlClient.SqlConnection "Server=tcp:$Server,1433;Database=$Database;Encrypt=True;Connect Timeout=120;Pooling=False;Application Name=day9-deadlock"
    $c.AccessToken = $token
    $c.Open()
    return $c
}

function Split-Batches([string]$path) {
    (Get-Content -Raw $path) -split '(?m)^\s*GO\s*$' | Where-Object { $_ -match '(?m)^\s*[A-Z]' }
}

function Invoke-File([string]$name) {
    $c = New-Session
    $rows = @()
    foreach ($b in Split-Batches (Join-Path $here $name)) {
        $cmd = $c.CreateCommand(); $cmd.CommandText = $b
        $t = New-Object System.Data.DataTable
        $t.Load($cmd.ExecuteReader())
        $rows += $t.Rows
    }
    $c.Close()
    return , $rows
}

function Get-Steps([string]$path) {
    foreach ($batch in Split-Batches $path) {
        if ($batch -match '(?m)^-- Step (\d+) \(([AB])\): (.+)$') {
            [pscustomobject]@{ Step = [int]$Matches[1]; Session = $Matches[2]; Title = $Matches[3].Trim(); Sql = $batch }
        }
    }
}

function Wait-Step($run, [int]$ms) {
    try { return $run.Task.Wait($ms) } catch { return $true }
}

function Complete-Step($run) {
    if ($run.Task.IsFaulted) {
        $err = $run.Task.Exception.InnerException
        return "ERROR $($err.Number): $($err.Message)"
    }
    $n = $run.Task.Result
    return $(if ($n -ge 0) { "$n row(s) affected" } else { 'done' })
}

# Runs both session scripts of one demo, interleaved by step number.
function Invoke-TwoSessions([string]$prefix) {
    $steps = @(Get-Steps (Join-Path $here "$prefix-session-a.sql")) + @(Get-Steps (Join-Path $here "$prefix-session-b.sql")) | Sort-Object Step
    $sessions = @{ A = New-Session; B = New-Session }
    $pending = @{}
    $log = New-Object System.Collections.Generic.List[object]
    $clock = [Diagnostics.Stopwatch]::StartNew()

    function Add-Result($run, [string]$note) {
        $log.Add([pscustomobject]@{ Step = $run.Step.Step; Session = $run.Step.Session; Title = $run.Step.Title; Result = (Complete-Step $run); Note = $note; At = $clock.Elapsed.TotalSeconds })
    }
    function Resolve-Pending([string]$except, [string]$cause, [int]$ms) {
        foreach ($s in @($pending.Keys)) {
            if ($s -ne $except -and (Wait-Step $pending[$s] $ms)) {
                $run = $pending[$s]; $pending.Remove($s); Add-Result $run $cause
            }
        }
    }

    foreach ($step in $steps) {
        if ($pending.ContainsKey($step.Session)) {
            # This session is still stuck on its previous step: wait it out.
            $run = $pending[$step.Session]; $pending.Remove($step.Session)
            if (-not (Wait-Step $run 60000)) { throw "Step $($run.Step.Step) never finished" }
            Add-Result $run 'finished while waiting'
            Resolve-Pending $step.Session 'finished while waiting' 0
        }
        $cmd = $sessions[$step.Session].CreateCommand()
        $cmd.CommandText = $step.Sql
        $cmd.CommandTimeout = 120
        $run = [pscustomobject]@{ Step = $step; Task = $cmd.ExecuteNonQueryAsync() }
        if (Wait-Step $run $BlockedAfterMs) {
            Add-Result $run ''
        } else {
            $pending[$step.Session] = $run
            $log.Add([pscustomobject]@{ Step = $step.Step; Session = $step.Session; Title = $step.Title; Result = 'BLOCKED'; Note = 'waiting for a lock'; At = $clock.Elapsed.TotalSeconds })
        }
        Resolve-Pending $step.Session "released after step $($step.Step)" 1000
    }
    Resolve-Pending '' 'finished while waiting' 60000
    $sessions.A.Close(); $sessions.B.Close()

    foreach ($l in $log) {
        $note = if ($l.Note) { "   [$($l.Note)]" } else { '' }
        Write-Host ("   {0,5:0.0}s  Step {1} ({2}) {3,-60} -> {4}{5}" -f $l.At, $l.Step, $l.Session, $l.Title, $l.Result, $note)
    }
}

function Write-Balances {
    $c = New-Session
    $cmd = $c.CreateCommand(); $cmd.CommandText = 'SELECT [AccountId], [Owner], [Balance] FROM [deadlock].[Accounts] ORDER BY [AccountId]'
    $t = New-Object System.Data.DataTable; $t.Load($cmd.ExecuteReader()); $c.Close()
    Write-Host ('   Balances: ' + (($t.Rows | ForEach-Object { "$($_.AccountId) $($_.Owner)=$($_.Balance)" }) -join ', ') + ' (total ' + ($t.Rows | Measure-Object -Property Balance -Sum).Sum + ')')
}

Write-Host '== setup + start Extended Events session =='
Invoke-File '00-setup.sql' | Out-Null
Invoke-File '01-capture-deadlocks.sql' | Out-Null
Write-Balances

Write-Host '== REPRO: A locks 1 then 2, B locks 2 then 1 =='
Invoke-TwoSessions '02-deadlock'
Write-Balances

Write-Host '== deadlock graph (Extended Events ring buffer) =='
$graph = $null
for ($i = 0; $i -lt 10 -and -not $graph; $i++) {
    $rows = Invoke-File '03-read-deadlock-graph.sql'
    if ($rows.Count -gt 0) { $graph = [xml]$rows[0].DeadlockGraph } else { Start-Sleep 2 }
}
if (-not $graph) { throw 'No deadlock graph captured' }
# Keep the graph shareable: drop who/where ran it and the native stack frames.
foreach ($p in $graph.SelectNodes('//process')) {
    foreach ($a in 'loginname', 'hostname', 'hostpid') { if ($p.HasAttribute($a)) { $p.SetAttribute($a, 'redacted') } }
    foreach ($s in @($p.SelectNodes('stackFrames'))) { [void]$p.RemoveChild($s) }
}
$xdl = Join-Path $here 'deadlock-graph.xdl'
$graph.Save($xdl)
Write-Host "   saved $xdl (captured at $($rows[0].CapturedAtUtc) UTC)"

# Which session (A or B) a process is, from the step comment in its input buffer.
function Get-Who($p) {
    $buf = $p.SelectSingleNode('inputbuf').InnerText
    if ($buf -match '-- Step (\d+) \(([AB])\)') { "Session $($Matches[2]) (spid $($p.spid), Step $($Matches[1]))" } else { "spid $($p.spid)" }
}
$victim = $graph.SelectSingleNode('//victim-list/victimProcess').id
$procs = @{}
foreach ($p in $graph.SelectNodes('//process-list/process')) {
    $procs[$p.id] = Get-Who $p
    $role = if ($p.id -eq $victim) { 'VICTIM  ' } else { 'survivor' }
    Write-Host ("   {0} {1}  waited {2} ms for {3}" -f $role, $procs[$p.id], $p.waittime, $p.waitresource)
}
foreach ($r in $graph.SelectNodes('//resource-list/*')) {
    $key = $r.SelectSingleNode('.//keylock') ; if (-not $key) { $key = $r }
    $owner = $r.SelectSingleNode('owner-list/owner'); $waiter = $r.SelectSingleNode('waiter-list/waiter')
    Write-Host ("   {0} on {1}: held by {2} ({3}), wanted by {4} ({5})" -f $r.LocalName, $key.indexname, $procs[$owner.id], $owner.mode, $procs[$waiter.id], $waiter.mode)
}

Write-Host '== FIX: both sessions lock account 1 first =='
Invoke-File '00-setup.sql' | Out-Null
$before = (Invoke-File '03-read-deadlock-graph.sql').Count
Invoke-TwoSessions '04-fixed'
Write-Balances
Start-Sleep 3
$after = (Invoke-File '03-read-deadlock-graph.sql').Count
Write-Host "   deadlocks captured during the fixed run: $($after - $before)"
