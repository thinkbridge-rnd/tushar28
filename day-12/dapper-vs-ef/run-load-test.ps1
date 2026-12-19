# Day 12, dapper-vs-ef: EF Core vs Dapper for the author-cards read, under the
# same load.
#
# Builds and starts the API from read-models-cqrs-lite (Release, logging at
# Warning so console output does not skew latency), warms up both endpoints,
# then runs bombardier against each in turn (EF, Dapper, EF, Dapper...) so any
# drift in the serverless database affects both equally. Same settings as the
# Day 11 load tests.
#
# Prerequisites: az login; bombardier (https://github.com/codesenberg/bombardier/releases).
#
# Usage: .\run-load-test.ps1 [-Connections 10] [-Duration 30s] [-Rounds 2]

param(
    [int]$Connections = 10,
    [string]$Duration = "30s",
    [int]$Rounds = 2,
    [string]$Bombardier = "",
    [int]$Port = 5139
)

$ErrorActionPreference = "Stop"

if (-not $Bombardier) {
    $onPath = Get-Command bombardier -ErrorAction SilentlyContinue
    if ($onPath) { $Bombardier = $onPath.Source }
    else { $Bombardier = Join-Path $env:USERPROFILE "tools\bombardier.exe" }
}
if (-not (Test-Path $Bombardier)) { throw "bombardier not found at '$Bombardier'. Pass -Bombardier." }

$apiDir = Resolve-Path (Join-Path $PSScriptRoot "..\read-models-cqrs-lite\QuotesApi")
$resultsDir = Join-Path $PSScriptRoot "results"
New-Item -ItemType Directory -Force $resultsDir | Out-Null

$endpoints = [ordered]@{
    "ef"     = "/api/authors/cards"
    "dapper" = "/api/authors/cards-dapper"
}

Write-Host "Building QuotesApi (Release)..."
dotnet build $apiDir -c Release -nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

# Process-scoped settings, inherited by the API only.
$settings = @{
    "ASPNETCORE_ENVIRONMENT" = "Development"
    "ASPNETCORE_URLS" = "http://localhost:$Port"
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
    $first = "http://localhost:$Port$($endpoints['ef'])"
    Write-Host "Waiting for the API on port $Port..."
    $ready = $false
    for ($i = 0; $i -lt 60 -and -not $ready; $i++) {
        Start-Sleep -Seconds 2
        try { $ready = (Invoke-WebRequest $first -UseBasicParsing -TimeoutSec 120).StatusCode -eq 200 } catch { }
    }
    if (-not $ready) { throw "API did not answer 200 on $first." }

    Write-Host "Warm-up (20 requests per endpoint)..."
    foreach ($path in $endpoints.Values) {
        1..20 | ForEach-Object { Invoke-WebRequest "http://localhost:$Port$path" -UseBasicParsing -TimeoutSec 120 | Out-Null }
    }

    for ($round = 1; $round -le $Rounds; $round++) {
        foreach ($e in $endpoints.GetEnumerator()) {
            $url = "http://localhost:$Port$($e.Value)"
            $output = Join-Path $resultsDir "bombardier-$($e.Key)-c$Connections-$round.txt"
            Write-Host "`n[$($e.Key), round $round] bombardier -c $Connections -d $Duration -l $url"
            & $Bombardier -c $Connections -d $Duration -l -t 120s $url | Tee-Object -FilePath $output
        }
    }
}
finally {
    Stop-Process -Id $api.Id -ErrorAction SilentlyContinue
}
