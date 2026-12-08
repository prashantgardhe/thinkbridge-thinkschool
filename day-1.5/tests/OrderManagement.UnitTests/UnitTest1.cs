using Xunit;
using Microsoft.Extensions.Logging.Abstractions;
using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Repositories;
using OrderManagement.Services;
using OrderManagement.Services.Discounts;

namespace OrderManagement.UnitTests;

public sealed class OrderServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_SavesOrderAndReturnsResponse()
    {
        var repository = new FakeOrderRepository();
        var service = new OrderService(repository, [], NullLogger<OrderService>.Instance);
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
        var service = new OrderService(new FakeOrderRepository(), [], NullLogger<OrderService>.Instance);
        var request = new CreateOrderRequest { CustomerId = 42, Items = [] };

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(request, CancellationToken.None));
    }


    // Test: validation rejects orders with zero quantity
    [Fact]
    public async Task CreateAsync_NonPositiveQuantity_ThrowsArgumentException()
    {
        var service = new OrderService(new FakeOrderRepository(), [], NullLogger<OrderService>.Instance);
        var request = new CreateOrderRequest
        {
            CustomerId = 43,
            Items = [new CreateOrderItemRequest { ProductId = 7, Quantity = 0 }]
        };

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(request, CancellationToken.None));
    }


    // Test: validation rejects orders with negative quantity
    [Fact]
    public async Task CreateAsync_NegativeQuantity_ThrowsArgumentException()
    {
        var service = new OrderService(
            new FakeOrderRepository(),
            [],
            NullLogger<OrderService>.Instance);

        var request = new CreateOrderRequest
        {
            CustomerId = 42,
            Items = [new CreateOrderItemRequest { ProductId = 7, Quantity = -1 }]
        };

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateAsync(request, CancellationToken.None));
    }


    [Fact]
    public async Task CreateAsync_CallsEveryDiscountRuleWithSameContext()
    {
        var first = new RecordingDiscountRule(0m);
        var second = new RecordingDiscountRule(0m);
        var service = new OrderService(new FakeOrderRepository(), [first, second], NullLogger<OrderService>.Instance);

        await service.CreateAsync(ValidRequest(quantity: 3), CancellationToken.None);

        Assert.NotNull(first.Received);
        Assert.Same(first.Received, second.Received);
        Assert.Equal(new DiscountLine(Quantity: 3, LineTotal: 0m), Assert.Single(first.Received.Lines));
    }

    [Fact]
    public async Task CreateAsync_PassesReadOnlyDiscountLinesToRules()
    {
        var rule = new RecordingDiscountRule(0m);
        var service = new OrderService(new FakeOrderRepository(), [rule], NullLogger<OrderService>.Instance);

        await service.CreateAsync(ValidRequest(quantity: 3), CancellationToken.None);

        // A rule cannot replace a line through the collection (DiscountLine itself has no setters).
        var lines = (IList<DiscountLine>)rule.Received!.Lines;
        Assert.Throws<NotSupportedException>(() => lines[0] = new DiscountLine(99, 0m));
        Assert.Throws<NotSupportedException>(() => lines.Add(new DiscountLine(1, 0m)));
    }

    // CalculateDiscount tests use any subtotal. CreateAsync always gives a subtotal of 0, because prices are 0.
    [Theory]
    [InlineData(30, 100, 30)]     // under the subtotal: unchanged
    [InlineData(100, 100, 100)]   // equal to the subtotal: unchanged
    [InlineData(999, 100, 100)]   // over the subtotal: capped at the subtotal
    [InlineData(-50, 100, 0)]     // negative discount: floored at 0
    [InlineData(999, -100, 0)]    // negative subtotal: cap gives -100, floor gives 0 (legacy order)
    [InlineData(-5, -100, 0)]     // negative subtotal and negative discount: 0
    [InlineData(0, 0, 0)]
    public void CalculateDiscount_CapsAtSubtotalAndFloorsAtZero(decimal rulesTotal, decimal subtotal, decimal expected)
    {
        var result = OrderService.CalculateDiscount([new RecordingDiscountRule(rulesTotal)], new DiscountContext([], subtotal));

        Assert.Equal(expected, result);
    }

    [Fact]
    public void CalculateDiscount_AddsEveryRuleBeforeCapping()
    {
        // 40 + 70 = 110, capped at subtotal 100. If capping ran per rule, the result would be 110.
        var result = OrderService.CalculateDiscount(
            [new RecordingDiscountRule(40m), new RecordingDiscountRule(70m)], new DiscountContext([], 100m));

        Assert.Equal(100m, result);
    }

    [Fact]
    public void CalculateDiscount_NoRules_ReturnsZero()
    {
        Assert.Equal(0m, OrderService.CalculateDiscount([], new DiscountContext([new DiscountLine(50, 5000m)], 5000m)));
    }

    [Fact]
    public void CalculateDiscount_RealRules_StackBulkTiersAndLargeOrderDiscount()
    {
        // 100 units at 10.01: line total 1001.
        // Bulk: 5% + 10% = 150.15. Large order (1001 > 1000): 3% = 30.03. Total 180.18 (legacy gives the same).
        IDiscountRule[] rules = [new BulkQuantityDiscountRule(), new LargeOrderDiscountRule()];

        var result = OrderService.CalculateDiscount(rules, new DiscountContext([new DiscountLine(100, 1001m)], 1001m));

        Assert.Equal(180.18m, result);
    }

    [Fact]
    public async Task CreateAsync_DiscountAboveSubtotal_IsCappedAtSubtotal()
    {
        // The service sets every price to 0, so the subtotal is 0 and any positive discount is capped to 0.
        var service = new OrderService(new FakeOrderRepository(), [new RecordingDiscountRule(5m)], NullLogger<OrderService>.Instance);

        var result = await service.CreateAsync(ValidRequest(quantity: 25), CancellationToken.None);

        Assert.Equal(0m, result.Discount);
        Assert.Equal(result.Subtotal, result.Total);
    }

    [Fact]
    public async Task CreateAsync_NegativeDiscount_IsFlooredAtZero()
    {
        var service = new OrderService(new FakeOrderRepository(), [new RecordingDiscountRule(-5m)], NullLogger<OrderService>.Instance);

        var result = await service.CreateAsync(ValidRequest(quantity: 1), CancellationToken.None);

        Assert.Equal(0m, result.Discount);
        Assert.Equal(result.Subtotal, result.Total);
    }

    private static CreateOrderRequest ValidRequest(int quantity) => new()
    {
        CustomerId = 42,
        Items = [new CreateOrderItemRequest { ProductId = 7, Quantity = quantity }]
    };

    private sealed class RecordingDiscountRule(decimal amount) : IDiscountRule
    {
        public DiscountContext? Received { get; private set; }

        public decimal Calculate(DiscountContext context)
        {
            Received = context;
            return amount;
        }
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
