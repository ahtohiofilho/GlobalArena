using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached two-market, one-owner, integer cargo conversion approximation.
// Frozen direct ground rate; no other routes, foreign trade, tax leakage,
// allocation feedback, construction or new canonical events.
internal sealed record SuefTwoNodeCommodityInput(CommodityId Item,ulong OriginDemandMicro,
    ulong DestinationDemandMicro,ulong OriginSupplyMicro,ulong DestinationSupplyMicro);
internal sealed record SuefTwoNodeCommodityEstimate(SuefTwoNodeCommodityInput Input,
    ulong OriginReceivedMicro,ulong DestinationReceivedMicro,ulong OriginToDestinationMicro,
    ulong DestinationToOriginMicro,ulong? OriginPriceMicro,ulong? DestinationPriceMicro,
    FoundationRealizedMaintenanceReading OriginMaintenance,FoundationRealizedMaintenanceReading DestinationMaintenance,
    BigInteger GrossScaled,BigInteger FreightScaled,int SearchComparisons)
{
    internal int SequentialLots { get; init; }
    internal BigInteger OperatingResultScaled=>GrossScaled-FreightScaled-
        OriginMaintenance.BurdenScaled-DestinationMaintenance.BurdenScaled;
}

internal static class SuefTwoNodeCommodityEstimator
{
    // Native integrated utility has 64 binary fractional bits and one
    // commodity/cargo micro factor. Double it to preserve half-micro freight.
    private const ulong Micro=1_000_000UL;
    private static readonly BigInteger SqrtScale=BigInteger.One<<64;
    internal const int MaxComparisonsPerCommodity=64;

    internal static SuefTwoNodeCommodityEstimate? Evaluate(SuefTwoNodeCommodityInput row,
        ulong directRateHalfMicro,uint taxBasisPoints,ulong cargoMultiple=1UL)
    {
        if(!row.Item.IsValid || taxBasisPoints>10_000U||cargoMultiple==0UL)
            throw new ArgumentException("Require canonical item and explicit tax.");
        ulong total=checked(row.OriginSupplyMicro+row.DestinationSupplyMicro);
        if(total>0UL && row.OriginDemandMicro==0UL && row.DestinationDemandMicro==0UL) return null;
        // With nonnegative symmetric freight, opposite-direction shipments
        // can be canceled without changing market receipts. Thus the net
        // transfer completely describes the conditional optimum.
        ulong lo=row.DestinationDemandMicro==0UL?total:0UL;
        ulong hi=row.OriginDemandMicro==0UL?0UL:total;
        BigInteger Benefit(ulong d,ulong q)=>q==0UL?BigInteger.Zero:
            FoundationPhysicalMarginalIntegratedUtility.MarketBenefitScaled(Micro,d,q);
        BigInteger Potential(ulong a)
        {
            var transfer=BigInteger.Abs((BigInteger)a-row.OriginSupplyMicro);
            return 2*(Benefit(row.OriginDemandMicro,a)+Benefit(row.DestinationDemandMicro,total-a))-
                transfer*directRateHalfMicro*cargoMultiple*Micro*SqrtScale;
        }
        // Concave integrated utility less convex absolute freight. Binary
        // search of the discrete marginal; no iterative global market solve.
        // At ties use the lower origin receipt for deterministic output.
        int comparisons=0;
        while(lo<hi)
        {
            ulong mid=lo+(hi-lo)/2UL;
            if(Potential(mid+1UL)>Potential(mid)) lo=mid+1UL;
            else hi=mid;
            comparisons++;
        }
        ulong aReceived=lo,bReceived=total-lo;
        ulong ab=row.OriginSupplyMicro>aReceived?row.OriginSupplyMicro-aReceived:0UL;
        ulong ba=aReceived>row.OriginSupplyMicro?aReceived-row.OriginSupplyMicro:0UL;
        ulong? Price(ulong demand,ulong received)=>received==0UL?null:
            checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                (BigInteger)demand*Micro*Micro/received));
        var aPrice=Price(row.OriginDemandMicro,aReceived);
        var bPrice=Price(row.DestinationDemandMicro,bReceived);
        var aMaintenance=FoundationRealizedMaintenance.Evaluate(row.OriginDemandMicro,aReceived,aPrice);
        var bMaintenance=FoundationRealizedMaintenance.Evaluate(row.DestinationDemandMicro,bReceived,bPrice);
        BigInteger freight=((BigInteger)ab+ba)*directRateHalfMicro*cargoMultiple*5_000U;
        BigInteger gross=((BigInteger)aReceived*(aPrice??0UL)+(BigInteger)bReceived*(bPrice??0UL))*10_000U;
        // A native sale may not carry negative seller net even though own
        // revenue taxes return to the civilization. Do not invent a quote
        // for a conditional optimum that violates this admission rule.
        BigInteger crossedGrossBeforeTax=(BigInteger)ab*(bPrice??0UL)+(BigInteger)ba*(aPrice??0UL);
        if(freight>crossedGrossBeforeTax*(10_000U-taxBasisPoints)) return null;
        if(comparisons>MaxComparisonsPerCommodity)
            throw new InvalidOperationException("Two-node search exceeded its deterministic bound.");
        return new(row,aReceived,bReceived,ab,ba,aPrice,bPrice,aMaintenance,bMaintenance,gross,freight,comparisons);
    }
}
