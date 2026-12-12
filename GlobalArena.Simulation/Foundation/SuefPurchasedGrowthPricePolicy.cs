using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit SUEF purchased-growth curve. The initial free
/// workforce is not a purchase. Historical paid acquisitions alone set
/// the exponent. Budget-bounded exact quotes avoid constructing enormous
/// integers for requests that cannot possibly be afforded.</summary>
internal sealed class SuefPurchasedGrowthPricePolicy
{
    internal ulong InitialMoneyMicro { get; }

    internal SuefPurchasedGrowthPricePolicy(ulong initialMoneyMicro)
    {
        if(initialMoneyMicro==0UL) throw new ArgumentOutOfRangeException(nameof(initialMoneyMicro));
        InitialMoneyMicro=initialMoneyMicro;
    }

    // C0 * 2^p * (2^q - 1), where p is the lifetime paid acquisition
    // count and q is the requested quantity. Null means unaffordable,
    // never a capped price or an arithmetic wrap. Money is in micro-units,
    // not the larger treasury accounting scale.
    internal BigInteger? QuoteBatchWithinBudget(FoundationPurchasedDemographyAccount account,
        ulong quantity,BigInteger availableMoneyMicro)
    {
        ArgumentNullException.ThrowIfNull(account);
        if(!account.Civilization.IsValid || availableMoneyMicro.Sign<0)
            throw new ArgumentException("Invalid demographic account or budget.");
        if(quantity==0UL) return BigInteger.Zero;
        var budget=availableMoneyMicro/InitialMoneyMicro;
        if(budget.IsZero) return null;
        // Since 2^(q-1) <= 2^q-1, a necessary condition for
        // affordability is p+q-1 < bitLength(budget).
        ulong bits=checked((ulong)budget.GetBitLength());
        ulong purchased=account.PurchasedWorkers;
        if(purchased>=bits || quantity>bits-purchased) return null;
        _=checked(purchased+quantity);
        var normalized=((BigInteger.One<<checked((int)quantity))-BigInteger.One)
            <<checked((int)purchased);
        return normalized<=budget?normalized*InitialMoneyMicro:null;
    }
}
