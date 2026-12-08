using Xunit;
using Microsoft.Extensions.Logging.Abstractions;
using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Repositories;
using OrderManagement.Services;

namespace OrderManagement.UnitTests;

public sealed class OrderServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_SavesOrderAndReturnsResponse()
    {
        var repository = new FakeOrderRepository();
        var service = new OrderService(repository, NullLogger<OrderService>.Instance);
        var request = new CreateOrderRequest
        {
            CustomerId = 42,
            Items = [new CreateOrderItemRequest { ProductId = 7, Quantity = 2 }]
        };

        var result = await service.CreateAsync(request, CancellationToken.None);

        Assert.Equal(1, result.Id);
        Assert.Equal(42, result.CustomerId);
        Assert.Single(result.Items);
        Assert.Equal(2, result.Items[0].Quantity);
        Assert.NotNull(repository.SavedOrder);
    }

    [Fact]
    public async Task CreateAsync_EmptyItems_ThrowsArgumentException()
    {
        var service = new OrderService(new FakeOrderRepository(), NullLogger<OrderService>.Instance);
        var request = new CreateOrderRequest { CustomerId = 42, Items = [] };

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_NonPositiveQuantity_ThrowsArgumentException()
    {
        var service = new OrderService(new FakeOrderRepository(), NullLogger<OrderService>.Instance);
        var request = new CreateOrderRequest
        {
            CustomerId = 42,
            Items = [new CreateOrderItemRequest { ProductId = 7, Quantity = 0 }]
        };

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(request, CancellationToken.None));
    }

    private sealed class FakeOrderRepository : IOrderRepository
    {
        public Order? SavedOrder { get; private set; }

        public Task<Order> AddAsync(Order order, CancellationToken cancellationToken)
        {
            order.Id = 1;
            SavedOrder = order;
            return Task.FromResult(order);
        }

        public Task<Order?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(SavedOrder?.Id == id ? SavedOrder : null);
    }
}
