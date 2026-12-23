
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.DTOs;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class QuoteEndpointExtensions
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(
        this IEndpointRouteBuilder app)
    {
        // POST: Create a quote (Authentication required)
        app.MapPost("/api/quotes", async (
            [FromBody] CreateQuoteRequest request,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            var validationResults = new List<ValidationResult>();

            var isValid = Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true
            );

            if (!isValid)
            {
                var errors = validationResults
                    .GroupBy(e => e.MemberNames.FirstOrDefault() ?? "")
                    .ToDictionary(
                        group => group.Key,
                        group => group.Select(
                            e => e.ErrorMessage ?? "Invalid value"
                        ).ToArray()
                    );

                return Results.ValidationProblem(errors);
            }

            var quote = new Quote
            {
                Author = request.Author.Trim(),
                Text = request.Text.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            var createdQuote = await repository.CreateAsync(
                quote,
                cancellationToken
            );

            logger.LogInformation(
                "Quote {QuoteId} created by {Author}",
                createdQuote.Id,
                createdQuote.Author
            );

            var response = new QuoteResponse(
                createdQuote.Id,
                createdQuote.Author,
                createdQuote.Text,
                createdQuote.CreatedAt
            );

            return Results.Created(
                $"/api/quotes/{createdQuote.Id}",
                response
            );
        })
        .WithName("CreateQuote")
        .WithSummary("Create a new quote")
        .Produces<QuoteResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .RequireAuthorization();


        // GET: Get all quotes with pagination (Public)
        app.MapGet("/api/quotes", async (
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken,
            [FromQuery] int page = 1,
            [FromQuery] int size = 10) =>
        {
            var errors = new Dictionary<string, string[]>();

            if (page < 1)
            {
                errors["page"] = ["Page must be greater than 0."];
            }

            if (size < 1 || size > 100)
            {
                errors["size"] = ["Size must be between 1 and 100."];
            }

            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var quotes = await repository.GetAllAsync(
                page,
                size,
                cancellationToken
            );

            var response = quotes.Select(q => new QuoteResponse(
                q.Id,
                q.Author,
                q.Text,
                q.CreatedAt
            ));

            logger.LogInformation(
                "Retrieved {QuoteCount} quotes for page {Page} with size {Size}",
                quotes.Count,
                page,
                size
            );

            return Results.Ok(response);
        })
        .WithName("GetAllQuotes")
        .WithSummary("Get all quotes with pagination")
        .Produces<IEnumerable<QuoteResponse>>(StatusCodes.Status200OK)
        .ProducesValidationProblem();


        // GET: Get quote by ID (Authentication required: the client's /quotes/:id route is guarded too)
        app.MapGet("/api/quotes/{id:int}", async (
            int id,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            if (id <= 0)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["id"] = ["Quote ID must be greater than 0."]
                    }
                );
            }

            var quote = await repository.GetByIdAsync(
                id,
                cancellationToken
            );

            if (quote == null)
            {
                logger.LogWarning(
                    "Quote {QuoteId} was not found",
                    id
                );

                return Results.NotFound();
            }

            logger.LogInformation(
                "Retrieved quote {QuoteId}",
                id
            );

            var response = new QuoteResponse(
                quote.Id,
                quote.Author,
                quote.Text,
                quote.CreatedAt
            );

            return Results.Ok(response);
        })
        .WithName("GetQuoteById")
        .WithSummary("Get a quote by ID")
        .Produces<QuoteResponse>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status404NotFound)
        .ProducesValidationProblem()
        .RequireAuthorization();


        // DELETE: Delete quote by ID (Authentication required)
        app.MapDelete("/api/quotes/{id:int}", async (
            int id,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            if (id <= 0)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["id"] = ["Quote ID must be greater than 0."]
                    }
                );
            }

            var isDeleted = await repository.DeleteAsync(
                id,
                cancellationToken
            );

            if (!isDeleted)
            {
                logger.LogWarning(
                    "Cannot delete quote {QuoteId}. Quote not found.",
                    id
                );

                return Results.NotFound();
            }

            logger.LogInformation(
                "Quote {QuoteId} deleted successfully",
                id
            );

            return Results.NoContent();
        })
        .WithName("DeleteQuote")
        .WithSummary("Delete a quote by ID")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .ProducesValidationProblem()
        .RequireAuthorization();

        return app;
    }
}
