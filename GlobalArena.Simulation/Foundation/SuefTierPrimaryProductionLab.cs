using GlobalArena.Foundation.Agriculture;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached natural primary-output projection of the recomposed
/// field, not a runtime provider or a mineral/territorial economy binding.</summary>
internal static class SuefTierPrimaryProductionLab
{
    internal sealed record Tile(IReadOnlyList<ulong> Crops,ulong Wood,ulong Stone);

    internal static IReadOnlyList<Tile> Read(SuefRecomposedFaultGeographyLab.Reading geography,
        IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,SuefPrimaryProductionReferences references)
    {
        if(!references.SampledLocalRelief||soil.Count!=geography.Tiles.Count)
            throw new ArgumentException("Require matching sampled production inputs.");
        long span=geography.Tiles.Max(t=>t.ElevationRaw)-geography.SeaLevelRaw;
        var result=new Tile[soil.Count];
        for(int i=0;i<soil.Count;i++)
        {
            var t=geography.Tiles[i];var s=soil[i];
            if(t.Cell!=s.Cell)throw new ArgumentException("Mismatched production tile.");
            bool land=SuefTerrainClassifier.Surface(s.Terrain)==FoundationFineSurfaceKind.Land;
            int slope=checked((int)Math.Min(AgriculturalSuitability.Scale,s.LocalReliefRaw));
            var node=new AgriculturalNode(checked((int)t.TemperatureRaw),checked((int)s.EffectiveMoistureRaw),slope,land);
            var crops=CropCatalog.All.Select(c=>FoundationLandClimateResponse.LimitAgriculturalOutput(
                checked((ulong)((UInt128)references.CropYieldMicro*(uint)AgriculturalSuitability.Evaluate(c.Id,node)/AgriculturalSuitability.Scale)),
                t.TemperatureRaw)).ToArray();
            int altitude=span<=0?0:checked((int)(Math.Max(0L,t.ElevationRaw-geography.SeaLevelRaw)*FoundationLandClimateResponse.Scale/span));
            result[i]=new(Array.AsReadOnly(crops),
                land?FoundationLandClimateResponse.LimitForestryOutput(references.WoodYieldMicro,t.TemperatureRaw,s.EffectiveMoistureRaw):0,
                land?FoundationLandClimateResponse.LimitStoneOutput(references.StoneYieldMicro,altitude,slope,t.TemperatureRaw):0);
        }
        return Array.AsReadOnly(result);
    }
}
