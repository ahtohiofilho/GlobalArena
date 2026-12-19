namespace GlobalArena.World;

// Candidate free-overflow rating in existing dimensionless GA units.
// Bank heights and crest are in doubled-height units. Width is the
// inundated part of the sampled cross-bank profile, in reference widths.
public readonly record struct SuefOutletRating(long CrestSumRaw,long FirstBankSumRaw,long SecondBankSumRaw,
    double FirstWidth,double SecondWidth,long ReferenceFlowRaw,long ReferenceHeadSumRaw)
{
    public long CapacityAt(long level)
    {
        if(ReferenceFlowRaw<=0||ReferenceHeadSumRaw<=0||!double.IsFinite(FirstWidth)||
            !double.IsFinite(SecondWidth)||FirstWidth<=0||SecondWidth<=0)
            throw new ArgumentOutOfRangeException(nameof(ReferenceFlowRaw));
        if(level<=CrestSumRaw)return 0;
        double head=(double)level-CrestSumRaw;
        // A static helper must not capture the readonly struct instance.
        static double Fraction(long bank,long crest,double h)
            =>bank<=crest?1.0:Math.Min(1.0,h/((double)bank-crest));
        double width=FirstWidth*Fraction(FirstBankSumRaw,CrestSumRaw,head)+
            SecondWidth*Fraction(SecondBankSumRaw,CrestSumRaw,head);
        double q=ReferenceFlowRaw*width*Math.Pow(head/ReferenceHeadSumRaw,1.5);
        return q>=long.MaxValue?long.MaxValue:(long)Math.Floor(q);
    }
}

public readonly record struct SuefHydraulicBalance(long LevelSumRaw,long SupplyRaw,long LossRaw,long OutletRaw,
    long CapacityRaw,long AreaMicro,long StorageSumRaw,long UnresolvedRaw);

public readonly record struct SuefLakeHydraulicReading(StrategicVertexId Basin,StrategicEdgeId Outlet,
    long OriginalLevelSumRaw,long OriginalAreaMicro,long OriginalOutletRaw,long? AlternativeSillSumRaw,
    SuefHydraulicBalance Candidate,int AdditionalCandidateTiles,bool RequiresTopologyReview);

// Read-only first gate: a finite outlet requires positive head, and the
// reservoir area and evaporation respond to that head. Do not replace the
// authoritative single-spill routing with a speculative above-spill result.
public static class SuefLakeHydraulicCandidate
{
    public static SuefHydraulicBalance Solve(long supply,long floor,long maximumLevel,
        IReadOnlyList<SuefLakeAreaBand> bands,SuefOutletRating rating)
    {
        if(supply<0||maximumLevel<floor||bands.Any(b=>b.FullLevelSumRaw<=b.FloorSumRaw||
            b.MaxAreaMicro is <0 or >1_000_000L||b.FullLossRaw<0))
            throw new ArgumentOutOfRangeException(nameof(supply));
        long Loss(long level)=>bands.Sum(b=>b.LossAt(level));
        bool Meets(long level)=>(Int128)Loss(level)+rating.CapacityAt(level)>=supply;
        long lo=floor,hi=maximumLevel;
        if(supply==0)hi=floor;
        else if(Meets(hi))
            while(lo<hi)
            {
                long mid=lo+(hi-lo)/2;
                if(Meets(mid))hi=mid;else lo=mid+1;
            }
        long level=hi,loss=Math.Min(supply,Loss(level)),capacity=rating.CapacityAt(level);
        long outlet=Math.Min(supply-loss,capacity);
        return new(level,supply,loss,outlet,capacity,bands.Sum(b=>b.AreaAt(level)),
            bands.Sum(b=>b.StorageAt(level)),supply-loss-outlet);
    }

