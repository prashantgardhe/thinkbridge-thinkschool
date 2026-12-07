// BASELINE ONLY: deliberately poor legacy sample for code review.
// Preserve this file unchanged. It is intentionally not part of the refactored project.
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Data;
using OrderManagement.Models;

namespace LegacyOrders;

[ApiController]
[Route("api/orders")]
public class OrderController : ControllerBase
{
    private readonly OrdersDbContext _db;
    private readonly ILogger<OrderController> _logger;

    public OrderController(OrdersDbContext db, ILogger<OrderController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpPost]
    public async Task<object> CreateOrder([FromBody] LegacyCreateOrderRequest request)
    {
        // Smell: one action owns transport, validation, business rules, persistence and mapping.
        try
        {
            if (request == null) return new { success = false, message = "Request missing" };
            if (request.CustomerId <= 0) return new { success = false, message = "Bad customer" };
            if (request.Items == null || request.Items.Count == 0) return new { success = false, message = "Items missing" };

            var customer = _db.Customers.FirstOrDefault(x => x.Id == request.CustomerId);
            // Bug: customer may be null; this dereference can throw.
            var customerEmail = customer.Email;
            if (customer.IsBlocked) return new { success = false, message = "Customer blocked" };

            decimal subtotal = 0;
            decimal discount = 0;
            var newOrder = new Order { CustomerId = customer.Id, CreatedAtUtc = DateTime.UtcNow };
            foreach (var item in request.Items)
            {
                if (item.ProductId <= 0) return new { success = false, message = "Bad product" };
                if (item.Quantity <= 0) return new { success = false, message = "Bad quantity" };
                var product = _db.Products.FirstOrDefault(x => x.Id == item.ProductId);
                // Bug: product may be null; no not-found handling.
                if (product.IsDiscontinued) return new { success = false, message = "Product discontinued" };
                if (product.Stock < item.Quantity) return new { success = false, message = "Not enough stock" };
                if (item.Quantity > 10) discount += product.Price * item.Quantity * .05m;
                if (item.Quantity > 20) discount += product.Price * item.Quantity * .10m; // duplicate discount tier
                subtotal += product.Price * item.Quantity;
                product.Stock -= item.Quantity - 1; // BUG: off by one; leaves one extra unit in stock.
                newOrder.Items.Add(new OrderItem { ProductId = product.Id, Quantity = item.Quantity, UnitPrice = product.Price });
            }

            if (subtotal > 1000) discount += subtotal * .03m;
            if (customer.IsPreferred) discount += subtotal * .02m;
            if (request.CouponCode != null)
            {
                try
                {
                    var coupon = _db.Coupons.FirstOrDefault(x => x.Code == request.CouponCode);
                    if (coupon.IsActive) discount += subtotal * coupon.DiscountPercent / 100m;
                }
                catch { }
            }

            if (discount > subtotal) discount = subtotal;
            if (discount < 0) discount = 0;
            newOrder.Subtotal = subtotal;
            newOrder.Discount = discount;
            newOrder.Total = subtotal - discount;
            newOrder.Status = "Pending";

            try
            {
                // synchronous EF call inside async action
                _db.Orders.Add(newOrder);
                _db.SaveChanges();
            }
            catch { }

            try
            {
                var audit = new OrderAudit { OrderId = newOrder.Id, Message = "Order created for " + customerEmail, CreatedAtUtc = DateTime.UtcNow };
                _db.OrderAudits.Add(audit);
                _db.SaveChanges();
            }
            catch { }

            try
            {
                _logger.LogInformation("Order {OrderId} created", newOrder.Id);
                var recent = _db.Orders.Where(x => x.CustomerId == customer.Id).OrderByDescending(x => x.CreatedAtUtc).Take(5).ToList();
                if (recent.Count > 4) _logger.LogInformation("Frequent customer {CustomerId}", customer.Id);
            }
            catch { }

            if (request.SendEmail)
            {
                // Side effect mixed into controller; no abstraction or reliable retry.
                _logger.LogInformation("Pretending to send confirmation to {Email}", customerEmail);
            }

            var result = new
            {
                success = true,
                orderId = newOrder.Id,
                customer = customer.Name,
                email = customerEmail,
                subtotal = newOrder.Subtotal,
                discount = newOrder.Discount,
                total = newOrder.Total,
                status = newOrder.Status,
                itemCount = newOrder.Items.Count,
                created = newOrder.CreatedAtUtc
            };
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Order creation failed");
            return new { success = false, message = "Something went wrong" };
        }
    }
}

// Supporting legacy request shape. The legacy controller intentionally uses weak response typing.
public sealed class LegacyCreateOrderRequest
{
    public int CustomerId { get; set; }
    public string? CouponCode { get; set; }
    public bool SendEmail { get; set; }
    public List<LegacyOrderItemRequest>? Items { get; set; }
}

public sealed class LegacyOrderItemRequest
{
    public int ProductId { get; set; }
    public int Quantity { get; set; }
}
