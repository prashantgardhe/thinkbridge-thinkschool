using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Repositories;
using OrderManagement.Services.Discounts;

namespace OrderManagement.Services;

public sealed class OrderService(
    IOrderRepository repository,
    IEnumerable<IDiscountRule> discountRules,
    ILogger<OrderService> logger) : IOrderService
{
    public async Task<OrderResponse> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException("At least one order item is required.", nameof(request));

        if (request.Items.Any(x => x.Quantity <= 0 || x.ProductId <= 0))
            throw new ArgumentException("Each item must have a valid product ID and positive quantity.", nameof(request));

        // This exercise has no product catalogue/pricing service. The request's sample price is fixed
        // by the service at zero; extend this by retrieving trusted prices from a product repository.
        // Never accept client-supplied prices in a production ordering API.
        var items = request.Items.Select(x => new OrderItem
        {
            ProductId = x.ProductId,
            Quantity = x.Quantity,
            UnitPrice = 0m
        }).ToList();

        var subtotal = items.Sum(x => x.LineTotal);
        // Rules get read-only copies of the lines, never the OrderItem objects that will be saved.
        var lines = items.Select(x => new DiscountLine(x.Quantity, x.LineTotal)).ToList().AsReadOnly();
        var discount = CalculateDiscount(discountRules, new DiscountContext(lines, subtotal));

        var order = new Order
        {
            CustomerId = request.CustomerId,
            CreatedAtUtc = DateTime.UtcNow,
            Items = items,
            Subtotal = subtotal,
            Discount = discount,
            Total = subtotal - discount,
            Status = "Pending"
        };

        var saved = await repository.AddAsync(order, cancellationToken);
        logger.LogInformation("Created order {OrderId} for customer {CustomerId}", saved.Id, saved.CustomerId);
        return Map(saved);
    }

    public async Task<OrderResponse?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var order = await repository.GetByIdAsync(id, cancellationToken);
        return order is null ? null : Map(order);
    }

    // Add up every rule, then apply the legacy caps: never more than the subtotal, never below zero.
    // Not rounded, to keep the legacy behaviour.
    // internal (not private) only so unit tests can use any subtotal; prices are still 0 through CreateAsync.
    internal static decimal CalculateDiscount(IEnumerable<IDiscountRule> rules, DiscountContext context)
    {
        var discount = rules.Sum(rule => rule.Calculate(context));
        return Math.Max(Math.Min(discount, context.Subtotal), 0m);
    }

    private static OrderResponse Map(Order order) => new(
        order.Id,
        order.CustomerId,
        order.CreatedAtUtc,
        order.Subtotal,
        order.Discount,
        order.Total,
        order.Status,
        order.Items.Select(x => new OrderItemResponse(x.ProductId, x.Quantity, x.UnitPrice, x.LineTotal)).ToArray());
}
