
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Models;
using QuotesApi.Repositories;
using Tests.Authorization.Authentication;

namespace Tests.Authorization;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly bool _authenticate;
    private readonly string _quoteOwnerId;

    public CustomWebApplicationFactory(
        bool authenticate = true,
        string quoteOwnerId = "another-user-id")
    {
        _authenticate = authenticate;
        _quoteOwnerId = quoteOwnerId;
    }

    // Test-only 256-bit signing key so tests never depend on user-secrets
    // (which are absent in CI). Not used outside the test host.
    public const string TestJwtSecretKey =
        "dGVzdC1vbmx5LXNpZ25pbmcta2V5LWZvci1jaS0zMi1ieXRlcyE=";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Jwt:SigningKey", TestJwtSecretKey);
        builder.UseSetting("SeedUser:Email", "seed-user@test.local");
        builder.UseSetting("SeedUser:Password", "Test-Only-Password-123!");

        // No collector runs in tests: telemetry is still created, just not sent.
        builder.UseSetting("Telemetry:ExportToOtlp", "false");

        // Never reach Azure from tests, even when a developer has set a vault.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        builder.ConfigureTestServices(services =>
        {
            // Replace the real repository with our test repository.
            services.RemoveAll<IQuoteRepository>();

            services.AddSingleton<IQuoteRepository>(
                new FakeQuoteRepository(_quoteOwnerId));

            // Use fake authentication only for authenticated tests.
            if (_authenticate)
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultScheme = "Test";
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                    options.DefaultForbidScheme = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    "Test",
                    options => { });
            }
        });
    }
}

public class FakeQuoteRepository : IQuoteRepository
{
    private readonly Quote _quote;

    public FakeQuoteRepository(string ownerId = "another-user-id")
    {
        _quote = new Quote
        {
            Id = 100,
            Author = "Test User",
            Text = "Testing authorization",
            OwnerId = ownerId
        };
    }

    public Task<List<Quote>> GetAllAsync(
        int page,
        int size,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<Quote> { _quote });
    }

    public Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(
            id == _quote.Id ? _quote : null);
    }

    public Task<List<Quote>> GetByIdsAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(
            ids.Contains(_quote.Id) ? new List<Quote> { _quote } : []);
    }

    public Task<Quote> CreateAsync(
        Quote quote,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(quote);
    }

    public Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(id == _quote.Id);
    }
}
