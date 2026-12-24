using System.Collections.ObjectModel;

namespace GlobalArena.World;

/// <summary>Procedural candidate incision, not a change to the solved
/// drainage, terrain mesh or vessel admission. Explicit reference
/// dimensions are required: runoff alone does not determine a section.</summary>
public static class SuefRiverTransverseGeometry
{
    public const long Scale=SuefGeometricCrossing.Scale;
    public readonly record struct Reference(long WidthMicro,long DepthMicro,long NavigationDepthMicro);
    public readonly record struct Bank(long RunMicro,long RiseRaw);
    public readonly record struct Sample(int Index,Bank First,Bank Second,
        long FirstWidthMicro,long SecondWidthMicro,long DepthMicro,SuefGeometricWater.Section Section)
    {
        public bool WithinApproachSpan=>FirstWidthMicro<=First.RunMicro&&SecondWidthMicro<=Second.RunMicro;
    }
    public sealed record Reach(int Link,StrategicEdgeId Edge,long FlowRaw,IReadOnlyList<Sample> Samples)
    {
        public Sample Limiting=>Samples.OrderBy(s=>s.Section.EffectiveWidthPico!.Value).ThenBy(s=>s.Index).First();
        public long MinimumWidthMicro=>Samples.Min(s=>s.Section.WidthMicro);
        public long MinimumAreaMicro=>Samples.Min(s=>s.Section.AreaMicro);
        public bool WithinApproachSpan=>Samples.All(s=>s.WithinApproachSpan);
    }
    public sealed record Reading(Reference Calibration,IReadOnlyDictionary<int,Reach> Reaches,
        IReadOnlyList<int> UnsupportedLinks);

    private static void Validate(Reference reference)
    {
        if(reference.WidthMicro<=0||reference.DepthMicro<=0||reference.NavigationDepthMicro<=0)
            throw new ArgumentException("Require explicit positive physical reference dimensions.");
    }

    // Deterministic decimal Newton solve. No floating-point platform
    // dependency. Converges at decimal precision before final flooring.
    private static decimal Root(decimal value)
    {
        if(value<=0m)throw new ArgumentOutOfRangeException(nameof(value));
        decimal x=value>=1m?value:1m;
        for(int i=0;i<128;i++)
        {
            decimal next=(x+value/x)/2m;
            if(next==x||Math.Abs(next-x)<=0.00000000000000000001m)return next;
            x=next;
        }
        throw new InvalidOperationException("River section root did not converge.");
    }

    // A V-shaped bed is the minimal non-rectangular candidate. The
    // reference flat valley slope is 2*Dref/Wref. Add only the positive
    // measured rise/run of each bank. Thus flat terrain retains a finite
    // baseline and a steeper valley has a narrower, deeper section at
    // the same area. No hard cap on width/depth or new random factor.
    // A = Aref * Q/Qnav is a dimensional closure hypothesis, not a
    // physical discharge/velocity conversion. All dimensions in GA units.
    public static Sample Measure(int sample,long flowRaw,Bank first,Bank second,Reference reference)
    {
        Validate(reference);
        if(sample is <1 or >3||flowRaw<=0||first.RunMicro<=0||second.RunMicro<=0)
            throw new ArgumentException("Require positive flow, bank approaches and interior sample.");
        decimal baseSlope=2m*reference.DepthMicro/reference.WidthMicro;
        decimal Side(Bank b)=>baseSlope+Math.Max(0m,(decimal)b.RiseRaw)/b.RunMicro;
        decimal a=Side(first),b=Side(second);
        decimal area2=(decimal)reference.WidthMicro*reference.DepthMicro*
            ((decimal)flowRaw/FoundationSpillNavigation.NavigationReferenceFlowRaw);
        decimal depth=Root(area2/(1m/a+1m/b));
        long d=checked((long)decimal.Floor(depth));
        long w1=checked((long)decimal.Floor(depth/a));
        long w2=checked((long)decimal.Floor(depth/b));
        if(d<=0||w1<=0||w2<=0)
            throw new ArgumentException("Candidate section below physical resolution.");
        long doubledDepth=checked(2L*d);
        // Actual depth varies linearly along each side of the channel.
        // Reuse exactly the same effective-width integral as ocean cuts.
        var left=SuefGeometricWater.MeasureEffective(w1,0,doubledDepth,reference.NavigationDepthMicro);
        var right=SuefGeometricWater.MeasureEffective(w2,doubledDepth,0,reference.NavigationDepthMicro);
        return new(sample,first,second,w1,w2,d,left+right);
    }

    public static Reading Read(SuefPreparedFaultWorld world,Reference reference)
        =>Read(world,reference,world.Rivers,world.Soil);

    internal static Reading Read(SuefPreparedFaultWorld world,Reference reference,
        SuefTierRiverMaterializationLab.Result rivers,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil)
    {
        ArgumentNullException.ThrowIfNull(world);Validate(reference);
        var reaches=new Dictionary<int,Reach>();var unsupported=new List<int>();
        var selected=rivers.Rivers.ToLookup(r=>r.Edge!.Value);
        foreach(var r in rivers.Rivers.OrderBy(r=>r.Flow.Link))
        {
            var id=r.Edge!.Value;var edge=world.Topology.Edges[checked((int)id.Value-1)];
            if(!edge.IncidentCellIds.All(c=>SuefTerrainClassifier.Surface(soil[checked((int)c.Value-1)].Terrain)==FoundationFineSurfaceKind.Land)||
                selected[id].Count()!=1)
            {unsupported.Add(r.Flow.Link);continue;}
            var first=edge.IncidentCellIds[0];var second=edge.IncidentCellIds[1];
            if(world.Relief.IsSplit(id))
            {
                var own=SuefTierRiverMaterializationLab.VerifiedOwnBank(edge,r,world.Geography.Graph);
                if(own is null){unsupported.Add(r.Flow.Link);continue;}
                // Minimal symmetric section proxy based on the occupied
                // bank alone. Do not infer a second channel or access
                // across the fault; no transverse terrain reconstruction.
                first=second=own.Value;
            }
            var u=world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
            var v=world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
            Bank Approach(StrategicCellId cell,int i)=>new(
                SuefGeometricCrossing.RadialRunMicro(world.Geometry.GetCell(cell).Center,u,v,i),
                checked(world.Relief.Center(cell)-world.Relief.Bank(id,cell).At(i)));
            var samples=Enumerable.Range(1,3).Select(i=>Measure(i,r.Flow.Raw,Approach(first,i),Approach(second,i),reference)).ToArray();
            reaches.Add(r.Flow.Link,new(r.Flow.Link,id,r.Flow.Raw,Array.AsReadOnly(samples)));
        }
        return new(reference,new ReadOnlyDictionary<int,Reach>(reaches),Array.AsReadOnly(unsupported.ToArray()));
    }
}
