using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Extensions;

namespace Quotes.Tests.Unit.Infrastructure;

/// <summary>
/// The provider switch decides which database (and which migrations) the API
/// talks to. A deploy-config typo must fail loudly at startup rather than
/// silently fall back to a local SQLite file.
/// </summary>
public class InfrastructureExtensionsTests
{
    private static IServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        return new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
    }

    private static AppDbContext ResolveContext(IServiceProvider provider) =>
        provider.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    [Fact]
    public void AddInfrastructure_WhenProviderIsNotSet_UsesSqlite()
    {
        var provider = Build(new()
        {
            ["ConnectionStrings:DefaultConnection"] = "Data Source=test.db",
        });

        var context = ResolveContext(provider);

        context.Should().BeOfType<AppDbContext>();
        context.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.Sqlite");
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("sqlserver")]
    [InlineData("SQLSERVER")]
    public void AddInfrastructure_WhenProviderIsSqlServerInAnyCase_UsesSqlServerContext(string name)
    {
        var provider = Build(new()
        {
            ["Database:Provider"] = name,
            ["ConnectionStrings:SqlServer"] = "Server=localhost;Database=Quotes;Trusted_Connection=True;",
        });

        var context = ResolveContext(provider);

        // App code resolves AppDbContext; SQL Server must hand back the subclass
        // that owns the SQL Server migrations.
        context.Should().BeOfType<SqlServerAppDbContext>();
        context.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.SqlServer");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddInfrastructure_WhenSqlServerConnectionStringIsMissing_Throws(string? connectionString)
    {
        var act = () => Build(new()
        {
            ["Database:Provider"] = "SqlServer",
            ["ConnectionStrings:SqlServer"] = connectionString,
        });

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("ConnectionStrings:SqlServer is missing.");
    }

    [Fact]
    public void AddInfrastructure_WhenProviderIsUnknown_ThrowsInsteadOfFallingBackToSqlite()
    {
        var act = () => Build(new()
        {
            ["Database:Provider"] = "Postgres",
        });

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Unknown Database:Provider 'Postgres'. Use 'Sqlite' or 'SqlServer'.");
    }
}
