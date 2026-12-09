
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
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            // Replace the real repository with our test repository.
            services.RemoveAll<IQuoteRepository>();
            services.AddSingleton<IQuoteRepository, FakeQuoteRepository>();

            // Use our fake authentication handler instead of Entra ID.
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
        });
    }
}

public class FakeQuoteRepository : IQuoteRepository
{
    private readonly Quote _quote = new()
    {
        Id = 100,
        Author = "Another User",
        Text = "Testing authorization",
        OwnerId = "another-user-id"
    };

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
