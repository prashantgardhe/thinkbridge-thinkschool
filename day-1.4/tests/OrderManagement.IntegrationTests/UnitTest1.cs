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

namespace OrderManagement.IntegrationTests;

public sealed class OrdersApiTests : IClassFixture<OrdersApiFactory>
{
    private readonly HttpClient _client;

    public OrdersApiTests(OrdersApiFactory factory) => _client = factory.CreateClient();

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
