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

// Day 11 fix (day-11/drop-p99-10x): the same response in two projections,
// whatever the number of authors. Both use IX_Quotes_AuthorId_CreatedAt.
app.MapGet("/api/v2/authors/with-quotes", async (AppDbContext db, CancellationToken ct) =>
{
    // 1. Authors and their counts: the count is a correlated subquery, one
    //    index seek per author that reads only the narrow index.
    var authors = await db.Authors
        .OrderBy(a => a.Name)
        .Select(a => new
        {
            a.Id,
            a.Name,
            a.KnownFor,
            QuoteCount = db.Quotes.Count(q => q.AuthorId == a.Id),
        })
        .ToListAsync(ct);

    // 2. Latest three per author, as CROSS APPLY (SELECT TOP(3) ...): a seek
    //    per author that stops after 3 index rows, already in CreatedAt DESC
    //    order, so no sort. Selecting a.Id inside the subquery is what keeps it
    //    an APPLY. Without it (or with .Take(3) in a collection projection)
    //    EF Core rewrites it as ROW_NUMBER() over every quote joined back, which
    //    with this index means 100,000 key lookups for 75 rows.
    var latest = await db.Authors
        .SelectMany(a => db.Quotes
            .Where(q => q.AuthorId == a.Id)
            .OrderByDescending(q => q.CreatedAt)
            .Take(3)
            .Select(q => new { AuthorId = a.Id, Quote = new AuthorQuote(q.Id, q.Text, q.CreatedAt) }))
        .ToListAsync(ct);

    var latestByAuthor = latest.ToLookup(x => x.AuthorId, x => x.Quote);

    var response = authors
        .Select(a => new AuthorWithQuotes(
            a.Id,
            a.Name,
            a.KnownFor,
            a.QuoteCount,
            latestByAuthor[a.Id].OrderByDescending(q => q.CreatedAt).ToList()))
        .ToList();

    return Results.Ok(response);
});

app.Run();
