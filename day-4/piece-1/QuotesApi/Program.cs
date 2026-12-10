using Microsoft.AspNetCore.Authorization;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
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
