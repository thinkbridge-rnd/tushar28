# Shared by the Day 11 profiling scripts: open a connection to the Azure SQL
# database with the signed-in Azure CLI account (az login). Dot-source it.

$script:AzureSqlServer = "sql-quotes-dev-77042e.database.windows.net"
$script:AzureSqlDatabase = "QuotesPerfDb"

function New-AzureSqlConnection {
    $token = az account get-access-token --resource https://database.windows.net/ --query accessToken -o tsv
    if ($LASTEXITCODE -ne 0 -or -not $token) { throw "Could not get an Azure SQL token. Run 'az login' first." }

    # Connect Timeout covers a serverless database resuming from auto-pause.
    $connection = New-Object System.Data.SqlClient.SqlConnection(
        "Server=tcp:$script:AzureSqlServer,1433;Database=$script:AzureSqlDatabase;Encrypt=True;Connect Timeout=120")
    $connection.AccessToken = $token.Trim()
    $connection.Open()
    return $connection
}

function Invoke-AzureSqlScript([string]$path) {
    $connection = New-AzureSqlConnection
    $connection.add_InfoMessage({ param($s, $e) Write-Host $e.Message })
    try {
        $command = $connection.CreateCommand()
        $command.CommandText = [IO.File]::ReadAllText($path)
        $command.CommandTimeout = 600
        $adapter = New-Object System.Data.SqlClient.SqlDataAdapter($command)
        $results = New-Object System.Data.DataSet
        [void]$adapter.Fill($results)
        foreach ($table in $results.Tables) { $table | Format-Table -AutoSize | Out-String | Write-Host }
    }
    finally { $connection.Close() }
}
