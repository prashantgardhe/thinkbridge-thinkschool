// New Update code....

using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<ExceptionMiddleware>();

app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    // Startup I/O is cancellable too: a shutdown signal during migration stops it.
    await db.Database.MigrateAsync(app.Lifetime.ApplicationStopping);
}

await app.RunAsync();

// Exposes the implicit Program class to WebApplicationFactory<Program> in tests.
public partial class Program { }
