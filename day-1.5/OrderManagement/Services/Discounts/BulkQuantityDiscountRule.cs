namespace OrderManagement.Services.Discounts;

/// <summary>
/// Per-line bulk discount ported from the legacy controller:
/// quantity over 10 gets 5% of the line total; quantity over 20 gets a further 10% (15% in total).
/// The tiers stack on purpose, to keep the legacy behaviour.
/// </summary>
public sealed class BulkQuantityDiscountRule : IDiscountRule
{
    private const int FirstTierQuantity = 10;
    private const decimal FirstTierRate = 0.05m;
    private const int SecondTierQuantity = 20;
    private const decimal SecondTierRate = 0.10m;

    public decimal Calculate(DiscountContext context)
    {
        decimal discount = 0m;
        foreach (var line in context.Lines)
        {
            if (line.Quantity > FirstTierQuantity) discount += line.LineTotal * FirstTierRate;
            if (line.Quantity > SecondTierQuantity) discount += line.LineTotal * SecondTierRate;
        }
        return discount;
    }
}
