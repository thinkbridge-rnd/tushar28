# Day 17 — Deploy to Azure: Static Web Apps + Managed Identity (directed, then verified)

**Live site: https://wonderful-tree-060f6fb00.5.azurestaticapps.net**

**Exercise:** Direct Claude Code to put the Angular app live on Azure Static Web Apps, calling my
Week-1 Quotes API with a Managed Identity token and no stored client secret. Lighthouse ≥ 95.

| Deliverable | Where |
| --- | --- |
| (1) Brief to the agent | [Below](#1-my-brief-to-the-agent) |
| (2) The agent's output: site + CI/CD config, Managed Identity wiring | [Files and code](#2-the-agents-output) |
| (3) Verification log | [Lighthouse](#live-site-and-lighthouse) · [Managed Identity](#the-api-call-uses-a-managed-identity-token) · [No secrets](#no-secret-stored) · [States](#states-exercised) · [Bug caught](#the-wrong-assumption-i-caught-who-github-says-it-is) · [What breaks](#what-breaks-if-the-api-changes) |

## 1. My brief to the agent

> **Goal:** QuoteHub (`quotes-client/`, Angular 21) live on Azure Static Web Apps, using my Week-1
> Quotes API on Azure. No client secret, key or password in the repo or in any app setting.
>
> **Target URLs**
> - Site: `https://<generated>.azurestaticapps.net`. Azure picks the name when the site is created.
>   I have no custom domain yet, so leave that as a separate last step.
> - API: `https://<app>.<environment>.centralindia.azurecontainerapps.io`, also generated.
>   Read both from the deployment output. Never guess or hard-code them in Angular, which keeps
>   calling relative `/api/...` URLs.
>
> **The API:** `quote_backend/`, cut down from my Week-1 API (`day-3/entra-id-authentication`) to
> what the app uses. Leave out collections, password login, refresh tokens and the JWT signing key.
>
> | Endpoint | Success | Failures the app handles |
> | --- | --- | --- |
> | `GET /api/quotes?page&size` | 200, bare array, newest first, `[]` past the end | 400 if page < 1 or size is outside 1–100 |
> | `GET /api/quotes/{id:int}` | 200, one quote | 404 with no body; 400 if id ≤ 0 |
> | `POST /api/quotes` with `{ author, text }` | 201, the new quote | 400 keyed `Author` / `Text` (2–100 and 5–1000 characters) |
> | `DELETE /api/quotes/{id:int}` | 204 | 403 if it isn't the user's own quote; 404 |
> | `GET /health` | 200, no token needed | |
>
> A quote is exactly `{ id: number, author: string, text: string, createdAt: string }`. Don't rename
> or wrap anything: the client's contract test depends on this shape.
>
> **Auth: two separate questions**
>
> ```
> Browser ──sign-in cookie──▶ Static Web App ──/api──▶ proxy (Container App)
>                                                        │ Managed Identity token
>                                                        ▼
>                                                     Quotes API ──Managed Identity──▶ Azure SQL
> ```
>
> 1. *Which app is calling?* A browser can't hold a Managed Identity, so a small proxy app sits
>    behind `/api` and gets an Entra token for the API with its own identity. The API checks issuer,
>    audience (`55d5b075-ef95-4163-b68c-a2c608d2d8a5`, my `QuotesApi-Entra` registration) and the app
>    role `Quotes.ReadWrite`. Check the role, not the `quotes.write` scope: a Managed Identity token
>    never carries user scopes. **Every** quotes endpoint needs this, including the list.
> 2. *Which user is it?* Use Static Web Apps' built-in Microsoft sign-in, which needs no secret from
>    me. The proxy reads the user from `x-ms-client-principal` and sends their id as `X-User-Id`. It
>    must drop any `X-User-Id` the browser sent. The list is public; opening, adding and deleting a
>    quote need sign-in, otherwise 401. Any Microsoft account can sign in, so users may delete only
>    their own quotes.
>
> **No secrets, specifically**
> - Azure SQL: `Authentication=Active Directory Managed Identity`, with no user password.
> - Proxy hosting: it must link to Static Web Apps **and** need no stored key. Confirm both in the
>   docs before building. (That ruled out Azure Functions: Consumption and Premium need a storage
>   key, and the docs contradict themselves on linking Flex Consumption. So: a Container App.)
> - The proxy trusts `x-ms-client-principal`, which isn't signed. Only the Static Web App may reach
>   the proxy. Prove that a direct call with a forged header is refused **before** giving the proxy
>   its role on the API.
> - GitHub Actions: sign in to Azure with OIDC. No publish profile or deployment token saved in GitHub.
> - Container image pull: Managed Identity with `AcrPull`, registry admin user off.
>
> **Order:** backend locally → backend and database on Azure → proxy → Angular → CI/CD.
> Stop after each step and show me evidence before starting the next.
>
> **Prove it**
> - Calling the API directly without a token gives 401; a token without the role gives 403.
> - Through the site: loading, empty, error, not found, and signed out (401) all show correctly.
> - Show the claims of a real proxy token (audience, role, identity), never the token itself.
> - List every app setting and GitHub secret, and search the repo, to show nothing is stored.
> - Lighthouse ≥ 95 on the live URL.

**What Azure generated for those two URLs**

- Site: https://wonderful-tree-060f6fb00.5.azurestaticapps.net
- API: https://ca-quote-backend.jollymeadow-6de51868.centralindia.azurecontainerapps.io

## 2. The agent's output

| Part | File |
| --- | --- |
| Azure resources, including the link from the site to the proxy | [`infra/main.bicep`](../infra/main.bicep) |
| Site config: fallback route, caching, security headers | [`staticwebapp.config.json`](../quotes-client/public/staticwebapp.config.json) |
| CI/CD | [`quotehub-deploy.yml`](../../.github/workflows/quotehub-deploy.yml) |
| What GitHub Actions may do in Azure | [`infra/github-deployer.bicep`](../infra/github-deployer.bicep) |
| Gets the Managed Identity token and calls the API | [`quote_proxy/`](../quote_proxy/) |
| Checks that token; reads Azure SQL with its own identity | [`quote_backend/`](../quote_backend/) |

### The auth wiring

**The proxy signs in as itself.** No secret is involved, only the identity's client id
([`Program.cs`](../quote_proxy/Program.cs), [`QuotesForwarder.cs`](../quote_proxy/QuotesForwarder.cs)):

```csharp
builder.Services.AddSingleton<TokenCredential>(
    new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId)));

var token = await credential.GetTokenAsync(_tokenRequest, cancellationToken);
request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
```

**The API accepts only a caller with the app role**
([`Program.cs`](../quote_backend/Program.cs)). Issuer and audience are in
[`appsettings.json`](../quote_backend/appsettings.json):

```csharp
.AddPolicy(ProxyOnlyPolicy, policy => policy.RequireClaim("roles", "Quotes.ReadWrite"));
```

**The API reaches Azure SQL the same way.** It refuses to start if the connection string has a password:

```
Server=tcp:sql-quotehub-….database.windows.net,1433;Database=quotehub;Authentication=Active Directory Managed Identity;User Id=<client id>
```

**GitHub Actions signs in with OIDC.** The workflow holds three ids and no secrets. Azure trusts only
this repo's `main` branch:

```yaml
- uses: azure/login@v3
  with:
    client-id: 88e11a67-8f38-4f9b-a12a-9a815d304dd7
    tenant-id: eb85a180-65fd-4801-8443-0207a211d625
    subscription-id: 7ea40de2-d544-427b-a61d-104d4732ce44
```

Pull requests only build and test. A merge to `main` also deploys, then runs
[`smoke-test.sh`](../infra/smoke-test.sh) against the live site.

## 3. Verification log

Checked on 24 December 2026.

### Live site and Lighthouse

https://wonderful-tree-060f6fb00.5.azurestaticapps.net loads, and `GET /api/quotes` returns the quotes
from Azure SQL.

| Lighthouse 13.9.1, live site | Performance | Accessibility | Best practices | SEO |
| --- | --- | --- | --- | --- |
| Mobile, median of 3 runs (98, 99, 94) | **98** | 100 | 100 | 100 |
| Desktop, 1 run | **100** | 100 | 100 | 100 |

Reports: [mobile 1](lighthouse/mobile1.report.html), [mobile 2](lighthouse/mobile2.report.html),
[mobile 3](lighthouse/mobile3.report.html), [desktop](lighthouse/desktop.report.html). The site was
already awake, and the runs are from before the search and "Starting the backend" changes listed below. The first round scored
91 for SEO because there was no `robots.txt`; adding one fixed it.

### The API call uses a Managed Identity token

| Call | Result | What it shows |
| --- | --- | --- |
| `GET /api/quotes` on the API, no token | 401 | A token is required, even for the list |
| The same, with a real Entra token for my own account | 403 | A valid token isn't enough without the role |
| Through the site, before the proxy had the role | 502 (the proxy logged a 403 from the API) | The proxy's own token was being checked |
| Through the site, after giving the role to `id-quote-proxy` | 200 | The Managed Identity token is what gets in |

`id-quote-proxy` is the **only** holder of `Quotes.ReadWrite` on `QuotesApi-Entra`, so a 200 can only
come from its token.

### No secret stored

| Where | Found |
| --- | --- |
| `ca-quote-backend` | No secrets. One setting: the connection string, with no password |
| `ca-quote-proxy` | No secrets. Three settings: the API's URL, a client id, the token scope |
| `swa-quotehub` app settings | Empty |
| `QuotesApi-Entra` and `github-quotehub-deploy` | 0 client secrets, 0 certificates |
| Azure SQL | Entra sign-in only; password logins are off |
| Container registry | Admin user off; images are pulled with Managed Identity |
| Repo and workflow | A search for passwords, keys and tokens found none; the workflow uses no GitHub secrets |

Static Web Apps always has a deployment token of its own. It isn't saved in GitHub: the workflow reads
it from Azure during the run and masks it.

### States exercised

| State | Where | Result |
| --- | --- | --- |
| Loading | Live, API held back | Skeleton cards, then the list |
| Loading for over 3 seconds | Local, slow stand-in API | "Starting the backend…" above the skeletons; it goes away when the quotes load |
| Error | Live, API calls blocked | "Couldn't load quotes"; **Retry** recovers |
| Empty | Local, empty database | "No quotes yet" |
| No search match | Live | "No quotes match", with **Clear search** |
| Not found, `/quotes/99999` | Local | Not-found message |
| Signed out, `/quotes/1` | Live | Goes to `/login?returnUrl=/quotes/1`; the API call gets 401 |
| Signed in | Live, my account | Sign-in returns to the quote; adding a quote and deleting my own work |
| Someone else's quote | Live, my account | Refused: "You can only delete quotes you added." |
| Forged `x-ms-client-principal` | Live, through the site and directly at the proxy | 401 both ways |
| Proxy's token refused, API down, API hanging | Local | 502, 502, and 504 after 40 s. Never 401, so a signed-in user isn't sent to log in |

| Loading | Error | Search |
| --- | --- | --- |
| ![Skeleton cards while the quotes load](screenshots/day-17/live-loading.png) | ![Error message with a Retry button](screenshots/day-17/live-error.png) | ![Searching "dream dream" finds "Dream, dream, dream."](screenshots/day-17/live-search.png) |

Automated tests: 51 unit tests, and 27 contract tests that run against the real proxy and API.

### The wrong assumption I caught: who GitHub says it is

The agent set Azure to trust `repo:thinkbridge-rnd/tushar28:ref:refs/heads/main`, the usual format in
the documentation. The first deployment from `main` failed at sign-in, and I took the log back to it:

```
AADSTS700213: No matching federated identity record found for presented assertion subject
'repo:thinkbridge-rnd@161419152/tushar28@1487932253:ref:refs/heads/main'
```

This organisation's tokens include GitHub's permanent ids for the owner and the repo. The fix was to
trust that exact subject, **not** to fall back to a client secret. The re-run then deployed. It is also
stricter: another repo that later takes the same name isn't trusted.

Verification also caught:

- **A time limit in the wrong place.** The proxy's 40-second limit covered the API call but not getting
  the token. With no identity available, a request hung for over 55 seconds, and Static Web Apps gives
  up at 45. One limit now covers both.
- **A sleeping database looked like a crash.** The first visitor got a 504 and then a 500, which the app
  doesn't retry. The API now answers 503 after 25 seconds, which it does.
- **Search missed obvious matches.** "dream dream" didn't find "Dream, dream, dream", and only the
  current page was searched. I had it cover every quote and ignore capitals, spaces and punctuation.
- **A long wait with no explanation.** After a quiet spell I saw only skeleton cards for about a minute,
  because the backend scales to zero. The page now says "Starting the backend…" when an answer takes
  over 3 seconds; a normal load never shows it.

  ![Starting the backend message above the skeleton cards](screenshots/day-17/backend-starting.png)

### What breaks if the API changes

| Change | What happens | What catches it |
| --- | --- | --- |
| The proxy loses `Quotes.ReadWrite`, or the role is renamed | Every quotes call gives 502; the list shows "Can't reach the Quotes API" | Smoke test: "list is public" |
| The API's audience or tenant changes | The same: the API answers 401 and the proxy turns it into 502 | Smoke test |
| The site is unlinked from the proxy | `/api` stops working. If the proxy's sign-in check is removed too, anyone could forge a user | Smoke test: "proxy called directly, forged user" |
| `GET /api/quotes` moves or is renamed | 404 from the proxy, which forwards only known routes | Contract tests, smoke test |
| A field is renamed, e.g. `text` to `body` | Cards show no text, with no error | Contract tests |
| The list becomes `{ items, total }` | The list fails to load | Contract tests |
| The repo is renamed or moved to another organisation | Deployments fail at sign-in; the live site keeps running | The workflow |

A new role assignment can also seem not to work: Azure caches Managed Identity tokens for up to
24 hours, and restarting the app doesn't clear them. This happened during the deployment.

### Not done, or not proven

- **Custom domain:** I don't have one yet. The site uses its `azurestaticapps.net` address.
- **Token claims:** I proved the token by who holds the role and what gets refused. I didn't capture the
  claims of a real proxy token, which my brief asked for.
- **Waking up:** the 503 was tested against a simulated stuck database, not one that was really asleep.
  The first visit after a long quiet spell still takes about a minute; the page now explains why.
- **Database changes** are applied by hand. The pipeline has no access to the database.
