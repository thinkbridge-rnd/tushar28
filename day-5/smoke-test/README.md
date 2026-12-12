# Day 5 — Smoke-test the deployed API and Week 1 reflection

**Exercise:** hit every endpoint on the deployed URL, confirm everything works end
to end, note anything that feels fragile, and write a 500-word Week 1 reflection.

| Deliverable | Where |
| --- | --- |
| Every endpoint on the deployed URL, verified end to end | [1. Smoke test](#1-smoke-test-every-endpoint-on-the-deployed-url) |
| Anything that feels fragile | [2. What feels fragile](#2-what-feels-fragile) |
| Week 1 reflection | [3. Week 1 reflection](#3-week-1-reflection) |

**Deployed URL:** https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io
(deployed with [azd](../azd-deploy/README.md), image from
[container-image](../container-image/README.md)).

## Result at a glance

| | |
| --- | --- |
| Endpoints covered | **11 of 11** API routes, plus `/health` and an unknown route |
| Checks | **37 of 37 passed** ([`results/latest.md`](results/latest.md), [`results/latest.json`](results/latest.json)) |
| Auth paths | anonymous, malformed token, custom JWT, real Entra ID token |
| Data flow | quote and collection created, read back, listed, changed, deleted, and confirmed gone |
| Latency (warm) | p50 16 ms, max 75 ms |
| Cold start | **16.9 s** for the first request after scale-to-zero |
| Fragile | data lost on every scale-to-zero, unauthenticated collections, no Polly in the deployed build (see [section 2](#2-what-feels-fragile)) |

## 1. Smoke test: every endpoint on the deployed URL

### How it is verified

The first version of this smoke test sent each request with a body and pasted
the response. That showed the endpoints answered, but it didn't verify the
deployment. This version is a script,
[`smoke-test.ps1`](smoke-test.ps1), that you can run again and that fails loudly:

- **Every route, and more than the happy path.** Each endpoint gets a
  success case, a validation failure and an auth failure where it has one,
  which adds up to 37 checks.
- **Response content, not just status codes.** Bodies, `Location` headers,
  problem-details `errors`, error messages and `Content-Type` are checked
  against what was sent.
- **End to end through the database.** The test creates a quote, reads it back
  anonymously, finds it in the paged list, adds it to a new collection, checks
  the collection returns that quote's text, removes it, deletes the quote, and
  confirms it is gone. Each step uses the ids returned by the step before.
- **Real authentication.** The Entra token is a real one from
  `az account get-access-token` (scope `quotes.write`, issuer
  `login.microsoftonline.com/<tenant>/v2.0`). Production seeds no user, so
  `/api/auth/login` cannot issue a custom JWT. Instead the script signs a
  10-minute HS256 token with the deployment's own `JWT_SIGNING_KEY` from the
  azd env. Neither the key nor any token is printed.
- **A clear verdict.** Each check prints `PASS`/`FAIL` with the reason. The
  script exits with code 1 if any check fails and writes a Markdown and a JSON
  report.

Run it (from `day-5/smoke-test`, after `az login`; it reads the URL from the azd env):

```powershell
powershell -ExecutionPolicy Bypass -File .\smoke-test.ps1
```

### Endpoint coverage

| Endpoint | Auth required | Checks | Verified |
| --- | --- | ---: | --- |
| `GET /health` | none | 2 | `200`, body `Healthy` |
| `POST /api/auth/login` | none | 3 | missing fields → 400 with message; unknown user → 401; malformed JSON → 400, not 500 |
| `POST /api/auth/refresh` | none | 2 | missing token → 400; unknown token → 401 |
| `GET /api/quotes` | any JWT | 7 | no token / bad token → 401; custom and Entra → 200 JSON; `size=0`, `size=101` → 400; created quote is listed |
| `POST /api/quotes` | `quotes.write` | 4 | no token → 401; custom JWT → 403; empty fields → 400 with `Author` and `Text` errors; valid → 201 with `Location` and matching body |
| `GET /api/quotes/{id}` | none | 4 | created quote read back; `0` → 400; unknown → 404; after delete → 404 |
| `DELETE /api/quotes/{id}` | `quotes.write` + owner | 3 | custom JWT → 403; owner → 204; second delete → 403 |
| `POST /api/collections` | **none** | 2 | empty name → 400 with `errors.name`; valid → 201 with `Location` |
| `POST /api/collections/{id}/items` | **none** | 3 | add → 204; duplicate → 400 "already exists"; unknown quote → 404 |
| `GET /api/collections/{id}` | **none** | 3 | returns the added quote's text; empty after removal; unknown → 404 |
| `GET /api/collections` | **none** | 1 | new collection listed with 1 item |
| `DELETE /api/collections/{id}/items/{quoteId}` | **none** | 2 | remove → 204; again → 400 |
| unknown route | none | 1 | `404` |

### Results

Run 2026-12-12 11:12 local time (05:42 UTC) against the deployed URL.

| # | Area | Check | Request | Auth | Expected | Actual | ms | Result |
|---:|---|---|---|---|---:|---:|---:|---|
| 1 | Health | Health check (first call, may be a cold start) | `GET /health` | none | 200 | 200 | 90 | PASS |
| 2 | Health | Health check (warm) | `GET /health` | none | 200 | 200 | 10 | PASS |
| 3 | Health | Unknown route returns 404 | `GET /api/does-not-exist` | none | 404 | 404 | 12 | PASS |
| 4 | Auth | Login without email/password is rejected | `POST /api/auth/login` | none | 400 | 400 | 19 | PASS |
| 5 | Auth | Login with unknown user is rejected | `POST /api/auth/login` | none | 401 | 401 | 19 | PASS |
| 6 | Auth | Malformed JSON gives 400, not 500 | `POST /api/auth/login` | none | 400 | 400 | 18 | PASS |
| 7 | Auth | Refresh without token is rejected | `POST /api/auth/refresh` | none | 400 | 400 | 18 | PASS |
| 8 | Auth | Refresh with unknown token is rejected | `POST /api/auth/refresh` | none | 401 | 401 | 31 | PASS |
| 9 | Quotes | List quotes without a token | `GET /api/quotes` | none | 401 | 401 | 10 | PASS |
| 10 | Quotes | List quotes with a malformed token | `GET /api/quotes` | garbage | 401 | 401 | 10 | PASS |
| 11 | Quotes | List quotes with custom JWT | `GET /api/quotes` | custom | 200 | 200 | 12 | PASS |
| 12 | Quotes | List quotes with Entra token | `GET /api/quotes` | entra | 200 | 200 | 14 | PASS |
| 13 | Quotes | Page size 0 fails validation | `GET /api/quotes?size=0` | entra | 400 | 400 | 11 | PASS |
| 14 | Quotes | Page size 101 fails validation | `GET /api/quotes?size=101` | entra | 400 | 400 | 11 | PASS |
| 15 | Quotes | Create quote without a token | `POST /api/quotes` | none | 401 | 401 | 11 | PASS |
| 16 | Quotes | Create quote with custom JWT (no quotes.write scope) | `POST /api/quotes` | custom | 403 | 403 | 45 | PASS |
| 17 | Quotes | Create quote with empty fields fails validation | `POST /api/quotes` | entra | 400 | 400 | 55 | PASS |
| 18 | Quotes | Create quote with Entra token | `POST /api/quotes` | entra | 201 | 201 | 68 | PASS |
| 19 | Quotes | Read the created quote back (anonymous) | `GET /api/quotes/2` | none | 200 | 200 | 12 | PASS |
| 20 | Quotes | Created quote appears in the list | `GET /api/quotes?page=1&size=100` | entra | 200 | 200 | 12 | PASS |
| 21 | Quotes | Quote id 0 fails validation | `GET /api/quotes/0` | none | 400 | 400 | 12 | PASS |
| 22 | Quotes | Unknown quote id returns 404 | `GET /api/quotes/999999` | none | 404 | 404 | 12 | PASS |
| 23 | Collections | Create collection with empty name fails validation | `POST /api/collections` | none | 400 | 400 | 20 | PASS |
| 24 | Collections | Create collection (no token needed) | `POST /api/collections` | none | 201 | 201 | 22 | PASS |
| 25 | Collections | Add the created quote to the collection | `POST /api/collections/2/items` | none | 204 | 204 | 22 | PASS |
| 26 | Collections | Adding the same quote twice is rejected | `POST /api/collections/2/items` | none | 400 | 400 | 68 | PASS |
| 27 | Collections | Adding an unknown quote returns 404 | `POST /api/collections/2/items` | none | 404 | 404 | 19 | PASS |
| 28 | Collections | Collection details include the quote text | `GET /api/collections/2` | none | 200 | 200 | 19 | PASS |
| 29 | Collections | Collection appears in the list | `GET /api/collections` | none | 200 | 200 | 12 | PASS |
| 30 | Collections | Remove the quote from the collection | `DELETE /api/collections/2/items/2` | none | 204 | 204 | 16 | PASS |
| 31 | Collections | Collection is empty after removal | `GET /api/collections/2` | none | 200 | 200 | 11 | PASS |
| 32 | Collections | Removing it again is rejected | `DELETE /api/collections/2/items/2` | none | 400 | 400 | 12 | PASS |
| 33 | Collections | Unknown collection returns 404 | `GET /api/collections/999999` | none | 404 | 404 | 35 | PASS |
| 34 | Quotes | Delete quote with custom JWT (no scope) | `DELETE /api/quotes/2` | custom | 403 | 403 | 22 | PASS |
| 35 | Quotes | Delete own quote with Entra token | `DELETE /api/quotes/2` | entra | 204 | 204 | 75 | PASS |
| 36 | Quotes | Deleted quote is gone | `GET /api/quotes/2` | none | 404 | 404 | 12 | PASS |
| 37 | Quotes | Deleting it again returns 403, not 404 | `DELETE /api/quotes/2` | entra | 403 | 403 | 74 | PASS |

### The first run failed, and that was useful

The first run reported **35 of 37**. Both failures were mistakes in the test, and
only checking the response body caught them:

1. `POST /api/auth/refresh` with `{"refreshToken": "..."}` returned **400
   "Refresh token is required."**, not 401. `RefreshRequest` maps the field to
   `refresh_token` (snake_case), while every other request uses camelCase.
   The status code looked plausible, and the message was the only clue.
2. The collection details check looked for `quotes[0].id`, but
   `CollectionQuoteResponse` names the field `quoteId`. A status-only check
   would have passed.

After fixing the field names in the script (the API was not changed), the run
above passed 37 of 37.

### Cold start, measured separately

The script's first call above was warm, because a replica was already running.
The real cold start came from the first request of the session, sent while the
app was scaled to zero:

```
$ curl -s -o /dev/null -w "%{http_code} %{time_total}s\n" https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io/health
200 16.918410s
```

`az containerapp replica list` shows that this request started the running
replica (created `2026-12-12T05:39:29Z`):

```
Name                                                  Created               State
----------------------------------------------------  --------------------  -------
ca-api-yxumfy6hwna2y--azd-1797050132-74f7d94c4-jhs5t  2026-12-12T05:39:29Z  Running
```

## 2. What feels fragile

Ordered by impact. Each item is either observed in this run or read from the
deployed configuration, and says which.

| # | Fragility | Evidence | Fix before production |
| ---: | --- | --- | --- |
| 1 | **All data is lost whenever the app scales to zero.** SQLite lives in `/tmp` inside the container, `minReplicas` is 0, and the cool-down is 300 s. | **Observed.** `generate-traffic.ps1` created 20 "Traffic N" collections at 04:26–04:56 UTC. After the app scaled to zero, `GET /api/collections` returned only the smoke-test collection, and the new quote and collection both got **id 1**. | Azure SQL (the SQL Server provider already exists), or at least an Azure Files volume. |
| 2 | **Replicas would not share data.** Up to 3 replicas, each with its own SQLite file: a write on one replica is invisible on the others. | **From config** (`maxReplicas: 3`, no volumes). Not observed, because only 1 replica ran. | Same fix as #1. |
| 3 | **16.9 s cold start.** The first caller after an idle period waits about 17 s. | **Observed** (curl above). | `minReplicas: 1` for anything user-facing. |
| 4 | **Collections have no authentication.** Anyone can create collections, add or remove items, and choose any `ownerId` in the request body. | **Observed.** Checks 23–33 all passed without a token. | Require auth and take the owner from the token's `oid`, as quotes do. |
| 5 | **No Polly resilience in the deployed build.** The deployed image comes from `container-image/QuotesApi`, which has no `Microsoft.Extensions.Http.Resilience`. The [polly-resilience](../polly-resilience/README.md) work isn't deployed, so the Entra metadata fetch has no retries. | **From the source** that azd builds. | Deploy from the latest project folder. |
| 6 | **Login cannot succeed in production.** No user is seeded outside Development and there is no sign-up endpoint, so the custom-JWT flow only works with a token signed outside the API. | **Observed** (check 5). | A real user store, or remove custom JWT and use Entra only. |
| 7 | **Inconsistent API contract.** `refresh_token` is snake_case where everything else is camelCase, and a misnamed field comes back as "Refresh token is required." | **Observed** (first run, failure 1). | Use camelCase, and return a clearer error for a body that doesn't match. |
| 8 | **Delete of a missing quote returns 403, not 404.** The ownership check runs before the existence check, so "not found" looks like "not yours". | **Observed** (check 37). | Look up the quote first, then authorize. |
| 9 | **Read rules are inconsistent.** `GET /api/quotes/{id}` is anonymous, but `GET /api/quotes` needs a token. | **Observed** (checks 9 and 19). | Decide on one rule for reads. |
| 10 | **Smoke-test data stays behind.** There is no `DELETE /api/collections/{id}`, so each run leaves an empty collection (for now, #1 wipes them anyway). | **Observed.** | Add the endpoint, or point smoke tests at a separate environment. |

## 3. Week 1 reflection

### Weekly Reflection – Week 1: Learning, AI, and Engineering Mindset

This first week has been a great learning experience for me. One of the biggest things I noticed was how AI accelerated my development workflow. It helped me significantly with documenting code, creating well-structured files and folder structures, and writing unit tests. For example, AI helped me write 12 integration tests in a single day using `WebApplicationFactory`, covering quotes, authentication and collections. It also helped with repetitive development activities such as writing commit messages, pushing code, and managing CI workflows. This allowed me to spend more time understanding concepts and implementing actual solutions rather than getting stuck on repetitive tasks.

However, I also learned that AI-generated code is not always the best engineering solution, even when it works perfectly. One example was when I asked AI to create an API to retrieve quotes from a database. It initially generated a basic query that retrieved all records and returned them in a single response. This worked perfectly when I had around 100 quotes, but when I started thinking about real-world scalability, I realized the problem. Retrieving everything in one request could consume significant database resources, increase response times, and make the application unresponsive. A better approach is pagination, where we retrieve only 20–30 records per request and allow users to request more when needed. Another example was a bug in the EF Core mapping for `CollectionItems.QuoteId`. It passed all my SQLite tests, but when I ran smoke tests against SQL Server using Testcontainers, they failed with "Cannot insert explicit value for identity column", because EF treated `QuoteId` as an auto-generated column. After these experiences, I realized that an engineer should not simply check whether code works without errors. We must also evaluate whether the solution is scalable, maintainable, and appropriate for real-world requirements. We should question whether a solution is under-engineered, over-engineered, or actually necessary.

Another important challenge for me this week was adjusting to a professional office environment. Since this was my first experience working in an office while learning through practical assignments and deadlines, I sometimes felt nervous. That nervousness affected my confidence and sometimes prevented me from performing at my full potential. By the end of the week, I started believing in my ability to complete this six-week program successfully and earn the Apprentice Software Engineer offer. My plan for Week 2 is to work on my confidence, trust my abilities, ask questions whenever I get stuck, and give my 100% effort.

What surprised me most about this week was how much we could learn and implement in such a short period. Initially, the pace and number of tasks felt overwhelming, but I gradually realized how quickly I could improve through practical implementation. I also understood that using AI effectively requires more than just knowing how to write prompts. We need to understand its suggestions, question its decisions, and take responsibility for the final implementation.

I am ending Week 1 with more confidence than I started with, and I am ready to give my best in the remaining five weeks.
