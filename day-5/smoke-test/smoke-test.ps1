# Day 5 smoke test: calls every QuotesApi endpoint on the deployed URL and checks
# the status code AND the response (body, headers, data round-trips). Writes the
# results to results/latest.md and results/latest.json.
#
# Run (from day-5/smoke-test, after `az login`):
#   powershell -ExecutionPolicy Bypass -File .\smoke-test.ps1
#
# Tokens:
#   Entra   - a real token from `az account get-access-token` (scope quotes.write).
#   Custom  - a short-lived HS256 token signed with the deployment's JWT_SIGNING_KEY,
#             read from the azd env. Production seeds no user, so /api/auth/login
#             cannot issue one. The key and the tokens are never printed.

param(
    [string] $BaseUrl,
    [string] $AzdEnvDir = (Join-Path $PSScriptRoot '..\azd-deploy'),
    [string] $TenantId  = 'eb85a180-65fd-4801-8443-0207a211d625',
    [string] $ApiScope  = 'api://55d5b075-ef95-4163-b68c-a2c608d2d8a5/quotes.write'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

if (-not $BaseUrl) {
    $BaseUrl = (azd env get-value SERVICE_API_URI --cwd $AzdEnvDir).Trim()
}
$BaseUrl = $BaseUrl.TrimEnd('/')

# ---------- tokens ----------

function ConvertTo-Base64Url([byte[]] $bytes) {
    [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function New-CustomJwt([string] $signingKeyBase64) {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $header  = '{"alg":"HS256","typ":"JWT"}'
    $payload = '{"sub":"smoke-test","iss":"QuotesApi","aud":"QuotesApiClient","iat":' + $now +
               ',"nbf":' + $now + ',"exp":' + ($now + 600) + '}'
    $unsigned = (ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes($header))) + '.' +
                (ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes($payload)))
    $hmac = New-Object System.Security.Cryptography.HMACSHA256 (,[Convert]::FromBase64String($signingKeyBase64))
    $unsigned + '.' + (ConvertTo-Base64Url $hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($unsigned)))
}

$entraToken = (az account get-access-token --scope $ApiScope --tenant $TenantId --query accessToken -o tsv).Trim()
if (-not $entraToken) { throw 'Could not get an Entra token. Run "az login" first.' }

$signingKey = (azd env get-value JWT_SIGNING_KEY --cwd $AzdEnvDir).Trim()
$customToken = New-CustomJwt $signingKey
$signingKey = $null

# ---------- HTTP + checks ----------

$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromSeconds(120)
$results = New-Object System.Collections.Generic.List[object]

function Send-Request([string] $Method, [string] $Path, [string] $Token, [string] $Body) {
    $request = New-Object System.Net.Http.HttpRequestMessage ([System.Net.Http.HttpMethod]::new($Method)), ($BaseUrl + $Path)
    if ($Token) {
        $request.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue 'Bearer', $Token
    }
    if ($Body) {   # [string] params turn $null into '', so test for empty
        $request.Content = New-Object System.Net.Http.StringContent $Body, ([Text.Encoding]::UTF8), 'application/json'
    }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $response = $http.SendAsync($request).GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $watch.Stop()

    $json = $null
    if ($text -and ($text.TrimStart().StartsWith('{') -or $text.TrimStart().StartsWith('['))) {
        $json = ConvertFrom-Json $text
    }
    [pscustomobject]@{
        Status      = [int] $response.StatusCode
        Ms          = [int] $watch.ElapsedMilliseconds
        Text        = $text
        Json        = $json
        Location    = $response.Headers.Location
        ContentType = if ($response.Content.Headers.ContentType) { $response.Content.Headers.ContentType.MediaType } else { '' }
    }
}