    // Evaluate actual overflow basins only, without generating a second
    // planet or replaying any water. Candidate expansion is confined to
    // tiles with all corners in the same original basin. An external
    // crossing at the predicted level invalidates the single-outlet
    // assumption and must be resolved by the next routing increment.
    public static IReadOnlyList<SuefLakeHydraulicReading> Evaluate(SuefRetentionIntegratedCandidate surface,
        StrategicVertexId? selectedBasin=null)
    {
        if(surface.Equilibrium is not { } equilibrium||surface.Source.SharedRelief is not { } field)
            return Array.Empty<SuefLakeHydraulicReading>();
        var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        int I(ulong id)=>checked((int)id-1);
        var maximum=SuefRetentionTopologyAudit.Generate(source,surface.GeometryProfile,
            equilibriumLevels:source.Basins.ToDictionary(b=>b.Id,b=>b.SpillLevelSumRaw));
        var original=maximum.Geometry.Where(g=>g.ConnectedCorners*2>=
            topology.Cells[I(g.Previous.Tile.FineStrategicCellId.Value)].IncidentVertexIds.Count)
            .ToLookup(g=>g.Previous.Basin);
        var assigned=maximum.Geometry.ToDictionary(g=>g.Previous.Tile.FineStrategicCellId,g=>g.Previous.Basin);
        var basins=source.Basins.ToDictionary(b=>b.Id);
        long reference=SuefRetentionIntegratedCandidate.ScaleCutoff(1_000_000L,23_042,topology.Cells.Count);
        double widthRef=Math.Sqrt(4*Math.PI/topology.Cells.Count);
        var result=new List<SuefLakeHydraulicReading>();
        foreach(var row in equilibrium.Basins)
        {
            if(selectedBasin.HasValue&&row.Basin!=selectedBasin.Value)continue;
            var b=row.Balance;
            if(b.OutletRaw<=0)continue;
            var basin=basins[row.Basin];long spill=row.SpillLevelSumRaw;
            var members=basin.Vertices.ToHashSet();
            var bands=new List<SuefLakeAreaBand>();
            var used=new HashSet<StrategicCellId>();
            long FullLoss(int i)
            {
                long t=world.Tiles[i].TemperatureRaw;
                var water=t<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                    SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
                return SuefLakeLossCandidate.TileDemand(water,t,equilibrium.Loss.CoefficientRaw);
            }
            SuefLakeAreaBand Band(StrategicCellId id,long area,bool expansion)
            {
                int i=I(id.Value);var t=field.Tiles[i];
                long floor=checked(2*t.MinimumSampleRaw);
                if(expansion)floor=Math.Max(floor,spill);
                long full=Math.Max(floor+1,checked(2*t.MaximumSampleRaw));
                return new(floor,full,area,FullLoss(i));
            }
            foreach(var g in original[row.Basin])
            {
                var id=g.Previous.Tile.FineStrategicCellId;used.Add(id);
                bands.Add(Band(id,1_000_000L*g.ConnectedCorners/topology.Cells[I(id.Value)].IncidentVertexIds.Count,false));
            }
            // Reproduce the authoritative balance at the original spill.
            if(bands.Sum(x=>x.LossAt(spill))!=b.LossRaw||bands.Sum(x=>x.AreaAt(spill))!=b.AreaMicro)
                throw new InvalidOperationException("Hydraulic baseline differs from equilibrium.");
            var additional=new List<SuefLakeAreaBand>();
            foreach(var id in basin.Vertices.SelectMany(v=>topology.Vertices[I(v.Value)].IncidentCellIds).Distinct().OrderBy(x=>x.Value))
            {
                if(used.Contains(id)||assigned.ContainsKey(id))continue;
                int i=I(id.Value);
                if(world.Tiles[i].SurfaceCandidate!=FoundationFineSurfaceKind.Land||
                    !topology.Cells[i].IncidentVertexIds.All(members.Contains))continue;
                var band=Band(id,1_000_000L,true);additional.Add(band);bands.Add(band);
            }
            var outlet=field.Boundaries[I(row.OutletEdge.Value)];
            var profile=outlet.Midpoint;
            var rating=new SuefOutletRating(spill,checked(2*outlet.FirstCenterRaw),checked(2*outlet.SecondCenterRaw),
                profile.FirstLegRadians/widthRef,profile.SecondLegRadians/widthRef,reference,2*SuefTerrainClassifier.HillReliefRaw);
            long? alternative=null;
            foreach(var edgeId in basin.Vertices.SelectMany(v=>topology.Vertices[I(v.Value)].IncidentEdgeIds).Distinct())
            {
                if(edgeId==row.OutletEdge)continue;
                var e=topology.Edges[I(edgeId.Value)];
                if(e.IncidentVertexIds.All(members.Contains))continue;
                if(!e.IncidentCellIds.All(c=>world.Tiles[I(c.Value)].SurfaceCandidate==FoundationFineSurfaceKind.Land))continue;
                // Not necessarily an independent new outlet: this marks
                // where the original equal-escape component ceases to be
                // sufficient for hydraulic reasoning.
                var outside=e.IncidentVertexIds.Single(v=>!members.Contains(v));
                long sill=Math.Max(spill,Math.Max(source.SillSumRaw(edgeId),source.SpillLevelsSumRaw[outside]));
                alternative=alternative.HasValue?Math.Min(alternative.Value,sill):sill;
            }
            // Bracket by doubling the reference head, not an arbitrary
            // maximum lake depth. The result is an isolated-basin estimate.
            long head=rating.ReferenceHeadSumRaw;
            while((Int128)bands.Sum(x=>x.LossAt(checked(spill+head)))+rating.CapacityAt(checked(spill+head))<b.SupplyRaw)
                head=checked(head*2);
            var candidate=Solve(b.SupplyRaw,spill,checked(spill+head),bands,rating);
            result.Add(new(row.Basin,row.OutletEdge,b.LevelSumRaw,b.AreaMicro,b.OutletRaw,alternative,candidate,
                additional.Count(x=>x.AreaAt(candidate.LevelSumRaw)>0),
                alternative.HasValue&&candidate.LevelSumRaw>=alternative.Value));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}
