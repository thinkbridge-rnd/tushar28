using MediatR;
using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Features.Quotes;

// Command: add a quote for an author. Returns the new id, or validation errors.
public record AddQuoteCommand(int AuthorId, string? Text) : IRequest<AddQuoteResult>;

public record AddQuoteResult(int? QuoteId, IDictionary<string, string[]> Errors)
{
    public bool Succeeded => QuoteId is not null;

    public static AddQuoteResult Created(int id) => new(id, new Dictionary<string, string[]>());

    public static AddQuoteResult Invalid(string field, string message) =>
        new(null, new Dictionary<string, string[]> { [field] = [message] });
}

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
