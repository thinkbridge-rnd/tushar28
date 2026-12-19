using Dapper;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Features.Authors;

// Day 12, dapper-vs-ef (day-12/dapper-vs-ef): the same read as
// GetAuthorCardsHandler, same AuthorCard read model, written with Dapper.
public record GetAuthorCardsDapperQuery(int LatestPerAuthor = 3) : IRequest<IReadOnlyList<AuthorCard>>;

public class GetAuthorCardsDapperHandler(AppDbContext db)
    : IRequestHandler<GetAuthorCardsDapperQuery, IReadOnlyList<AuthorCard>>
{
    // The same two statements EF Core generates, written by hand and sent as
    // one batch: one round trip instead of two. Both seek
    // IX_Quotes_AuthorId_CreatedAt.
    private const string Sql = """
        SELECT a.Id, a.Name, a.KnownFor,
               (SELECT COUNT(*) FROM dbo.Quotes AS q WHERE q.AuthorId = a.Id) AS QuoteCount
        FROM dbo.Authors AS a
        ORDER BY a.Name;

        SELECT a.Id AS AuthorId, q.Id, q.Text, q.CreatedAt
        FROM dbo.Authors AS a
        CROSS APPLY (
            SELECT TOP (@LatestPerAuthor) q.Id, q.Text, q.CreatedAt
            FROM dbo.Quotes AS q
            WHERE q.AuthorId = a.Id
            ORDER BY q.CreatedAt DESC
        ) AS q
        ORDER BY a.Id, q.CreatedAt DESC;
        """;

    public async Task<IReadOnlyList<AuthorCard>> Handle(GetAuthorCardsDapperQuery query, CancellationToken ct)
    {
        // EF Core's connection: same connection string, Entra auth and pool.
        // Dapper opens and closes it.
        var connection = db.Database.GetDbConnection();

        using var results = await connection.QueryMultipleAsync(new CommandDefinition(
            Sql, new { query.LatestPerAuthor }, cancellationToken: ct));

        var authors = (await results.ReadAsync<AuthorRow>()).AsList();
        var latestByAuthor = (await results.ReadAsync<QuoteRow>())
            .ToLookup(r => r.AuthorId, r => new AuthorCardQuote(r.Id, r.Text, r.CreatedAt));

        var cards = new List<AuthorCard>(authors.Count);
        foreach (var a in authors)
            cards.Add(new AuthorCard(a.Id, a.Name, a.KnownFor, a.QuoteCount, latestByAuthor[a.Id].ToList()));

        return cards;
    }

    // Row shapes for Dapper to map into. Dapper matches the constructor to the
    // result columns by name, in column order.
    private sealed record AuthorRow(int Id, string Name, string KnownFor, int QuoteCount);

    private sealed record QuoteRow(int AuthorId, int Id, string Text, DateTime CreatedAt);
}