# $Verify gets the response and returns $null when it is right, or a message saying what is wrong.
function Test-Endpoint {
    param(
        [string] $Area, [string] $Name, [string] $Method, [string] $Path,
        [string] $Auth = 'none', [string] $Body = $null, [int] $Expect,
        [scriptblock] $Verify = { $null }
    )
    $token = switch ($Auth) {
        'entra'   { $entraToken }
        'custom'  { $customToken }
        'garbage' { 'not-a-jwt' }
        default   { $null }
    }
    $r = Send-Request $Method $Path $token $Body
    $problem = $null
    if ($r.Status -ne $Expect) {
        $snippet = if ($r.Text.Length -gt 120) { $r.Text.Substring(0, 120) + '...' } else { $r.Text }
        $problem = "expected $Expect, got $($r.Status) $snippet"
    } else {
        $problem = & $Verify $r
    }
    $passed = -not $problem
    $results.Add([pscustomobject]@{
        Id = $results.Count + 1; Area = $Area; Name = $Name; Method = $Method; Path = $Path
        Auth = $Auth; Expected = $Expect; Actual = $r.Status; Ms = $r.Ms
        Passed = $passed; Problem = $problem
    })
    $mark = if ($passed) { 'PASS' } else { 'FAIL' }
    $color = if ($passed) { 'Green' } else { 'Red' }
    Write-Host ('{0,-4} {1,3} {2,-6} {3,-38} {4,-7} {5,5} ms  {6}' -f $mark, $r.Status, $Method, $Path, $Auth, $r.Ms, $Name) -ForegroundColor $color
    if ($problem) { Write-Host "       $problem" -ForegroundColor Red }
    return $r
}

$runStarted = Get-Date
$stamp = Get-Date -Format 'yyyyMMddHHmmss'
Write-Host "Smoke test against $BaseUrl" -ForegroundColor Cyan

# ---------- 1. Health + cold start ----------

$health = Test-Endpoint Health 'Health check (first call, may be a cold start)' GET '/health' -Expect 200 -Verify {
    param($r) if ($r.Text -ne 'Healthy') { "body was '$($r.Text)', expected 'Healthy'" } }
$coldStartMs = $health.Ms

Test-Endpoint Health 'Health check (warm)' GET '/health' -Expect 200 -Verify {
    param($r) if ($r.Text -ne 'Healthy') { "body was '$($r.Text)'" } } | Out-Null

Test-Endpoint Health 'Unknown route returns 404' GET '/api/does-not-exist' -Expect 404 | Out-Null

# ---------- 2. Auth endpoints ----------

Test-Endpoint Auth 'Login without email/password is rejected' POST '/api/auth/login' -Body '{}' -Expect 400 -Verify {
    param($r) if ($r.Json.message -ne 'Email and password are required.') { "message was '$($r.Json.message)'" } } | Out-Null

Test-Endpoint Auth 'Login with unknown user is rejected' POST '/api/auth/login' `
    -Body '{"email":"nobody@example.com","password":"Wrong-Password-1"}' -Expect 401 | Out-Null

Test-Endpoint Auth 'Malformed JSON gives 400, not 500' POST '/api/auth/login' -Body '{"email":' -Expect 400 | Out-Null

Test-Endpoint Auth 'Refresh without token is rejected' POST '/api/auth/refresh' -Body '{}' -Expect 400 -Verify {
    param($r) if ($r.Json.message -ne 'Refresh token is required.') { "message was '$($r.Json.message)'" } } | Out-Null

Test-Endpoint Auth 'Refresh with unknown token is rejected' POST '/api/auth/refresh' `
    -Body '{"refresh_token":"smoke-test-unknown-token"}' -Expect 401 | Out-Null

# ---------- 3. Quotes: authentication and authorization ----------

Test-Endpoint Quotes 'List quotes without a token' GET '/api/quotes' -Expect 401 | Out-Null
Test-Endpoint Quotes 'List quotes with a malformed token' GET '/api/quotes' -Auth garbage -Expect 401 | Out-Null

Test-Endpoint Quotes 'List quotes with custom JWT' GET '/api/quotes' -Auth custom -Expect 200 -Verify {
    param($r) if ($r.ContentType -ne 'application/json') { "content type $($r.ContentType)" } } | Out-Null

Test-Endpoint Quotes 'List quotes with Entra token' GET '/api/quotes' -Auth entra -Expect 200 -Verify {
    param($r) if ($r.ContentType -ne 'application/json') { "content type $($r.ContentType)" } } | Out-Null

