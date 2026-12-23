# Days 13–17: Angular (QuoteHub)

This is one Angular 21 app, [`quotes-client/`](quotes-client/), extended assignment by assignment instead of copied each day. Each assignment is a branch with a pull request into `main`, so its diff shows only what that task changed. Each has a write-up in [`docs/`](docs/).

| Day | Assignment | Branch | Write-up |
|---|---|---|---|
| 13 | Signals + zoneless + standalone | `day-13-signals-zoneless` | [day-13-signals-zoneless.md](docs/day-13-signals-zoneless.md) |
| 13 | A real component from a spec: list + detail | `day-13-list-detail` | [day-13-list-detail.md](docs/day-13-list-detail.md) |
| 14 | Reactive forms + accessibility: create a quote | `day-14-reactive-forms` | [day-14-reactive-forms.md](docs/day-14-reactive-forms.md) |
| 14 | Signal Forms preview: the same form, compared (`?form=signal`) | `day-14-signal-forms` | [day-14-signal-forms.md](docs/day-14-signal-forms.md) |
| 15 | HttpClient + interceptors: contract test, auth header, retry with backoff, ProblemDetails → typed error | `day-15-httpclient-interceptors` | [day-15-httpclient-interceptors.md](docs/day-15-httpclient-interceptors.md) |
| 16 | Routing: lazy routes, functional auth guard, `/quotes/:id`, View Transitions | `day-16-routing-guards` | [day-16-routing-lazy-guards.md](docs/day-16-routing-lazy-guards.md) |
| 16 | State management, signals first: a signal store service, verified, and when to move to NgRx | `day-16-signals-state` | [day-16-signals-state.md](docs/day-16-signals-state.md) |

**Stack:**
- Angular 21: standalone components, zoneless, signals
- Tailwind CSS v4
- The Week-1 Quotes API in [`day-1/piece2/QuotesApi`](../day-1/piece2/QuotesApi)

## Run it

```bash
# 1. API: http://localhost:5139
cd day-1/piece2/QuotesApi
dotnet run --launch-profile http

# 2. App: http://localhost:4200 (/api is proxied to the API by proxy.conf.json)
cd day-13-to-17-angular/quotes-client
npm install
npx ng serve
```

**Tests:** `npm test` runs the unit tests (no server needed). `npm run test:contract` runs the Day 15 characterization test against the **running** API (set `QUOTES_API_URL` to point elsewhere). It adds two quotes and deletes them again, so run it against a throwaway database.

**Add-quote form:** http://localhost:4200 opens the reactive-forms version. http://localhost:4200/?form=signal opens the Signal Forms version. Both render the same dialog, so the Day 14 write-ups share one set of screenshots, [`docs/screenshots/day-14-reactive-forms/`](docs/screenshots/day-14-reactive-forms/).
