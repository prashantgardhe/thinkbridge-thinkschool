
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class CollectionEndpointExtensions
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections");

        // Create collection
        group.MapPost("/", async (
            CreateCollectionRequest request,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var collection = new Collection(
                    request.Name,
                    request.OwnerId);

                await repository.AddAsync(
                    collection,
                    cancellationToken);

                return Results.Created(
                    $"/api/collections/{collection.Id}",
                    ToResponse(collection));
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new
                {
                    error = exception.Message
                });
            }
        });

        // Add quote to collection
        group.MapPost("/{id:int}/items", async (
            int id,
            AddQuoteToCollectionRequest request,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(
                id,
                cancellationToken);

            if (collection is null)
                return Results.NotFound(new
                {
                    error = "Collection not found."
                });

            try
            {
                collection.AddItem(request.QuoteId);

                await repository.UpdateAsync(
                    collection,
                    cancellationToken);

                return Results.Ok(ToResponse(collection));
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new
                {
                    error = exception.Message
                });
            }
            catch (InvalidOperationException exception)
            {
                return Results.Conflict(new
                {
                    error = exception.Message
                });
            }
        });

        // Get collection by ID
        group.MapGet("/{id:int}", async (
            int id,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(
                id,
                cancellationToken);

            if (collection is null)
            {
                return Results.NotFound(new
                {
                    error = "Collection not found."
                });
            }

            return Results.Ok(ToResponse(collection));
        });

        // Remove quote from collection
        group.MapDelete("/{id:int}/items/{quoteId:int}", async (
            int id,
            int quoteId,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(
                id,
                cancellationToken);

            if (collection is null)
                return Results.NotFound(new
                {
                    error = "Collection not found."
                });

            try
            {
                collection.RemoveItem(quoteId);

                await repository.UpdateAsync(
                    collection,
                    cancellationToken);

                return Results.NoContent();
            }
            catch (InvalidOperationException exception)
            {
                return Results.NotFound(new
                {
                    error = exception.Message
                });
            }
        });

        return app;
    }

    private static CollectionResponse ToResponse(Collection collection)
    {
        var items = collection.Items
            .Select(item => new CollectionItemResponse(
                item.QuoteId,
                item.AddedAt))
            .ToList();

        return new CollectionResponse(
            collection.Id,
            collection.Name,
            collection.OwnerId,
            items);
    }
}
