namespace GlobalArena.World;

// Read the actual prepared fault world on demand. Elevations use the
// same sea-relative datum as the renderer; levels retain the solver's
// exact twice-height units. No new routing or water placement.
public static class SuefFaultTileInspection
{
    public sealed record Surface(StrategicCellId Cell,SuefTerrainKind Terrain,long CenterRaw,
        bool Ocean,long? WaterLevelSumRaw,int? Basin);
    public sealed record Bank(StrategicEdgeId Edge,Surface Neighbor,IReadOnlyList<long> OwnRaw,
        IReadOnlyList<long> AcrossRaw);
    public sealed record Reading(Surface Tile,IReadOnlyList<Bank> Banks,
        long? SpillLevelSumRaw,SuefLakeBalance? Balance);

    public static Reading Read(SuefPreparedFaultWorld world,StrategicCellId cell)
    {
        ArgumentNullException.ThrowIfNull(world);
        if(!cell.IsValid||cell.Value>(ulong)world.Topology.Cells.Count)
            throw new ArgumentOutOfRangeException(nameof(cell));
        long sea=world.Geography.SeaLevelRaw;
        var retained=world.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain))
            .ToDictionary(r=>r.Cell);
        var balances=world.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        Surface At(StrategicCellId id)
        {
            bool ocean=world.Geography.Ocean.Contains(id);
            int? basin=retained.TryGetValue(id,out var footprint)?footprint.Basin:null;
            long? level=ocean?0L:basin.HasValue?checked(balances[basin.Value].LevelSumRaw-2L*sea):null;
            return new(id,world.Soil[checked((int)id.Value-1)].Terrain,
                checked(world.Relief.Center(id)-sea),ocean,level,basin);
        }
        IReadOnlyList<long> Samples(StrategicEdgeId edge,StrategicCellId id)
        {
            var p=world.Relief.Bank(edge,id);
            return Array.AsReadOnly(Enumerable.Range(0,5).Select(i=>checked(p.At(i)-sea)).ToArray());
        }
        var tile=At(cell);
        var banks=world.Topology.Cells[checked((int)cell.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value)
            .Select(id=>{
                var edge=world.Topology.Edges[checked((int)id.Value-1)];
                var other=edge.IncidentCellIds.Single(c=>c!=cell);
                return new Bank(id,At(other),Samples(id,cell),Samples(id,other));
            }).ToArray();
        long? spill=tile.Basin is int b?checked(world.Geography.Basins.Basins.Single(x=>x.Id==b).LevelSumRaw-2L*sea):null;
        return new(tile,Array.AsReadOnly(banks),spill,tile.Basin is int k?balances[k]:null);
    }

    public static string Format(Reading reading)
    {
        string Level(long? sum)=>sum.HasValue?FormattableString.Invariant($"{sum.Value/2.0:F1}"):"none";
        string Describe(Surface s)=>$"tile {s.Cell.Value} {s.Terrain}; center={s.CenterRaw}; water={Level(s.WaterLevelSumRaw)}; "+
            (s.Ocean?"ocean-connected":s.Basin.HasValue?$"retained basin {s.Basin}":"no mapped water");
        var rows=new List<string>{"Water / relief | heights relative to sea datum (raw index, not metres)",Describe(reading.Tile)};
        if(reading.Balance is { } b)
            rows.Add($"Basin spill={Level(reading.SpillLevelSumRaw)}; inflow={b.SupplyRaw}; loss={b.LossRaw}; outlet={b.OutletRaw}");
        rows.Add("Each edge: own and opposite five bank elevations, in common sample order.");
        foreach(var bank in reading.Banks)
        {
            rows.Add($"E{bank.Edge.Value} -> {Describe(bank.Neighbor)}");
            rows.Add($"  own [{string.Join(", ",bank.OwnRaw)}] | across [{string.Join(", ",bank.AcrossRaw)}]");
        }
        return string.Join("\n",rows);
    }
}
