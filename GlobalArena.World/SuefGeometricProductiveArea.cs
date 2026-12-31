using System.Numerics;

namespace GlobalArena.World;

// Integer counterpart of the tangent-plane fan metric. Quantize globe
// coordinates once at 1e-9 radius, not the floating-point slope or angle.
// Economic loss is min(1, gradient^4); visual thresholds are unrelated.
public static class SuefGeometricProductiveArea
{
    public const long CoordinateScale=1_000_000_000L;
    public const int Scale=1_000_000;
    private readonly record struct V(BigInteger X,BigInteger Y,BigInteger Z)
    {
        internal static V From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        private static long Q(double d)=>checked((long)Math.Round(d*CoordinateScale,MidpointRounding.ToEven));
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,long k)=>new(a.X*k,a.Y*k,a.Z*k);
        internal BigInteger Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
        internal V Cross(V b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
    }

    public static int LossMicro(int gradientMicro)
    {
        if(gradientMicro<0)throw new ArgumentOutOfRangeException(nameof(gradientMicro));
        if(gradientMicro>=Scale)return Scale;
        Int128 squared=(Int128)gradientMicro*gradientMicro;
        return checked((int)(squared*squared/((Int128)Scale*Scale*Scale)));
    }

    private static readonly BigInteger NumeratorScale=(BigInteger)4*CoordinateScale*11*4*CoordinateScale*11;
    private static readonly BigInteger Length=(BigInteger)480*SuefGeometricTerrain.HeightRawPerUnit;

    private static int Face(V a,BigInteger norm,V d1,V d2,BigInteger denominator,long center,SuefFaultBankRelief.Profile bank,int segment)
    {
        var l=d2*checked(bank.At(segment)-center)-d1*checked(bank.At(segment+1)-center);
        var dot=l.Dot(a);
        var numerator=l.Dot(l)*norm-dot*dot;
        // |h1 V - h2 U| / |U cross V|, with the common tangent
        // projection and 4*coordinateScale/(radius*heightRawPerUnit).
        // Radius 480/11; raw units 1e6. No trigonometry or float rounding
        // enters the response after the input coordinate quantization.
        numerator*=NumeratorScale;
        // The exact rational is the squared gradient. Square it again,
        // with a bounded upper gate; no square root or angle calculation.
        if(numerator>=denominator)return Scale;
        return checked((int)(numerator*numerator*Scale/(denominator*denominator)));
    }

    // Exact area ratio of the positive-depth polygon of a linear face.
    // Doubled height units preserve the existing half-unit lake stages.
    // Equal-stage vertices contribute no wet area by themselves.
    public static int WetAreaMicro(long a,long b,long c,long stage)
    {
        var heights=new[]{a,b,c};Array.Sort(heights);
        if(stage<=heights[0])return 0;
        if(stage>=heights[2])return Scale;
        BigInteger lo=heights[0],mid=heights[1],hi=heights[2],s=stage;
        if(s<=mid)return checked((int)((s-lo)*(s-lo)*Scale/((mid-lo)*(hi-lo))));
        return Scale-checked((int)(((hi-s)*(hi-s)*Scale+(hi-lo)*(hi-mid)-1)/((hi-lo)*(hi-mid))));
    }

