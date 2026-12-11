using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Extensions;
using Serilog.Core;
using Serilog.Events;
using Xunit.Abstractions;

namespace Quotes.Tests.Integration.Resilience;

/// <summary>
/// End to end: a request with an Entra ID token makes JwtBearer fetch Entra's OIDC
/// metadata and signing keys through the resilient "entra-id" client. A fake Entra
/// answers instead of login.microsoftonline.com and fails on purpose.
/// </summary>
public class EntraIdMetadataRetryTests(ITestOutputHelper output) : IDisposable
{
    private readonly QuotesApiFactory _baseFactory = new();
    private readonly CollectingSink _sink = new(output);
    private readonly RSA _signingKey = RSA.Create(2048);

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

    [Fact]
    public async Task EntraStaysDown_EveryRetryIsLogged_AndTheRequestIsRejectedNot500()
    {
        var entra = new FakeEntraId(_signingKey, metadataFailures: int.MaxValue);
        var client = CreateClient(entra);

        var response = await client.GetAsync("/api/quotes");

        // The failure is not swallowed: the token cannot be checked, so the caller gets 401.
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        // JwtBearer may ask for the configuration more than once per request;
        // every fetch is exactly 1 call + 3 logged retries.
        var fetches = entra.MetadataCalls / 4;
        fetches.Should().BeGreaterThanOrEqualTo(1);
        entra.MetadataCalls.Should().Be(fetches * 4, "each fetch is 1 call + 3 retries");
        RetryLogs().Should().HaveCount(fetches * 3);
        RetryLogs().Should().Contain(m => m.Contains("entra-id: retry 3 of 3"));
        _sink.Events.Should().Contain(e =>
            e.Level == LogEventLevel.Error || e.Exception != null,
            "JwtBearer logs that it could not get the configuration");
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

        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var token = CreateEntraToken(
            configuration["EntraId:TenantId"]!,
            configuration["EntraId:Audience"]!);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private string CreateEntraToken(string tenantId, string audience)
    {
        var key = new RsaSecurityKey(_signingKey) { KeyId = FakeEntraId.KeyId };

        var token = new JwtSecurityToken(
            issuer: $"https://login.microsoftonline.com/{tenantId}/v2.0",
            audience: audience,
            claims: [new Claim("oid", "entra-user-1"), new Claim("scp", "quotes.write")],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private List<string> RetryLogs() =>
        _sink.Events
            .Select(Render)
            .Where(m => m.Contains(": retry "))
            .ToList();

    // RenderMessage() puts quotes around string values; drop them for readable text.
    private static string Render(LogEvent logEvent) =>
        logEvent.RenderMessage().Replace("\"", "");

    public void Dispose()
    {
        _baseFactory.Dispose();
        _signingKey.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Stands in for login.microsoftonline.com: metadata (failing N times), then the signing keys.</summary>
    private sealed class FakeEntraId(RSA signingKey, int metadataFailures) : HttpMessageHandler
    {
        public const string KeyId = "test-key";

        private int _metadataCalls;

        public int MetadataCalls => _metadataCalls;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;

            if (uri.AbsolutePath.EndsWith("/.well-known/openid-configuration"))
            {
                if (Interlocked.Increment(ref _metadataCalls) <= metadataFailures)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                var issuer = uri.GetLeftPart(UriPartial.Path).Replace("/.well-known/openid-configuration", "");
                return Json($$"""{ "issuer": "{{issuer}}", "jwks_uri": "{{issuer}}/keys" }""");
            }

            if (uri.AbsolutePath.EndsWith("/keys"))
            {
                var parameters = signingKey.ExportParameters(includePrivateParameters: false);
                return Json($$"""
                    { "keys": [ {
                        "kty": "RSA", "use": "sig", "alg": "RS256", "kid": "{{KeyId}}",
                        "n": "{{Base64UrlEncoder.Encode(parameters.Modulus)}}",
                        "e": "{{Base64UrlEncoder.Encode(parameters.Exponent)}}"
                    } ] }
                    """);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static Task<HttpResponseMessage> Json(string body) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }

    /// <summary>Program.cs reads Serilog sinks from DI, so this sees every app log event.</summary>
    private sealed class CollectingSink(ITestOutputHelper output) : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public IReadOnlyCollection<LogEvent> Events => _events.ToArray();

        public void Emit(LogEvent logEvent)
        {
            _events.Enqueue(logEvent);
            try
            {
                output.WriteLine($"[{logEvent.Level}] {Render(logEvent)}");
            }
            catch (InvalidOperationException)
            {
                // Logged after the test finished; nothing to show it in.
            }
        }
    }
}
