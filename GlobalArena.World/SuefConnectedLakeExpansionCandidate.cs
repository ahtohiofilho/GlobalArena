namespace GlobalArena.World;

public readonly record struct SuefExpansionOutlet(StrategicEdgeId Edge,SuefOutletRating Rating);
public readonly record struct SuefExpansionDischarge(StrategicEdgeId Edge,long CrestSumRaw,long CapacityRaw,long FlowRaw);
public sealed record SuefExpansionBalance(SuefHydraulicBalance Balance,IReadOnlyList<SuefExpansionDischarge> Outlets);
public readonly record struct SuefExpandedLakeTile(StrategicCellId Tile,long AreaMicro,bool WholeWater);
public sealed record SuefConnectedLakeExpansion(StrategicVertexId Basin,long OriginalLevelSumRaw,long OriginalAreaMicro,
    SuefExpansionBalance Result,IReadOnlyList<SuefExpandedLakeTile> Tiles,int OtherBasinContacts);

// Local generation experiment, not authoritative routing. Expand into the
// connected upstream catchment, not the entire downstream valley. Allow all
// reachable escape edges out of that catchment to share the residual flow.
// Existing downstream routing and other reservoirs are not changed.
public static class SuefConnectedLakeExpansionCandidate
{
    public static SuefExpansionBalance Solve(long supply,long floor,long maximumLevel,
        IReadOnlyList<SuefLakeAreaBand> bands,IReadOnlyList<SuefExpansionOutlet> outlets)
    {
        if(supply<0||maximumLevel<floor||bands.Any(b=>b.FullLevelSumRaw<=b.FloorSumRaw||
            b.MaxAreaMicro is <0 or >1_000_000L||b.FullLossRaw<0)||
            outlets.Select(o=>o.Edge).Distinct().Count()!=outlets.Count)
            throw new ArgumentOutOfRangeException(nameof(supply));
        long Loss(long level)=>bands.Sum(b=>b.LossAt(level));
        Int128 Capacity(long level)
        {
            Int128 sum=0;
            foreach(var o in outlets)sum+=o.Rating.CapacityAt(level);
            return sum;
        }
        bool Meets(long level)=>(Int128)Loss(level)+Capacity(level)>=supply;
        long lo=floor,hi=maximumLevel;
        if(supply==0)hi=floor;
        else if(Meets(hi))
            while(lo<hi)
            {
                long mid=lo+(hi-lo)/2;
                if(Meets(mid))hi=mid;else lo=mid+1;
            }
        long level=hi,loss=Math.Min(supply,Loss(level));
        var capacities=outlets.OrderBy(o=>o.Edge.Value).Select(o=>(Outlet:o,Capacity:o.Rating.CapacityAt(level)))
            .Where(o=>o.Capacity>0).ToArray();
        Int128 total=0;
        foreach(var c in capacities)total+=c.Capacity;
        long discharge=(long)Int128.Min(supply-loss,total);
        // Integer proportional allocation; the residual is less than the
        // number of active outlets. Stable ID order resolves rounding only.
        var flows=new SuefExpansionDischarge[capacities.Length];
        long remaining=discharge;
        for(int i=0;i<flows.Length;i++)
        {
            var c=capacities[i];
            long q=(long)((Int128)discharge*c.Capacity/total);
            remaining-=q;
            flows[i]=new(c.Outlet.Edge,c.Outlet.Rating.CrestSumRaw,c.Capacity,q);
        }
        for(int i=0;i<flows.Length&&remaining>0;i++)
            if(flows[i].FlowRaw<flows[i].CapacityRaw)
            {
                flows[i]=flows[i] with {FlowRaw=flows[i].FlowRaw+1};
                remaining--;
            }
        if(remaining!=0)throw new InvalidOperationException("Outlet allocation did not conserve supply.");
        var balance=new SuefHydraulicBalance(level,supply,loss,discharge,
            (long)Int128.Min(total,long.MaxValue),bands.Sum(b=>b.AreaAt(level)),
            bands.Sum(b=>b.StorageAt(level)),supply-loss-discharge);
        return new(balance,Array.AsReadOnly(flows));
    }

