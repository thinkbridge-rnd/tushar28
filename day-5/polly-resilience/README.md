# Day 5 — Add Polly resilience to HTTP calls

**Exercise:** paste your HttpClient, your resilience handler config, and a test
that forces a transient failure and shows the retry logs.

| Deliverable | Where |
| --- | --- |
| HttpClient | [1. HttpClient](#1-httpclient) |
| Resilience handler config | [2. Resilience handler config](#2-resilience-handler-config) |
| Test forcing a transient failure, with retry logs | [3. Test: force a transient failure](#3-test-force-a-transient-failure) |

QuotesApi makes one outbound HTTP call. To validate an Entra ID token, JwtBearer
downloads Entra's OIDC metadata and signing keys from `login.microsoftonline.com`.
That call now goes through a named HttpClient, `entra-id`, with a resilience
handler from `Microsoft.Extensions.Http.Resilience`, which is built on Polly.

## Result at a glance

| Forced failure | What happens | Logged |
| --- | --- | --- |
| Entra returns 503 twice, then 200 | Retried, the token is accepted, the API answers **200** | 2 `WRN` retry lines |
| Entra stays down (always 503) | 3 retries, then the API answers **401**, not 500 | 3 `WRN` retry lines per fetch |
| Circuit breaker, timeouts, 404 | Each one checked on its own in unit tests | `WRN` / `ERR` lines |

Resilience tests: 2 integration + 7 unit, all passing.

## 1. HttpClient

Package (`QuotesApi/QuotesApi.csproj`):

```xml
<PackageReference Include="Microsoft.Extensions.Http.Resilience" Version="10.11.1" />
```

The client ([`Extensions/ResilientHttpClientExtensions.cs`](QuotesApi/Extensions/ResilientHttpClientExtensions.cs)):

```csharp
public static IHttpClientBuilder AddEntraIdHttpClient(
    this IServiceCollection services,
    IConfiguration configuration)
{
    services
        .AddOptions<HttpResilienceOptions>()
        .Bind(configuration.GetSection(HttpResilienceOptions.SectionName));

    var client = services.AddHttpClient(EntraIdClient, http =>
    {
        // The resilience handler owns timeouts; HttpClient's own 100 s limit must not cut it short.
        http.Timeout = Timeout.InfiniteTimeSpan;
    });

    client.AddDefaultResilienceHandler();   // this project's own extension, section 2

    return client;
}
```

JwtBearer uses it in [`Program.cs`](QuotesApi/Program.cs):

```csharp
builder.Services.AddEntraIdHttpClient(builder.Configuration);

// JwtBearer fetches Entra's OIDC metadata and signing keys with its Backchannel.
// Point it at the resilient client instead of a plain HttpClient.
builder.Services
    .AddOptions<JwtBearerOptions>(EntraJwtScheme)
    .Configure<IHttpClientFactory>((options, httpClientFactory) =>
        options.Backchannel = httpClientFactory.CreateClient(
            ResilientHttpClientExtensions.EntraIdClient));
```

## 2. Resilience handler config

From [`Extensions/ResilientHttpClientExtensions.cs`](QuotesApi/Extensions/ResilientHttpClientExtensions.cs).
`AddDefaultResilienceHandler` is this project's own extension method. It is not the
library's `AddStandardResilienceHandler`, because it adds a log line to every
retry, timeout and circuit change. The default values are added here as
comments, and the half-open and closed
handlers are shortened to one line each:

```csharp
return client.AddResilienceHandler("default", (pipeline, context) =>
{
    var options = context.ServiceProvider
        .GetRequiredService<IOptions<HttpResilienceOptions>>().Value;
    var logger = context.ServiceProvider
        .GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);
    var clientName = client.Name;

    pipeline
        .AddTimeout(new HttpTimeoutStrategyOptions
        {
            Name = "total-timeout",
            Timeout = options.TotalTimeout,                        // 10 s
            OnTimeout = args =>
            {
                logger.LogError(
                    "{Client}: call gave up after the total timeout of {Timeout}",
                    clientName, args.Timeout);
                return default;
            }
        })
        .AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = options.MaxRetryAttempts,           // 3
            BackoffType = DelayBackoffType.Exponential,            // 1 s, 2 s, 4 s
            UseJitter = true,
            Delay = options.RetryBaseDelay,
            OnRetry = args =>
            {
                logger.LogWarning(
                    "{Client}: retry {RetryNumber} of {MaxRetries} for {Method} {Uri} in {DelayMs} ms after {Outcome}",
                    clientName,
                    args.AttemptNumber + 1,
                    options.MaxRetryAttempts,
                    args.Context.GetRequestMessage()?.Method,
                    args.Context.GetRequestMessage()?.RequestUri,
                    (int)args.RetryDelay.TotalMilliseconds,
                    Describe(args.Outcome));
                return default;
            }
        })
        .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = options.FailureRatio,                   // 50 %
            SamplingDuration = options.SamplingDuration,           // 30 s
            MinimumThroughput = options.MinimumThroughput,         // 10 calls
            BreakDuration = options.BreakDuration,                 // 30 s
            OnOpened = args =>
            {
                logger.LogError(
                    "{Client}: circuit opened for {BreakDuration} after {Outcome}",
                    clientName, args.BreakDuration, Describe(args.Outcome));
                return default;
            },
            OnHalfOpened = _ => { logger.LogInformation("{Client}: circuit half-open, trying one call", clientName); return default; },
            OnClosed = _ => { logger.LogInformation("{Client}: circuit closed", clientName); return default; }
        })
        .AddTimeout(new HttpTimeoutStrategyOptions
        {
            Name = "attempt-timeout",
            Timeout = options.AttemptTimeout,                      // 3 s
            OnTimeout = args =>
            {
                logger.LogWarning(
                    "{Client}: attempt timed out after {Timeout}",
                    clientName, args.Timeout);
                return default;
            }
        });
});
```

The defaults are in [`Options/HttpResilienceOptions.cs`](QuotesApi/Options/HttpResilienceOptions.cs).
You can override them under the `HttpResilience` section of the configuration.

| Setting | Default |
|---|---|
| `MaxRetryAttempts` | 3 |
| `RetryBaseDelay` | 1 s; exponential, jittered |
| `FailureRatio` | 0.5 |
| `SamplingDuration` | 30 s |
| `MinimumThroughput` | 10 |
| `BreakDuration` | 30 s |
| `AttemptTimeout` | 3 s |
| `TotalTimeout` | 10 s |

### Design choices

- **Strategy order.** The first strategy added is the outermost.
  - The 10-second total timeout wraps everything, so it covers all retries and
    the delays between them.
  - The retry sits outside the circuit breaker. Every attempt counts towards the
    failure ratio, and once the circuit is open, the next call fails at once
    instead of waiting through more retries.
  - Each attempt gets its own 3-second timeout. A hung attempt times out and is
    retried, instead of using up the whole 10-second budget.
- **What is retried.** The `Http*StrategyOptions` defaults treat these as
  transient:
  - 5xx responses, 408 and 429
  - `HttpRequestException`
  - an attempt timeout

  A 4xx such as 404 is not retried, because sending it again would not change
  the answer.
- **Nothing fails silently.**
  - Every retry is logged as a Warning with its attempt number, URL, delay and
    cause.
  - Circuit openings and total timeouts are logged as Errors.
  - When the last retry fails, the caller still gets the error. The client
    returns the failing response, throws `BrokenCircuitException` or throws
    `TimeoutRejectedException`.
  - For a request with an Entra token, JwtBearer cannot get the signing keys.
    It logs the error and the API answers **401**, not 500, and does not accept
    the token unchecked.
## 3. Test: force a transient failure

### End to end (integration)

[`Quotes.Tests.Integration/Resilience/EntraIdMetadataRetryTests.cs`](Quotes.Tests.Integration/Resilience/EntraIdMetadataRetryTests.cs)
starts the whole API with `WebApplicationFactory`. Only the network handler of
the `entra-id` client is replaced, by a fake Entra ID that:

- returns **503 twice** for `/.well-known/openid-configuration`, then the real
  metadata;
- serves a JWKS with a test RSA key, which signs the test's Entra token.

```csharp
[Fact]
public async Task MetadataFailsTwice_RetriesAreLogged_AndTheTokenIsStillAccepted()
{
    var entra = new FakeEntraId(_signingKey, metadataFailures: 2);
    var client = CreateClient(entra);

    var response = await client.GetAsync("/api/quotes");

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    entra.MetadataCalls.Should().Be(3, "two 503s, then a success");
    RetryLogs().Should().HaveCount(2);
    RetryLogs()[0].Should().Contain("entra-id: retry 1 of 3")
        .And.Contain(".well-known/openid-configuration")
        .And.Contain("HTTP 503 ServiceUnavailable");
}

private HttpClient CreateClient(FakeEntraId entra)
{
    var factory = _baseFactory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("HttpResilience:RetryBaseDelay", "00:00:00.010");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILogEventSink>(_sink);

            // Replaces only the network: the resilience handler stays in front of it.
            services
                .AddHttpClient(ResilientHttpClientExtensions.EntraIdClient)
                .ConfigurePrimaryHttpMessageHandler(() => entra);
        });
    });
    // ... adds an Entra ID token signed with the test key
}
```

The test shortens the base delay to 10 ms to keep the run fast.

The retry logs below come from the API's own Serilog console output during the
test. Each line carries the request's TraceId:

```
[16:12:04 WRN] [b24fa67ff28e3cfea19bbff69e3fa859] QuotesApi.Resilience: entra-id: retry 1 of 3 for GET https://login.microsoftonline.com/eb85a180-65fd-4801-8443-0207a211d625/v2.0/.well-known/openid-configuration in 2 ms after HTTP 503 ServiceUnavailable
[16:12:04 WRN] [b24fa67ff28e3cfea19bbff69e3fa859] QuotesApi.Resilience: entra-id: retry 2 of 3 for GET https://login.microsoftonline.com/eb85a180-65fd-4801-8443-0207a211d625/v2.0/.well-known/openid-configuration in 14 ms after HTTP 503 ServiceUnavailable
  Passed Quotes.Tests.Integration.Resilience.EntraIdMetadataRetryTests.MetadataFailsTwice_RetriesAreLogged_AndTheTokenIsStillAccepted [3 s]
```

The second test, `EntraStaysDown_EveryRetryIsLogged_AndTheRequestIsRejectedNot500`,
keeps Entra down. Every fetch makes 1 call plus 3 logged retries, and the
request ends in **401**:

```
[16:12:01 WRN] [572e157572a2ad4e72ea59322df1d3c8] QuotesApi.Resilience: entra-id: retry 1 of 3 for GET https://login.microsoftonline.com/eb85a180-.../v2.0/.well-known/openid-configuration in 9 ms after HTTP 503 ServiceUnavailable
[16:12:01 WRN] [572e157572a2ad4e72ea59322df1d3c8] QuotesApi.Resilience: entra-id: retry 2 of 3 for GET https://login.microsoftonline.com/eb85a180-.../v2.0/.well-known/openid-configuration in 8 ms after HTTP 503 ServiceUnavailable
[16:12:01 WRN] [572e157572a2ad4e72ea59322df1d3c8] QuotesApi.Resilience: entra-id: retry 3 of 3 for GET https://login.microsoftonline.com/eb85a180-.../v2.0/.well-known/openid-configuration in 16 ms after HTTP 503 ServiceUnavailable
  Passed Quotes.Tests.Integration.Resilience.EntraIdMetadataRetryTests.EntraStaysDown_EveryRetryIsLogged_AndTheRequestIsRejectedNot500 [15 s]
```

JwtBearer asked for the configuration a second time within the same request,
so that run logged the same three retries twice.

### Each policy on its own (unit)

[`Quotes.Tests.Unit/Resilience/ResilientHttpClientTests.cs`](Quotes.Tests.Unit/Resilience/ResilientHttpClientTests.cs)
builds the real `entra-id` client with a scripted handler and checks each policy:

| Test | Forced failure | Result |
|---|---|---|
| `TransientFailures_AreRetried_AndEachRetryIsLogged` | 503, 503, then 200 | 200 after 3 calls, 2 retry logs |
| `NetworkErrors_AreRetried` | `HttpRequestException`, then 200 | 200, 1 retry log |
| `WhenEveryRetryFails_TheFailureReachesTheCaller` | always 503 | 4 calls, 3 retry logs, caller gets the 503 |
| `ClientErrors_AreNotRetried` | 404 | 1 call, no retries |
| `CircuitOpens_AtHalfFailures_AndThenFailsFast` | always 503 | circuit opens; the next call throws `BrokenCircuitException` without reaching the service |
| `SlowAttempts_TimeOut_AndAreRetried` | first attempt hangs | attempt times out after 0.2 s, is retried, then 200 |
| `TotalTimeout_StopsTheWholeCall` | every attempt hangs | `TimeoutRejectedException` after the 0.5 s total |

Output of `dotnet test --filter "FullyQualifiedName~Resilience" --logger "console;verbosity=detailed"`
(abridged; the delays are shortened for the test):

```
  Passed ...TransientFailures_AreRetried_AndEachRetryIsLogged [35 ms]
 [Warning] entra-id: retry 1 of 3 for GET https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration in 5 ms after HTTP 503 ServiceUnavailable
 [Warning] entra-id: retry 2 of 3 for GET https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration in 12 ms after HTTP 503 ServiceUnavailable
  Passed ...NetworkErrors_AreRetried [47 ms]
 [Warning] entra-id: retry 1 of 3 for GET https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration in 6 ms after HttpRequestException: Connection refused
  Passed ...CircuitOpens_AtHalfFailures_AndThenFailsFast [97 ms]
 [Warning] entra-id: retry 1 of 3 for GET ... in 11 ms after HTTP 503 ServiceUnavailable
 [Warning] entra-id: retry 2 of 3 for GET ... in 11 ms after HTTP 503 ServiceUnavailable
 [Warning] entra-id: retry 3 of 3 for GET ... in 19 ms after HTTP 503 ServiceUnavailable
 [Error] entra-id: circuit opened for 00:00:30 after HTTP 503 ServiceUnavailable
  Passed ...SlowAttempts_TimeOut_AndAreRetried [279 ms]
 [Warning] entra-id: attempt timed out after 00:00:00.2000000
 [Warning] entra-id: retry 1 of 3 for GET ... in 13 ms after TimeoutRejectedException: The operation didn't complete within the allowed timeout of '00:00:00.2000000'.
  Passed ...TotalTimeout_StopsTheWholeCall [580 ms]
 [Warning] entra-id: attempt timed out after 00:00:00.2000000
 [Warning] entra-id: retry 1 of 3 for GET ... in 13 ms after TimeoutRejectedException: ...
 [Warning] entra-id: attempt timed out after 00:00:00.2000000
 [Warning] entra-id: retry 2 of 3 for GET ... in 3 ms after TimeoutRejectedException: ...
 [Error] entra-id: call gave up after the total timeout of 00:00:00.5000000
Total tests: 7
     Passed: 7
```

## Run it

From `day-5/polly-resilience`:

```powershell
dotnet test Quotes.Tests.Unit --filter "FullyQualifiedName~Resilience" --logger "console;verbosity=detailed"
dotnet test Quotes.Tests.Integration --filter "FullyQualifiedName~Resilience" --logger "console;verbosity=detailed"
```

Full suites: Unit 103, Integration 33 and Authorization 5 tests, all passing.
