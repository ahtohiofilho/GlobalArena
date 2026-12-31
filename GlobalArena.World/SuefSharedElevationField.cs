namespace GlobalArena.World;

/// <summary>Detached geographic witness, not a canonical recipe or movement rule.
/// One seed-defined field supplies cell centers, shared corners and edge
/// midpoints. Samples retain signed physical altitude, never terrain classes.
/// </summary>
public sealed class SuefSharedElevationField
{
    public sealed record Cell(StrategicCellId Id,long CenterRaw,long MinimumSampleRaw,long MaximumSampleRaw)
    {
        public long ReliefRaw=>MaximumSampleRaw-MinimumSampleRaw;
    }

    public sealed record Edge(StrategicEdgeId Id,long MidpointRaw,long MinimumSampleRaw,long MaximumSampleRaw,
        long FirstCellRaw,long SecondCellRaw)
    {
        // Witnesses, not exact extrema or a traversability formula.
        public long MidpointRiseRaw=>MidpointRaw-Math.Min(FirstCellRaw,SecondCellRaw);
        public long SampledSaddleDepthRaw=>Math.Max(0L,Math.Min(FirstCellRaw,SecondCellRaw)-MinimumSampleRaw);
        public long SampledBarrierAboveBothRaw=>Math.Max(0L,MinimumSampleRaw-Math.Max(FirstCellRaw,SecondCellRaw));
    }

    public IReadOnlyList<Cell> Cells {get;}
    public IReadOnlyList<Edge> Edges {get;}
    public IReadOnlyList<long> VertexElevationRaw {get;}

    private SuefSharedElevationField(Cell[] cells,Edge[] edges,long[] vertices)
    {
        Cells=Array.AsReadOnly(cells);Edges=Array.AsReadOnly(edges);VertexElevationRaw=Array.AsReadOnly(vertices);
    }

    public static SuefSharedElevationField GenerateForAudit(StrategicTopology topology,ulong seed,
        double macroWeight,double mediumWeight=2.0,double microWeight=3.0)
    {
        ArgumentNullException.ThrowIfNull(topology);
        var geometry=StrategicSphericalGeometryGenerator.Generate(topology);
        var sample=TacticalIndependentScaleGenerator.CreateSampler(macroWeight,mediumWeight,microWeight,seed,true,true);
        return Sample(topology,geometry,sample);
    }

    internal static SuefSharedElevationField Sample(StrategicTopology topology,StrategicSphericalGeometry geometry,Func<SphericalPoint3,long> sample,
        IReadOnlyList<long>? sampledCenters=null)
    {
        // Only trusted generation-local rows in canonical cell order.
        if(sampledCenters is not null&&sampledCenters.Count!=geometry.Cells.Count)
            throw new ArgumentException("Mismatched precomputed center count.",nameof(sampledCenters));
        var centers=sampledCenters?.ToArray()??geometry.Cells.Select(c=>sample(c.Center)).ToArray();
        var vertices=geometry.Vertices.Select(v=>sample(v.Position)).ToArray();
        int Index(ulong id)=>checked((int)id-1);
        var edges=new Edge[topology.Edges.Count];
        for(int i=0;i<edges.Length;i++)
        {
            var e=topology.Edges[i];
            int a=Index(e.IncidentVertexIds[0].Value),b=Index(e.IncidentVertexIds[1].Value);
            var p=geometry.Vertices[a].Position;var q=geometry.Vertices[b].Position;
            long mid=sample(new SphericalPoint3(p.X+q.X,p.Y+q.Y,p.Z+q.Z));
            edges[i]=new(e.Id,mid,Math.Min(mid,Math.Min(vertices[a],vertices[b])),
                Math.Max(mid,Math.Max(vertices[a],vertices[b])),
                centers[Index(e.IncidentCellIds[0].Value)],centers[Index(e.IncidentCellIds[1].Value)]);
        }
        var cells=new Cell[topology.Cells.Count];
        for(int i=0;i<cells.Length;i++)
        {
            var c=topology.Cells[i];
            long min=centers[i],max=centers[i];
            foreach(var e in c.IncidentEdgeIds)
            {
                var row=edges[Index(e.Value)];min=Math.Min(min,row.MinimumSampleRaw);max=Math.Max(max,row.MaximumSampleRaw);
            }
            cells[i]=new(c.Id,centers[i],min,max);
        }
        return new(cells,edges,vertices);
    }
}
