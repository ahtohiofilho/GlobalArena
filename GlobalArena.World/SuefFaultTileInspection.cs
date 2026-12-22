namespace GlobalArena.World;

// Read the actual prepared fault world on demand. Elevations use the
// same sea-relative datum as the renderer; levels retain the solver's
// exact twice-height units. No new routing or water placement.
public static class SuefFaultTileInspection
{
    public sealed record Surface(StrategicCellId Cell,SuefTerrainKind Terrain,long CenterRaw,
        bool Ocean,long? WaterLevelSumRaw,int? Basin);
    public sealed record DirectedReach(int Link,StrategicEdgeId? Edge,int From,int To,
        StrategicVertexId FromVertex,StrategicVertexId ToVertex,long FlowRaw,
        long FromEscapeSumRaw,long ToEscapeSumRaw,bool SeaContact,SuefRetentionEdgeRole? VisibleRole);
    public sealed record BasinRoute(IReadOnlyList<DirectedReach> Reaches,bool CoastalTerminal);
    public sealed record Bank(StrategicEdgeId Edge,Surface Neighbor,IReadOnlyList<long> OwnRaw,
        IReadOnlyList<long> AcrossRaw,IReadOnlyList<DirectedReach> Rivers);
    public sealed record Reading(Surface Tile,IReadOnlyList<Bank> Banks,
        long? SpillLevelSumRaw,SuefLakeBalance? Balance,BasinRoute? OutletRoute);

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
        var graph=world.Geography.Graph;
        var materialized=world.Rivers.Rivers.ToDictionary(r=>r.Flow.Link,r=>r.Role);
        DirectedReach ReadReach(SuefTierWaterBalanceLab.Flow flow)
        {
            var link=graph.Links[flow.Link];
            return new(flow.Link,link.Edge,flow.From,flow.To,graph.Nodes[flow.From].Vertex,
                graph.Nodes[flow.To].Vertex,flow.Raw,
                checked(world.Geography.Drainage.EscapeLevels[flow.From]-2L*sea),
                checked(world.Geography.Drainage.EscapeLevels[flow.To]-2L*sea),
                link.SeaContact,materialized.TryGetValue(flow.Link,out var role)?role:null);
        }
        var rivers=world.Rivers.Rivers.Where(r=>r.Edge.HasValue).ToLookup(r=>r.Edge!.Value);
        var tile=At(cell);
        var banks=world.Topology.Cells[checked((int)cell.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value)
            .Select(id=>{
                var edge=world.Topology.Edges[checked((int)id.Value-1)];
                var other=edge.IncidentCellIds.Single(c=>c!=cell);
                return new Bank(id,At(other),Samples(id,cell),Samples(id,other),
                    Array.AsReadOnly(rivers[id].Select(r=>ReadReach(r.Flow)).ToArray()));
            }).ToArray();
        var basin=tile.Basin is int b?world.Geography.Basins.Basins.Single(x=>x.Id==b):null;
        long? spill=basin is null?null:checked(basin.LevelSumRaw-2L*sea);
        BasinRoute? route=null;
        if(basin is not null)
        {
            // Follow the actual conservative replay, not the pre-basin
            // escape parent tree, visible line segments or nearest coast.
            var outgoing=world.Retention.Balance.Flows.ToDictionary(f=>f.From);
            var steps=new List<DirectedReach>();
            int at=basin.OutletFrom;
            while(outgoing.TryGetValue(at,out var flow))
            {
                steps.Add(ReadReach(flow));
                at=flow.To;
                if(steps.Count>graph.Nodes.Count)throw new InvalidOperationException("Cycle in prepared basin outlet.");
            }
            route=new(Array.AsReadOnly(steps.ToArray()),graph.Nodes[at].Coast);
        }
        return new(tile,Array.AsReadOnly(banks),spill,tile.Basin is int k?balances[k]:null,route);
    }

    public static string Format(Reading reading)
    {
        string Level(long? sum)=>sum.HasValue?FormattableString.Invariant($"{sum.Value/2.0:F1}"):"none";
        string Describe(Surface s)=>$"tile {s.Cell.Value} {s.Terrain}; center={s.CenterRaw}; water={Level(s.WaterLevelSumRaw)}; "+
            (s.Ocean?"ocean-connected":s.Basin.HasValue?$"retained basin {s.Basin}":"no mapped water");
        var rows=new List<string>{"Water / relief | heights relative to sea datum (raw index, not metres)",Describe(reading.Tile)};
        if(reading.Balance is { } b)
            rows.Add($"Basin spill={Level(reading.SpillLevelSumRaw)}; inflow={b.SupplyRaw}; loss={b.LossRaw}; outlet={b.OutletRaw}");
        string Reach(DirectedReach r)=>$"L{r.Link} "+(r.Edge is { } e?$"E{e.Value}":r.SeaContact?"sea-contact":"tier-transfer")+
            $" V{r.FromVertex.Value}/node {r.From} -> V{r.ToVertex.Value}/node {r.To}; Q={r.FlowRaw}; "+
            $"escape={Level(r.FromEscapeSumRaw)} -> {Level(r.ToEscapeSumRaw)}; {r.VisibleRole?.ToString()??"not drawn"}";
        if(reading.OutletRoute is { } route&&route.Reaches.Count>0)
        {
            var first=route.Reaches[0];var last=route.Reaches[^1];
            rows.Add($"Outlet route: {route.Reaches.Count} links; {route.Reaches.Count(r=>r.VisibleRole.HasValue)} drawn; "+
                $"{route.Reaches.Count(r=>r.FlowRaw>0)} positive; coastal terminal={route.CoastalTerminal}");
            rows.Add("  First: "+Reach(first));
            rows.Add("  Last: "+Reach(last));
        }
        rows.Add("Each edge: own and opposite five bank elevations, in common sample order.");
        foreach(var bank in reading.Banks)
        {
            rows.Add($"E{bank.Edge.Value} -> {Describe(bank.Neighbor)}");
            rows.Add($"  own [{string.Join(", ",bank.OwnRaw)}] | across [{string.Join(", ",bank.AcrossRaw)}]");
            foreach(var river in bank.Rivers)rows.Add("  River: "+Reach(river));
        }
        return string.Join("\n",rows);
    }
}
