# Day 11 fix: capture the actual execution plans of the SQL that
# GET /api/v2/authors/with-quotes sends, plus STATISTICS IO/TIME.
#
# The SQL is EF Core's, copied from the SQL log. The "before" plans (the N+1
# statements) are in ..\..\slow-endpoint-profiling\profiling\plans.
# Writes plans\<Label>-<statement>.sqlplan (open them in SSMS) and
# plans\<Label>-statistics.txt.
#
# -Shape final      : the two statements v2 sends now (counts + CROSS APPLY)
# -Shape row-number : the single ROW_NUMBER() statement of the first attempt
#
# Usage: .\capture-plan.ps1 -Label after -Shape final

param(
    [Parameter(Mandatory)][string]$Label,
    [ValidateSet("final", "row-number")][string]$Shape = "final"
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\..\slow-endpoint-profiling\profiling\AzureSql.ps1")
$plansDir = Join-Path $PSScriptRoot "plans"
New-Item -ItemType Directory -Force $plansDir | Out-Null

$statements = [ordered]@{}
if ($Shape -eq "final") {
    $statements["1-authors-with-counts"] = @"
SELECT [a].[Id], [a].[Name], [a].[KnownFor], (
    SELECT COUNT(*)
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]) AS [QuoteCount]
FROM [Authors] AS [a]
ORDER BY [a].[Name]
"@
    $statements["2-latest-3-per-author"] = @"
SELECT [q0].[Id], [q0].[Id0], [q0].[Text], [q0].[CreatedAt]
FROM [Authors] AS [a]
CROSS APPLY (
    SELECT TOP(3) [a].[Id], [q].[Id] AS [Id0], [q].[Text], [q].[CreatedAt]
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]
    ORDER BY [q].[CreatedAt] DESC
) AS [q0]
"@
}
else {
    $statements["single-query"] = @"
SELECT [a].[Id], [a].[Name], [a].[KnownFor], (
    SELECT COUNT(*)
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]), [q2].[Id], [q2].[Text], [q2].[CreatedAt]
FROM [Authors] AS [a]
LEFT JOIN (
    SELECT [q1].[Id], [q1].[Text], [q1].[CreatedAt], [q1].[AuthorId]
    FROM (
        SELECT [q0].[Id], [q0].[Text], [q0].[CreatedAt], [q0].[AuthorId], ROW_NUMBER() OVER(PARTITION BY [q0].[AuthorId] ORDER BY [q0].[CreatedAt] DESC) AS [row]
        FROM [Quotes] AS [q0]
    ) AS [q1]
    WHERE [q1].[row] <= 3
) AS [q2] ON [a].[Id] = [q2].[AuthorId]
ORDER BY [a].[Name], [a].[Id], [q2].[AuthorId], [q2].[CreatedAt] DESC
"@
}

$connection = New-AzureSqlConnection
$statistics = New-Object System.Collections.Generic.List[string]
$connection.add_InfoMessage({ param($s, $e) $statistics.Add($e.Message) })

$set = $connection.CreateCommand()
$set.CommandText = "SET STATISTICS IO ON; SET STATISTICS TIME ON; SET STATISTICS XML ON;"
[void]$set.ExecuteNonQuery()

foreach ($name in $statements.Keys) {
    $statistics.Add("==== $name ====")
    $command = $connection.CreateCommand()
    $command.CommandText = $statements[$name]
    $command.CommandTimeout = 120
    $reader = $command.ExecuteReader()
    $rows = 0
    while ($reader.Read()) { $rows++ }

    # With STATISTICS XML ON, the actual plan arrives as one more result set.
    $plan = $null
    while ($reader.NextResult()) {
        if ($reader.Read() -and $reader.GetName(0) -like "Microsoft SQL Server*XML Showplan") {
            $plan = $reader.GetString(0)
        }
    }
    $reader.Close()

    $planPath = Join-Path $plansDir "$Label-$name.sqlplan"
    [IO.File]::WriteAllText($planPath, $plan)

    $xml = [xml]$plan
    $ns = New-Object System.Xml.XmlNamespaceManager($xml.NameTable)
    $ns.AddNamespace("sp", "http://schemas.microsoft.com/sqlserver/2004/07/showplan")

    Write-Host ""
    Write-Host "== $name ($rows rows) -> $planPath"
    foreach ($op in $xml.SelectNodes("//sp:RelOp", $ns)) {
        $actualRows = 0; $rowsRead = 0; $executions = 0
        foreach ($thread in $op.SelectNodes("sp:RunTimeInformation/sp:RunTimeCountersPerThread", $ns)) {
            $actualRows += [long]$thread.GetAttribute("ActualRows")
            $executions += [long]$thread.GetAttribute("ActualExecutions")
            if ($thread.HasAttribute("ActualRowsRead")) { $rowsRead += [long]$thread.GetAttribute("ActualRowsRead") }
        }
        $object = $op.SelectSingleNode(".//sp:Object", $ns)
        $index = if ($object -and $op.PhysicalOp -match "Scan|Seek|Lookup") { " " + $object.GetAttribute("Index") } else { "" }
        $line = "   [{0,2}] {1,-24} execs {2,6:N0}  actual rows {3,8:N0}" -f $op.NodeId, $op.PhysicalOp, $executions, $actualRows
        if ($rowsRead) { $line += ("  rows read {0:N0}" -f $rowsRead) }
        Write-Host ($line + $index)
    }
    $grant = $xml.SelectSingleNode("//sp:MemoryGrantInfo", $ns)
    if ($grant) {
        Write-Host ("   memory grant: requested {0:N0} KB, used {1:N0} KB" -f [int]$grant.RequestedMemory, [int]$grant.MaxUsedMemory)
    }
}
$connection.Close()

$statsPath = Join-Path $plansDir "$Label-statistics.txt"
[IO.File]::WriteAllLines($statsPath, $statistics)
Write-Host ""
$statistics | Where-Object { $_ -match "====|Table '\[|CPU time = [1-9]" } | ForEach-Object { Write-Host "   $($_.Trim() -replace ', physical reads.*$', '')" }
Write-Host "STATISTICS IO/TIME -> $statsPath"
