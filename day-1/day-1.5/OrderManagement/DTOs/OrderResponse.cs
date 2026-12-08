namespace OrderManagement.DTOs;

public sealed record OrderResponse(
    int Id,
    int CustomerId,
    DateTime CreatedAtUtc,
    decimal Subtotal,
    decimal Discount,
    decimal Total,
    string Status,
    IReadOnlyList<OrderItemResponse> Items);

public sealed record OrderItemResponse(int ProductId, int Quantity, decimal UnitPrice, decimal LineTotal);
