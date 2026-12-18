using Microsoft.EntityFrameworkCore;
using QuotesApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("QuotesPerfDb")));

var app = builder.Build();

// Deliberately slow. One query for the authors, then two more per author
// (latest quotes + count): 2N + 1 round trips. Each per-author query filters
// on Quotes.AuthorId, which has no index.
app.MapGet("/api/authors/with-quotes", async (AppDbContext db, CancellationToken ct) =>
{
    var authors = await db.Authors
        .AsNoTracking()
        .OrderBy(a => a.Name)
        .ToListAsync(ct);

    var response = new List<AuthorWithQuotes>(authors.Count);

    foreach (var author in authors)
    {
        var latest = await db.Quotes
            .AsNoTracking()
            .Where(q => q.AuthorId == author.Id)
            .OrderByDescending(q => q.CreatedAt)
            .Take(3)
            .Select(q => new AuthorQuote(q.Id, q.Text, q.CreatedAt))
            .ToListAsync(ct);

        var count = await db.Quotes
            .CountAsync(q => q.AuthorId == author.Id, ct);

        response.Add(new AuthorWithQuotes(author.Id, author.Name, author.KnownFor, count, latest));
    }

    return Results.Ok(response);
});

app.Run();
