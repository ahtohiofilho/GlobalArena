using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPurchasedGrowthPricePolicyTests
{
    [Fact]
    public void FirstPaidAcquisitionIgnoresFreeFoundersAndNextPricesDouble()
    {
        var policy=new SuefPurchasedGrowthPricePolicy(5UL);
        var owner=new CivilizationId(1UL);
        var other=new CivilizationId(2UL);
        var ledger=FoundationPurchasedDemographyRuntimeState.CreateOpening(
            new[]{(owner,1UL),(other,3UL)},5UL,1UL);
        for(int i=0;i<10;i++)
        {
            var expected=new BigInteger(5UL)<<i;
            Assert.Equal(expected,policy.QuoteBatchWithinBudget(ledger.Get(owner),1UL,expected));
            Assert.Null(policy.QuoteBatchWithinBudget(ledger.Get(owner),1UL,expected-1));
            Assert.Equal(new BigInteger(5UL),policy.QuoteBatchWithinBudget(ledger.Get(other),1UL,5));
            ledger=ledger.RecordAcquisitions(owner,1UL);
        }
        // A changed number of free founders cannot affect this price.
        var history=ledger.Get(owner);
        Assert.Equal(policy.QuoteBatchWithinBudget(history,1UL,100_000),
            policy.QuoteBatchWithinBudget(history with { InitialWorkers=0UL },1UL,100_000));
        Assert.Equal(10UL,history.PurchasedWorkers);
    }

    [Fact]
    public void BatchEqualsSequentialPurchasesAndRetainsHistoricalCount()
    {
        var policy=new SuefPurchasedGrowthPricePolicy(7UL);
        var owner=new CivilizationId(1UL);
        var ledger=FoundationPurchasedDemographyRuntimeState.CreateOpening(new[]{(owner,1UL)},7UL,1UL)
            .RecordAcquisitions(owner,8UL);
        var account=ledger.Get(owner);
        BigInteger exact=7*256*7;
        Assert.Equal(exact,policy.QuoteBatchWithinBudget(account,3UL,exact));
        Assert.Null(policy.QuoteBatchWithinBudget(account,3UL,exact-1));
        var sum=BigInteger.Zero;
        for(ulong i=0UL;i<3UL;i++)
        {
            sum+=policy.QuoteBatchWithinBudget(ledger.Get(owner),1UL,exact)!.Value;
            ledger=ledger.RecordAcquisitions(owner,1UL);
        }
        Assert.Equal(exact,sum);
        Assert.Equal(11UL,ledger.Get(owner).PurchasedWorkers);
    }

    [Fact]
    public void ExactLargeMoneyAndUnaffordableExtremeRequestsDoNotWrapOrCap()
    {
        var policy=new SuefPurchasedGrowthPricePolicy(1UL);
        var account=new FoundationPurchasedDemographyAccount(new CivilizationId(1UL),1UL,100UL);
        var price=BigInteger.One<<100;
        Assert.Equal(price,policy.QuoteBatchWithinBudget(account,1UL,price));
        Assert.Null(policy.QuoteBatchWithinBudget(account,1UL,price-1));
        Assert.Null(policy.QuoteBatchWithinBudget(account,ulong.MaxValue,price));
        Assert.Null(policy.QuoteBatchWithinBudget(account with { PurchasedWorkers=ulong.MaxValue },1UL,price));
        Assert.Equal(BigInteger.Zero,policy.QuoteBatchWithinBudget(account,0UL,0));
        Assert.Throws<ArgumentException>(()=>policy.QuoteBatchWithinBudget(account,1UL,-1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new SuefPurchasedGrowthPricePolicy(0UL));
    }
}
