using GlobalArena.Kernel;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationAiRealizedIncomeEvidenceTests
{
    [Fact]
    public void NoSaleIsNotAZeroPriceObservation()
    {
        var missing = new FoundationAiObservedItemIncome(new CommodityId(1U),0UL,BigInteger.Zero);
        var zeroNet = new FoundationAiObservedItemIncome(new CommodityId(1U),10UL,BigInteger.Zero);
        Assert.Null(missing.EstimateAtObservedUnitNet(20UL));
        Assert.Null(missing.EstimateAtObservedUnitNet(0UL));
        Assert.Equal(BigInteger.Zero,zeroNet.EstimateAtObservedUnitNet(20UL)!.Value);
    }

    [Fact]
    public void EstimateUsesExactNetSellerReceiptsAndNoIntermediateRounding()
    {
        var item = new FoundationAiObservedItemIncome(new CommodityId(1U),3UL,new BigInteger(7));
        Assert.Equal(new BigInteger(7),item.EstimateAtObservedUnitNet(3UL)!.Value);
        Assert.Equal(new BigInteger(4),item.EstimateAtObservedUnitNet(2UL)!.Value);
        var large = item with { NetSalesScaled = BigInteger.Pow(10,40) };
        Assert.Equal(BigInteger.Pow(10,40)*2/3,large.EstimateAtObservedUnitNet(2UL)!.Value);
    }
}
