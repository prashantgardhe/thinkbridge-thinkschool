namespace QuotesApi.Domain;

public sealed class Quote
{
    public const int AuthorMaxLength = 200;
    public const int TextMaxLength = 1000;

    // Used by EF Core to materialize rows; application code must go through Create.
    private Quote() { }

    private Quote(string author, string text)
    {
        Author = author;
        Text = text;
    }

    public int Id { get; private set; }

    public string Author { get; private init; } = string.Empty;

    // init-only: set once at construction, never changed afterwards.
    public string Text { get; private init; } = string.Empty;

    public bool IsDeleted { get; private set; }

    public static Result<Quote> Create(string? author, string? text)
    {
        var errors = new List<DomainError>();
        var trimmedAuthor = author?.Trim();
        var trimmedText = text?.Trim();

        if (string.IsNullOrEmpty(trimmedAuthor))
            errors.Add(new("author", "Author is required."));
        else if (trimmedAuthor.Length > AuthorMaxLength)
            errors.Add(new("author", $"Author cannot exceed {AuthorMaxLength} characters."));

        if (string.IsNullOrEmpty(trimmedText))
            errors.Add(new("text", "Text is required."));
        else if (trimmedText.Length > TextMaxLength)
            errors.Add(new("text", $"Text cannot exceed {TextMaxLength} characters."));

        return errors.Count > 0
            ? Result<Quote>.Failure(errors)
            : Result<Quote>.Success(new Quote(trimmedAuthor!, trimmedText!));
    }

    public void SoftDelete() => IsDeleted = true;
}
