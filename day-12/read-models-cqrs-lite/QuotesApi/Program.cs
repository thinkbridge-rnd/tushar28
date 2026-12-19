using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi;
using QuotesApi.Features.Authors;
using QuotesApi.Features.Quotes;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("QuotesPerfDb")));

builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblyContaining<Program>());
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

// Endpoints only translate HTTP to a command or query and back. All the work
// happens in the handlers.

// Write path.
app.MapPost("/api/authors/{authorId:int}/quotes", async (
    int authorId, AddQuoteRequest body, ISender sender, CancellationToken ct) =>
{
    var result = await sender.Send(new AddQuoteCommand(authorId, body.Text), ct);

    return result.Succeeded
        ? Results.Created((string?)null, new { id = result.QuoteId })
        : Results.ValidationProblem(result.Errors);
});

// Read path.
app.MapGet("/api/authors/cards", async (ISender sender, CancellationToken ct) =>
    Results.Ok(await sender.Send(new GetAuthorCardsQuery(), ct)));

// Day 12, dapper-vs-ef: the same read model from a Dapper handler, to compare
// against the EF Core one above.
app.MapGet("/api/authors/cards-dapper", async (ISender sender, CancellationToken ct) =>
    Results.Ok(await sender.Send(new GetAuthorCardsDapperQuery(), ct)));

app.Run();

public record AddQuoteRequest(string? Text);
