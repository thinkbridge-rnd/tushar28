# Day 17 — Deploy to Azure: Static Web Apps + Managed Identity (directed, then verified)

**Live site: https://wonderful-tree-060f6fb00.5.azurestaticapps.net**

**Exercise:** Direct Claude Code to put the Angular app live on Azure Static Web Apps, calling my
Week-1 Quotes API with a Managed Identity token and no stored client secret. Lighthouse ≥ 95.

| Deliverable | Status |
| --- | --- |
| (1) Brief to the agent | [Below](#1-my-brief-to-the-agent) |
| (2) Agent's output | API: [`quote_backend/`](../quote_backend/) · Managed Identity call: [`quote_proxy/`](../quote_proxy/) · Azure resources: [`infra/`](../infra/) · Site config: [`staticwebapp.config.json`](../quotes-client/public/staticwebapp.config.json) · CI/CD: [`quotehub-deploy.yml`](../../.github/workflows/quotehub-deploy.yml) |
| (3) Verification log | To be written. Lighthouse reports: [`docs/lighthouse/`](lighthouse/) |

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
