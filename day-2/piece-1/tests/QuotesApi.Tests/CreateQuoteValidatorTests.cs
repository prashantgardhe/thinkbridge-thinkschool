using QuotesApi.Contracts;
using QuotesApi.Validation;

namespace QuotesApi.Tests;

/// <summary>Plain unit tests: the validator has no dependencies, so no container is needed.</summary>
public sealed class CreateQuoteValidatorTests
{
    private readonly CreateQuoteValidator _validator = new();

    [Fact]
    public void Valid_request_has_no_errors()
    {
        Assert.Empty(_validator.Validate(new CreateQuoteRequest("Knuth", "Some text")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_author_and_text_are_both_reported(string? value)
    {
        var errors = _validator.Validate(new CreateQuoteRequest(value, value));

        Assert.Equal(["Author is required."], errors["author"]);
        Assert.Equal(["Text is required."], errors["text"]);
    }

    [Fact]
    public void Too_long_values_are_rejected()
    {
        var errors = _validator.Validate(new CreateQuoteRequest(
            new string('a', CreateQuoteValidator.AuthorMaxLength + 1),
            new string('t', CreateQuoteValidator.TextMaxLength + 1)));

        Assert.Contains("author", errors.Keys);
        Assert.Contains("text", errors.Keys);
    }

    [Fact]
    public void Values_at_the_limit_are_accepted_after_trimming()
    {
        var errors = _validator.Validate(new CreateQuoteRequest(
            "  " + new string('a', CreateQuoteValidator.AuthorMaxLength) + "  ",
            new string('t', CreateQuoteValidator.TextMaxLength)));

        Assert.Empty(errors);
    }
}
