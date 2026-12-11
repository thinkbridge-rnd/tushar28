# Creates the resource group and Container Apps environment for Day 5,
# then writes the output of `az containerapp env show` to env-show.json
# and pastes it into README.md.
#
# Run from any folder:  powershell -ExecutionPolicy Bypass -File .\create-environment.ps1

$ErrorActionPreference = 'Stop'

$resourceGroup = 'thinkschool-rg'
$envName       = 'thinkschool-env'
$location      = 'centralindia'

function Invoke-Az {
    param([Parameter(ValueFromRemainingArguments = $true)] [string[]] $AzArgs)
    Write-Host "> az $($AzArgs -join ' ')" -ForegroundColor Cyan
    $output = & az @AzArgs
    if ($LASTEXITCODE -ne 0) { throw "az $($AzArgs[0]) failed with exit code $LASTEXITCODE" }
    return $output
}

# 0. Make sure a real subscription is selected
$subscription = az account show --query name -o tsv
if ($LASTEXITCODE -ne 0 -or $subscription -eq 'N/A(tenant level account)') {
    throw 'No Azure subscription selected. Run "az login" and pick a subscription first.'
}
Write-Host "Using subscription: $subscription" -ForegroundColor Green

# 1. One-time setup: CLI extension + resource providers
Invoke-Az extension add --name containerapp --upgrade --only-show-errors | Out-Null
Invoke-Az provider register --namespace Microsoft.App --wait | Out-Null
Invoke-Az provider register --namespace Microsoft.OperationalInsights --wait | Out-Null

# 2. Resource group
Invoke-Az group create -n $resourceGroup -l $location -o table

# 3. Container Apps environment (also creates a Log Analytics workspace)
Invoke-Az containerapp env create -n $envName -g $resourceGroup -l $location -o table

# 4. Show the environment as JSON
$json = (Invoke-Az containerapp env show -n $envName -g $resourceGroup -o json) -join "`n"

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'env-show.json'), $json + "`n", $utf8NoBom)

# 5. Paste the JSON into README.md between the markers
$readmePath = Join-Path $PSScriptRoot 'README.md'
$readme = [IO.File]::ReadAllText($readmePath)
$startMarker = '<!-- env-show:start -->'
$endMarker   = '<!-- env-show:end -->'
$start = $readme.IndexOf($startMarker)
$end   = $readme.IndexOf($endMarker)
if ($start -lt 0 -or $end -lt $start) { throw 'env-show markers not found in README.md' }
$fence = '```'
$block = "$startMarker`n${fence}json`n$json`n$fence`n"
$readme = $readme.Substring(0, $start) + $block + $readme.Substring($end)
[IO.File]::WriteAllText($readmePath, $readme, $utf8NoBom)

Write-Host 'Done. env-show.json written and README.md updated.' -ForegroundColor Green
