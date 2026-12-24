using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Endpoints;

public static class QuoteEndpoints
{
    /// <summary>
    /// The signed-in user's id, set by the proxy. It can be trusted only because every endpoint
    /// here first requires the proxy's own app role: nobody else gets far enough to send it.
    /// </summary>
    private const string UserIdHeader = "X-User-Id";

    public static void MapQuoteEndpoints(this IEndpointRouteBuilder app, string policy)
    {
        var quotes = app.MapGroup("/api/quotes").RequireAuthorization(policy);

        quotes.MapGet("/", GetPage);
        quotes.MapGet("/{id:int}", GetById);
        quotes.MapPost("/", Create);
        quotes.MapDelete("/{id:int}", Delete);
    }

    private static async Task<IResult> GetPage(
        QuotesDbContext db, CancellationToken cancellationToken, int page = 1, int size = 10, string? search = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1) errors["page"] = ["Page must be greater than 0."];
        if (size is < 1 or > 100) errors["size"] = ["Size must be between 1 and 100."];
        if (search?.Length > QuoteSearch.MaxLength)
            errors["search"] = [$"Search must be at most {QuoteSearch.MaxLength} characters."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        // Past int range there can't be any rows, and Skip() would overflow.
        var skip = (page - 1L) * size;
        if (skip > int.MaxValue) return Results.Ok(Array.Empty<QuoteResponse>());

        var result = await db.Quotes
            .AsNoTracking()
            .Matching(search)
            .OrderByDescending(q => q.CreatedAt)
            .ThenByDescending(q => q.Id)
            .Skip((int)skip)
            .Take(size)
            .Select(q => new QuoteResponse(q.Id, q.Author, q.Text, q.CreatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetById(
        int id, QuotesDbContext db, CancellationToken cancellationToken)
    {
        if (id <= 0) return InvalidId();

        var quote = await db.Quotes.AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

        return quote is null ? Results.NotFound() : Results.Ok(QuoteResponse.From(quote));
    }

    private static async Task<IResult> Create(
        CreateQuoteRequest request,
        [FromHeader(Name = UserIdHeader)] string? userId,
        QuotesDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId)) return Results.Forbid();

        // Trim first, so the length rules apply to what is stored.
        request.Author = request.Author?.Trim();
        request.Text = request.Text?.Trim();

        var failures = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), failures, validateAllProperties: true))
        {
            return Results.ValidationProblem(failures
                .GroupBy(f => f.MemberNames.FirstOrDefault() ?? "")
                .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage ?? "Invalid value").ToArray()));
        }

        var quote = new Quote
        {
            Author = request.Author!,
            Text = request.Text!,
            OwnerId = userId,
            CreatedAt = DateTime.UtcNow
        };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/quotes/{quote.Id}", QuoteResponse.From(quote));
    }

    private static async Task<IResult> Delete(
        int id,
        [FromHeader(Name = UserIdHeader)] string? userId,
        QuotesDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId)) return Results.Forbid();
        if (id <= 0) return InvalidId();

        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, cancellationToken);
        if (quote is null) return Results.NotFound();
        if (quote.OwnerId != userId) return Results.Forbid();

        db.Quotes.Remove(quote);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static IResult InvalidId() =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["id"] = ["Quote ID must be greater than 0."] });
}
