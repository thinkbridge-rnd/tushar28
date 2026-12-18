# Day 11: create the separate Azure SQL database used for profiling.
# Serverless General Purpose, 1 vCore, auto-pauses after 60 minutes idle.
# The schema then comes from the API's EF Core migration (InitialCreate):
#
#   cd ..\QuotesApi
#   $env:AZURE_TOKEN_CREDENTIALS = "dev"
#   dotnet ef database update

az sql db create `
    --resource-group rg-quotes-dev `
    --server sql-quotes-dev-77042e `
    --name QuotesPerfDb `
    --edition GeneralPurpose --compute-model Serverless --family Gen5 `
    --capacity 1 --min-capacity 0.5 --auto-pause-delay 60 `
    --backup-storage-redundancy Local
