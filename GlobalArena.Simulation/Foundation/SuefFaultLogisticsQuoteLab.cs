using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached typed adapter: physical variation is bounded by
/// geometry, effective resistance is not an altitude. Preserve existing
/// climate, river, capital and effort laws, without feeding a quadratic
/// resistance into a second quadratic construction function.</summary>
internal static class SuefFaultLogisticsQuoteLab
{
    internal readonly record struct GroundQuote(ulong Rate,ulong NonChannelRate,ulong CapitalReference);

    private static ulong ReliefCharge(FoundationNaturalLogisticsCostPreview policy,
        SuefFaultQuadraticResistance.Reading crossing)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(!policy.SampledCrossingRelief||crossing.Sample is <1 or >3||
            crossing.LinearRaw is <0 or >4_000_000||crossing.WallRaw<0||
            crossing.WallRaw>crossing.LinearRaw||crossing.QuadraticExtraRaw<0||
            (crossing.WallRaw==0&&crossing.QuadraticExtraRaw!=0))
            throw new ArgumentException("Require sampled physical variation and nonnegative wall resistance.");
        // Same coefficient and one relief rounding as the existing law.
        // The 4M geometric domain does not bound this effective index.
        return checked((ulong)((BigInteger)policy.ReliefMicro*crossing.ResistanceRaw/1_000_000L));
    }

    internal static GroundQuote Ground(FoundationNaturalLogisticsCostPreview operating,
        FoundationMonetaryConstructionPolicy construction,SuefFaultQuadraticResistance.Reading crossing,
        long temperatureA,long moistureA,long temperatureB,long moistureB,long flow)
    {
        ArgumentNullException.ThrowIfNull(construction);
        if(!construction.SampledLandRelief)throw new ArgumentException("Require sampled construction.");
        ulong relief=ReliefCharge(operating,crossing);
        ulong nonChannel=checked(operating.Ground(temperatureA,moistureA,temperatureB,moistureB,0,0)+relief);
        ulong rate=checked(nonChannel+operating.Transverse(flow));
        // Existing capital law already squares the measured vertical
        // variation. Use the SAME chosen crossing, but its physical
        // variation, not the operating resistance index.
        ulong capital=construction.LandCapitalReferenceMoneyMicro(crossing.LinearRaw,flow);
        return new(rate,nonChannel,capital);
    }

    internal static ulong Coast(FoundationNaturalLogisticsCostPreview operating,
        SuefFaultQuadraticResistance.Reading crossing,long temperature,long moisture)
        =>checked(operating.Access(temperature,moisture,0)+ReliefCharge(operating,crossing));
}
