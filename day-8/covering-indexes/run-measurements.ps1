# Day 8 covering indexes runner: reproduces every number in the README.
#
#   1. 00-prerequisites.sql   -> clustered + narrow CustomerId index, no covering index
#   2. 01-query.sql           -> BEFORE: STATISTICS IO + actual plan (Key Lookup)
#   3. 02-covering-index.sql  -> create the covering index
#   4. 01-query.sql           -> AFTER: STATISTICS IO + actual plan (no Key Lookup)
#   5. index sizes
#
# Actual plans are saved to plans/ (open in SSMS). For each plan operator it
# prints actual rows, executions and logical reads from the plan's runtime info.
#
# Auth: Microsoft Entra via the Azure CLI (run `az login` first).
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
    (Get-Content -Raw $path) -split '(?m)^\s*GO\s*$' | Where-Object { $_ -match '(?m)^\s*(CREATE|DROP|IF|SELECT)' }
}

$token = az account get-access-token --resource https://database.windows.net/ --query accessToken -o tsv
if (-not $token) { throw 'No Entra token: run az login first.' }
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

# One line per plan operator: name, index, actual rows / executions / logical reads.
function Get-PlanOperators([xml]$plan) {
    $ns = New-Object Xml.XmlNamespaceManager $plan.NameTable
    $ns.AddNamespace('sp', 'http://schemas.microsoft.com/sqlserver/2004/07/showplan')
    foreach ($op in $plan.SelectNodes('//sp:RelOp', $ns)) {
        $name = $op.PhysicalOp
        $seekNode = $op.SelectSingleNode('./sp:IndexScan', $ns)
        if ($seekNode -and $seekNode.Lookup -eq '1') { $name = 'Key Lookup' }
        $obj = $op.SelectSingleNode('./sp:IndexScan/sp:Object', $ns)
        $rt = $op.SelectNodes('./sp:RunTimeInformation/sp:RunTimeCountersPerThread', $ns)
        [pscustomobject]@{
            Operator       = $name
            Index          = if ($obj) { $obj.Index } else { '' }
            ActualRows     = ($rt | Measure-Object -Property ActualRows -Sum).Sum
            Executions     = ($rt | Measure-Object -Property ActualExecutions -Sum).Sum
            LogicalReads   = ($rt | Where-Object { $_.ActualLogicalReads } | Measure-Object -Property ActualLogicalReads -Sum).Sum
        }
    }
}

function Get-Reads {
    (($script:messages | Where-Object { $_ -match "^Table '" }) -join ' | ') -replace '\s+', ' ' -replace ', physical reads.*', ''
}

$query = (Split-Batches (Join-Path $here '01-query.sql')) | Select-Object -First 1

Write-Host '== prerequisites =='
foreach ($b in Split-Batches (Join-Path $here '00-prerequisites.sql')) { Invoke-Batch $b $null | Out-Null }

foreach ($stage in 'before', 'after') {
    if ($stage -eq 'after') {
        Write-Host '== creating covering index =='
        Invoke-Batch "SET STATISTICS IO ON; SET STATISTICS TIME ON;`n$((Split-Batches (Join-Path $here '02-covering-index.sql')) | Select-Object -First 1)" $null | Out-Null
        foreach ($m in $script:messages) { if ($m -match "^Table '|elapsed") { Write-Host ('   ' + ($m -replace '\s+', ' ' -replace ', physical reads.*', '')) } }
    }
    Invoke-Batch 'SET STATISTICS TIME OFF; SET STATISTICS IO ON; SET STATISTICS XML ON;' $null | Out-Null
    $planFile = Join-Path $plansDir "$stage.sqlplan"
    $t = Invoke-Batch $query $planFile
    $reads = Get-Reads   # read before the next batch clears the messages
    Invoke-Batch 'SET STATISTICS XML OFF; SET STATISTICS IO OFF;' $null | Out-Null
    Write-Host "== $stage : $($t[0].Count) rows =="
    Write-Host ('   ' + $reads)
    Get-PlanOperators $script:lastPlan | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
}

Write-Host '== index sizes =='
$t = Invoke-Batch @"
SELECT i.[name] AS [Index], s.[index_depth] AS [Depth], s.[page_count] AS [LeafPages],
       CAST(s.[avg_record_size_in_bytes] AS decimal(6,1)) AS [AvgRowBytes]
FROM sys.dm_db_index_physical_stats(DB_ID(), OBJECT_ID(N'dbo.Orders'), NULL, NULL, 'DETAILED') AS s
JOIN sys.indexes AS i ON i.[object_id] = s.[object_id] AND i.[index_id] = s.[index_id]
WHERE s.[index_level] = 0
ORDER BY i.[index_id];
"@ $null
$t[0] | Format-Table -AutoSize | Out-String -Width 200 | Write-Host

$conn.Close()
