using System.Numerics;

namespace GlobalArena.World;

/// <summary>Detached incision candidate along the exposed terminal ray.
/// Measure transverse bank slopes from the actual two touching planar
/// faces, not the radial water seam (which lies along the approach).
/// Reuse the existing river section closure and calibrated depth integral.
/// No carved bed, hydraulic solution, vessel admission or live capacity.</summary>
public static class SuefMouthTransverseGeometry
{
    private readonly record struct V(BigInteger X,BigInteger Y,BigInteger Z)
    {
        private static long Q(double x)=>checked((long)Math.Round(x*SuefGeometricProductiveArea.CoordinateScale,MidpointRounding.ToEven));
        internal static V From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,int n)=>new(a.X*n,a.Y*n,a.Z*n);
        internal BigInteger Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
    }
    public sealed record Reading(IReadOnlyList<SuefRiverTransverseGeometry.Sample> Samples)
    {
        public SuefRiverTransverseGeometry.Sample Limiting=>Samples.OrderBy(s=>s.Section.EffectiveWidthPico!.Value).ThenBy(s=>s.Index).First();
        public bool WithinApproachSpan=>Samples.All(s=>s.WithinApproachSpan);
    }

    // At fraction lambda from center to corner, intersect a perpendicular
    // ray with the boundary of the touching quarter triangle. In its
    // tangent coordinates v=corner, q=adjacent quarter, the ray is
    // lambda*v + t*(q-k*v), k=dot(v,q)/dot(v,v).
    // Barycentric constraints determine its first boundary, not a
    // chosen bank width. Exact rational arithmetic after quantization.
    public static SuefRiverTransverseGeometry.Bank MeasureBank(SphericalPoint3 center,
        SphericalPoint3 corner,SphericalPoint3 neighbor,long centerRaw,long cornerRaw,long quarterRaw,
        BigInteger lambdaNumerator,BigInteger lambdaDenominator)
    {
        if(lambdaDenominator<=0||lambdaNumerator<=0||lambdaNumerator>=lambdaDenominator)
            throw new ArgumentOutOfRangeException(nameof(lambdaNumerator));
        var c=V.From(center);var v=(V.From(corner)-c)*4;
        var q=V.From(corner)*3+V.From(neighbor)-c*4;
        BigInteger norm=c.Dot(c);
        BigInteger Dot(V a,V b)=>a.Dot(b)*norm-a.Dot(c)*b.Dot(c);
        BigInteger vv=Dot(v,v),vq=Dot(v,q),qq=Dot(q,q);
        BigInteger area=qq*vv-vq*vq;
        if(vv<=0||area<=0)throw new InvalidOperationException("Degenerate mouth fan.");
        BigInteger n=0,d=1;
        void Bound(BigInteger bn,BigInteger bd)
        {
            if(bd<=0)return;
            if(n.IsZero||bn*d<n*bd){n=bn;d=bd;}
        }
        Bound(lambdaNumerator*vv,lambdaDenominator*vq);
        Bound((lambdaDenominator-lambdaNumerator)*vv,lambdaDenominator*(vv-vq));
        if(n<=0)throw new InvalidOperationException("Missing transverse boundary.");
        BigInteger scale=(BigInteger)480*SuefGeometricCrossing.Scale;
        BigInteger unit=(BigInteger)44*SuefGeometricProductiveArea.CoordinateScale;
        BigInteger square=n*n*area*scale*scale/(d*d*norm*vv*unit*unit);
        long run=checked((long)Math.Sqrt((double)square));
        while((BigInteger)(run+1)*(run+1)<=square)run++;
        while((BigInteger)run*run>square)run--;
        BigInteger rise=n*(((BigInteger)quarterRaw-centerRaw)*vv-
            vq*((BigInteger)cornerRaw-centerRaw))/(d*vv);
        return new(run,checked((long)rise));
    }

    public static Reading? Read(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,
        SuefRiverTransverseGeometry.Reference reference)
    {
        ArgumentNullException.ThrowIfNull(world);ArgumentNullException.ThrowIfNull(terminal);
        var approach=terminal.Approach;
        if(!approach.RequiresContinuation||!approach.HasPositiveWater)return null;
        var reach=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        var tile=world.Topology.Cells[checked((int)terminal.Water.Value-1)];
        var edges=tile.IncidentEdgeIds.Select(e=>world.Topology.Edges[checked((int)e.Value-1)])
            .Where(e=>e.IncidentVertexIds.Contains(terminal.Vertex)).OrderBy(e=>e.Id.Value).ToArray();
        if(edges.Length!=2)throw new InvalidOperationException("Missing terminal fan faces.");
        var center=world.Geometry.GetCell(terminal.Water).Center;
        var corner=world.Geometry.GetVertex(terminal.Vertex).Position;
        long centerRaw=world.Relief.Center(terminal.Water);
        BigInteger dry=-(BigInteger)approach.CornerDepthSumRaw;
        BigInteger den=3*(dry+approach.CenterDepthSumRaw);
        var samples=new List<SuefRiverTransverseGeometry.Sample>();
        // Three transverse sections including the actual shoreline.
        // These are sampled candidates, not proof of a continuous bed.
        for(int i=1;i<=3;i++)
        {
            var banks=edges.Select(e=>{
                bool first=e.IncidentVertexIds[0]==terminal.Vertex;
                var bank=world.Relief.Bank(e.Id,terminal.Water);
                var other=world.Geometry.GetVertex(e.IncidentVertexIds[first?1:0]).Position;
                return MeasureBank(center,corner,other,centerRaw,bank.At(first?0:4),
                    bank.At(first?1:3),den-i*dry,den);
            }).ToArray();
            if(banks.Any(b=>b.RunMicro<=0))return null;
            samples.Add(SuefRiverTransverseGeometry.Measure(i,reach.Flow.Raw,banks[0],banks[1],reference));
        }
        return new(samples.AsReadOnly());
    }
}
