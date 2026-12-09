using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class QuoteEndpointExtensions
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/quotes").WithTags("Quotes");

        group.MapGet("", async (
            int? page,
            int? size,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            var currentPage = page ?? 1;
            var pageSize = size ?? 10;
            var errors = new Dictionary<string, string[]>();
            if (currentPage < 1)
                errors["page"] = ["Page must be greater than or equal to 1."];
            if (pageSize < 1 || pageSize > 100)
                errors["size"] = ["Size must be between 1 and 100."];
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var result = await repository.GetPageAsync(
                currentPage, pageSize, cancellationToken);
            var items = result.Items
                .Select(q => new QuoteResponse(q.Id, q.Author, q.Text))
                .ToArray();
            var totalPages = (int)Math.Ceiling(result.TotalCount / (double)pageSize);

            return Results.Ok(new PagedQuotesResponse(
                currentPage, pageSize, result.TotalCount, totalPages, items));
        })
        .WithName("GetQuotes")
        .Produces<PagedQuotesResponse>()
        .ProducesValidationProblem();

        group.MapPost("", async (
            CreateQuoteRequest request,
            IQuoteRepository repository,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var result = Quote.Create(request.Author, request.Text);
            if (!result.IsSuccess)
                return Results.ValidationProblem(result.Errors
                    .GroupBy(e => e.Field)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));

            var created = await repository.AddAsync(result.Value!, cancellationToken);
            var response = new QuoteResponse(created.Id, created.Author, created.Text);
            loggerFactory.CreateLogger("QuoteEndpoints")
                .LogInformation("POST /api/quotes created quote {QuoteId}", created.Id);

            return Results.Created($"/api/quotes/{created.Id}", response);
        })
        .RequireAuthorization()
        .WithName("CreateQuote")
        .Produces<QuoteResponse>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            if (id <= 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["id"] = ["ID must be greater than zero."]
                });

            var quote = await repository.GetByIdAsync(id, cancellationToken);
            return quote is null
                ? (IResult)Results.NotFound()
                : Results.Ok(new QuoteResponse(quote.Id, quote.Author, quote.Text));
        })
        .WithName("GetQuoteById")
        .Produces<QuoteResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem();

        group.MapDelete("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            if (id <= 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["id"] = ["ID must be greater than zero."]
                });

            var deleted = await repository.DeleteAsync(id, cancellationToken);
            return deleted ? (IResult)Results.NoContent() : Results.NotFound();
        })
        .RequireAuthorization()
        .WithName("DeleteQuote")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem();

        return endpoints;
    }
}
