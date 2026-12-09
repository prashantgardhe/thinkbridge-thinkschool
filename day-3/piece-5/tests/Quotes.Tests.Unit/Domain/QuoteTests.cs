using QuotesApi.Domain;

namespace Quotes.Tests.Unit.Domain;

public sealed class QuoteTests
{
    // ----- Create: success -----

    [Fact]
    public void Create_ValidInput_ReturnsSuccessWithTrimmedValues()
    {
        // Arrange
        const string author = "  Seneca  ";
        const string text = "  Luck is what happens when preparation meets opportunity.  ";
        const string owner = "local:1";

        // Act
        var result = Quote.Create(author, text, owner);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Errors.Should().BeEmpty();
        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("Luck is what happens when preparation meets opportunity.");
        result.Value.OwnerId.Should().Be(owner);
        result.Value.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ValuesExactlyAtMaxLength_ReturnsSuccess()
    {
        // Arrange
        var author = new string('a', Quote.AuthorMaxLength);
        var text = new string('t', Quote.TextMaxLength);
        var owner = new string('o', Quote.OwnerIdMaxLength);

        // Act
        var result = Quote.Create(author, text, owner);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Create_AuthorOverMaxOnlyBecauseOfSurroundingSpaces_ReturnsSuccess()
    {
        // Arrange: length is checked after trimming
        var author = "   " + new string('a', Quote.AuthorMaxLength) + "   ";

        // Act
        var result = Quote.Create(author, "Some text", "local:1");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value!.Author.Should().HaveLength(Quote.AuthorMaxLength);
    }

    // ----- Create: every failure mode -----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_MissingAuthor_ReturnsAuthorRequiredError(string? author)
    {
        // Arrange
        const string text = "Some text";

        // Act
        var result = Quote.Create(author, text, "local:1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(new DomainError("author", "Author is required."));
    }

    [Fact]
    public void Create_AuthorLongerThanMax_ReturnsAuthorTooLongError()
    {
        // Arrange
        var author = new string('a', Quote.AuthorMaxLength + 1);

        // Act
        var result = Quote.Create(author, "Some text", "local:1");

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(new DomainError("author", "Author cannot exceed 200 characters."));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\t \n")]
    public void Create_MissingText_ReturnsTextRequiredError(string? text)
    {
        // Arrange
        const string author = "Seneca";

        // Act
        var result = Quote.Create(author, text, "local:1");

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(new DomainError("text", "Text is required."));
    }

    [Fact]
    public void Create_TextLongerThanMax_ReturnsTextTooLongError()
    {
        // Arrange
        var text = new string('t', Quote.TextMaxLength + 1);

        // Act
        var result = Quote.Create("Seneca", text, "local:1");

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(new DomainError("text", "Text cannot exceed 1000 characters."));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_MissingOwner_ReturnsOwnerRequiredError(string? owner)
    {
        // Arrange
        const string author = "Seneca";
        const string text = "Some text";

        // Act
        var result = Quote.Create(author, text, owner);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(new DomainError("owner", "Owner is required."));
    }

    [Fact]
    public void Create_OwnerLongerThanMax_ReturnsOwnerTooLongError()
    {
        // Arrange
        var owner = new string('o', Quote.OwnerIdMaxLength + 1);

        // Act
        var result = Quote.Create("Seneca", "Some text", owner);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(new DomainError("owner", "Owner cannot exceed 100 characters."));
    }

    [Fact]
    public void Create_EveryFieldInvalid_ReturnsOneErrorPerFieldAndNoValue()
    {
        // Arrange
        string? author = null;
        var text = new string('t', Quote.TextMaxLength + 1);
        const string owner = " ";

        // Act
        var result = Quote.Create(author, text, owner);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Errors.Select(e => e.Field).Should().Equal("author", "text", "owner");
    }

    // ----- IsOwnedBy / SoftDelete -----

    [Theory]
    [InlineData("local:1", true)]
    [InlineData("local:2", false)]
    [InlineData("LOCAL:1", false)] // ordinal: owner IDs are case-sensitive
    [InlineData(null, false)]
    public void IsOwnedBy_GivenCaller_ReturnsWhetherCallerIsTheOwner(string? caller, bool expected)
    {
        // Arrange
        var quote = Quote.Create("Seneca", "Some text", "local:1").Value!;

        // Act
        var owned = quote.IsOwnedBy(caller);

        // Assert
        owned.Should().Be(expected);
    }

    [Fact]
    public void SoftDelete_NewQuote_MarksItDeleted()
    {
        // Arrange
        var quote = Quote.Create("Seneca", "Some text", "local:1").Value!;

        // Act
        quote.SoftDelete();

        // Assert
        quote.IsDeleted.Should().BeTrue();
    }
}
