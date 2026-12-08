using Xunit;
using OrderManagement.Services.Discounts;

namespace OrderManagement.UnitTests;

public sealed class BulkQuantityDiscountRuleTests
{
    private readonly BulkQuantityDiscountRule _rule = new();

    [Theory]
    [InlineData(1, 0)]      // no tier
    [InlineData(10, 0)]     // boundary: "over 10" excludes 10
    [InlineData(11, 5.50)]  // 11 * 10 = 110, 5%
    [InlineData(20, 10.00)] // 200, 5% only: "over 20" excludes 20
    [InlineData(21, 31.50)] // 210, 5% + 10% stacked (legacy behaviour) = 15%
    public void Calculate_AppliesTiersPerLine(int quantity, decimal expected)
    {
        var context = Context(Line(quantity, unitPrice: 10m));

        Assert.Equal(expected, _rule.Calculate(context));
    }

    [Fact]
    public void Calculate_SumsDiscountAcrossLines()
    {
        // 11 * 10 = 110 -> 5.50; 21 * 10 = 210 -> 31.50; 5 * 10 = 50 -> 0
        var context = Context(Line(11, 10m), Line(21, 10m), Line(5, 10m));

        Assert.Equal(37.00m, _rule.Calculate(context));
    }

    [Fact]
    public void Calculate_ZeroPrice_ReturnsZero()
    {
        Assert.Equal(0m, _rule.Calculate(Context(Line(50, 0m))));
    }

    private static DiscountLine Line(int quantity, decimal unitPrice) => new(quantity, quantity * unitPrice);

    private static DiscountContext Context(params DiscountLine[] lines) =>
        new(lines, lines.Sum(x => x.LineTotal));
}

public sealed class LargeOrderDiscountRuleTests
{
    private readonly LargeOrderDiscountRule _rule = new();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1000, 0)]         // boundary: "over 1000" excludes 1000
    [InlineData(1000.01, 30.0003)] // 3%, not rounded (legacy behaviour)
    [InlineData(2000, 60)]
    public void Calculate_AppliesThreePercentAboveThreshold(decimal subtotal, decimal expected)
    {
        Assert.Equal(expected, _rule.Calculate(new DiscountContext([], subtotal)));
    }
}
