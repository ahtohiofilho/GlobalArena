using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Read-only physical evidence. The common area unit is the native
// quantized horizontal fan weight times the 1e6 fraction denominator.
// No monetary capital, labor coefficient, new terrain or market state.
internal static class SuefSharedSurfaceGeography
{
    internal sealed record Surface(StrategicCellId Cell,BigInteger Whole,
        BigInteger Dry,BigInteger Wet,BigInteger Excluded,
        BigInteger CultivableEquivalent,BigInteger DrySlopeLossEquivalent);

    internal static Surface Read(SuefPreparedFaultWorld world,StrategicCellId id)
    {
        ArgumentNullException.ThrowIfNull(world);
        var lakes=world.ConservedLakes??throw new ArgumentException("Require accepted conserved-lake area evidence.",nameof(world));
        BigInteger weight=SuefGeometricProductiveArea.HorizontalFanWeightForAudit(world,id);
        BigInteger whole=weight*SuefGeometricProductiveArea.Scale;
        // Nominal water/ice is outside the terrestrial domain. The native
        // area row is empty there, not a measurement of wet surface.
        if(world.SurfaceAt(id)!=FoundationFineSurfaceKind.Land)
            return new(id,whole,0,0,whole,0,0);
        var area=lakes.ProductiveArea[checked((int)id.Value-1)];
        if(area.WetMicro<0||area.DryMicro<0||area.CultivableMicro<0||area.DrySlopeLossMicro<0||
            (long)area.WetMicro+area.DryMicro!=SuefGeometricProductiveArea.Scale||
            (long)area.CultivableMicro+area.DrySlopeLossMicro!=area.DryMicro)
            throw new InvalidOperationException("Unclosed native land area evidence.");
        return new(id,whole,weight*area.DryMicro,weight*area.WetMicro,0,
            weight*area.CultivableMicro,weight*area.DrySlopeLossMicro);
    }
}
