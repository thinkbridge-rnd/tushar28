# Sends a mix of requests to QuotesApi so App Insights has something to summarize.
#
# Run from day-5/app-insights-kql/scripts, against the URL `azd up` printed:
#   $url = azd env get-value SERVICE_API_URI --cwd ..\..\azd-deploy
#   powershell -ExecutionPolicy Bypass -File .\generate-traffic.ps1 -BaseUrl $url
#
# Timings come from App Insights (server side), not from this script.

param(
    [Parameter(Mandatory)] [string] $BaseUrl,
    [int] $Rounds = 20
)

$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')
$sent = New-Object System.Collections.Generic.List[string]

# Returns the response body, or $null for a 4xx/5xx response.
function Send-Request {
    param([string] $Method, [string] $Path, [object] $Body)

    $request = @{
        Uri             = "$BaseUrl$Path"
        Method          = $Method
        UseBasicParsing = $true
        TimeoutSec      = 60
    }
    if ($null -ne $Body) {
        $request.Body        = ($Body | ConvertTo-Json -Compress)
        $request.ContentType = 'application/json'
    }

    try {
        $response = Invoke-WebRequest @request
        $sent.Add("$Method $Path -> $([int] $response.StatusCode)")
        return $response.Content
    }
    catch [System.Net.WebException] {
        if ($null -eq $_.Exception.Response) { throw }
        $sent.Add("$Method $Path -> $([int] $_.Exception.Response.StatusCode)")
        return $null
    }
}

# The first request wakes the app if it has scaled to zero; it can take a few seconds.
Write-Host "Waking $BaseUrl ..." -ForegroundColor Cyan
Invoke-WebRequest "$BaseUrl/health" -UseBasicParsing -TimeoutSec 120 | Out-Null

for ($round = 1; $round -le $Rounds; $round++) {
    $null = Send-Request GET '/health'

    # Needs a token, so expect 401.
    $null = Send-Request GET '/api/quotes'

    # A fresh database has no quotes, so expect 404.
    $null = Send-Request GET "/api/quotes/$round"

    $created = Send-Request POST '/api/collections/' @{ name = "Traffic $round"; ownerId = 1 }
    $collectionId = ($created | ConvertFrom-Json).id
    $null = Send-Request GET "/api/collections/$collectionId"
    $null = Send-Request GET '/api/collections/'

    # Unknown user, so expect 401. Only every 5th round, so one endpoint has a low count.
    if ($round % 5 -eq 0) {
        $null = Send-Request POST '/api/auth/login' @{ email = 'nobody@example.com'; password = 'wrong-password' }
    }

    Write-Host "Round $round/$Rounds done"
}

# Status codes per path (ids folded into {id}), as a quick sanity check.
$sent -replace '/\d+ ', '/{id} ' |
    Group-Object |
    Sort-Object Name |
    Format-Table Count, Name -AutoSize

Write-Host "Sent $($sent.Count) requests. App Insights shows them after a 1-3 minute ingestion delay." -ForegroundColor Green
