using System.Runtime.CompilerServices;
using QuotesApi.Domain;

namespace QuotesApi.Tests.Domain;

/// <summary>Pure domain tests: no HTTP, no DbContext, no database.</summary>
public sealed class QuoteTests
{
    private const string ValidAuthor = "Seneca";
    private const string ValidText = "Luck is what happens when preparation meets opportunity.";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_EmptyText_IsRejected(string? text)
    {
        var result = Quote.Create(ValidAuthor, text);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Field == "text" && e.Message == "Text is required.");
    }

    [Fact]
    public void Create_TextLongerThan1000Characters_IsRejected()
    {
        var result = Quote.Create(ValidAuthor, new string('t', 1001));

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Field == "text");
    }

    [Fact]
    public void Create_TextOfExactly1000Characters_IsAccepted()
    {
        var result = Quote.Create(ValidAuthor, new string('t', 1000));

        Assert.True(result.IsSuccess);
        Assert.Equal(1000, result.Value!.Text.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_EmptyAuthor_IsRejected(string? author)
    {
        var result = Quote.Create(author, ValidText);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Field == "author" && e.Message == "Author is required.");
    }

    [Fact]
    public void Create_AuthorLongerThan200Characters_IsRejected()
    {
        var result = Quote.Create(new string('a', 201), ValidText);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Field == "author");
    }

    [Fact]
    public void Create_AuthorOfExactly200Characters_IsAccepted()
    {
        var result = Quote.Create(new string('a', 200), ValidText);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.Value!.Author.Length);
    }

    [Fact]
    public void Create_ValidInput_ReturnsTrimmedNotDeletedQuote()
    {
        var result = Quote.Create("  Seneca  ", $"  {ValidText}  ");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.Equal("Seneca", result.Value!.Author);
        Assert.Equal(ValidText, result.Value.Text);
        Assert.False(result.Value.IsDeleted);
    }

    [Fact]
    public void Create_InvalidInput_ReturnsDomainErrorsAndNoQuote()
    {
        var result = Quote.Create("", "");

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(["author", "text"], result.Errors.Select(e => e.Field));
    }

    [Fact]
    public void Text_CannotBeChangedAfterCreation()
    {
        // The only setter is private *and* init-only: it can run during construction,
        // never afterwards. `quote.Text = "x"` is a compile error everywhere.
        var setter = typeof(Quote).GetProperty(nameof(Quote.Text))!.SetMethod!;

        Assert.False(setter.IsPublic);
        Assert.Contains(
            typeof(IsExternalInit),
            setter.ReturnParameter.GetRequiredCustomModifiers());
        Assert.DoesNotContain(
            typeof(Quote).GetMethods(),
            m => m.IsPublic && m.GetParameters().Any(p => p.Name == "text") && !m.IsStatic);
    }

    [Fact]
    public void SoftDelete_SetsIsDeletedToTrue()
    {
        var quote = Quote.Create(ValidAuthor, ValidText).Value!;

        quote.SoftDelete();

        Assert.True(quote.IsDeleted);
        Assert.Equal(ValidText, quote.Text); // soft delete keeps the data
    }
}
