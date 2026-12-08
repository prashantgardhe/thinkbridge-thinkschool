using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Repositories;

namespace OrderManagement.Services;

public sealed class OrderService(IOrderRepository repository, ILogger<OrderService> logger) : IOrderService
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

        var order = new Order
        {
            CustomerId = request.CustomerId,
            CreatedAtUtc = DateTime.UtcNow,
            Items = items,
            Subtotal = items.Sum(x => x.LineTotal),
            Discount = 0m,
            Total = items.Sum(x => x.LineTotal),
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
