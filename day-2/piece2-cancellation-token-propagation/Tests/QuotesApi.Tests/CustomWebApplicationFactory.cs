
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public class CustomWebApplicationFactory
    : WebApplicationFactory<Program>
{
    public FakeCollectionRepository FakeRepository { get; } = new();

    protected override void ConfigureWebHost(
        IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICollectionRepository>();

            services.AddSingleton<ICollectionRepository>(
                FakeRepository
            );
        });
    }
}
