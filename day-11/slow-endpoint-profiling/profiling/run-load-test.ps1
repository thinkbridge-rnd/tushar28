# Day 11: baseline p50/p99 for GET /api/authors/with-quotes under load.
#
# Starts the API (Release build, connected to Azure SQL QuotesPerfDb) with
# logging turned down so console output does not skew latency, warms it up,
# runs bombardier, then stops the API. Also records how long the database
# spent waiting for memory grants (RESOURCE_SEMAPHORE) during the run.
#
# Prerequisites: az login; profiling\00-create-database.ps1, the migration,
# then profiling\01-seed.ps1; and bombardier
# (https://github.com/codesenberg/bombardier/releases).
#
# Usage: .\run-load-test.ps1 [-Connections 10] [-Duration 60s] [-Label baseline]
#        [-Path /api/v2/authors/with-quotes] [-ResultsDir <folder>]

param(
    [int]$Connections = 10,
    [string]$Duration = "60s",
    [string]$Label = "baseline",
    [string]$Bombardier = "",
    [int]$Port = 5139,
    [string]$Path = "/api/authors/with-quotes",
    [string]$ResultsDir = ""
)

$ErrorActionPreference = "Stop"

if (-not $Bombardier) {
    $onPath = Get-Command bombardier -ErrorAction SilentlyContinue
    if ($onPath) { $Bombardier = $onPath.Source }
    else { $Bombardier = Join-Path $env:USERPROFILE "tools\bombardier.exe" }
}
if (-not (Test-Path $Bombardier)) {
    throw "bombardier not found at '$Bombardier'. Download it from https://github.com/codesenberg/bombardier/releases or pass -Bombardier."
}

$apiDir = Resolve-Path (Join-Path $PSScriptRoot "..\QuotesApi")
$resultsDir = if ($ResultsDir) { $ResultsDir } else { Join-Path $PSScriptRoot "results" }
New-Item -ItemType Directory -Force $resultsDir | Out-Null
$url = "http://localhost:$Port$Path"

. (Join-Path $PSScriptRoot "AzureSql.ps1")

function Get-SqlScalar([string]$sql) {
    $connection = New-AzureSqlConnection
    try {
        $command = $connection.CreateCommand()
        $command.CommandText = $sql
        $value = $command.ExecuteScalar()
        if ($value -is [DBNull]) { return 0 }
        return $value
    }
    finally { $connection.Close() }
}

# Database-scoped wait stats: Azure SQL Database does not expose the instance-wide ones.
$grantWaitSql = "SELECT COALESCE(SUM(wait_time_ms), 0) FROM sys.dm_db_wait_stats WHERE wait_type = N'RESOURCE_SEMAPHORE'"
$grantPoolMb = Get-SqlScalar "SELECT COALESCE(MAX(target_memory_kb), 0) / 1024 FROM sys.dm_exec_query_resource_semaphores WHERE resource_semaphore_id = 0"
Write-Host "Database query-memory pool: $grantPoolMb MB"

Write-Host "Building QuotesApi (Release)..."
dotnet build $apiDir -c Release -nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

# Process-scoped settings, inherited by the API only.
$settings = @{
    "ASPNETCORE_ENVIRONMENT" = "Development"
    "ASPNETCORE_URLS" = "http://localhost:$Port"
    # "Active Directory Default" then uses only developer sign-ins (az login);
    # without it, the managed-identity probe made connections time out.
    "AZURE_TOKEN_CREDENTIALS" = "dev"
    "Logging__LogLevel__Default" = "Warning"
    "Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command" = "Warning"
}
foreach ($s in $settings.GetEnumerator()) {
    [Environment]::SetEnvironmentVariable($s.Key, $s.Value, "Process")
}

$api = Start-Process dotnet -ArgumentList "bin\Release\net10.0\QuotesApi.dll" `
    -WorkingDirectory $apiDir -PassThru -WindowStyle Hidden

try {
    Write-Host "Waiting for the API on port $Port..."
    $ready = $false
    for ($i = 0; $i -lt 60 -and -not $ready; $i++) {
        Start-Sleep -Seconds 2
        try { $ready = (Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 120).StatusCode -eq 200 } catch { }
    }
    if (-not $ready) { throw "API did not answer 200 on $url." }

    Write-Host "Warm-up (5 requests)..."
    1..5 | ForEach-Object { Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 120 | Out-Null }

    $grantWaitBefore = [long](Get-SqlScalar $grantWaitSql)

    $output = Join-Path $resultsDir "bombardier-$Label.txt"
    Write-Host "bombardier -c $Connections -d $Duration -l -t 120s $url"
    # -t: allow slow responses instead of counting them as errors (default is 2s).
    & $Bombardier -c $Connections -d $Duration -l -t 120s $url | Tee-Object -FilePath $output

    $grantWaitMs = [long](Get-SqlScalar $grantWaitSql) - $grantWaitBefore
    $line = "SQL Server RESOURCE_SEMAPHORE (memory grant) wait during the run: $grantWaitMs ms (pool $grantPoolMb MB)"
    Write-Host $line
    Add-Content -Path $output -Value $line
}
finally {
    Stop-Process -Id $api.Id -ErrorAction SilentlyContinue
}
