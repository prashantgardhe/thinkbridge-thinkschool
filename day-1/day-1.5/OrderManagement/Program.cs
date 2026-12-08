using Microsoft.EntityFrameworkCore;
using OrderManagement.Data;
using OrderManagement.Middleware;
using OrderManagement.Repositories;
using OrderManagement.Services;
using OrderManagement.Services.Discounts;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddDbContext<OrdersDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Orders") ?? "Data Source=orders.db"));
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IOrderService, OrderService>();

// Discount strategies: OrderService receives every IDiscountRule registered here.
// To add a rule, create a class and register it here. OrderService does not change.
builder.Services.AddSingleton<IDiscountRule, BulkQuantityDiscountRule>();
builder.Services.AddSingleton<IDiscountRule, LargeOrderDiscountRule>();

var app = builder.Build();
app.UseMiddleware<ExceptionHandlingMiddleware>();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapControllers();

// For this learning starter, EnsureCreated creates the schema on first run.
// In a production project, create EF Core migrations and use MigrateAsync instead.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();

public partial class Program { }
