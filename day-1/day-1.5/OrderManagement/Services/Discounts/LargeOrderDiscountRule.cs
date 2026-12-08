namespace OrderManagement.Services.Discounts;

/// <summary>
/// Order-level discount ported from the legacy controller: a subtotal over 1000 gets 3% off.
/// </summary>
public sealed class LargeOrderDiscountRule : IDiscountRule
{
    private const decimal Threshold = 1000m;
    private const decimal Rate = 0.03m;

    public decimal Calculate(DiscountContext context) =>
        context.Subtotal > Threshold ? context.Subtotal * Rate : 0m;
}
