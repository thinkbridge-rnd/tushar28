# Creates the resource group and Container Apps environment for Day 5,
# then writes the real command output into README.md.
#
# Run:  powershell -ExecutionPolicy Bypass -File .\create-environment.ps1
# If the subscription's policy blocks centralindia (Azure for Students can),
# pass an allowed region:  ... -File .\create-environment.ps1 -Location southeastasia

param(
    [string] $ResourceGroup = 'thinkschool-rg',
    [string] $EnvName       = 'thinkschool-env',
    [string] $Location      = 'centralindia'
)

$ErrorActionPreference = 'Stop'

# Plain function (no param block) so flags like -o and -n pass straight to az.
function Invoke-Az {
    $AzArgs = $args
    Write-Host "> az $($AzArgs -join ' ')" -ForegroundColor Cyan
    $output = & az @AzArgs
    if ($LASTEXITCODE -ne 0) { throw "az $($AzArgs[0]) failed with exit code $LASTEXITCODE" }
    return ($output -join "`n")
}

$readmePath = Join-Path $PSScriptRoot 'README.md'
$readme = [IO.File]::ReadAllText($readmePath)

# Replaces the text between <!-- name:start --> and <!-- name:end --> in README.md.
function Set-ReadmeSection {
    param([string] $Name, [string] $Content)
    $startMarker = "<!-- ${Name}:start -->"
    $endMarker   = "<!-- ${Name}:end -->"
    $start = $script:readme.IndexOf($startMarker)
    $end   = $script:readme.IndexOf($endMarker)
    if ($start -lt 0 -or $end -lt $start) { throw "Markers for '$Name' not found in README.md" }
    $script:readme = $script:readme.Substring(0, $start) + "$startMarker`n$Content`n" + $script:readme.Substring($end)
}

$fence = '```'

# 0. Make sure a real subscription is selected
$subscription = az account show --query name -o tsv
if ($LASTEXITCODE -ne 0 -or $subscription -eq 'N/A(tenant level account)') {
    throw 'No Azure subscription selected. Run "az login" and pick a subscription first.'
}
Write-Host "Using subscription: $subscription" -ForegroundColor Green

# 1. First-time setup
Invoke-Az provider register -n Microsoft.App --wait | Out-Null
Invoke-Az provider register -n Microsoft.OperationalInsights --wait | Out-Null
Invoke-Az extension add -n containerapp --upgrade -y --only-show-errors | Out-Null

# 2. Resource group + environment
Invoke-Az group create -n $ResourceGroup -l $Location -o none | Out-Null
Invoke-Az containerapp env create -n $EnvName -g $ResourceGroup -l $Location -o none | Out-Null

# 3. Show the environment
$envJson = Invoke-Az containerapp env show -n $EnvName -g $ResourceGroup -o json

# 4. Write the commands actually run and the real JSON into README.md
$commands = @(
    'az provider register -n Microsoft.App --wait'
    'az provider register -n Microsoft.OperationalInsights --wait'
    'az extension add -n containerapp --upgrade -y'
    ''
    "az group create -n $ResourceGroup -l $Location"
    "az containerapp env create -n $EnvName -g $ResourceGroup -l $Location"
    "az containerapp env show -n $EnvName -g $ResourceGroup -o json"
) -join "`n"
Set-ReadmeSection 'commands' "${fence}pwsh`n$commands`n$fence"
Set-ReadmeSection 'env-show' "${fence}json`n$envJson`n$fence"

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText($readmePath, $readme, $utf8NoBom)
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'env-show.json'), $envJson + "`n", $utf8NoBom)

Write-Host 'Done. README.md updated and env-show.json written.' -ForegroundColor Green