Test-Endpoint Quotes 'Page size 0 fails validation' GET '/api/quotes?size=0' -Auth entra -Expect 400 -Verify {
    param($r) if (-not $r.Json.errors.size) { 'no errors.size in the problem details' } } | Out-Null

Test-Endpoint Quotes 'Page size 101 fails validation' GET '/api/quotes?size=101' -Auth entra -Expect 400 | Out-Null

Test-Endpoint Quotes 'Create quote without a token' POST '/api/quotes' `
    -Body '{"author":"Smoke","text":"Should not be created"}' -Expect 401 | Out-Null

Test-Endpoint Quotes 'Create quote with custom JWT (no quotes.write scope)' POST '/api/quotes' -Auth custom `
    -Body '{"author":"Smoke","text":"Should not be created"}' -Expect 403 | Out-Null

Test-Endpoint Quotes 'Create quote with empty fields fails validation' POST '/api/quotes' -Auth entra `
    -Body '{"author":"","text":""}' -Expect 400 -Verify {
    param($r) if (-not $r.Json.errors.Author -or -not $r.Json.errors.Text) { 'expected errors for Author and Text' } } | Out-Null

# ---------- 4. Quotes: create -> read -> list -> delete ----------

$author = 'Smoke Test'
$text = "Deployed smoke test $stamp"
$created = Test-Endpoint Quotes 'Create quote with Entra token' POST '/api/quotes' -Auth entra `
    -Body (@{ author = $author; text = $text } | ConvertTo-Json -Compress) -Expect 201 -Verify {
    param($r)
    if (-not $r.Json.id) { return 'no id in body' }
    if ($r.Json.author -ne $author -or $r.Json.text -ne $text) { return 'body does not echo the author/text sent' }
    if ("$($r.Location)" -ne "/api/quotes/$($r.Json.id)") { return "Location header was '$($r.Location)'" }
}
$quoteId = $created.Json.id

Test-Endpoint Quotes 'Read the created quote back (anonymous)' GET "/api/quotes/$quoteId" -Expect 200 -Verify {
    param($r) if ($r.Json.id -ne $quoteId -or $r.Json.text -ne $text) { 'stored quote differs from what was created' } } | Out-Null

Test-Endpoint Quotes 'Created quote appears in the list' GET '/api/quotes?page=1&size=100' -Auth entra -Expect 200 -Verify {
    param($r) if (-not (@($r.Json) | Where-Object { $_.id -eq $quoteId })) { "quote $quoteId not in the first 100" } } | Out-Null

Test-Endpoint Quotes 'Quote id 0 fails validation' GET '/api/quotes/0' -Expect 400 | Out-Null
Test-Endpoint Quotes 'Unknown quote id returns 404' GET '/api/quotes/999999' -Expect 404 | Out-Null

# ---------- 5. Collections: create -> add item -> read -> remove ----------

Test-Endpoint Collections 'Create collection with empty name fails validation' POST '/api/collections' `
    -Body '{"name":"","ownerId":1}' -Expect 400 -Verify {
    param($r) if (-not $r.Json.errors.name) { 'no errors.name in the problem details' } } | Out-Null

$collectionName = "Smoke $stamp"
$collection = Test-Endpoint Collections 'Create collection (no token needed)' POST '/api/collections' `
    -Body (@{ name = $collectionName; ownerId = 1 } | ConvertTo-Json -Compress) -Expect 201 -Verify {
    param($r)
    if (-not $r.Json.id -or $r.Json.name -ne $collectionName) { return 'body does not echo the collection' }
    if ("$($r.Location)" -ne "/api/collections/$($r.Json.id)") { return "Location header was '$($r.Location)'" }
}
$collectionId = $collection.Json.id

Test-Endpoint Collections 'Add the created quote to the collection' POST "/api/collections/$collectionId/items" `
    -Body (@{ quoteId = $quoteId } | ConvertTo-Json -Compress) -Expect 204 | Out-Null

Test-Endpoint Collections 'Adding the same quote twice is rejected' POST "/api/collections/$collectionId/items" `
    -Body (@{ quoteId = $quoteId } | ConvertTo-Json -Compress) -Expect 400 -Verify {
    param($r) if (-not ($r.Text -like '*already exists*')) { 'expected the "already exists" message' } } | Out-Null

