using GlobalArena.Foundation.Agriculture;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached natural primary-output projection of the recomposed
/// field, not a runtime provider or a mineral/territorial economy binding.</summary>
internal static class SuefTierPrimaryProductionLab
{
    internal sealed record Tile(IReadOnlyList<ulong> Crops,ulong Wood,ulong Stone);

    // Final prepared geometry is authoritative for the recomposed economy.
    // Keep legacy climate and snow responses, but replace the abstract
    // crop slope penalty and stone relief bonus rather than stacking them.
    internal static IReadOnlyList<Tile> Read(SuefPreparedFaultWorld world,SuefPrimaryProductionReferences references)
    {
        if(!references.SampledLocalRelief)throw new ArgumentException("Require geometric production profile.");
        var result=new Tile[world.Soil.Count];
        for(int i=0;i<result.Length;i++)
        {
            var t=world.Geography.Tiles[i];var s=world.Soil[i];
            if(t.Cell!=s.Cell)throw new ArgumentException("Mismatched production tile.");
            bool land=world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land;
            result[i]=world.ConservedLakes is { } lakes?
                GeometricTileWithArea(references,t.TemperatureRaw,s.EffectiveMoistureRaw,land,lakes.ProductiveArea[i]):
                GeometricTile(references,t.TemperatureRaw,s.EffectiveMoistureRaw,land,world.SlopeLossMicro[i]);
        }
        return Array.AsReadOnly(result);
    }

    // Audit only: evaluate existing climate and yield rules at the
    // candidate moisture and terrestrial area, without publishing output.
    internal static IReadOnlyList<Tile> ReadCandidate(SuefPreparedFaultWorld world,
        SuefPrimaryProductionReferences references,SuefLakeFaceHypsometry.Comparison candidate,
        IReadOnlyList<SuefGeometricProductiveArea.AreaReading> areas)
    {
        if(!references.SampledLocalRelief||areas.Count!=world.Soil.Count)
            throw new ArgumentException("Require matching geometric production inputs.");
        var result=new Tile[areas.Count];
        for(int i=0;i<result.Length;i++)
        {
            var t=world.Geography.Tiles[i];var s=candidate.Consumers.Soil[i];
            if(t.Cell!=s.Cell)throw new InvalidOperationException("Mismatched candidate tile.");
            result[i]=GeometricTileWithArea(references,t.TemperatureRaw,s.EffectiveMoistureRaw,
                SuefTerrainClassifier.Surface(s.Terrain)==FoundationFineSurfaceKind.Land,areas[i]);
        }
        return Array.AsReadOnly(result);
    }

    internal static Tile GeometricTileWithArea(SuefPrimaryProductionReferences references,long temperature,
        long moisture,bool land,SuefGeometricProductiveArea.AreaReading area)
    {
        const int scale=SuefGeometricProductiveArea.Scale;
        if(!land)return GeometricTile(references,temperature,moisture,false,scale);
        if(area.WetMicro<0||area.DryMicro<0||area.CultivableMicro<0||area.DrySlopeLossMicro<0||
            (long)area.WetMicro+area.DryMicro!=scale||
            (long)area.CultivableMicro+area.DrySlopeLossMicro!=area.DryMicro)
            throw new ArgumentException("Invalid candidate productive area.");
        // Crop and wood availability is wet loss plus dry slope loss,
        // never two independently applied whole-tile penalties.
        var output=GeometricTile(references,temperature,moisture,true,scale-area.CultivableMicro);
        // Stone is not agricultural output. Use the old stone response
        // to mean slope loss on dry land only, scaled by available dry area.
        // In particular water must not masquerade as steep exposed rock.
        int drySlope=area.DryMicro==0?0:checked((int)((long)area.DrySlopeLossMicro*scale/area.DryMicro));
        ulong stone=area.DryMicro==0?0UL:checked((ulong)((UInt128)FoundationLandClimateResponse.LimitStoneOutput(
            references.StoneYieldMicro,drySlope,drySlope,temperature)*(uint)area.DryMicro/scale));
        return output with {Stone=stone};
    }

    internal static Tile GeometricTile(SuefPrimaryProductionReferences references,long temperature,long moisture,bool land,int slopeLoss)
    {
        const int scale=SuefGeometricProductiveArea.Scale;
        if(slopeLoss<0||slopeLoss>scale)throw new ArgumentOutOfRangeException(nameof(slopeLoss));
        var node=new AgriculturalNode(checked((int)temperature),checked((int)moisture),0,land);
        ulong Available(ulong output)=>checked((ulong)((UInt128)output*(uint)(scale-slopeLoss)/scale));
        // Preserve crop-specific suitability, snow and geometric availability.
        // A favorable temperature or drought-tolerant crop cannot create water.
        // The shared dry-side availability scales the complete natural quote,
        // preserving comparative advantages without changing any crop profile.
        uint waterAvailability=checked((uint)WorldGenerationV2AgriculturalProductivity.DryWaterAvailability(moisture));
        var crops=CropCatalog.All.Select(c=>{
            ulong prior=Available(FoundationLandClimateResponse.LimitAgriculturalOutput(
                checked((ulong)((UInt128)references.CropYieldMicro*(uint)AgriculturalSuitability.Evaluate(c.Id,node)/scale)),
                temperature));
            return checked((ulong)((UInt128)prior*waterAvailability/scale));
        }).ToArray();
        // Reuse the prior stone floor, relief budget and snow accessibility.
        // Both old relief inputs are replaced by one physical slope-loss fraction.
        return new(Array.AsReadOnly(crops),
            land?Available(FoundationLandClimateResponse.LimitForestryOutput(references.WoodYieldMicro,temperature,moisture)):0UL,
            land?FoundationLandClimateResponse.LimitStoneOutput(references.StoneYieldMicro,slopeLoss,slopeLoss,temperature):0UL);
    }

    // Historical compatibility audit only; not the recomposed provider.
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
