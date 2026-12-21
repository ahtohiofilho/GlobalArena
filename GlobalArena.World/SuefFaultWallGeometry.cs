namespace GlobalArena.World;

/// <summary>Detached triangulation of the radial wall between actual
/// bank samples. Coordinates are spherical directions plus raw elevation,
/// not render-scaled positions. No water or gameplay interpretation.</summary>
public static class SuefFaultWallGeometry
{
    public readonly record struct Vertex(double Fraction,SphericalPoint3 Direction,double HeightRaw);
    public readonly record struct Triangle(Vertex A,Vertex B,Vertex C,StrategicCellId LowerBank)
    {
        // Positive winding in the edge-fraction / raw-height plane.
        public double TwiceParametricArea=>(B.Fraction-A.Fraction)*(C.HeightRaw-A.HeightRaw)
            -(C.Fraction-A.Fraction)*(B.HeightRaw-A.HeightRaw);
    }
    public sealed record Wall(StrategicEdgeId Edge,IReadOnlyList<Triangle> Triangles);

    public static Wall BuildStrip(StrategicEdgeId edge,StrategicCellId first,StrategicCellId second,
        SphericalPoint3 start,SphericalPoint3 end,SuefFaultBankRelief.Profile a,
        SuefFaultBankRelief.Profile b,IEnumerable<long>? startJunction=null,IEnumerable<long>? endJunction=null)
    {
        if(first==second||!start.IsValid||!end.IsValid||start==end)
            throw new ArgumentException("Require distinct incident cells and valid edge endpoints.");
        var startHeights=(startJunction??Array.Empty<long>()).Distinct().OrderBy(h=>h).ToArray();
        var endHeights=(endJunction??Array.Empty<long>()).Distinct().OrderBy(h=>h).ToArray();
        var triangles=new List<Triangle>();
        SphericalPoint3 Direction(double t)=>t==0?start:t==1?end:
            new((1-t)*start.X+t*end.X,(1-t)*start.Y+t*end.Y,(1-t)*start.Z+t*end.Z);
        Vertex[] Column(double t,double lo,double hi)
        {
            IEnumerable<long> junction=t==0?startHeights:t==1?endHeights:Array.Empty<long>();
            var heights=new List<double>{lo};
            foreach(long h in junction)if(h>lo&&h<hi)heights.Add(h);
            if(hi!=lo)heights.Add(hi);
            var p=Direction(t);
            return heights.Select(h=>new Vertex(t,p,h)).ToArray();
        }
        void Emit(double t0,double t1,double a0,double b0,double a1,double b1,StrategicCellId lower)
        {
            var left=Column(t0,Math.Min(a0,b0),Math.Max(a0,b0));
            var right=Column(t1,Math.Min(a1,b1),Math.Max(a1,b1));
            // Diagonal from lower left to upper right. Subdivide vertical
            // endpoints at other incident bank heights to avoid T-junctions.
            for(int j=0;j+1<right.Length;j++)
                triangles.Add(new(left[0],right[j],right[j+1],lower));
            for(int j=left.Length-1;j>0;j--)
                triangles.Add(new(right[^1],left[j],left[j-1],lower));
        }
        for(int i=0;i<4;i++)
        {
            double t0=i*0.25,t1=(i+1)*0.25;
            double a0=a.At(i),a1=a.At(i+1),b0=b.At(i),b1=b.At(i+1);
            double d0=a0-b0,d1=a1-b1;
            if(d0==0&&d1==0)continue;
            StrategicCellId Lower(double difference)=>difference<0?first:second;
            if(d0!=0&&d1!=0&&Math.Sign(d0)!=Math.Sign(d1))
            {
                // The piecewise-linear profiles intersect at one common
                // point. Split here, rather than emitting a twisted quad.
                double u=Math.Abs(d0)/(Math.Abs(d0)+Math.Abs(d1));
                double t=t0+(t1-t0)*u;
                double h=a0+(a1-a0)*u;
                Emit(t0,t,a0,b0,h,h,Lower(d0));
                Emit(t,t1,h,h,a1,b1,Lower(d1));
            }
            else Emit(t0,t1,a0,b0,a1,b1,Lower(d0!=0?d0:d1));
        }
        return new(edge,Array.AsReadOnly(triangles.ToArray()));
    }

    public static IReadOnlyList<Wall> Build(StrategicTopology topology,
        StrategicSphericalGeometry geometry,SuefFaultBankRelief relief)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(relief);
        if(geometry.Vertices.Count!=topology.Vertices.Count)
            throw new ArgumentException("Require matching geometry.");
        int I(ulong id)=>checked((int)id-1);
        var junctions=new Dictionary<StrategicVertexId,long[]>();
        long[] Junction(StrategicVertexId id)
        {
            if(junctions.TryGetValue(id,out var known))return known;
            var banks=new Dictionary<StrategicCellId,long>();
            foreach(var edgeId in topology.Vertices[I(id.Value)].IncidentEdgeIds)
            {
                var edge=topology.Edges[I(edgeId.Value)];
                int sample=edge.IncidentVertexIds[0]==id?0:4;
                foreach(var cell in edge.IncidentCellIds)
                {
                    long h=relief.Bank(edgeId,cell).At(sample);
                    if(banks.TryGetValue(cell,out long prior)&&prior!=h)
                        throw new InvalidOperationException("Inconsistent bank corner.");
                    banks[cell]=h;
                }
            }
            var levels=banks.Values.Distinct().OrderBy(h=>h).ToArray();
            junctions.Add(id,levels);
            return levels;
        }
        var walls=new List<Wall>();
        foreach(var id in relief.SplitEdges)
        {
            var edge=topology.Edges[I(id.Value)];
            var first=edge.IncidentCellIds[0];var second=edge.IncidentCellIds[1];
            var start=edge.IncidentVertexIds[0];var end=edge.IncidentVertexIds[1];
            walls.Add(BuildStrip(id,first,second,geometry.Vertices[I(start.Value)].Position,
                geometry.Vertices[I(end.Value)].Position,relief.Bank(id,first),relief.Bank(id,second),
                Junction(start),Junction(end)));
        }
        return Array.AsReadOnly(walls.ToArray());
    }
}
