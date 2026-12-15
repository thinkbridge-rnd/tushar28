# Day 8 runner: reproduces every number in the README against Azure SQL.
#
#   1. 04-reset.sql      -> dbo.Orders back to a HEAP (no indexes)
#   2. Q1-Q3 from 01-queries.sql (baseline)
#   3. each index from 02-indexes.sql in turn, re-running Q1-Q3 after each
#   4. 03-write-cost.sql
#
# For every query it records the STATISTICS IO message and saves the ACTUAL
# execution plan (SET STATISTICS XML ON) to plans/, openable in SSMS.
#
# Auth: Microsoft Entra via the Azure CLI (run `az login` first). Your account
# must be the server's Entra admin or a user in the database.
#
# Usage: powershell -File run-measurements.ps1

param(
    [string]$Server   = 'sql-quotes-dev-77042e.database.windows.net',
    [string]$Database = 'IndexPerformanceDb'
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$plansDir = Join-Path $here 'plans'
New-Item -ItemType Directory -Force $plansDir | Out-Null

function Split-Batches([string]$path) {
    (Get-Content -Raw $path) -split '(?m)^\s*GO\s*$' | Where-Object { $_.Trim() }
}

$token = az account get-access-token --resource https://database.windows.net/ --query accessToken -o tsv
if (-not $token) { throw 'No Entra token: run az login first.' }
# Long connect timeout: a serverless database may need ~1 minute to resume.
$conn = New-Object System.Data.SqlClient.SqlConnection "Server=tcp:$Server,1433;Database=$Database;Encrypt=True;Connect Timeout=120"
$conn.AccessToken = $token
$script:messages = New-Object System.Collections.Generic.List[string]
$conn.add_InfoMessage({ param($s, $e) foreach ($err in $e.Errors) { $script:messages.Add($err.Message) } })
$conn.Open()

function Invoke-Batch([string]$sql, [string]$planFile) {
    $script:messages.Clear()
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = $sql
    $cmd.CommandTimeout = 600
    $reader = $cmd.ExecuteReader()
    $tables = @()
    do {
        $isPlan = $reader.FieldCount -eq 1 -and $reader.GetName(0) -like '*XML Showplan*'
        $rows = @()
        while ($reader.Read()) {
            if ($isPlan) {
                if ($planFile) { [IO.File]::WriteAllText($planFile, $reader.GetString(0)) }
                $script:lastPlan = [xml]$reader.GetString(0)
            } else {
                $row = [ordered]@{}
                for ($i = 0; $i -lt $reader.FieldCount; $i++) { $row[$reader.GetName($i)] = $reader.GetValue($i) }
                $rows += [pscustomobject]$row
            }
        }
        if (-not $isPlan -and $reader.FieldCount -gt 0) { $tables += , $rows }
    } while ($reader.NextResult())
    $reader.Close()
    return , $tables
}

# Operators in plan order, e.g. "Nested Loops -> Index Seek [IX_...] -> Key Lookup [CIX_...]"
function Get-PlanShape([xml]$plan) {
    $ns = @{ sp = 'http://schemas.microsoft.com/sqlserver/2004/07/showplan' }
    $ops = Select-Xml -Xml $plan -XPath '//sp:RelOp' -Namespace $ns | ForEach-Object {
        $op = $_.Node
        $idx = ($op.ChildNodes | ForEach-Object { $_.Object } | Where-Object { $_ } | Select-Object -First 1).Index
        $name = $op.PhysicalOp
        if ($op.ChildNodes | Where-Object { $_.Lookup -eq '1' }) { $name = 'Key Lookup' }
        if ($idx) { "$name $idx" } else { $name }
    }
    ($ops | Where-Object { $_ -notmatch '^(Compute Scalar|Parallelism)' }) -join ' -> '
}

function Get-Reads {
    (($script:messages | Where-Object { $_ -match "^Table '(\[dbo\]\.)?\[?Orders\]?'" }) -join ' | ') -replace '\s+', ' ' -replace ', physical reads.*', ''
}

# ---- 1. reset to heap -------------------------------------------------------
Write-Host '== reset to heap =='
foreach ($b in Split-Batches (Join-Path $here '04-reset.sql')) { Invoke-Batch $b $null | Out-Null }

# ---- 2/3. queries before and after each index -------------------------------
$queries = Split-Batches (Join-Path $here '01-queries.sql') | Where-Object { $_.Trim() -like '-- Q*' }
$indexes = Split-Batches (Join-Path $here '02-indexes.sql') | Where-Object { $_ -match 'CREATE .*INDEX' }

$stages = @('0-heap', '1-clustered', '2-plus-ix-customer', '3-plus-ix-orderdate')
$results = @()
for ($s = 0; $s -lt $stages.Count; $s++) {
    if ($s -gt 0) {
        Write-Host "== creating index $s =="
        Invoke-Batch "SET STATISTICS IO ON; SET STATISTICS TIME ON;`n$($indexes[$s - 1])" $null | Out-Null
        foreach ($m in $script:messages) { if ($m -match "^Table '|elapsed") { Write-Host ('   ' + ($m -replace '\s+', ' ')) } }
    }
    Invoke-Batch 'SET STATISTICS TIME OFF; SET STATISTICS IO ON; SET STATISTICS XML ON;' $null | Out-Null
    for ($q = 0; $q -lt $queries.Count; $q++) {
        $planFile = Join-Path $plansDir ("q{0}-after-{1}.sqlplan" -f ($q + 1), $stages[$s])
        $t = Invoke-Batch $queries[$q] $planFile
        $results += [pscustomobject]@{
            Stage = $stages[$s]; Query = "Q$($q + 1)"; Rows = $t[0].Count
            Reads = Get-Reads; Plan = Get-PlanShape $script:lastPlan
        }
    }
    Invoke-Batch 'SET STATISTICS XML OFF;' $null | Out-Null
}
Invoke-Batch 'SET STATISTICS IO OFF;' $null | Out-Null
$results | Format-Table -AutoSize -Wrap | Out-String -Width 300 | Write-Host

# ---- 4. write cost ----------------------------------------------------------
Write-Host '== write cost =='
foreach ($b in Split-Batches (Join-Path $here '03-write-cost.sql')) {
    $t = Invoke-Batch $b $null
    foreach ($m in $script:messages) { if ($m -match "^Table '|CPU time") { Write-Host ('   ' + ($m -replace '\s+', ' ' -replace ', physical reads.*', '')) } }
    foreach ($tbl in $t) { $tbl | Format-Table -AutoSize | Out-String -Width 300 | Write-Host }
}

$conn.Close()
