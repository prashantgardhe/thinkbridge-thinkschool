using Microsoft.Extensions.Configuration;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>JwtOptions.LoadAndValidate: every branch of the startup validator.</summary>
public sealed class JwtOptionsTests
{
    private static readonly string ValidKey = Convert.ToBase64String(new byte[32]);

    [Fact]
    public void LoadAndValidate_CompleteSettings_ReturnsOptions()
    {
        // Arrange
        var configuration = Configuration(("Jwt:Issuer", "QuotesApi"), ("Jwt:Audience", "Clients"),
            ("Jwt:SigningKey", ValidKey), ("Jwt:AccessTokenMinutes", "20"), ("Jwt:RefreshTokenDays", "14"));

        // Act
        var options = JwtOptions.LoadAndValidate(configuration);

        // Assert
        options.Issuer.Should().Be("QuotesApi");
        options.AccessTokenMinutes.Should().Be(20);
        options.RefreshTokenDays.Should().Be(14);
        options.SigningKeyBytes.Should().HaveCount(32);
    }

    [Theory]
    [InlineData("Jwt:Issuer", "Jwt:Issuer is required.")]
    [InlineData("Jwt:Audience", "Jwt:Audience is required.")]
    [InlineData("Jwt:SigningKey", "Jwt:SigningKey is missing.")]
    public void LoadAndValidate_RequiredSettingMissing_ThrowsNamingTheSetting(string missing, string expectedMessage)
    {
        // Arrange
        var settings = new List<(string, string?)>
        {
            ("Jwt:Issuer", "QuotesApi"), ("Jwt:Audience", "Clients"), ("Jwt:SigningKey", ValidKey)
        };
        settings.RemoveAll(s => s.Item1 == missing);
        var configuration = Configuration(settings.ToArray());

        // Act
        var act = () => JwtOptions.LoadAndValidate(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage($"*{expectedMessage}*");
    }

    [Fact]
    public void LoadAndValidate_SigningKeyNotBase64_Throws()
    {
        // Arrange
        var configuration = Configuration(("Jwt:Issuer", "QuotesApi"), ("Jwt:Audience", "Clients"),
            ("Jwt:SigningKey", "this is not base64!"));

        // Act
        var act = () => JwtOptions.LoadAndValidate(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*must be a Base64-encoded string*");
    }

    [Fact]
    public void LoadAndValidate_SigningKeyShorterThan32Bytes_Throws()
    {
        // Arrange
        var shortKey = Convert.ToBase64String(new byte[31]);
        var configuration = Configuration(("Jwt:Issuer", "QuotesApi"), ("Jwt:Audience", "Clients"),
            ("Jwt:SigningKey", shortKey));

        // Act
        var act = () => JwtOptions.LoadAndValidate(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*at least 32 bytes*it is 31 bytes*");
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("1440", true)]
    [InlineData("1441", false)]
    public void LoadAndValidate_AccessTokenMinutes_AcceptsOnly1To1440(string minutes, bool valid)
    {
        // Arrange
        var configuration = Configuration(("Jwt:Issuer", "QuotesApi"), ("Jwt:Audience", "Clients"),
            ("Jwt:SigningKey", ValidKey), ("Jwt:AccessTokenMinutes", minutes));

        // Act
        var act = () => JwtOptions.LoadAndValidate(configuration);

        // Assert
        if (valid)
            act.Should().NotThrow();
        else
            act.Should().Throw<InvalidOperationException>().WithMessage("*AccessTokenMinutes*");
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("90", true)]
    [InlineData("91", false)]
    public void LoadAndValidate_RefreshTokenDays_AcceptsOnly1To90(string days, bool valid)
    {
        // Arrange
        var configuration = Configuration(("Jwt:Issuer", "QuotesApi"), ("Jwt:Audience", "Clients"),
            ("Jwt:SigningKey", ValidKey), ("Jwt:RefreshTokenDays", days));

        // Act
        var act = () => JwtOptions.LoadAndValidate(configuration);

        // Assert
        if (valid)
            act.Should().NotThrow();
        else
            act.Should().Throw<InvalidOperationException>().WithMessage("*RefreshTokenDays*");
    }

    [Theory]
    [InlineData(" MOD@example.com ", true)]
    [InlineData("other@example.com", false)]
    public void IsAdmin_GivenEmail_MatchesConfiguredAdminsIgnoringCaseAndSpaces(string email, bool expected)
    {
        // Arrange
        var options = new JwtOptions { AdminEmails = ["mod@example.com"] };

        // Act
        var isAdmin = options.IsAdmin(email);

        // Assert
        isAdmin.Should().Be(expected);
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();
}
