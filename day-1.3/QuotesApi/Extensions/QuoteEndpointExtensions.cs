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
            var errors = Validate(request);
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var quote = new Quote
            {
                Author = request.Author!.Trim(),
                Text = request.Text!.Trim()
            };
            var created = await repository.AddAsync(quote, cancellationToken);
            var response = new QuoteResponse(created.Id, created.Author, created.Text);
            loggerFactory.CreateLogger("QuoteEndpoints")
                .LogInformation("POST /api/quotes created quote {QuoteId}", created.Id);

            return Results.Created($"/api/quotes/{created.Id}", response);
        })
        .WithName("CreateQuote")
        .Produces<QuoteResponse>(StatusCodes.Status201Created)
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
        .WithName("DeleteQuote")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem();

        return endpoints;
    }

    private static Dictionary<string, string[]> Validate(CreateQuoteRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Author))
            errors["author"] = ["Author is required."];
        else if (request.Author.Trim().Length > 100)
            errors["author"] = ["Author cannot exceed 100 characters."];

        if (string.IsNullOrWhiteSpace(request.Text))
            errors["text"] = ["Text is required."];
        else if (request.Text.Trim().Length > 1000)
            errors["text"] = ["Text cannot exceed 1000 characters."];

        return errors;
    }
}
