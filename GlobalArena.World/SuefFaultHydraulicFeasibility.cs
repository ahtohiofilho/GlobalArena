namespace GlobalArena.World;

/// <summary>Detached feasibility witness: project two banks onto one
/// potential lower-envelope channel on the unchanged physical graph.
/// No assertion that every such channel is a real river. In particular,
/// higher perched channels and bank-specific coastal contact are lost.
/// </summary>
public static class SuefFaultHydraulicFeasibility
{
    public sealed record Result(IReadOnlyList<long> FloorsSumRaw,IReadOnlyList<long> SillsSumRaw,
        IReadOnlyList<FoundationSpillBasinComponent> Basins,IReadOnlyList<FoundationSpillEdgeReading> Edges,
        IReadOnlyDictionary<StrategicVertexId,long> SpillLevelsSumRaw,long InputRaw,long CoastalRaw,
        int BankSwitchEdges,int JunctionCollapseVertices,int ElevatedCoastalBankCorners,
        int LandCells,int CoastVertices,long ProjectionMilliseconds,long SolveMilliseconds);

    // The maximum of the lower of two piecewise-linear profiles. At a
    // crossing of the bank heights the lower envelope may peak between
    // samples. Round up in the solver's existing doubled-height units.
    public static long LowerEnvelopeSillSumRaw(SuefFaultBankRelief.Profile a,SuefFaultBankRelief.Profile b)
    {
        long maximum=long.MinValue;
        for(int i=0;i<5;i++)
        {
            maximum=Math.Max(maximum,checked(2L*Math.Min(a.At(i),b.At(i))));
            if(i==4)continue;
            // Decimal keeps the integer raw readings exact for the
            // bounded relief domain, including negative elevations.
            decimal d0=(decimal)a.At(i)-b.At(i),d1=(decimal)a.At(i+1)-b.At(i+1);
            if(d0==0||d1==0||Math.Sign(d0)==Math.Sign(d1))continue;
            decimal u=Math.Abs(d0)/(Math.Abs(d0)+Math.Abs(d1));
            decimal h=a.At(i)+((decimal)a.At(i+1)-a.At(i))*u;
            maximum=Math.Max(maximum,checked((long)decimal.Ceiling(2*h)));
        }
        return maximum;
    }

    // Reuse the actual minimax/basin solver without modifying its graph
    // or its canonical callers. The two comparison arms deliberately
    // use one fixed sea datum, fixed land mask and identical runoff.
    // Thus this isolates the channel projection, not complete worldgen.
    public static Result Run(StrategicTopology topology,SuefPhysicalReliefProjection reference,
        SuefFaultBankRelief relief,long seaLevelRaw,IReadOnlyList<long> fixedTileRunoff)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(relief);
        ArgumentNullException.ThrowIfNull(fixedTileRunoff);
        if(reference.Tiles.Count!=topology.Cells.Count||fixedTileRunoff.Count!=topology.Cells.Count)
            throw new ArgumentException("Require matching fields.");
        var clock=System.Diagnostics.Stopwatch.StartNew();
        int I(ulong id)=>checked((int)id-1);
        var graph=new StrategicSurfaceGraph(topology);
        // Keep reference land/water and source supply identical in both
        // arms; only the bank-dependent channel floors/sills change.
        var elevation=new StrategicScalarField(graph,reference.Tiles.Select(t=>t.CenterRaw));
        var landWater=new StrategicLandWaterMap(elevation,new StrategicSeaLevel(seaLevelRaw));
        bool Land(StrategicCellId id)=>landWater.GetKind(I(id.Value))==StrategicLandWaterKind.Land;
        if(landWater.LandCount==0||landWater.WaterCount==0)
            throw new ArgumentException("Require a mixed land/water reference.");
        foreach(var cell in topology.Cells)
            if(fixedTileRunoff[I(cell.Id.Value)]<0||(!Land(cell.Id)&&fixedTileRunoff[I(cell.Id.Value)]!=0))
                throw new ArgumentException("Runoff must be nonnegative and land-only.");
        var local=FoundationLocalRunoffAllocation.Generate(topology,fixedTileRunoff,
            reference.Tiles.Select(t=>t.CenterRaw).ToArray(),reference.VertexElevationRaw);
        var floors=new long[topology.Vertices.Count];var sills=new long[topology.Edges.Count];
        int collapsed=0,switches=0,elevatedCoastal=0,coastVertices=0;
        foreach(var vertex in topology.Vertices)
        {
            var banks=new Dictionary<StrategicCellId,long>();
            foreach(var edgeId in vertex.IncidentEdgeIds)
            {
                var edge=topology.Edges[I(edgeId.Value)];
                int sample=edge.IncidentVertexIds[0]==vertex.Id?0:4;
                foreach(var id in edge.IncidentCellIds)
                {
                    long h=relief.Bank(edgeId,id).At(sample);
                    if(banks.TryGetValue(id,out long previous)&&previous!=h)
                        throw new InvalidOperationException("Inconsistent physical bank corner.");
                    banks[id]=h;
                }
            }
            long minimum=banks.Values.Min();
            floors[I(vertex.Id.Value)]=checked(2L*minimum);
            bool coast=banks.Keys.Any(Land)&&banks.Keys.Any(id=>!Land(id));
            if(coast)coastVertices++;
            if(banks.Values.Any(h=>h!=minimum)&&banks.Keys.All(Land))collapsed++;
            // Only count newly elevated/split coastal land corners;
            // baseline coastal terminals already idealize shore contact.
            if(coast&&banks.Values.Any(h=>h!=minimum))
                elevatedCoastal+=banks.Count(b=>Land(b.Key)&&b.Value>seaLevelRaw&&b.Value>minimum);
        }
        foreach(var edge in topology.Edges)
        {
            var a=relief.Bank(edge.Id,edge.IncidentCellIds[0]);
            var b=relief.Bank(edge.Id,edge.IncidentCellIds[1]);
            sills[I(edge.Id.Value)]=LowerEnvelopeSillSumRaw(a,b);
            if(edge.IncidentCellIds.All(Land)&&Enumerable.Range(0,5).Any(j=>a.At(j)<b.At(j))&&
                Enumerable.Range(0,5).Any(j=>a.At(j)>b.At(j)))switches++;
        }
        long projectionMs=clock.ElapsedMilliseconds;clock.Restart();
        var raw=FoundationFineSpillBasinDrainage.GenerateRaw(elevation,landWater,
            new StrategicScalarField(graph,fixedTileRunoff),sills,floors,local,false);
        long solveMs=clock.ElapsedMilliseconds;
        long input=fixedTileRunoff.Sum();
        if(input!=raw.CoastalRunoff)throw new InvalidOperationException("Detached feasibility runoff imbalance.");
        return new(Array.AsReadOnly(floors),Array.AsReadOnly(sills),Array.AsReadOnly(raw.Basins),
            Array.AsReadOnly(raw.Edges),raw.SpillLevels,input,raw.CoastalRunoff,switches,collapsed,
            elevatedCoastal,landWater.LandCount,coastVertices,projectionMs,solveMs);
    }
}
