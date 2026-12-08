using Microsoft.EntityFrameworkCore;
using QuotesApi.Common;
using QuotesApi.Infrastructure;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Quotes")
            ?? throw new InvalidOperationException(
                "Connection string 'Quotes' was not found.");

        // Singleton: one instance for the app's lifetime. SystemClock has no state,
        // so sharing it across threads and requests is safe.
        services.AddSingleton<IClock, SystemClock>();

        // Scoped: one instance per HTTP request. DbContext tracks entities and is
        // not thread-safe, so each request gets its own; the repository depends on
        // it, so it must be Scoped (or shorter) too, never Singleton.
        services.AddDbContext<QuotesDbContext>(options =>
            options.UseSqlite(connectionString));
        services.AddScoped<IQuoteRepository, QuoteRepository>();

        // Transient: a new instance every time it's resolved. Stateless and cheap.
        services.AddTransient<ICreateQuoteValidator, CreateQuoteValidator>();

        return services;
    }
}
