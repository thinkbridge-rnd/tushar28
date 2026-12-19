# Day 12 — Read models + CQRS-lite

**Exercise:** reads and writes have different shapes. Split one feature into a
write model (normalized, validated) and a read model (denormalized,
projection-shaped for the screen that uses it). No event sourcing, just
separate query and command paths. Paste the command handler, the
query/read-model, and one line on what got simpler by separating them.

| Deliverable | Where |
| --- | --- |
| Command handler | [1. The command handler](#1-the-command-handler) ([AddQuote.cs](QuotesApi/Features/Quotes/AddQuote.cs)) |
| Query + read model | [2. The query and read model](#2-the-query-and-read-model) ([GetAuthorCards.cs](QuotesApi/Features/Authors/GetAuthorCards.cs)) |
| What got simpler | [3. What got simpler](#3-what-got-simpler) |
| Write model | [WriteModel.cs](QuotesApi/WriteModel.cs), [AppDbContext.cs](QuotesApi/AppDbContext.cs) |
| Endpoints | [Program.cs](QuotesApi/Program.cs) |

**The feature:** an author's quotes, from the Day 11
[QuotesApi](../../day-11/slow-endpoint-profiling/QuotesApi/).

- **Write path:** `POST /api/authors/{authorId}/quotes` sends
  `AddQuoteCommand`. The handler validates the input, works on the normalized
  `Author` and `Quote` entities through the change tracker, and returns only
  the new id.
- **Read path:** `GET /api/authors/cards` sends `GetAuthorCardsQuery`. The
  handler returns `AuthorCard` read models: one flat record per card on the
  authors screen, filled by LINQ projections. No entities are loaded or
  tracked.

Both go through MediatR (`ISender.Send`). The endpoints only map HTTP to a
request and back. MediatR is pinned to **12.5.0**, the last Apache-2.0
release. Versions 13 and later need a commercial license key.

**Database:** the same Azure SQL `QuotesPerfDb` on `sql-quotes-dev-77042e` as
Day 11 (25 authors, 100,000 quotes, `IX_Quotes_AuthorId_CreatedAt`). One
database, two code paths. This project has no migrations of its own.

## 1. The command handler

```csharp
public record AddQuoteCommand(int AuthorId, string? Text) : IRequest<AddQuoteResult>;

public class AddQuoteHandler(AppDbContext db, TimeProvider clock)
    : IRequestHandler<AddQuoteCommand, AddQuoteResult>
{
    public const int MaxTextLength = 1000;

    public async Task<AddQuoteResult> Handle(AddQuoteCommand command, CancellationToken ct)
    {
        // 1. Validate the input.
        var text = command.Text?.Trim() ?? string.Empty;

        if (text.Length == 0)
            return AddQuoteResult.Invalid(nameof(command.Text), "Text is required.");

        if (text.Length > MaxTextLength)
            return AddQuoteResult.Invalid(nameof(command.Text), $"Text must be at most {MaxTextLength} characters.");

        // 2. Validate against current state: the author must exist and must not
        //    already have this exact quote.
        if (!await db.Authors.AnyAsync(a => a.Id == command.AuthorId, ct))
            return AddQuoteResult.Invalid(nameof(command.AuthorId), $"Author {command.AuthorId} does not exist.");

        if (await db.Quotes.AnyAsync(q => q.AuthorId == command.AuthorId && q.Text == text, ct))
            return AddQuoteResult.Invalid(nameof(command.Text), "This author already has this quote.");

        // 3. Change the write model through the change tracker and save.
        var quote = new Quote
        {
            AuthorId = command.AuthorId,
            Text = text,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };

        db.Quotes.Add(quote);
        await db.SaveChangesAsync(ct);

        return AddQuoteResult.Created(quote.Id);
    }
}
```

## 2. The query and read model

```csharp
public record GetAuthorCardsQuery(int LatestPerAuthor = 3) : IRequest<IReadOnlyList<AuthorCard>>;

// The read model: denormalized and shaped for the card.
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
                a.Id, a.Name, a.KnownFor, a.QuoteCount,
                latestByAuthor[a.Id].OrderByDescending(q => q.CreatedAt).ToList()))
            .ToList();
    }
}
```

The SQL this generates (from the EF Core command log). Two round trips, both
seeking `IX_Quotes_AuthorId_CreatedAt`, and only the columns the card shows:

```sql
SELECT [a].[Id], [a].[Name], [a].[KnownFor], (
    SELECT COUNT(*)
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]) AS [QuoteCount]
FROM [Authors] AS [a]
ORDER BY [a].[Name]

SELECT [q0].[Id], [q0].[Id0], [q0].[Text], [q0].[CreatedAt]
FROM [Authors] AS [a]
CROSS APPLY (
    SELECT TOP(@query_LatestPerAuthor) [a].[Id], [q].[Id] AS [Id0], [q].[Text], [q].[CreatedAt]
    FROM [Quotes] AS [q]
    WHERE [q].[AuthorId] = [a].[Id]
    ORDER BY [q].[CreatedAt] DESC
) AS [q0]
```

## 3. What got simpler

**Each side now does one job.** The read side is a single projection into the
card's shape, with no entities, no tracking and no validation. The write side
validates and saves plain entities and never has to build screen-shaped data.

## Run it

```powershell
cd day-12/read-models-cqrs-lite/QuotesApi
az login            # Entra auth to Azure SQL
dotnet run          # http://localhost:5139 (sets AZURE_TOKEN_CREDENTIALS=dev)
```

What I ran on 2026-12-19:

| Request | Result |
| --- | --- |
| `GET /api/authors/cards` | 25 cards. Kalam: `quoteCount` 9378 |
| `POST /api/authors/1/quotes` `{"text":"  "}` | 400, `Text: Text is required.` |
| `POST /api/authors/9999/quotes` `{"text":"Hello"}` | 400, `AuthorId: Author 9999 does not exist.` |
| `POST /api/authors/1/quotes` `{"text":"Day 12 demo: ..."}` | 201, `{"id":100001}` (one `INSERT INTO [Quotes]`) |
| Same POST again | 400, `Text: This author already has this quote.` |
| `GET /api/authors/cards` | Kalam: `quoteCount` 9379, the new quote first in `latestQuotes` |

The write is immediately visible to the read: both paths use the same tables.
That is the "lite" in CQRS-lite.
