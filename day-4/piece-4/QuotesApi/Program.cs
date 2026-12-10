using Microsoft.AspNetCore.Authorization;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Context;

var builder = WebApplication.CreateBuilder(args);

// Serilog replaces the default logger. Levels and console format come from the "Serilog" section of
// appsettings.json (+ appsettings.{Environment}.json). FromLogContext adds the per-request TraceId below
// to every log line. Registered per host (no static Log.Logger), so tests can start many apps in one process.
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiAuthentication(builder.Configuration); // who: local JWT + Entra ID

// Can they: endpoints name a policy; the rule behind it lives only here.
builder.Services.AddAuthorization(options =>
{
    // Deny by default: an endpoint that names no policy and isn't marked AllowAnonymous still
    // requires a signed-in caller. A new endpoint can't ship public by accident; being public
    // is an explicit .AllowAnonymous() (see EndpointAuthorizationCoverageTests).
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy(Policies.CanEditQuotes, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(Scopes.ClaimType, Scopes.QuotesWrite));

    options.AddPolicy(Policies.CanDeleteQuote, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(Scopes.ClaimType, Scopes.QuotesWrite)
        .AddRequirements(new QuoteOwnerRequirement())); // own quote, or moderator
});

// Handlers for custom requirements come from DI. Scoped: QuoteOwnerHandler uses the per-request repository.
builder.Services.AddScoped<IAuthorizationHandler, QuoteOwnerHandler>();
builder.Services.AddScoped<IAuthorizationHandler, QuoteModeratorHandler>();

var app = builder.Build();

// Correlation: every log line written while handling a request carries the same TraceId. First in the
// pipeline, so the request summary and unhandled-exception logs are inside the scope too.
app.Use((context, next) =>
{
    using (LogContext.PushProperty("TraceId", context.TraceIdentifier))
        return next(context);
});
app.UseSerilogRequestLogging(); // one structured line per request: method, path, status, elapsed ms
app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapQuoteEndpoints();

// Apply all pending EF Core migrations before accepting requests.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();

    // Development-only test account, from User Secrets. Never runs in other environments.
    var seedEmail = app.Configuration["SeedUser:Email"];
    var seedPassword = app.Configuration["SeedUser:Password"];
    if (app.Environment.IsDevelopment()
        && !string.IsNullOrWhiteSpace(seedEmail)
        && !string.IsNullOrEmpty(seedPassword))
    {
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        await DevelopmentUserSeeder.SeedAsync(users, seedEmail, seedPassword, CancellationToken.None);
    }
}

app.Run();

// Exposes the implicit Program class to WebApplicationFactory<Program> in tests.
public partial class Program { }
