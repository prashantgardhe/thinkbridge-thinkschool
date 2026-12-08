using Xunit;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.Data;
using OrderManagement.DTOs;
using OrderManagement.Services.Discounts;

namespace OrderManagement.IntegrationTests;

public sealed class OrdersApiTests : IClassFixture<OrdersApiFactory>
{
    private readonly OrdersApiFactory _factory;
    private readonly HttpClient _client;

    public OrdersApiTests(OrdersApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public void DiscountRules_AreAllRegisteredInContainer()
    {
        var rules = _factory.Services.GetServices<IDiscountRule>().Select(x => x.GetType()).ToArray();

        Assert.Equal(2, rules.Length);
        Assert.Contains(typeof(BulkQuantityDiscountRule), rules);
        Assert.Contains(typeof(LargeOrderDiscountRule), rules);
    }

    [Fact]
    public async Task PostOrder_QuantityAboveDiscountTiers_ResponseUnchangedWhilePricesAreZero()
    {
        // Prices are still fixed at 0, so the discount rules run but cannot change the totals.
        var request = new CreateOrderRequest
        {
            CustomerId = 7,
            Items = [new CreateOrderItemRequest { ProductId = 1, Quantity = 25 }]
        };

        var post = await _client.PostAsJsonAsync("/api/orders", request);

        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        var created = await post.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.NotNull(created);
        Assert.Equal(0m, created.Subtotal);
        Assert.Equal(0m, created.Discount);
        Assert.Equal(0m, created.Total);
        Assert.Equal("Pending", created.Status);
    }

    [Fact]
    public async Task PostOrder_ValidRequest_ReturnsCreatedAndCanBeRetrieved()
    {
        var request = new CreateOrderRequest
        {
            CustomerId = 123,
            Items = [new CreateOrderItemRequest { ProductId = 5, Quantity = 2 }]
        };

        var post = await _client.PostAsJsonAsync("/api/orders", request);

        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        var created = await post.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.NotNull(created);
        Assert.True(created.Id > 0);

        var get = await _client.GetAsync($"/api/orders/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var fetched = await get.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.NotNull(fetched);
        Assert.Equal(123, fetched.CustomerId);
        Assert.Single(fetched.Items);
    }
}

public sealed class OrdersApiFactory : WebApplicationFactory<Program>
{
    private SqliteConnection? _connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<OrdersDbContext>>();
            services.RemoveAll<OrdersDbContext>();
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            services.AddDbContext<OrdersDbContext>(options => options.UseSqlite(_connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection?.Dispose();
    }
}
