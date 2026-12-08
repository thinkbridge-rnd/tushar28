
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace OrderManagement.Tests.IntegrationTests;

public class CustomWebApplicationFactory
    : WebApplicationFactory<Program>
{
    private readonly string _databaseName =
        Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureServices(services =>
 {
     services.RemoveAll<AppDbContext>();
     services.RemoveAll<DbContextOptions<AppDbContext>>();

     // Remove the original SQL Server provider configuration.
     services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

     // Register InMemory provider for integration tests.
     services.AddDbContext<AppDbContext>(options =>
     {
         options.UseInMemoryDatabase(_databaseName);

         options.ConfigureWarnings(warnings =>
             warnings.Ignore(
                 Microsoft.EntityFrameworkCore.Diagnostics
                     .InMemoryEventId.TransactionIgnoredWarning));
     });
 });
    }
}
