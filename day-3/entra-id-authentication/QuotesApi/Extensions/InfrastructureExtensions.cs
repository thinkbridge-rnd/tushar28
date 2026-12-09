
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // "Sqlite" (default) or "SqlServer". Each provider has its own
        // connection string and its own migrations.
        var provider = configuration["Database:Provider"] ?? DatabaseProviders.Sqlite;

        if (provider.Equals(DatabaseProviders.SqlServer, StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = configuration.GetConnectionString("SqlServer");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "ConnectionStrings:SqlServer is missing.");
            }

            // The app keeps resolving AppDbContext; SQL Server just uses the
            // subclass that owns the SQL Server migrations.
            services.AddDbContext<AppDbContext, SqlServerAppDbContext>(options =>
                options.UseSqlServer(connectionString));
        }
        else if (provider.Equals(DatabaseProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
        {
            var connectionString =
                configuration.GetConnectionString("DefaultConnection");

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(connectionString));
        }
        else
        {
            throw new InvalidOperationException(
                $"Unknown Database:Provider '{provider}'. Use 'Sqlite' or 'SqlServer'.");
        }

        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();

        return services;
    }
}

public static class DatabaseProviders
{
    public const string Sqlite = "Sqlite";

    public const string SqlServer = "SqlServer";
}
