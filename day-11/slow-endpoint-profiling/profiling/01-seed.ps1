# Day 11: run 01-seed-authors-quotes.sql against the Azure QuotesPerfDb.
. (Join-Path $PSScriptRoot "AzureSql.ps1")
Invoke-AzureSqlScript (Join-Path $PSScriptRoot "01-seed-authors-quotes.sql")
