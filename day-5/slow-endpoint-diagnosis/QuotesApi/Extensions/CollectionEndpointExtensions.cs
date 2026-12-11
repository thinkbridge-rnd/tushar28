using Microsoft.AspNetCore.Mvc;
using QuotesApi.DTOs.Collections;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Telemetry;

namespace QuotesApi.Extensions;

public static class CollectionEndpointExtensions
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections")
            .WithTags("Collections");

        // 1. Create collection
        group.MapPost("/", async (
            CreateCollectionRequest request,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var collection = new Collection(
                    request.Name,
                    request.OwnerId
                );

                await repository.AddAsync(
                    collection,
                    cancellationToken
                );

                return Results.Created(
                    $"/api/collections/{collection.Id}",
                    new
                    {
                        collection.Id,
                        collection.Name,
                        collection.OwnerId
                    }
                );
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["name"] = [ex.Message]
                    }
                );
            }
        });

        // 2. Add quote to collection
        group.MapPost("/{id:int}/items", async (
            int id,
            AddCollectionItemRequest request,
            ICollectionRepository repository,
            IQuoteRepository quoteRepository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(
                id,
                cancellationToken
            );

            if (collection is null)
                return Results.NotFound("Collection not found.");

            // Check that the quote actually exists.
            var quote = await quoteRepository.GetByIdAsync(
                request.QuoteId,
                cancellationToken
            );

            if (quote is null)
                return Results.NotFound("Quote not found.");

            try
            {
                // Business logic belongs to aggregate root.
                collection.AddItem(request.QuoteId);

                await repository.UpdateAsync(
                    collection,
                    cancellationToken
                );

                return Results.NoContent();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["quoteId"] = [ex.Message]
                    }
                );
            }
            catch (InvalidOperationException ex)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["quoteId"] = [ex.Message]
                    }
                );
            }
        });

        // 3. Remove quote from collection
        group.MapDelete("/{id:int}/items/{quoteId:int}", async (
            int id,
            int quoteId,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(
                id,
                cancellationToken
            );

            if (collection is null)
                return Results.NotFound("Collection not found.");

            try
            {
                // Business logic belongs to aggregate root.
                collection.RemoveItem(quoteId);

                await repository.UpdateAsync(
                    collection,
                    cancellationToken
                );

                return Results.NoContent();
            }
            catch (InvalidOperationException ex)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["quoteId"] = [ex.Message]
                    }
                );
            }
        });

        // Get all collections
        group.MapGet("/", async (
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collections = await repository.GetAllAsync(cancellationToken);

            return Results.Ok(collections.Select(collection => new
            {
                collection.Id,
                collection.Name,
                collection.OwnerId,
                Items = collection.Items.Select(item => new
                {
                    item.QuoteId,
                    item.AddedAt
                })
            }));
        });

        // Get one collection with the text of every quote in it
        group.MapGet("/{id:int}", async (
            int id,
            ICollectionRepository repository,
            IQuoteRepository quoteRepository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(
                id,
                cancellationToken
            );

            if (collection is null)
                return Results.NotFound("Collection not found.");

            using var activity = QuotesApiTelemetry.Source
                .StartActivity("load-collection-quotes");

            activity?.SetTag("collection.id", collection.Id);
            activity?.SetTag("collection.item_count", collection.Items.Count);

            // All the quotes in one query, not one query per item (N+1):
            // a database round trip costs far more than matching 50 rows
            // in memory.
            var quoteIds = collection.Items
                .Select(x => x.QuoteId)
                .ToList();

            var quotesById = (await quoteRepository.GetByIdsAsync(
                    quoteIds,
                    cancellationToken
                ))
                .ToDictionary(x => x.Id);

            var quotes = collection.Items
                .OrderBy(x => x.AddedAt)
                .Where(item => quotesById.ContainsKey(item.QuoteId))
                .Select(item =>
                {
                    var quote = quotesById[item.QuoteId];

                    return new CollectionQuoteResponse(
                        quote.Id,
                        quote.Author,
                        quote.Text,
                        item.AddedAt
                    );
                })
                .ToList();

            return Results.Ok(new CollectionDetailsResponse(
                collection.Id,
                collection.Name,
                collection.OwnerId,
                quotes
            ));
        });

        return app;
    }
}