using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiAuthentication(builder.Configuration); // local JWT + Entra ID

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
