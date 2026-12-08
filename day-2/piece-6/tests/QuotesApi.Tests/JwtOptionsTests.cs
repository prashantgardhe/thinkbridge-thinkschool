using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using QuotesApi.Auth;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>Startup must refuse to run with a missing or weak signing key.</summary>
public sealed class JwtOptionsTests
{
    [Fact]
    public void ValidSettings_AreAccepted()
    {
        var options = JwtOptions.LoadAndValidate(Config(Key(32)));

        Assert.Equal(15, options.AccessTokenMinutes);
        Assert.Equal(32, options.SigningKeyBytes.Length);
    }

    [Fact]
    public void MissingSigningKey_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() => JwtOptions.LoadAndValidate(Config(null)));

        Assert.Contains("Jwt:SigningKey is missing", error.Message);
    }

    [Fact]
    public void SigningKeyShorterThan256Bits_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() => JwtOptions.LoadAndValidate(Config(Key(16))));

        Assert.Contains("at least 32 bytes", error.Message);
    }

    [Fact]
    public void SigningKeyNotBase64_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => JwtOptions.LoadAndValidate(Config("this is not base64 !!")));

        Assert.Contains("Base64", error.Message);
    }

    [Fact]
    public void App_DoesNotStart_WithoutSigningKey()
    {
        using var factory = new QuotesApiFactory();
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("Jwt:SigningKey", ""));

        var error = Assert.ThrowsAny<Exception>(() => broken.CreateClient());

        Assert.Contains("Jwt:SigningKey is missing", error.ToString());
    }

    private static string Key(int bytes) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    private static IConfiguration Config(string? signingKey) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "QuotesApi",
                ["Jwt:Audience"] = "QuotesApi.Clients",
                ["Jwt:SigningKey"] = signingKey
            })
            .Build();
}