    public static SuefConnectedLakeExpansion? Evaluate(SuefRetentionIntegratedCandidate surface,
        SuefLakeHydraulicReading isolated)
    {
        if(surface.Equilibrium is not { } eq||surface.Source.SharedRelief is not { } field)return null;
        var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var basin=source.Basins.Single(b=>b.Id==isolated.Basin);
        var baseline=eq.Basins.Single(b=>b.Basin==isolated.Basin).Balance;
        if(baseline.OutletRaw<=0)return null;
        long spill=basin.SpillLevelSumRaw,upper=isolated.Candidate.LevelSumRaw;
        int I(ulong id)=>checked((int)id-1);
        bool Land(StrategicCellId id)=>world.Tiles[I(id.Value)].SurfaceCandidate==FoundationFineSurfaceKind.Land;
        var members=basin.Vertices.ToHashSet();
        // An upstream vertex already contributes to the original basin's
        // supply. Do not add its local rainfall again when it is inundated.
        var catchment=new HashSet<StrategicVertexId>(members);
        var incoming=source.Edges.ToLookup(r=>r.Flow.To,r=>r.Flow.From);
        var upstream=new Queue<StrategicVertexId>(basin.Vertices);
        while(upstream.TryDequeue(out var at))
            foreach(var v in incoming[at])
                if(catchment.Add(v))upstream.Enqueue(v);
        // Minimax arrival stage along actual connected eligible land edges.
        // Upper bound is the already-solved isolated estimate, not a quota
        // or radius: extra area and exits can only decrease the required head.
        var arrival=new Dictionary<StrategicVertexId,long>();
        var queue=new PriorityQueue<StrategicVertexId,(long Level,ulong Id)>();
        foreach(var v in basin.Vertices)
        {arrival.Add(v,spill);queue.Enqueue(v,(spill,v.Value));}
        var outlets=new Dictionary<StrategicEdgeId,SuefExpansionOutlet>();
        long reference=SuefRetentionIntegratedCandidate.ScaleCutoff(1_000_000L,23_042,topology.Cells.Count);
        double widthRef=Math.Sqrt(4*Math.PI/topology.Cells.Count);
        void AddOutlet(StrategicEdgeId id,long crest)
        {
            if(crest>=upper)return;
            if(outlets.TryGetValue(id,out var prior)&&prior.Rating.CrestSumRaw<=crest)return;
            var e=field.Boundaries[I(id.Value)];var p=e.Midpoint;
            outlets[id]=new(id,new(crest,checked(2*e.FirstCenterRaw),checked(2*e.SecondCenterRaw),
                p.FirstLegRadians/widthRef,p.SecondLegRadians/widthRef,reference,2*SuefTerrainClassifier.HillReliefRaw));
        }
        AddOutlet(basin.OutletEdge,spill);
        while(queue.TryDequeue(out var v,out var priority))
        {
            if(arrival[v]!=priority.Level)continue;
            foreach(var edgeId in topology.Vertices[I(v.Value)].IncidentEdgeIds)
            {
                var e=topology.Edges[I(edgeId.Value)];
                if(!e.IncidentCellIds.All(Land))continue;
                var target=e.IncidentVertexIds.Single(id=>id!=v);
                long level=Math.Max(priority.Level,source.SillSumRaw(edgeId));
                if(!catchment.Contains(target))
                {
                    // The original downstream path of an external target
                    // cannot return to this catchment. Its escape elevation
                    // must also be cleared. Shared downstream bottlenecks
                    // remain outside this local free-outflow approximation.
                    AddOutlet(edgeId,Math.Max(level,source.SpillLevelsSumRaw[target]));
                    continue;
                }
                if(level>upper||arrival.TryGetValue(target,out long previous)&&previous<=level)continue;
                arrival[target]=level;queue.Enqueue(target,(level,target.Value));
            }
        }
        var maximum=SuefRetentionTopologyAudit.Generate(source,surface.GeometryProfile,
            equilibriumLevels:source.Basins.ToDictionary(b=>b.Id,b=>b.SpillLevelSumRaw));
        var assigned=maximum.Geometry.ToDictionary(g=>g.Previous.Tile.FineStrategicCellId);
        var byTile=new Dictionary<StrategicCellId,List<SuefLakeAreaBand>>();
        var otherContacts=new Dictionary<StrategicCellId,long>();
        long FullLoss(int i)
        {
            long t=world.Tiles[i].TemperatureRaw;
            var water=t<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
            return SuefLakeLossCandidate.TileDemand(water,t,eq.Loss.CoefficientRaw);
        }
        foreach(var g in maximum.Geometry.Where(g=>g.Previous.Basin==basin.Id))
        {
            var id=g.Previous.Tile.FineStrategicCellId;
            int i=I(id.Value),n=topology.Cells[i].IncidentVertexIds.Count;
            if(g.ConnectedCorners*2<n)continue;
            long floor=checked(2*field.Tiles[i].MinimumSampleRaw);
            long full=Math.Max(floor+1,checked(2*field.Tiles[i].MaximumSampleRaw));
            byTile.Add(id,new(){new(floor,full,1_000_000L*g.ConnectedCorners/n,FullLoss(i))});
        }
        var initial=byTile.Values.SelectMany(x=>x).ToArray();
        if(initial.Sum(x=>x.AreaAt(spill))!=baseline.AreaMicro||initial.Sum(x=>x.LossAt(spill))!=baseline.LossRaw)
            throw new InvalidOperationException("Expansion baseline differs from equilibrium.");
        var touched=arrival.Keys.SelectMany(v=>topology.Vertices[I(v.Value)].IncidentCellIds).Distinct().OrderBy(id=>id.Value);
        foreach(var id in touched)
        {
            if(!Land(id))continue;
            int i=I(id.Value);
            var cell=topology.Cells[i];
            var stages=cell.IncidentVertexIds.Where(arrival.ContainsKey).Select(v=>arrival[v]).OrderBy(x=>x).ToArray();
            if(assigned.TryGetValue(id,out var other)&&other.Previous.Basin!=basin.Id)
            {
                // Do not double count any original allocation to another
                // basin; flag potential contact for a future joint solve.
                otherContacts[id]=Math.Max(stages[0],checked(2*field.Tiles[i].MinimumSampleRaw));
                continue;
            }
            int count=cell.IncidentVertexIds.Count;
            int covered=byTile.ContainsKey(id)?assigned[id].ConnectedCorners:0;
            if(!byTile.TryGetValue(id,out var bands)){bands=new();byTile.Add(id,bands);}
            for(int j=covered;j<stages.Length;j++)
            {
                long floor=Math.Max(spill,Math.Max(stages[j],checked(2*field.Tiles[i].MinimumSampleRaw)));
                if(floor>=upper)continue;
                long full=Math.Max(floor+1,checked(2*field.Tiles[i].MaximumSampleRaw));
                long area=1_000_000L*(j+1)/count-1_000_000L*j/count;
                bands.Add(new(floor,full,area,FullLoss(i)));
            }
        }
        var all=byTile.Values.SelectMany(x=>x).ToArray();
        var result=Solve(baseline.SupplyRaw,spill,upper,all,outlets.Values.ToArray());
        long stage=result.Balance.LevelSumRaw;
        var tiles=byTile.OrderBy(p=>p.Key.Value).Select(p=>{
            int i=I(p.Key.Value);
            long area=p.Value.Sum(b=>b.AreaAt(stage));
            bool whole=area==1_000_000L&&stage-2*world.Tiles[i].ElevationRaw>=surface.GeometryProfile.MinimumLakeDepthSumRaw;
            return new SuefExpandedLakeTile(p.Key,area,whole);
        }).Where(t=>t.AreaMicro>0).ToArray();
        return new(basin.Id,spill,baseline.AreaMicro,result,Array.AsReadOnly(tiles),
            otherContacts.Values.Count(level=>level<stage));
    }
}