    // Reference-tile area budget shared with the same integer tangent
    // projection used for dry production. Largest remainder closes 1e6.
    internal static IReadOnlyDictionary<StrategicEdgeId,int[]> FaceAreaWeights(
        StrategicTopology topology,StrategicSphericalGeometry geometry,StrategicCellId id)
    {
        var a=V.From(geometry.GetCell(id).Center);
        var rows=topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value).Select(eid=>{
            var e=topology.Edges[checked((int)eid.Value-1)];
            var u=V.From(geometry.GetVertex(e.IncidentVertexIds[0]).Position);
            var v=V.From(geometry.GetVertex(e.IncidentVertexIds[1]).Position);
            return (Edge:eid,Weight:BigInteger.Abs(a.Dot((u*4-a*4).Cross(v-u))));
        }).ToArray();
        var total=rows.Aggregate(BigInteger.Zero,(s,r)=>s+4*r.Weight);
        if(total<=0)throw new InvalidOperationException("Degenerate fan area.");
        var parts=rows.SelectMany(r=>Enumerable.Range(0,4).Select(q=>{
            var value=BigInteger.DivRem(r.Weight*Scale,total,out var rem);
            return (r.Edge,Quarter:q,Value:(int)value,Remainder:rem);
        })).ToArray();
        var result=rows.ToDictionary(r=>r.Edge,_=>new int[4]);
        foreach(var p in parts)result[p.Edge][p.Quarter]=p.Value;
        foreach(var p in parts.OrderByDescending(p=>p.Remainder).ThenBy(p=>p.Edge.Value).ThenBy(p=>p.Quarter)
            .Take(Scale-parts.Sum(p=>p.Value)))result[p.Edge][p.Quarter]++;
        return result;
    }

    // Audit metric in common quantized tangent-fan units. This is the
    // unnormalized horizontal area weight already used by FaceAreaWeights
    // (one quarter of its per-edge weight), not spherical hectares.
    // Keep the actual relative size of cells; do not normalize each to 1e6.
    public static BigInteger HorizontalFanWeightForAudit(SuefPreparedFaultWorld world,StrategicCellId id)
    {
        ArgumentNullException.ThrowIfNull(world);
        var geometry=world.Geometry;
        var a=V.From(geometry.GetCell(id).Center);
        BigInteger sum=0;
        foreach(var eid in world.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds)
        {
            var edge=world.Topology.Edges[checked((int)eid.Value-1)];
            var u=V.From(geometry.GetVertex(edge.IncidentVertexIds[0]).Position);
            var v=V.From(geometry.GetVertex(edge.IncidentVertexIds[1]).Position);
            sum+=BigInteger.Abs(a.Dot((u-a).Cross(v-u)));
        }
        if(sum.Sign<=0)throw new InvalidOperationException("Degenerate horizontal fan.");
        return sum;
    }

    public readonly record struct AreaReading(int WetMicro,int DryMicro,int CultivableMicro,int DrySlopeLossMicro);

    // Diagnostic only: the accepted equilibrium and land classification
    // remain unchanged. All fractions share the full horizontal tile area.
    // Use exactly the existing deterministic slope and area weights.
    public static IReadOnlyList<AreaReading> ReadRetainedArea(SuefPreparedFaultWorld world,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefRetainedLakeFringe.LakeStage> fringe)
    {
        var topology=world.Topology;var geometry=world.Geometry;var relief=world.Relief;
        var vertices=geometry.Vertices.Select(v=>V.From(v.Position)).ToArray();
        var result=new AreaReading[topology.Cells.Count];
        var affected=fringe.Keys.Select(k=>k.Cell).ToHashSet();
        foreach(var cell in topology.Cells)
        {
            int index=checked((int)cell.Id.Value-1);
            if(world.SurfaceAt(cell.Id)!=FoundationFineSurfaceKind.Land)continue;
            if(!affected.Contains(cell.Id))
            {
                int priorSlope=world.SlopeLossMicro[index];
                result[index]=new(0,Scale,Scale-priorSlope,priorSlope);
                continue;
            }
            var a=V.From(geometry.GetCell(cell.Id).Center);var norm=a.Dot(a);
            long center=relief.Center(cell.Id);
            BigInteger area=0,wet=0,drySlope=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=vertices[checked((int)e.IncidentVertexIds[0].Value-1)];
                var v=vertices[checked((int)e.IncidentVertexIds[1].Value-1)];
                var bank=relief.Bank(eid,cell.Id);
                var d=u*4-a*4;var step=v-u;
                var weight=BigInteger.Abs(a.Dot(d.Cross(step)));
                if(weight.IsZero)throw new InvalidOperationException("Degenerate quantized terrain fan.");
                var denominator=weight*weight*Length*Length;
                for(int q=0;q<4;q++)
                {
                    var next=d+step;int submerged=0;
                    if(fringe.TryGetValue(new(cell.Id,eid,q),out var stage))
                    {
                        long level=checked((long)(2d*stage.LevelRaw)+2L*world.Geography.SeaLevelRaw);
                        submerged=WetAreaMicro(checked(2L*center),checked(2L*bank.At(q)),
                            checked(2L*bank.At(q+1)),level);
                    }
                    int lost=Face(a,norm,d,next,denominator,center,bank,q);
                    area+=weight;wet+=weight*submerged;
                    drySlope+=weight*(Scale-submerged)*lost;
                    d=next;
                }
            }
            int water=checked((int)((wet+area/2)/area));
            int dry=Scale-water;
            BigInteger divisor=area*Scale;
            int slope=Math.Min(dry,checked((int)((drySlope+divisor/2)/divisor)));
            result[index]=new(water,dry,dry-slope,slope);
        }
        return Array.AsReadOnly(result);
    }

    // Detached candidate land budget. Wet area is taken verbatim from the
    // conserved field, using its integer reference-tile face weights.
    // Apply slope loss only to the remaining dry area. Preserve the
    // accepted full-tile slope result on unaffected land.
    public static IReadOnlyList<AreaReading> ReadCandidateArea(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>? coastal=null)
    {
        var topology=world.Topology;var geometry=world.Geometry;var relief=world.Relief;
        var wet=candidate.Support.WetFaces;
        var soil=candidate.Consumers.Soil;
        var affected=wet.Where(p=>p.Value.AreaMicro>0).Select(p=>p.Key.Cell).ToHashSet();
        if(coastal is not null)affected.UnionWith(coastal.Where(p=>p.Value.AreaMicro>0).Select(p=>p.Key.Cell));
        var result=new AreaReading[topology.Cells.Count];
        foreach(var cell in topology.Cells)
        {
            int i=checked((int)cell.Id.Value-1);
            if(soil[i].Cell!=cell.Id)throw new InvalidOperationException("Mismatched candidate soil.");
            // Nominal water tiles remain outside terrestrial production.
            if(SuefTerrainClassifier.Surface(soil[i].Terrain)!=FoundationFineSurfaceKind.Land)continue;
            if(!affected.Contains(cell.Id))
            {
                int slope=world.SlopeLossMicro[i];
                result[i]=new(0,Scale,Scale-slope,slope);
                continue;
            }
            var a=V.From(geometry.GetCell(cell.Id).Center);var norm=a.Dot(a);
            var weights=FaceAreaWeights(topology,geometry,cell.Id);
            long center=relief.Center(cell.Id),water=0,dry=0;
            long dryLossNumerator=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=V.From(geometry.GetVertex(e.IncidentVertexIds[0]).Position);
                var v=V.From(geometry.GetVertex(e.IncidentVertexIds[1]).Position);
                var bank=relief.Bank(eid,cell.Id);
                var d=u*4-a*4;var step=v-u;
                var weight=BigInteger.Abs(a.Dot(d.Cross(step)));
                if(weight.IsZero)throw new InvalidOperationException("Degenerate quantized terrain fan.");
                var denominator=weight*weight*Length*Length;
                for(int q=0;q<4;q++)
                {
                    var next=d+step;
                    var key=new SuefRetainedLakeFringe.LakeFace(cell.Id,eid,q);
                    long submerged=wet.TryGetValue(key,out var row)?row.AreaMicro:0;
                    // Both water planes clip the same original triangle:
                    // their wet sets are nested, so union = larger area.
                    if(coastal is not null&&coastal.TryGetValue(key,out var sea))
                        submerged=Math.Max(submerged,sea.AreaMicro);
                    long remaining=weights[eid][q]-submerged;
                    if(submerged<0||remaining<0)throw new InvalidOperationException("Invalid wet face budget.");
                    water+=submerged;dry+=remaining;
                    dryLossNumerator+=remaining*Face(a,norm,d,next,denominator,center,bank,q);
                    d=next;
                }
            }
            if(water+dry!=Scale)throw new InvalidOperationException("Unclosed candidate tile budget.");
            int lost=checked((int)((dryLossNumerator+Scale/2)/Scale));
            result[i]=new(checked((int)water),checked((int)dry),checked((int)dry)-lost,lost);
        }
        return Array.AsReadOnly(result);
    }

    public static IReadOnlyList<int> Read(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief)
        =>ReadForAudit(topology,geometry,relief,true);

    // Keep the accepted BigInteger implementation as an independent
    // reference. The optimized path below changes no quantization,
    // rounding, saturation, face weight or quartic response.
    public static IReadOnlyList<int> ReadForAudit(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief,bool optimize)
        =>optimize?ReadExact(topology,geometry,relief):ReadReference(topology,geometry,relief);

    // Unit-sphere coordinates quantized at 1e9 and their chord
    // triple products fit checked Int128. The larger squared
    // cross products and quartic rational retain BigInteger.
    private readonly record struct InlineV(Int128 X,Int128 Y,Int128 Z)
    {
        internal static InlineV From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        private static long Q(double d)=>checked((long)Math.Round(d*CoordinateScale,MidpointRounding.ToEven));
        public static InlineV operator +(InlineV a,InlineV b)=>new(checked(a.X+b.X),checked(a.Y+b.Y),checked(a.Z+b.Z));
        public static InlineV operator -(InlineV a,InlineV b)=>new(checked(a.X-b.X),checked(a.Y-b.Y),checked(a.Z-b.Z));
        public static InlineV operator *(InlineV a,long k)=>new(checked(a.X*k),checked(a.Y*k),checked(a.Z*k));
        internal Int128 Dot(InlineV b)=>checked(X*b.X+Y*b.Y+Z*b.Z);
        internal InlineV Cross(InlineV b)=>new(checked(Y*b.Z-Z*b.Y),checked(Z*b.X-X*b.Z),checked(X*b.Y-Y*b.X));
        internal (BigInteger X,BigInteger Y,BigInteger Z) Wide()=>((BigInteger)X,(BigInteger)Y,(BigInteger)Z);
    }

    private static int ExactFace(InlineV c1,InlineV c2,long h1,long h2,BigInteger denominator,BigInteger denominatorSquared)
    {
        // Lagrange identity: |l|²|a|²-(l·a)²=|l×a|².
        // c1=d1×a, c2=d2×a. Distributivity holds exactly for integers.
        if(h1==0&&h2==0)return 0;
        BigInteger squared;
        try
        {
            var cross=c2*h1-c1*h2;
            const long bound=7_000_000_000_000_000_000L;
            if(cross.X>=-bound&&cross.X<=bound&&cross.Y>=-bound&&cross.Y<=bound&&cross.Z>=-bound&&cross.Z<=bound)
                squared=(BigInteger)cross.Dot(cross);
            else
            {
                var (x,y,z)=cross.Wide();
                squared=x*x+y*y+z*z;
            }
        }
        catch(OverflowException)
        {
            // Preserve the original arbitrary-precision domain even
            // when unusually large height products exceed Int128.
            var (x1,y1,z1)=c1.Wide();var (x2,y2,z2)=c2.Wide();
            BigInteger x=x2*h1-x1*h2,y=y2*h1-y1*h2,z=z2*h1-z1*h2;
            squared=x*x+y*y+z*z;
        }
        var numerator=squared*NumeratorScale;
        if(numerator>=denominator)return Scale;
        return checked((int)(numerator*numerator*Scale/denominatorSquared));
    }

    private static IReadOnlyList<int> ReadExact(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief)
    {
        var vertices=geometry.Vertices.Select(v=>InlineV.From(v.Position)).ToArray();
        var result=new int[topology.Cells.Count];
        foreach(var cell in topology.Cells)
        {
            var a=InlineV.From(geometry.GetCell(cell.Id).Center);
            long center=relief.Center(cell.Id);
            Int128 area=0,loss=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=vertices[checked((int)e.IncidentVertexIds[0].Value-1)];
                var v=vertices[checked((int)e.IncidentVertexIds[1].Value-1)];
                var bank=relief.Bank(eid,cell.Id);
                var d=(u-a)*4;var step=v-u;
                Int128 signed=a.Dot(d.Cross(step));
                Int128 weight=checked(signed<0?-signed:signed);
                if(weight==0)throw new InvalidOperationException("Degenerate quantized terrain fan.");
                BigInteger wideWeight=(BigInteger)weight;
                var denominator=wideWeight*wideWeight*Length*Length;
                var denominatorSquared=denominator*denominator;
                var c=d.Cross(a);var increment=step.Cross(a);
                long h1=checked(bank.At(0)-center);
                int lost=0;
                for(int i=0;i<4;i++)
                {
                    var next=c+increment;
                    long h2=checked(bank.At(i+1)-center);
                    lost+=ExactFace(c,next,h1,h2,denominator,denominatorSquared);
                    c=next;h1=h2;
                }
                // Bound: unit-sphere integer coordinates <=1e9,
                // |d| components <=8e9, |step|<=2e9; even the
                // conservative triple-product bound times 24*1e6
                // is below signed Int128 for a canonical 5/6 fan.
                area=checked(area+weight*4);loss=checked(loss+weight*lost);
            }
            result[checked((int)cell.Id.Value-1)]=checked((int)(checked(loss+area/2)/area));
        }
        return Array.AsReadOnly(result);
    }

    private static IReadOnlyList<int> ReadReference(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief)
    {
        var vertices=geometry.Vertices.Select(v=>V.From(v.Position)).ToArray();
        var result=new int[topology.Cells.Count];
        foreach(var cell in topology.Cells)
        {
            var a=V.From(geometry.GetCell(cell.Id).Center);
            var norm=a.Dot(a);
            long center=relief.Center(cell.Id);
            BigInteger area=0,loss=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=vertices[checked((int)e.IncidentVertexIds[0].Value-1)];
                var v=vertices[checked((int)e.IncidentVertexIds[1].Value-1)];
                var bank=relief.Bank(eid,cell.Id);
                // D(i)=4(u-a)+i(v-u). Every adjacent pair has
                // the same exact cross product D(0) x (v-u).
                // Reuse its weight and denominator without rounding.
                var d=u*4-a*4;
                var step=v-u;
                var weight=BigInteger.Abs(a.Dot(d.Cross(step)));
                if(weight.IsZero)throw new InvalidOperationException("Degenerate quantized terrain fan.");
                var denominator=weight*weight*Length*Length;
                int lost=0;
                for(int i=0;i<4;i++)
                {
                    var next=d+step;
                    lost+=Face(a,norm,d,next,denominator,center,bank,i);
                    d=next;
                }
                area+=weight*4;loss+=weight*lost;
            }
            result[checked((int)cell.Id.Value-1)]=checked((int)((loss+area/2)/area));
        }
        return Array.AsReadOnly(result);
    }
}
