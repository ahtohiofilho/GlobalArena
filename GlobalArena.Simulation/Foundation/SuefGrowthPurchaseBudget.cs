using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Exact symbolic price even when materializing its integer would be
// disproportionate for an unaffordable display. No price cap in admission.
internal sealed record SuefGrowthPriceDisplay(ulong InitialMoneyMicro,ulong Exponent,BigInteger? ExactMoneyMicro);
internal sealed record SuefGrowthPurchaseQuote(ulong PendingQuantity,BigInteger PendingMoneyMicro,
    BigInteger RemainingCashScaled,SuefGrowthPriceDisplay NextPrice,bool CanAddOne);

/// <summary>Immutable owner-scoped planning quote, not a cash reservation.
/// Rebuild after accepted close or any pending movement/funding edit.
/// Final collective admission remains authoritative. No parent identities,
/// draw, mutable pending orders, market solve, or new state.</summary>
internal sealed class SuefGrowthPurchaseBudget
{
    private readonly SuefPurchasedGrowthPricePolicy _price;
    private readonly FoundationPurchasedDemographyAccount _account;
    internal CivilizationId Owner { get; }
    internal ulong OpeningRevision { get; }
    internal BigInteger AvailableCashScaled { get; }
    internal int EligibleWorkerCount { get; }
    internal ulong LifetimePurchases=>_account.PurchasedWorkers;
    internal ulong MaximumAffordableQuantity { get; }
    internal ulong MaximumPurchasableQuantity=>EligibleWorkerCount==0?0UL:MaximumAffordableQuantity;
    internal SuefGrowthPurchaseBudget(CivilizationId owner,ulong openingRevision,
        SuefPurchasedGrowthPricePolicy price,FoundationPurchasedDemographyAccount account,
        BigInteger availableCashScaled,int eligibleWorkerCount)
    {
        if(owner!=account.Civilization || !owner.IsValid || eligibleWorkerCount<0)
            throw new ArgumentException("Invalid owner purchase budget.");
        Owner=owner; OpeningRevision=openingRevision; _price=price; _account=account;
        AvailableCashScaled=availableCashScaled; EligibleWorkerCount=eligibleWorkerCount;
        // C0*2^p*(2^q-1)<=cash => q<=floor(log2(1+floor(cash/C0/2^p))).
        var normalized=BigInteger.Max(BigInteger.Zero,availableCashScaled)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro/price.InitialMoneyMicro;
        if(!normalized.IsZero && account.PurchasedWorkers<(ulong)normalized.GetBitLength())
        {
            var atNextPrice=normalized>>checked((int)account.PurchasedWorkers);
            MaximumAffordableQuantity=checked((ulong)((atNextPrice+BigInteger.One).GetBitLength()-1L));
        }
    }

    internal SuefGrowthPurchaseQuote Quote(ulong pendingQuantity)
    {
        if(pendingQuantity>MaximumPurchasableQuantity)
            throw new ArgumentOutOfRangeException(nameof(pendingQuantity));
        var money=_price.QuoteBatchWithinBudget(_account,pendingQuantity,
            BigInteger.Max(BigInteger.Zero,AvailableCashScaled)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)
            ?? throw new InvalidOperationException("Purchase budget is inconsistent.");
        ulong exponent=checked(_account.PurchasedWorkers+pendingQuantity);
        // Materialize ordinary and affordable prices. For extreme history
        // display C0*2^exponent, not a truncated or saturated price.
        long practicalBits=Math.Max(256L,(AvailableCashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro).GetBitLength()+1L);
        BigInteger? exact=exponent<=(ulong)practicalBits && exponent<=int.MaxValue?
            new BigInteger(_price.InitialMoneyMicro)<<checked((int)exponent):null;
        return new(pendingQuantity,money,AvailableCashScaled-money*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,
            new(_price.InitialMoneyMicro,exponent,exact),pendingQuantity<MaximumPurchasableQuantity);
    }

    internal SuefGrowthPurchaseOrder Order(ulong pendingQuantity)
    {
        if(pendingQuantity==0UL) throw new ArgumentOutOfRangeException(nameof(pendingQuantity));
        _=Quote(pendingQuantity);
        return new(Owner,pendingQuantity);
    }
}
