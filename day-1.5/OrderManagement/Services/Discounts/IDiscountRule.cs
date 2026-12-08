namespace OrderManagement.Services.Discounts;

/// <summary>
/// The part of one order line that discount rules may read. A copy, so a rule cannot change the order.
/// </summary>
public sealed record DiscountLine(int Quantity, decimal LineTotal);

/// <summary>
/// The order data a discount rule needs. Subtotal is passed in so every rule uses the same value.
/// </summary>
public sealed record DiscountContext(IReadOnlyList<DiscountLine> Lines, decimal Subtotal);

/// <summary>
/// One discount rule (a strategy). Every registered rule is applied and their amounts are added.
/// A rule returns 0 when it does not apply. Capping the total is the caller's job, not the rule's.
/// </summary>
public interface IDiscountRule
{
    decimal Calculate(DiscountContext context);
}
