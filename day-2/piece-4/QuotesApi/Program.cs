using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<ExceptionMiddleware>();
app.MapQuoteEndpoints();

// Apply all pending EF Core migrations before accepting requests.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();
}

app.Run();

// Exposes the implicit Program class to WebApplicationFactory<Program> in tests.
public partial class Program { }
