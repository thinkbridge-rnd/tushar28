
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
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
ClaimsPrincipal user,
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

            var ownerId = user.FindFirstValue(
    "http://schemas.microsoft.com/identity/claims/objectidentifier");

            if (string.IsNullOrEmpty(ownerId))
            {
                return Results.Forbid();
            }

            var quote = new Quote
            {
                Author = request.Author.Trim(),
                Text = request.Text.Trim(),
                CreatedAt = DateTime.UtcNow,
                OwnerId = ownerId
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
        .RequireAuthorization("can-edit-quotes");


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
.ProducesValidationProblem()
.RequireAuthorization();


        // GET: Get quote by ID (Public)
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
        .Produces(StatusCodes.Status404NotFound)
        .ProducesValidationProblem();



        // DELETE: Delete only your own quote
        app.MapDelete("/api/quotes/{id:int}", async (
            int id,
            ClaimsPrincipal user,
            IAuthorizationService authorizationService,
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

            // Check whether the current user owns this quote.
            var authorizationResult =
                await authorizationService.AuthorizeAsync(
                    user,
                    id,
                    "can-delete-own-quote");

            if (!authorizationResult.Succeeded)
            {
                logger.LogWarning(
                    "User is not authorized to delete quote {QuoteId}",
                    id
                );

                return Results.Forbid();
            }

            var isDeleted = await repository.DeleteAsync(
                id,
                cancellationToken
            );

            if (!isDeleted)
            {
                return Results.NotFound();
            }

            logger.LogInformation(
                "Quote {QuoteId} deleted successfully",
                id
            );

            return Results.NoContent();
        })
        .WithName("DeleteQuote")
        .WithSummary("Delete your own quote")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status403Forbidden)
        .Produces(StatusCodes.Status404NotFound)
        .ProducesValidationProblem()
        .RequireAuthorization("can-edit-quotes");

        return app;
    }
}
