namespace GlobalArena.World;

/// <summary>
/// LAB-02C: one discrete tactical terrain per physical tile, generated only
/// from the fine graph and seed. Raw fields remain available for future
/// hydrology and economic consumers; no production activation.
/// </summary>
public sealed class SuefFineTerrainCandidate
{
    public sealed record Tile(PhysicalTacticalTileId Id, long ElevationRaw,
        long MoistureRaw, long TemperatureRaw, long ReliefRaw,
        SuefTerrainKind TerrainCandidate, FoundationFineSurfaceKind SurfaceCandidate);

    public StrategicTopology PhysicalTopology { get; }
    public ulong Seed { get; }
    public long SeaLevelRaw { get; }
    public IReadOnlyList<Tile> Tiles { get; }
    public FoundationVolcanicProjection? Volcanism { get; }
    public bool CalibratedRelief { get; }
    public bool UsesConnectedOcean { get; }

    private SuefFineTerrainCandidate(StrategicTopology physicalTopology,
        ulong seed, long seaLevelRaw, Tile[] tiles,FoundationVolcanicProjection? volcanism,bool calibratedRelief=false,bool usesConnectedOcean=false)
    {
        UsesConnectedOcean=usesConnectedOcean;
        PhysicalTopology = physicalTopology;
        Seed = seed;
        SeaLevelRaw = seaLevelRaw;
        Tiles = Array.AsReadOnly(tiles);
        Volcanism = volcanism;
        CalibratedRelief = calibratedRelief;
    }

    public static SuefFineTerrainCandidate Generate(StrategicTopology physical,
        ulong seed, int landTargetPercent = 35,bool volcanicGeography=false)
    {
        ArgumentNullException.ThrowIfNull(physical);
        var geometry = StrategicSphericalGeometryGenerator.Generate(physical);
        var reference = WorldGenerationV2PhysicalComposition.Generate(
            geometry, seed, landTargetPercent,volcanicGeography);
        return FromComposition(physical, seed, reference);
    }

    // Experimental comparison only; callers must not activate this terrain
    // under an existing saved-world recipe or use it as authoritative state.
    public static SuefFineTerrainCandidate GenerateForAudit(StrategicTopology physical, ulong seed,
        double macroWeight, double mediumWeight, double microWeight, int landTargetPercent = 35, bool volcanicGeography=false, bool smoothRange=false, bool broadMacro=false)
    {
        ArgumentNullException.ThrowIfNull(physical);
        var geometry = StrategicSphericalGeometryGenerator.Generate(physical);
        var reference = WorldGenerationV2PhysicalComposition.GenerateForAudit(geometry, seed,
            landTargetPercent, volcanicGeography, macroWeight, mediumWeight, microWeight, smoothRange, broadMacro);
        return FromComposition(physical, seed, reference);
    }

    private static SuefFineTerrainCandidate FromComposition(StrategicTopology physical, ulong seed,
        WorldGenerationV2PhysicalComposition reference)
    {
        return FromFields(physical,seed,reference.SeaLevel,reference.Elevation,reference.Moisture,reference.Temperature,reference.Volcanism);
    }

    internal static SuefFineTerrainCandidate RecomposeForAudit(SuefFineTerrainCandidate original,StrategicSphericalGeometry geometry,IReadOnlyList<long> elevation,long? seaLevelRaw=null,bool extendedElevation=false,FoundationVolcanicProjection? volcanism=null,bool calibratedRelief=false)
    {
        if(original.Volcanism is not null)throw new ArgumentException("Volcanic erosion is outside this audit.");
        var moisture=original.Tiles.Select(t=>t.MoistureRaw).ToArray();
        return RecomposeForAudit(original.PhysicalTopology,original.Seed,geometry,elevation,moisture,
            seaLevelRaw??original.SeaLevelRaw,extendedElevation,volcanism,calibratedRelief);
    }

