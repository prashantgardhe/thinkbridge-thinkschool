using QuotesApi.Contracts;

namespace QuotesApi.Validation;

/// <summary>
/// Stateless, cheap to create, and builds a fresh error dictionary per call:
/// registered as Transient so no instance is ever shared between callers.
/// </summary>
public sealed class CreateQuoteValidator : ICreateQuoteValidator
{
    public const int AuthorMaxLength = 100;
    public const int TextMaxLength = 1000;

    public Dictionary<string, string[]> Validate(CreateQuoteRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Author))
            errors["author"] = ["Author is required."];
        else if (request.Author.Trim().Length > AuthorMaxLength)
            errors["author"] = [$"Author cannot exceed {AuthorMaxLength} characters."];

        if (string.IsNullOrWhiteSpace(request.Text))
            errors["text"] = ["Text is required."];
        else if (request.Text.Trim().Length > TextMaxLength)
            errors["text"] = [$"Text cannot exceed {TextMaxLength} characters."];

        return errors;
    }
}