Test-Endpoint Collections 'Adding an unknown quote returns 404' POST "/api/collections/$collectionId/items" `
    -Body '{"quoteId":999999}' -Expect 404 | Out-Null

Test-Endpoint Collections 'Collection details include the quote text' GET "/api/collections/$collectionId" -Expect 200 -Verify {
    param($r)
    $q = @($r.Json.quotes)
    if ($q.Count -ne 1 -or $q[0].quoteId -ne $quoteId -or $q[0].text -ne $text) { 'expected exactly the created quote' }
} | Out-Null

Test-Endpoint Collections 'Collection appears in the list' GET '/api/collections' -Expect 200 -Verify {
    param($r)
    $c = @($r.Json) | Where-Object { $_.id -eq $collectionId }
    if (-not $c) { return "collection $collectionId not listed" }
    if (@($c.items).Count -ne 1) { return 'listed collection should have 1 item' }
} | Out-Null

Test-Endpoint Collections 'Remove the quote from the collection' DELETE "/api/collections/$collectionId/items/$quoteId" -Expect 204 | Out-Null

Test-Endpoint Collections 'Collection is empty after removal' GET "/api/collections/$collectionId" -Expect 200 -Verify {
    param($r) if (@($r.Json.quotes).Count -ne 0) { 'quotes still present' } } | Out-Null

Test-Endpoint Collections 'Removing it again is rejected' DELETE "/api/collections/$collectionId/items/$quoteId" -Expect 400 | Out-Null
Test-Endpoint Collections 'Unknown collection returns 404' GET '/api/collections/999999' -Expect 404 | Out-Null

# ---------- 6. Quotes: delete (ownership) ----------

Test-Endpoint Quotes 'Delete quote with custom JWT (no scope)' DELETE "/api/quotes/$quoteId" -Auth custom -Expect 403 | Out-Null
Test-Endpoint Quotes 'Delete own quote with Entra token' DELETE "/api/quotes/$quoteId" -Auth entra -Expect 204 | Out-Null
Test-Endpoint Quotes 'Deleted quote is gone' GET "/api/quotes/$quoteId" -Expect 404 | Out-Null
Test-Endpoint Quotes 'Deleting it again returns 403, not 404' DELETE "/api/quotes/$quoteId" -Auth entra -Expect 403 | Out-Null

# ---------- results ----------

$passed = @($results | Where-Object Passed).Count
$failed = $results.Count - $passed
$warm = @($results | Select-Object -Skip 1 | ForEach-Object Ms | Sort-Object)
$p50 = $warm[[int][Math]::Floor(($warm.Count - 1) * 0.5)]
$max = $warm[-1]

$lines = @(
    "Run $($runStarted.ToString('yyyy-MM-dd HH:mm')) local time against ``$BaseUrl``.",
    '',
    "**$passed of $($results.Count) checks passed, $failed failed.** First call: $coldStartMs ms. Other calls: p50 $p50 ms, max $max ms.",
    '',
    '| # | Area | Check | Request | Auth | Expected | Actual | ms | Result |',
    '|---:|---|---|---|---|---:|---:|---:|---|'
)
foreach ($r in $results) {
    $res = if ($r.Passed) { 'PASS' } else { "**FAIL**: $($r.Problem -replace '\|', '\|')" }
    $lines += "| $($r.Id) | $($r.Area) | $($r.Name) | ``$($r.Method) $($r.Path)`` | $($r.Auth) | $($r.Expected) | $($r.Actual) | $($r.Ms) | $res |"
}

$outDir = Join-Path $PSScriptRoot 'results'
New-Item -ItemType Directory -Force $outDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $outDir 'latest.md'), ($lines -join "`n") + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $outDir 'latest.json'), ($results | ConvertTo-Json -Depth 3), $utf8)

Write-Host ''
Write-Host "$passed of $($results.Count) checks passed, $failed failed. First call $coldStartMs ms; warm p50 $p50 ms, max $max ms." -ForegroundColor $(if ($failed) { 'Red' } else { 'Green' })
Write-Host "Results: $outDir\latest.md"
if ($failed) { exit 1 }
