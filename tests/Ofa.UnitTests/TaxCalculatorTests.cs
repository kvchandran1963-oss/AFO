using Ofa.Common.Tax;
using Ofa.Domain.Enums;
using Xunit;

namespace Ofa.UnitTests;

public sealed class TaxCalculatorTests
{
    [Fact]
    public void IntraState_Exclusive_SplitsCgstAndSgst_AndIncludesCigaretteCess()
    {
        var result = TaxCalculator.CalculateLine(new TaxLineInput
        {
            Quantity = 2m,
            UnitPrice = 100m,
            SellerStateCode = "32",
            BuyerStateCode = "32",
            GstPercent = 28m,
            CigaretteCessPercent = 5m,
            CigaretteCessPerUnit = 10m
        });

        Assert.False(result.IsInterState);
        Assert.Equal(200m, result.TaxableValue);
        Assert.Equal(28m, result.CgstAmount);
        Assert.Equal(28m, result.SgstAmount);
        Assert.Equal(0m, result.IgstAmount);
        // 5% of 200 (10) + 2 * 10 (20) = 30
        Assert.Equal(30m, result.CigaretteCessAmount);
        Assert.Equal(286m, result.LineTotal);
    }

    [Fact]
    public void InterState_Inclusive_ComputesIgstWithoutOverwritingRate()
    {
        var result = TaxCalculator.CalculateLine(new TaxLineInput
        {
            Quantity = 1m,
            UnitPrice = 118m,
            IsTaxInclusive = true,
            SellerStateCode = "32",
            BuyerStateCode = "29",
            GstPercent = 18m
        });

        Assert.True(result.IsInterState);
        Assert.Equal(100m, result.TaxableValue);
        Assert.Equal(0m, result.CgstAmount);
        Assert.Equal(0m, result.SgstAmount);
        Assert.Equal(18m, result.IgstAmount);
        Assert.Equal(118m, result.LineTotal);
    }
}
