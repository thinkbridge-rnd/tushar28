using MediatR;
using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Features.Authors;

// Query: the "authors" screen, one card per author.
public record GetAuthorCardsQuery(int LatestPerAuthor = 3) : IRequest<IReadOnlyList<AuthorCard>>;

// The read model: denormalized and shaped for the card. It has the author's
// fields, the quote count and the latest quotes together, with nothing the
// card does not show. It is not an entity and is never tracked or saved.
public record AuthorCard(
    int Id,
    string Name,
    string KnownFor,
    int QuoteCount,
    IReadOnlyList<AuthorCardQuote> LatestQuotes);

public record AuthorCardQuote(int Id, string Text, DateTime CreatedAt);

public class GetAuthorCardsHandler(AppDbContext db)
    : IRequestHandler<GetAuthorCardsQuery, IReadOnlyList<AuthorCard>>
{
    public async Task<IReadOnlyList<AuthorCard>> Handle(GetAuthorCardsQuery query, CancellationToken ct)
    {
        // Both queries are projections, so EF Core loads no entities and tracks
        // nothing. The SQL reads only the columns the card shows. This is the
        // Day 11 v2 query (two round trips, both seeking
        // IX_Quotes_AuthorId_CreatedAt), moved into the read path.

        // 1. Authors and their counts.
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

        // 2. Latest N per author, as CROSS APPLY (SELECT TOP(N) ...).
        var latest = await db.Authors
            .SelectMany(a => db.Quotes
                .Where(q => q.AuthorId == a.Id)
                .OrderByDescending(q => q.CreatedAt)
                .Take(query.LatestPerAuthor)
                .Select(q => new { AuthorId = a.Id, Quote = new AuthorCardQuote(q.Id, q.Text, q.CreatedAt) }))
            .ToListAsync(ct);

        var latestByAuthor = latest.ToLookup(x => x.AuthorId, x => x.Quote);

        return authors
            .Select(a => new AuthorCard(
                a.Id,
                a.Name,
                a.KnownFor,
                a.QuoteCount,
                latestByAuthor[a.Id].OrderByDescending(q => q.CreatedAt).ToList()))
            .ToList();
    }
}
