# quote_proxy

Sits behind `/api` on the Static Web App and calls `quote_backend` with its own Managed Identity
token, because a browser can't hold a Managed Identity.

| Request | Who | Sent on to the API as |
|---|---|---|
| `GET /api/quotes` | Anyone | The proxy's token only |
| `GET /api/quotes/{id}`, `POST /api/quotes`, `DELETE /api/quotes/{id}` | Signed-in users, otherwise 401 | The proxy's token + `X-User-Id` |
| Anything else under `/api` | | Not forwarded |

- Nothing from the browser's headers is passed on except the POST content type.
- If the API refuses the proxy's **own** token, the browser gets 502, not 401, so a signed-in user
  isn't sent to the login page for our configuration mistake.
- One 40-second deadline covers getting the token and calling the API. Static Web Apps stops at 45.

**The signed-in user comes from `x-ms-client-principal`, which isn't signed.** It can be trusted only
while the app is linked to the Static Web App, which makes Azure refuse every other caller. Never
run this app publicly without that link.

## Run locally

Start `quote_backend` first and create a test token there (see its README), then:

```bash
dotnet user-secrets set "QuotesApi:DevToken" "<token>"
dotnet run     # http://localhost:5140
```

## On Azure

| Setting | Value |
|---|---|
| `QuotesApi__BaseUrl` | The backend's URL |
| `ManagedIdentityClientId` | Client id of the proxy's identity (an id, not a secret) |
