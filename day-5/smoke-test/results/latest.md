Run 2026-12-12 11:12 local time against `https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io`.

**37 of 37 checks passed, 0 failed.** First call: 90 ms. Other calls: p50 16 ms, max 75 ms.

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
