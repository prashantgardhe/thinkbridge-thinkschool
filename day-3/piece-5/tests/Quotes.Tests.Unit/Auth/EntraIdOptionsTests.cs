using Microsoft.Extensions.Configuration;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>EntraIdOptions.LoadAndValidate: every branch of the startup validator.</summary>
public sealed class EntraIdOptionsTests
{
    private const string Tenant = "11111111-2222-3333-4444-555555555555";
    private const string Client = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    [Fact]
    public void LoadAndValidate_NothingConfigured_ReturnsNull()
    {
        // Arrange
        var configuration = Configuration();

        // Act
        var options = EntraIdOptions.LoadAndValidate(configuration);

        // Assert
        options.Should().BeNull("Entra is optional; local JWT works alone");
    }

    [Fact]
    public void LoadAndValidate_ValidTenantAndClient_ReturnsOptionsWithBothIssuers()
    {
        // Arrange
        var configuration = Configuration(("EntraId:TenantId", Tenant), ("EntraId:ClientId", Client));

        // Act
        var options = EntraIdOptions.LoadAndValidate(configuration);

        // Assert
        options.Should().NotBeNull();
        options!.ValidIssuers.Should().Equal(
            $"https://login.microsoftonline.com/{Tenant}/v2.0",
            $"https://sts.windows.net/{Tenant}/");
        options.ValidAudiences.Should().Equal(Client, $"api://{Client}");
    }

    [Theory]
    [InlineData("common")]        // multi-tenant alias: would accept any tenant's tokens
    [InlineData("organizations")]
    [InlineData("")]              // client set, tenant forgotten
    public void LoadAndValidate_TenantNotAGuid_Throws(string tenant)
    {
        // Arrange
        var configuration = Configuration(("EntraId:TenantId", tenant), ("EntraId:ClientId", Client));

        // Act
        var act = () => EntraIdOptions.LoadAndValidate(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*TenantId*");
    }

    [Fact]
    public void LoadAndValidate_ClientNotAGuid_Throws()
    {
        // Arrange
        var configuration = Configuration(("EntraId:TenantId", Tenant), ("EntraId:ClientId", "my-api"));

        // Act
        var act = () => EntraIdOptions.LoadAndValidate(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*ClientId*");
    }

    [Theory]
    [InlineData("http://login.microsoftonline.com/")]
    [InlineData("login.microsoftonline.com")]
    public void LoadAndValidate_InstanceNotAbsoluteHttps_Throws(string instance)
    {
        // Arrange
        var configuration = Configuration(
            ("EntraId:TenantId", Tenant), ("EntraId:ClientId", Client), ("EntraId:Instance", instance));

        // Act
        var act = () => EntraIdOptions.LoadAndValidate(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*Instance*https*");
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();
}
