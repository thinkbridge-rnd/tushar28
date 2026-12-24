# quote_backend

The Quotes API behind QuoteHub, cut down from the Week-1 API (`day-3/entra-id-authentication`) to
the four quote endpoints the Angular app uses, plus `/health`.

Every `/api/quotes` endpoint needs an Entra token with the app role `Quotes.ReadWrite`, which only
the proxy's Managed Identity will have. Create and delete also need `X-User-Id`, sent by the proxy.

## Run locally

Uses a SQLite file (`quotes.db`), created on first start.

```bash
# A local test token. The signing key goes to user secrets on your machine, not into the repo.
dotnet user-jwts create --name proxy --audience 55d5b075-ef95-4163-b68c-a2c608d2d8a5 --claim roles=Quotes.ReadWrite --output token

dotnet run     # http://localhost:5139
curl -H "Authorization: Bearer <token>" http://localhost:5139/api/quotes
```

Always pass that `--audience`: `user-jwts` writes it into `appsettings.Development.json`, and a
different value makes the API reject your other tokens. These tokens work only in Development.

## On Azure

| Setting | Value |
|---|---|
| `ConnectionStrings__Quotes` | `Server=tcp:<server>.database.windows.net,1433;Database=<db>;Authentication=Active Directory Managed Identity;User Id=<identity client id>` |

- The app won't start if that connection string contains a password.
- The app doesn't change the Azure schema itself. Apply migrations as a deployment step
  (`dotnet ef database update`), so its identity needs only read and write access to data.
- Build the image without Docker: `dotnet publish -c Release --os linux --arch x64 -t:PublishContainer`.
  It listens on port 8080.
