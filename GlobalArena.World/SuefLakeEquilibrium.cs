namespace GlobalArena.World;

// Area in millionths of a reference tile; level and volume use the
// existing doubled-height index (not SI area, volume or discharge).
public readonly record struct SuefLakeAreaBand(long FloorSumRaw,long FullLevelSumRaw,long MaxAreaMicro,long FullLossRaw)
{
    public long AreaAt(long level)
    {
        if(level<=FloorSumRaw)return 0;
        if(level>=FullLevelSumRaw)return MaxAreaMicro;
        return checked((long)((Int128)MaxAreaMicro*(level-FloorSumRaw)/(FullLevelSumRaw-FloorSumRaw)));
    }
    public long LossAt(long level)=>checked((long)((Int128)FullLossRaw*AreaAt(level)/1_000_000L));
    public long StorageAt(long level)
    {
        if(level<=FloorSumRaw)return 0;
        long depth=level-FloorSumRaw,span=FullLevelSumRaw-FloorSumRaw;
        // Integral of the linear area ramp, followed by constant area.
        long d=Math.Min(depth,span);
        return checked((long)(((Int128)MaxAreaMicro*d*d/(2*(Int128)span)+
            (Int128)MaxAreaMicro*Math.Max(0L,depth-span))/1_000_000L));
    }
}

public readonly record struct SuefLakeBalance(long LevelSumRaw,long SupplyRaw,long LossRaw,long OutletRaw,
    long AreaMicro,long StorageSumRaw,long PotentialLossRaw);

public readonly record struct SuefLakeEquilibriumReading(StrategicVertexId Basin,StrategicEdgeId OutletEdge,
    long SpillLevelSumRaw,SuefLakeBalance Balance);

/// <summary>Generation-only steady water balance on the existing spill
/// components. Piecewise-linear sampled-tile hypsometry, not an exact
/// spherical inundation mesh or a nested depression hierarchy.</summary>
public sealed class SuefLakeEquilibrium
{
    public IReadOnlyList<SuefLakeEquilibriumReading> Basins {get;}
    public SuefRetentionTopologyAudit Geometry {get;}
    public SuefLakeLossCandidate Loss {get;}

    private SuefLakeEquilibrium(SuefLakeEquilibriumReading[] basins,SuefRetentionTopologyAudit geometry,SuefLakeLossCandidate loss)
    {Basins=Array.AsReadOnly(basins);Geometry=geometry;Loss=loss;}

    public static SuefLakeBalance Solve(long supply,long spill,IReadOnlyList<SuefLakeAreaBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        if(supply<0||bands.Any(b=>b.FloorSumRaw>=b.FullLevelSumRaw||b.MaxAreaMicro is <0 or >1_000_000L||b.FullLossRaw<0))
            throw new ArgumentOutOfRangeException(nameof(bands));
        long floor=bands.Count==0?spill:Math.Min(spill,bands.Min(b=>b.FloorSumRaw));
        long Demand(long level)=>bands.Sum(b=>b.LossAt(level));
        long level=spill;
        if(supply==0)level=floor;
        else if(Demand(spill)>=supply)
        {
            // Lowest integer level whose potential losses consume supply.
            // Actual loss is capped, so integer steps cannot create water.
            long lo=floor,hi=spill;
            while(lo<hi)
            {
                long mid=lo+(hi-lo)/2;
                if(Demand(mid)>=supply)hi=mid;else lo=mid+1;
            }
            level=lo;
        }
        long potential=Demand(level),loss=Math.Min(supply,potential);
        return new(level,supply,loss,supply-loss,bands.Sum(b=>b.AreaAt(level)),
            bands.Sum(b=>b.StorageAt(level)),potential);
    }

    internal static SuefLakeEquilibrium Generate(SuefEdgeDrainageCandidate drainage,SuefRetentionProjectionProfile profile,long coefficient)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        if(coefficient<0)throw new ArgumentOutOfRangeException(nameof(coefficient));
        var field=drainage.SharedRelief??throw new ArgumentException("Lake equilibrium requires shared relief.");
        var world=drainage.World;
        var spills=drainage.Basins.ToDictionary(b=>b.Id,b=>b.SpillLevelSumRaw);
        // Obtain all geometrically eligible spill footprints before applying
        // any supply gate. Include partial wetland candidates in the area
        // proxy, but never combine different basins' assigned tiles.
        var maximum=SuefRetentionTopologyAudit.Generate(drainage,profile,equilibriumLevels:spills);
        var rows=maximum.Geometry.Where(g=>g.ConnectedCorners*2>=
            world.PhysicalTopology.Cells[checked((int)g.Previous.Tile.FineStrategicCellId.Value-1)].IncidentVertexIds.Count)
            .GroupBy(g=>g.Previous.Basin).ToDictionary(g=>g.Key,g=>g.OrderBy(r=>r.Previous.Tile.FineStrategicCellId.Value).ToArray());
        var outlets=drainage.Basins.ToDictionary(b=>b.OutletFrom);
        var readings=new List<SuefLakeEquilibriumReading>();
        var tileLoss=new List<SuefLakeTileLossReading>();
        var requests=new Dictionary<StrategicVertexId,long>();
        var levels=new Dictionary<StrategicVertexId,long>();
        var flow=SuefConservativeFlowCandidate.Replay(drainage,(vertex,available)=>
        {
            if(!outlets.TryGetValue(vertex,out var basin)||!rows.TryGetValue(basin.Id,out var cells))return 0L;
            var bands=new SuefLakeAreaBand[cells.Length];
            var temperatures=new long[cells.Length];
            var waterTypes=new SuefTerrainKind[cells.Length];
            for(int i=0;i<cells.Length;i++)
            {
                var g=cells[i];
                int index=checked((int)g.Previous.Tile.FineStrategicCellId.Value-1);
                var tile=world.Tiles[index];var samples=field.Tiles[index];
                long floor=checked(2L*samples.MinimumSampleRaw);
                long full=Math.Max(checked(floor+1),checked(2L*samples.MaximumSampleRaw));
                long area=1_000_000L*g.ConnectedCorners/world.PhysicalTopology.Cells[index].IncidentVertexIds.Count;
                var water=tile.TemperatureRaw<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                    SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
                temperatures[i]=tile.TemperatureRaw;waterTypes[i]=water;
                bands[i]=new(floor,full,area,SuefLakeLossCandidate.TileDemand(water,tile.TemperatureRaw,coefficient));
            }
            var balance=Solve(available,basin.SpillLevelSumRaw,bands);
            levels.Add(basin.Id,balance.LevelSumRaw);
            readings.Add(new(basin.Id,basin.OutletEdge,basin.SpillLevelSumRaw,balance));
            long remaining=balance.LossRaw;
            for(int i=0;i<cells.Length;i++)
            {
                long applied=Math.Min(remaining,bands[i].LossAt(balance.LevelSumRaw));
                remaining-=applied;
                if(applied>0)tileLoss.Add(new(cells[i].Previous.Tile,waterTypes[i],temperatures[i],applied));
            }
            if(remaining!=0)throw new InvalidOperationException("Lake loss allocation mismatch.");
            if(balance.LossRaw>0)requests.Add(vertex,balance.LossRaw);
            return balance.LossRaw;
        });
        var geometry=SuefRetentionTopologyAudit.Generate(drainage,profile,equilibriumLevels:levels);
        var loss=new SuefLakeLossCandidate(coefficient,tileLoss.OrderBy(t=>t.Tile.FineStrategicCellId.Value).ToArray(),requests,flow);
        return new(readings.OrderBy(r=>r.Basin.Value).ToArray(),geometry,loss);
    }
}
