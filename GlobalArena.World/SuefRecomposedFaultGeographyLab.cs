namespace GlobalArena.World;

/// <summary>Detached recomposition from one bank-aware physical field.
/// No reuse of a stale ocean mask or temperature after moving terrain.
/// Moisture donor and sea datum stay fixed; no new erosion or canonical
/// retention/materialization policy is implied.</summary>
public static class SuefRecomposedFaultGeographyLab
{
    public sealed record Tile(StrategicCellId Cell,long ElevationRaw,long MoistureRaw,long TemperatureRaw,
        FoundationFineSurfaceKind Surface,long LiquidRunoffRaw);
    public sealed record Reading(IReadOnlyList<Tile> Tiles,IReadOnlySet<StrategicCellId> Ocean,
        SuefSparseHydraulicJunctionLab.Graph Graph,SuefSparseHydraulicJunctionLab.Result Drainage,
        SuefTierBasinContractLab.Audit Basins,SuefTierWaterBalanceLab.Result Balance,
        IReadOnlyDictionary<int,IReadOnlyList<StrategicCellId>> WholeTiles)
    {
        public long SeaLevelRaw {get;init;}
    }

    public static Reading Read(SuefEdgeDrainageCandidate reference,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief,long lossCoefficientRaw,bool sampledOcean,long? geologicalSeaLevelRaw=null)
    {
        ArgumentNullException.ThrowIfNull(reference);ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(relief);
        if(lossCoefficientRaw<0)throw new ArgumentOutOfRangeException(nameof(lossCoefficientRaw));
        var world=reference.World;var topology=world.PhysicalTopology;
        var shared=reference.SharedRelief??throw new ArgumentException("Require shared prepared relief.");
        if(!world.CalibratedRelief||!world.UsesConnectedOcean||!reference.UsesGradientRunoff)
            throw new ArgumentException("Require calibrated connected-ocean gradient reference.");
        long sea=geologicalSeaLevelRaw??world.SeaLevelRaw;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var heights=topology.Cells.Select(c=>relief.Center(c.Id)).ToArray();
        var moisture=world.Tiles.Select(t=>t.MoistureRaw).ToArray();
        var temperature=ExperimentalIceTemperatureComposer.Generate(geometry,heights,moisture,true,sea);
        var contact=SuefFaultOceanContactLab.Read(topology,relief,sea);
        var ocean=sampledOcean?contact.Sampled.OceanTiles:contact.CenterOnly.OceanTiles;
        var tiles=topology.Cells.Select(c=>{
            int i=I(c.Id);bool wet=ocean.Contains(c.Id);
            var surface=!wet?FoundationFineSurfaceKind.Land:
                temperature[i]<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                FoundationFineSurfaceKind.FirmSeaIce:FoundationFineSurfaceKind.OpenWater;
            long runoff=wet?0L:FoundationThermalRunoff.LiquidRaw(moisture[i],temperature[i],reference.ThermalProfile);
            return new Tile(c.Id,heights[i],moisture[i],temperature[i],surface,runoff);
        }).ToArray();
        var raw=SuefSparseHydraulicJunctionLab.Build(topology,shared,relief,sea,
            tiles.Select(t=>t.LiquidRunoffRaw).ToArray(),ocean,true);
        var graph=SuefTierCoastalContactLab.Attach(topology,raw,ocean,sea);
        var solved=SuefSparseHydraulicJunctionLab.Solve(graph,sea);
        var below=SuefTierCoastalContactLab.BelowDatumLandCorners(topology,graph,relief,ocean,sea);
        var basins=SuefTierBasinContractLab.Read(graph,solved,sea,below);
        var whole=SuefTierBasinContractLab.WholeTileWitnesses(topology,shared,graph,basins,sea,ocean,relief);
        long Demand(StrategicCellId id)
        {
            long temp=tiles[I(id)].TemperatureRaw;
            var kind=temp<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
            return SuefLakeLossCandidate.TileDemand(kind,temp,lossCoefficientRaw);
        }
        var balance=SuefTierWaterBalanceLab.Replay(graph,solved,basins,
            SuefTierWaterBalanceLab.WholeTileBands(topology,relief,whole,Demand));
        return new(Array.AsReadOnly(tiles),ocean,graph,solved,basins,balance,whole){SeaLevelRaw=sea};
    }
}
