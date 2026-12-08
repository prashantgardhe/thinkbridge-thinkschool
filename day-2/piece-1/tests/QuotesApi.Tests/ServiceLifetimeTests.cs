using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Common;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Validation;

namespace QuotesApi.Tests;

/// <summary>
/// Proves each registration in AddInfrastructure has the lifetime the lesson calls for.
/// Uses the real AddInfrastructure, so a change to a lifetime fails a test here.
/// </summary>
public sealed class ServiceLifetimeTests : IDisposable
{
    private readonly ServiceProvider _provider;

    public ServiceLifetimeTests()
    {
        _provider = BuildServices().BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public void Clock_is_a_singleton_shared_across_scopes()
    {
        using var scopeA = _provider.CreateScope();
        using var scopeB = _provider.CreateScope();

        Assert.Same(
            scopeA.ServiceProvider.GetRequiredService<IClock>(),
            scopeB.ServiceProvider.GetRequiredService<IClock>());
    }

    [Fact]
    public void Repository_and_DbContext_are_scoped_one_per_request()
    {
        using var scopeA = _provider.CreateScope();
        using var scopeB = _provider.CreateScope();

        var repoA1 = scopeA.ServiceProvider.GetRequiredService<IQuoteRepository>();
        var repoA2 = scopeA.ServiceProvider.GetRequiredService<IQuoteRepository>();
        var repoB = scopeB.ServiceProvider.GetRequiredService<IQuoteRepository>();

        Assert.Same(repoA1, repoA2);
        Assert.NotSame(repoA1, repoB);
        Assert.NotSame(
            scopeA.ServiceProvider.GetRequiredService<QuotesDbContext>(),
            scopeB.ServiceProvider.GetRequiredService<QuotesDbContext>());
    }

    [Fact]
    public void Validator_is_transient_new_instance_every_resolve()
    {
        using var scope = _provider.CreateScope();

        Assert.NotSame(
            scope.ServiceProvider.GetRequiredService<ICreateQuoteValidator>(),
            scope.ServiceProvider.GetRequiredService<ICreateQuoteValidator>());
    }

    [Fact]
    public void Singleton_capturing_a_scoped_DbContext_is_rejected_at_startup()
    {
        // The bug from the lesson: a singleton holding a scoped repository/DbContext
        // would share one DbContext across every request. ValidateOnBuild catches it.
        var services = BuildServices();
        services.AddSingleton<CaptiveQuoteCache>();

        var error = Assert.Throws<AggregateException>(() => services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }));

        Assert.Contains(error.InnerExceptions, e =>
            e.Message.Contains(nameof(IQuoteRepository)) && e.Message.Contains("singleton"));
    }

    private static ServiceCollection BuildServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Quotes"] = "Data Source=:memory:"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        return services;
    }

    private sealed class CaptiveQuoteCache(IQuoteRepository repository)
    {
        public IQuoteRepository Repository { get; } = repository;
    }
}
