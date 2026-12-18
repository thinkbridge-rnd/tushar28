# Day 11: capture the actual execution plans of the SQL that
# GET /api/authors/with-quotes emits, plus STATISTICS IO/TIME.
#
# The statements are EF Core's, copied from the SQL log, and are sent as
# parameterized commands (sp_executesql), the same way EF sends them.
# Writes plans/*.sqlplan (open them in SSMS) and plans/statistics.txt.
#
# Runs against the Azure QuotesPerfDb as the signed-in Azure CLI account.
#
# Usage: .\capture-plans.ps1 [-AuthorId 1]

param(
    [int]$AuthorId = 1
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "AzureSql.ps1")
$plansDir = Join-Path $PSScriptRoot "plans"
New-Item -ItemType Directory -Force $plansDir | Out-Null

$connection = New-AzureSqlConnection

$statistics = New-Object System.Collections.Generic.List[string]
$connection.add_InfoMessage({ param($s, $e) $statistics.Add($e.Message) })

$statements = [ordered]@{
    "1-authors" = @{
        Sql = "SELECT [a].[Id], [a].[KnownFor], [a].[Name]`nFROM [Authors] AS [a]`nORDER BY [a].[Name]"
        Parameters = @{}
    }
    "2-latest-quotes-per-author" = @{
        Sql = "SELECT TOP(@p) [q].[Id], [q].[Text], [q].[CreatedAt]`nFROM [Quotes] AS [q]`nWHERE [q].[AuthorId] = @author_Id`nORDER BY [q].[CreatedAt] DESC"
        Parameters = @{ "@p" = 3; "@author_Id" = $AuthorId }
    }
    "3-count-quotes-per-author" = @{
        Sql = "SELECT COUNT(*)`nFROM [Quotes] AS [q]`nWHERE [q].[AuthorId] = @author_Id"
        Parameters = @{ "@author_Id" = $AuthorId }
    }
}

function Invoke-NonQuery([string]$sql) {
    $command = $connection.CreateCommand()
    $command.CommandText = $sql
    [void]$command.ExecuteNonQuery()
}

Invoke-NonQuery "SET STATISTICS IO ON; SET STATISTICS TIME ON; SET STATISTICS XML ON;"

foreach ($name in $statements.Keys) {
    $statement = $statements[$name]
    $statistics.Add("==== $name ====")

    $command = $connection.CreateCommand()
    $command.CommandText = $statement.Sql
    $command.CommandTimeout = 120
    foreach ($parameter in $statement.Parameters.GetEnumerator()) {
        [void]$command.Parameters.Add(
            (New-Object System.Data.SqlClient.SqlParameter($parameter.Key, [System.Data.SqlDbType]::Int))).set_Value($parameter.Value)
    }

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

    $planPath = Join-Path $plansDir "$name.sqlplan"
    [IO.File]::WriteAllText($planPath, $plan)

    $xml = [xml]$plan
    $ns = New-Object System.Xml.XmlNamespaceManager($xml.NameTable)
    $ns.AddNamespace("sp", "http://schemas.microsoft.com/sqlserver/2004/07/showplan")
    $grant = $xml.SelectSingleNode("//sp:MemoryGrantInfo", $ns)
    $missing = $xml.SelectSingleNode("//sp:MissingIndexGroup", $ns)

    Write-Host ""
    Write-Host "== $name ($rows rows) -> $planPath"
    foreach ($op in $xml.SelectNodes("//sp:RelOp", $ns)) {
        $actual = $op.SelectNodes("sp:RunTimeInformation/sp:RunTimeCountersPerThread", $ns)
        $actualRows = 0; $rowsRead = 0
        foreach ($thread in $actual) {
            $actualRows += [long]$thread.GetAttribute("ActualRows")
            if ($thread.HasAttribute("ActualRowsRead")) { $rowsRead += [long]$thread.GetAttribute("ActualRowsRead") }
        }
        $line = "   {0,-22} est rows {1,8:N0}  actual rows {2,8:N0}" -f $op.PhysicalOp, [double]$op.EstimateRows, $actualRows
        if ($rowsRead) { $line += ("  rows read {0:N0}" -f $rowsRead) }
        Write-Host $line
    }
    if ($grant) {
        Write-Host ("   memory grant: requested {0:N0} KB, used {1:N0} KB" -f [int]$grant.RequestedMemory, [int]$grant.MaxUsedMemory)
    }
    if ($missing) {
        $column = $missing.SelectSingleNode(".//sp:Column", $ns).Name
        Write-Host ("   missing index suggested by SQL Server: {0} (impact {1}%)" -f $column, $missing.Impact)
    }
}

$connection.Close()

$statsPath = Join-Path $plansDir "statistics.txt"
[IO.File]::WriteAllLines($statsPath, $statistics)
Write-Host ""
Write-Host "STATISTICS IO/TIME -> $statsPath"
