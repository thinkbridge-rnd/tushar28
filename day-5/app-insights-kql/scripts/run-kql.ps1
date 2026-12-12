# Runs kql/endpoint-latency.kql against the App Insights resource azd created
# and writes the result table into README.md (between the kql-result markers).
#
# Run from day-5/app-insights-kql/scripts, after `azd up` and generate-traffic.ps1:
#   powershell -ExecutionPolicy Bypass -File .\run-kql.ps1
#
# App and resource group default to the azd environment's values.

param(
    [string] $AppName,
    [string] $ResourceGroup,
    [string] $AzdProject = (Join-Path $PSScriptRoot '..\..\azd-deploy')
)

$ErrorActionPreference = 'Stop'

if (-not $AppName)       { $AppName       = azd env get-value APPLICATIONINSIGHTS_NAME --cwd $AzdProject }
if (-not $ResourceGroup) { $ResourceGroup = azd env get-value AZURE_RESOURCE_GROUP --cwd $AzdProject }
if (-not $AppName -or -not $ResourceGroup) { throw 'Could not read the App Insights name from azd. Pass -AppName and -ResourceGroup.' }

az extension add -n application-insights --upgrade -y --only-show-errors | Out-Null

$root  = Split-Path $PSScriptRoot -Parent
# One line: az is a .cmd on Windows, and batch files cut an argument at its first newline.
$query = ([IO.File]::ReadAllText((Join-Path $root 'kql\endpoint-latency.kql')) -split "`r?`n" |
    ForEach-Object { $_.Trim() } |
    Where-Object { $_ -and $_ -notmatch '^//' }) -join ' '

Write-Host "Querying $AppName in $ResourceGroup ..." -ForegroundColor Cyan
$json = az monitor app-insights query --app $AppName -g $ResourceGroup --analytics-query $query -o json
if ($LASTEXITCODE -ne 0) { throw 'az monitor app-insights query failed.' }

$table = ($json | ConvertFrom-Json).tables[0]
if ($table.rows.Count -eq 0) { throw 'No rows yet. Run generate-traffic.ps1, wait 2-3 minutes, then try again.' }

# Markdown table: name, count, p50, p99 (ms, 1 decimal place).
$lines = @('| name | count_ | p50 (ms) | p99 (ms) |', '|---|---:|---:|---:|')
foreach ($row in $table.rows) {
    $name = [string] $row[0]; $count = [long] $row[1]; $p50 = [double] $row[2]; $p99 = [double] $row[3]
    $lines += ('| `{0}` | {1} | {2:N1} | {3:N1} |' -f $name, $count, $p50, $p99)
}
$lines += ''
$lines += "_Run $(Get-Date -Format 'yyyy-MM-dd HH:mm') local time against ``$AppName``._"
$markdown = $lines -join "`n"
Write-Host $markdown

$readmePath = Join-Path $root 'README.md'
$readme = [IO.File]::ReadAllText($readmePath)
$start = $readme.IndexOf('<!-- kql-result:start -->')
$end   = $readme.IndexOf('<!-- kql-result:end -->')
if ($start -lt 0 -or $end -lt $start) { throw 'kql-result markers not found in README.md' }
$readme = $readme.Substring(0, $start) + "<!-- kql-result:start -->`n$markdown`n" + $readme.Substring($end)
[IO.File]::WriteAllText($readmePath, $readme, (New-Object Text.UTF8Encoding $false))

Write-Host "README.md updated. Now take the portal screenshot (see README)." -ForegroundColor Green