    // The recomposition reads only seed moisture from the old control.
    // Avoid computing and discarding its elevation, biomes and thermal field.
    internal static SuefFineTerrainCandidate RecomposeForAudit(StrategicTopology physical,ulong seed,
        StrategicSphericalGeometry geometry,IReadOnlyList<long> elevation,IReadOnlyList<long> moisture,
        long seaLevelRaw,bool extendedElevation=false,FoundationVolcanicProjection? volcanism=null,bool calibratedRelief=false)
    {
        var temperature=ExperimentalIceTemperatureComposer.Generate(geometry,elevation,moisture,extendedElevation,
            calibratedRelief?seaLevelRaw:null);
        return FromFields(physical,seed,seaLevelRaw,elevation,moisture,temperature,volcanism,calibratedRelief);
    }

    internal SuefFineTerrainCandidate WithConnectedOcean()
    {
        var ocean=SuefOceanConnectivity.Read(PhysicalTopology,Tiles.Select(t=>t.ElevationRaw).ToArray(),SeaLevelRaw);
        if(ocean.OceanTiles.Count==0)throw new InvalidOperationException("Connected ocean experiment requires water.");
        var thresholds=ExperimentalPlanetMoistureQuartiles.Calculate(Tiles.Select(t=>t.MoistureRaw).ToArray());
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var tiles=Tiles.Select(t=>{
            var id=t.Id.FineStrategicCellId;
            if(ocean.OceanTiles.Contains(id))return t;
            long low=t.ElevationRaw,high=low;
            foreach(var next in PhysicalTopology.Cells[I(id)].AdjacentCellIds)
            {
                if(ocean.OceanTiles.Contains(next))continue;
                long h=Tiles[I(next)].ElevationRaw;
                low=Math.Min(low,h);high=Math.Max(high,h);
            }
            long relief=high-low;
            var terrain=SuefTerrainClassifier.Classify(Math.Max(1L,t.ElevationRaw-SeaLevelRaw),relief,t.TemperatureRaw,
                ExperimentalPlanetMoistureQuartiles.Classify(t.MoistureRaw,thresholds));
            return t with {ReliefRaw=relief,TerrainCandidate=terrain,SurfaceCandidate=FoundationFineSurfaceKind.Land};
        }).ToArray();
        return new(PhysicalTopology,Seed,SeaLevelRaw,tiles,Volcanism,CalibratedRelief,true);
    }

    private static SuefFineTerrainCandidate FromFields(StrategicTopology physical,ulong seed,long seaLevel,
        IReadOnlyList<long> elevation,IReadOnlyList<long> moistureRaw,IReadOnlyList<long> temperature,FoundationVolcanicProjection? volcanism,bool calibratedRelief=false)
    {
        var moistureThresholds = ExperimentalPlanetMoistureQuartiles.Calculate(moistureRaw);
        var tiles = new Tile[physical.Cells.Count];
        for (int i = 0; i < tiles.Length; i++)
        {
            long height = elevation[i];
            long thermal = temperature[i];
            long relief = 0;
            // Range of heights in the local land neighborhood (one graph
            // step). Ignore underwater depths so a coastline alone does not
            // create mountains. No regional or angular-scale normalization.
            if (height > seaLevel)
            {
                long low = height, high = height;
                foreach (var id in physical.Cells[i].AdjacentCellIds)
                {
                    long other = elevation[checked((int)id.Value - 1)];
                    if (other <= seaLevel) continue;
                    low = Math.Min(low, other);
                    high = Math.Max(high, other);
                }
                relief = high - low;
            }
            var moisture = ExperimentalPlanetMoistureQuartiles.Classify(
                moistureRaw[i], moistureThresholds);
            var terrain = SuefTerrainClassifier.Classify(height - seaLevel,
                relief, thermal, moisture);
            tiles[i] = new Tile(
                new PhysicalTacticalTileId(physical.Parameters, physical.Cells[i].Id),
                height, moistureRaw[i], thermal, relief, terrain,
                SuefTerrainClassifier.Surface(terrain));
        }
        return new SuefFineTerrainCandidate(physical, seed, seaLevel, tiles,volcanism,calibratedRelief);
    }
}
