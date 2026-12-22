using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One physical width reference for still-water borders,
/// radial cuts and candidate river sections. No vessel class, absolute
/// Earth units, or assumed river channel dimensions.</summary>
internal static class SuefAquaticWidthCapacity
{
    internal const long Scale=SuefGeometricCrossing.Scale;

    // This is the already activated still-water law; rounding remains
    // upward to the smallest discrete cargo quantum.
    internal static ulong ForWidth(long widthMicro,ulong cargoPerGaWidth)
        =>FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(widthMicro,Scale,cargoPerGaWidth);

    // Explicit units: precise width is not a micro-width argument.
    // Retain the rational capacity until the legacy integral profile
    // boundary. Its existing ceiling is a numerical limitation that
    // the next wide-money/fractional-capacity increment must remove.
    internal static ulong ForQuanta(long width,long scale,ulong density)
        =>FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(width,scale,density);

    internal static FoundationFractionalCargo ExactForQuanta(long width,long scale,ulong density)
    {
        if(width<=0||scale<=0||density==0||density==ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width));
        return new((UInt128)(ulong)width*density,(ulong)scale);
    }

    internal static FoundationFractionalCargo ExactForSection(SuefGeometricWater.Section section,ulong density)
        =>ExactForQuanta(section.EffectiveWidthPico??throw new ArgumentException("Require precise section."),
            SuefGeometricWater.EffectiveScale,density);

    internal static ulong ForPreciseSection(SuefGeometricWater.Section section,ulong density)
    {
        long width=section.EffectiveWidthPico??throw new ArgumentException("Require precise section.");
        if(width<0)
            throw new ArgumentException("Invalid precise effective width.");
        _=ForWidth(Scale,density);
        return width==0?0UL:ForQuanta(width,SuefGeometricWater.EffectiveScale,density);
    }

    // One capacity law for a calibrated effective section, independent
    // of whether the section belongs to a river, lake or open sea.
    // Zero resolved effective width means zero reference cargo in this
    // detached preview, not a new live navigation permission.
    internal static ulong ForSection(SuefGeometricWater.Section section,ulong cargoPerGaWidth)
    {
        long width=section.EffectiveWidthMicro??throw new ArgumentException("Require depth-weighted section.");
        if(width<0||width>section.WidthMicro)throw new ArgumentException("Invalid effective width.");
        _=ForWidth(Scale,cargoPerGaWidth);
        return width==0?0UL:ForWidth(width,cargoPerGaWidth);
    }

    internal static SuefGeometricWater.Section CandidateEffectiveSection(
        SuefRiverHydraulicGeometry.Reading reach,Calibration reference,long depthReferenceMicro)
    {
        var section=CandidateSection(reach,reference);
        return SuefGeometricWater.MeasureEffective(section.WidthMicro,section.MaximumDepthSumRaw,
            section.MaximumDepthSumRaw,depthReferenceMicro);
    }

    // Invert the OLD continuous river law in the active still-water
    // width units, not in ship beams or surveyed channel dimensions.
    internal static long LegacyEquivalentWidth(long flowRaw,long referenceFlowRaw)
    {
        if(flowRaw<=0||referenceFlowRaw<=0)throw new ArgumentOutOfRangeException(nameof(flowRaw));
        return checked((long)(((BigInteger)flowRaw*Scale+referenceFlowRaw-1)/referenceFlowRaw));
    }

    internal readonly record struct Calibration(long ReferenceWidthMicro,long ReferenceDepthMicro);
    internal readonly record struct Comparison(StrategicEdgeId Edge,long TransverseSpanMicro,
        long WidthIndexMicro,long LegacyEquivalentWidthMicro,long ReferenceWidthAtSpanMicro);

    // This is a rectangular self-similar channel hypothesis only.
    // Both dimensions follow the already existing sqrt(flow) index;
    // area then grows linearly with flow before discrete rounding.
    // No default width, depth or aspect ratio is selected here.
    internal static SuefGeometricWater.Section CandidateSection(
        SuefRiverHydraulicGeometry.Reading reach,Calibration reference)
    {
        if(reference.ReferenceWidthMicro<=0||reference.ReferenceDepthMicro<=0||reach.WidthIndexMicro<=0)
            throw new ArgumentException("Require explicit positive river dimensions.");
        long ScaleDimension(long value)=>checked((long)((BigInteger)value*reach.WidthIndexMicro/Scale));
        long width=ScaleDimension(reference.ReferenceWidthMicro),depth=ScaleDimension(reference.ReferenceDepthMicro);
        if(width==0||depth==0)throw new ArgumentException("Candidate dimension below resolved physical quantum.");
        long area=checked((long)((BigInteger)width*depth/Scale));
        return new(width,checked(2L*depth),area);
    }

    // The transverse span is the existing two land center-to-bank
    // approaches. It is a diagnostic size envelope, not a survey
    // of bankfull width, and not a clamp or a route permission.
    internal static Comparison Compare(SuefRiverHydraulicGeometry.Reading reach,
        long transverseSpanMicro,long referenceFlowRaw)
    {
        if(transverseSpanMicro<=0||reach.WidthIndexMicro<=0)
            throw new ArgumentException("Require positive transverse span and width index.");
        return new(reach.Edge,transverseSpanMicro,reach.WidthIndexMicro,
            LegacyEquivalentWidth(reach.FlowRaw,referenceFlowRaw),
            checked((long)((BigInteger)transverseSpanMicro*Scale/reach.WidthIndexMicro)));
    }
}
