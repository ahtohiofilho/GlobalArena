namespace GlobalArena.World;

/// <summary>Detached comparison to the October 14 strategic preview.
/// The historical raw radial field is recovered, not a historical save recipe.
/// All fine-scale consumers sample a common continuous spherical field.</summary>
public static class SuefHistoricalTerrainAudit
{
    public enum Mode { Current, HistoricalRadial, HistoricalWithDetail, DiffuseDepressions, DenseMicroRelief, DenseMicroReliefTighterRivers }

    public static SuefEdgeDrainageCandidate Generate(StrategicTopology topology,ulong seed,Mode mode,int landTargetPercent=35)
    {
        ArgumentNullException.ThrowIfNull(topology);
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        // A mask-only comparison: identical physical field and runoff.
        if(mode==Mode.DenseMicroReliefTighterRivers)mode=Mode.DenseMicroRelief;
        var control=SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,landTargetPercent,smoothRange:true,broadMacro:true);
        if(mode==Mode.Current)
            return SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(control,
                FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true);
        var geometry=StrategicSphericalGeometryGenerator.Generate(topology);
        bool diffuse=mode is Mode.DiffuseDepressions or Mode.DenseMicroRelief;
        var radial=TacticalRadialElevationGenerator.CreateRadialSampler(seed,diffuseDepressions:diffuse);
        var detail=TacticalIndependentScaleGenerator.CreateRawSampler(1.5,2,3,seed,true,includeMacro:false,diffuseDepressions:diffuse,
            microCountMultiplier:mode==Mode.DenseMicroRelief?2:1);
        long Sample(SphericalPoint3 p)
        {
            // Use the actual historical 36 broad foci as the parent field.
            // The hybrid adds only the existing medium/micro components,
            // removing their background offset, before one smooth mapping.
            double raw=radial(p);
            if(mode is Mode.HistoricalWithDetail or Mode.DiffuseDepressions or Mode.DenseMicroRelief)raw+=detail(p)+0.08;
            return (long)Math.Round(raw/Math.Sqrt(1+raw*raw)*1_000_000.0,MidpointRounding.AwayFromZero);
        }
        var field=SuefPhysicalReliefProjection.Sample(topology,geometry,Sample);
        var heights=field.Tiles.Select(t=>t.CenterRaw).ToArray();
        var sorted=heights.OrderBy(h=>h).ToArray();
        long sea=sorted[Math.Clamp((int)Math.Floor(sorted.Length*(100.0-landTargetPercent)/100.0),0,sorted.Length-1)];
        var world=SuefFineTerrainCandidate.RecomposeForAudit(control,geometry,heights,sea);
        return SuefEdgeDrainageCandidate.GenerateWithSharedReliefForAudit(world,field,
            FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true,preferDownhill:false);
    }

    // Exact legacy strategic presentation, with the original zero sea
    // threshold and hard clipping, kept separate from matched fine audit.
    public static IReadOnlyList<long> HistoricalStrategicHeights(StrategicTopology topology,ulong seed)
        =>TacticalRadialElevationGenerator.Generate(StrategicSphericalGeometryGenerator.Generate(topology),seed);
}
