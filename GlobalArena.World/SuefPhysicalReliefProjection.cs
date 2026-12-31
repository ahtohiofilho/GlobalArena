namespace GlobalArena.World;

/// <summary>
/// Detached generation-time physical readings from one procedural field.
/// Angles are spherical radians, heights are the existing raw index;
/// neither is a real-world distance in metres. No movement or production law.
/// </summary>
public sealed class SuefPhysicalReliefProjection
{
    public sealed record Tile(StrategicCellId Id,long CenterRaw,long MinimumSampleRaw,long MaximumSampleRaw,
        double MeanRadialGradientRaw,double MaximumRadialGradientRaw)
    {
        public long ReliefRaw=>MaximumSampleRaw-MinimumSampleRaw;
    }

    // A two-leg profile from the first center via an interior edge sample
    // to the second center. This is not an optimized continuous route.
    public sealed record Crossing(long HeightRaw,double FirstLegRadians,double SecondLegRadians,
        long FirstLegDeltaRaw,long SecondLegDeltaRaw)
    {
        public long ForwardAscentRaw=>Math.Max(0L,FirstLegDeltaRaw)+Math.Max(0L,SecondLegDeltaRaw);
        public long ReverseAscentRaw=>Math.Max(0L,-FirstLegDeltaRaw)+Math.Max(0L,-SecondLegDeltaRaw);
        public long VerticalVariationRaw=>ForwardAscentRaw+ReverseAscentRaw;
        public double MaximumGradientRaw=>Math.Max(Math.Abs(FirstLegDeltaRaw)/FirstLegRadians,
            Math.Abs(SecondLegDeltaRaw)/SecondLegRadians);
        public double PathRadians=>FirstLegRadians+SecondLegRadians;
    }

    public sealed record Boundary(StrategicEdgeId Id,StrategicCellId First,StrategicCellId Second,
        long FirstCenterRaw,long SecondCenterRaw,long MinimumSampleRaw,long MaximumSampleRaw,
        Crossing Quarter,Crossing Midpoint,Crossing ThreeQuarter)
    {
        public long CenterDeltaRaw=>SecondCenterRaw-FirstCenterRaw;
        // Symmetric two-leg variation through the easiest of the three
        // measured crossings. A ridge or valley between equal centers
        // still contributes resistance. Not an optimized continuous path.
        public long MinimumSampledVariationRaw=>Math.Min(Quarter.VerticalVariationRaw,
            Math.Min(Midpoint.VerticalVariationRaw,ThreeQuarter.VerticalVariationRaw));
        public long MinimumSampledApproachRaw(StrategicCellId bank)
            =>bank==First?Math.Min(Math.Abs(Quarter.FirstLegDeltaRaw),Math.Min(Math.Abs(Midpoint.FirstLegDeltaRaw),Math.Abs(ThreeQuarter.FirstLegDeltaRaw))):
              bank==Second?Math.Min(Math.Abs(Quarter.SecondLegDeltaRaw),Math.Min(Math.Abs(Midpoint.SecondLegDeltaRaw),Math.Abs(ThreeQuarter.SecondLegDeltaRaw))):
              throw new ArgumentOutOfRangeException(nameof(bank));
        // Separate measured geometry from the later cost/route decision.
        public long MinimumSampledForwardAscentRaw=>Math.Min(Quarter.ForwardAscentRaw,
            Math.Min(Midpoint.ForwardAscentRaw,ThreeQuarter.ForwardAscentRaw));
        public long MinimumSampledReverseAscentRaw=>Math.Min(Quarter.ReverseAscentRaw,
            Math.Min(Midpoint.ReverseAscentRaw,ThreeQuarter.ReverseAscentRaw));
    }

    public IReadOnlyList<Tile> Tiles {get;}
    public IReadOnlyList<Boundary> Boundaries {get;}
    public IReadOnlyList<long> VertexElevationRaw {get;}
    public IReadOnlyList<SuefOutletIncision>? OutletIncisions {get;}

    private SuefPhysicalReliefProjection(Tile[] tiles,Boundary[] boundaries,IReadOnlyList<long> vertices,IReadOnlyList<SuefOutletIncision>? outletIncisions)
    {
        Tiles=Array.AsReadOnly(tiles);Boundaries=Array.AsReadOnly(boundaries);VertexElevationRaw=vertices;
        OutletIncisions=outletIncisions is null?null:Array.AsReadOnly(outletIncisions.ToArray());
    }

    public static SuefPhysicalReliefProjection GenerateForAudit(StrategicTopology topology,ulong seed,
        double macroWeight=1.5,double mediumWeight=2.0,double microWeight=3.0)
    {
        ArgumentNullException.ThrowIfNull(topology);
        var geometry=StrategicSphericalGeometryGenerator.Generate(topology);
        var sample=TacticalIndependentScaleGenerator.CreateSampler(macroWeight,mediumWeight,microWeight,seed,true,true);
        return Sample(topology,geometry,sample);
    }

    internal static SuefPhysicalReliefProjection Sample(StrategicTopology topology,StrategicSphericalGeometry geometry,Func<SphericalPoint3,long> sample,IReadOnlyList<SuefOutletIncision>? outletIncisions=null,IReadOnlyList<long>? sampledCenters=null)
    {
        var shared=SuefSharedElevationField.Sample(topology,geometry,sample,sampledCenters);
        int I(ulong id)=>checked((int)id-1);
        static double Angle(SphericalPoint3 a,SphericalPoint3 b)=>Math.Acos(Math.Clamp(a.X*b.X+a.Y*b.Y+a.Z*b.Z,-1.0,1.0));
        static SphericalPoint3 Blend(SphericalPoint3 a,SphericalPoint3 b,double t)
            =>new((1-t)*a.X+t*b.X,(1-t)*a.Y+t*b.Y,(1-t)*a.Z+t*b.Z);
        var boundaries=new Boundary[topology.Edges.Count];
        for(int i=0;i<boundaries.Length;i++)
        {
            var e=topology.Edges[i];var row=shared.Edges[i];
            var a=geometry.Cells[I(e.IncidentCellIds[0].Value)].Center;
            var b=geometry.Cells[I(e.IncidentCellIds[1].Value)].Center;
            var p=geometry.Vertices[I(e.IncidentVertexIds[0].Value)].Position;
            var q=geometry.Vertices[I(e.IncidentVertexIds[1].Value)].Position;
            Crossing At(SphericalPoint3 point,long h)
            {
                double first=Angle(a,point),second=Angle(point,b);
                if(first<=0||second<=0)throw new InvalidOperationException("Degenerate crossing profile.");
                return new(h,first,second,h-row.FirstCellRaw,row.SecondCellRaw-h);
            }
            var left=Blend(p,q,0.25);var right=Blend(p,q,0.75);
            var quarter=At(left,sample(left));var mid=At(new(p.X+q.X,p.Y+q.Y,p.Z+q.Z),row.MidpointRaw);
            var threeQuarter=At(right,sample(right));
            long min=Math.Min(row.MinimumSampleRaw,Math.Min(quarter.HeightRaw,threeQuarter.HeightRaw));
            long max=Math.Max(row.MaximumSampleRaw,Math.Max(quarter.HeightRaw,threeQuarter.HeightRaw));
            boundaries[i]=new(e.Id,e.IncidentCellIds[0],e.IncidentCellIds[1],row.FirstCellRaw,row.SecondCellRaw,
                min,max,quarter,mid,threeQuarter);
        }
        var tiles=new Tile[topology.Cells.Count];
        for(int i=0;i<tiles.Length;i++)
        {
            var c=topology.Cells[i];var center=geometry.Cells[i].Center;long height=shared.Cells[i].CenterRaw;
            long min=height,max=height;double sum=0,maximum=0;int count=0;
            void Observe(SphericalPoint3 p,long h)
            {
                double distance=Angle(center,p);
                if(distance<=0)throw new InvalidOperationException("Degenerate radial relief sample.");
                double gradient=Math.Abs(h-height)/distance;
                sum+=gradient;maximum=Math.Max(maximum,gradient);count++;
                min=Math.Min(min,h);max=Math.Max(max,h);
            }
            foreach(var v in c.IncidentVertexIds)
                Observe(geometry.Vertices[I(v.Value)].Position,shared.VertexElevationRaw[I(v.Value)]);
            foreach(var edgeId in c.IncidentEdgeIds)
            {
                var e=topology.Edges[I(edgeId.Value)];var row=boundaries[I(edgeId.Value)];
                var p=geometry.Vertices[I(e.IncidentVertexIds[0].Value)].Position;
                var q=geometry.Vertices[I(e.IncidentVertexIds[1].Value)].Position;
                Observe(Blend(p,q,0.25),row.Quarter.HeightRaw);
                Observe(new(p.X+q.X,p.Y+q.Y,p.Z+q.Z),row.Midpoint.HeightRaw);
                Observe(Blend(p,q,0.75),row.ThreeQuarter.HeightRaw);
            }
            tiles[i]=new(c.Id,height,min,max,sum/count,maximum);
        }
        return new(tiles,boundaries,shared.VertexElevationRaw,outletIncisions);
    }

    // The original field already contains every sample needed by the
    // erosion pass. Transform those exact heights at the same spherical
    // positions; rebuild only readings whose inputs changed.
    internal SuefPhysicalReliefProjection ApplyIncisions(StrategicTopology topology,
        StrategicSphericalGeometry geometry,IReadOnlyList<SuefOutletIncision> cuts)
    {
        var transform=SuefHydrographicMaturation.CreateHeightTransform(topology,geometry,cuts);
        int I(ulong id)=>checked((int)id-1);
        static double Angle(SphericalPoint3 a,SphericalPoint3 b)=>Math.Acos(Math.Clamp(a.X*b.X+a.Y*b.Y+a.Z*b.Z,-1.0,1.0));
        static SphericalPoint3 Blend(SphericalPoint3 a,SphericalPoint3 b,double t)
            =>new((1-t)*a.X+t*b.X,(1-t)*a.Y+t*b.Y,(1-t)*a.Z+t*b.Z);
        var centers=new long[Tiles.Count];
        var vertices=new long[VertexElevationRaw.Count];
        var dirtyTiles=new bool[Tiles.Count];
        for(int i=0;i<centers.Length;i++)
        {
            centers[i]=transform(geometry.Cells[i].Center,Tiles[i].CenterRaw);
            dirtyTiles[i]=centers[i]!=Tiles[i].CenterRaw;
        }
        for(int i=0;i<vertices.Length;i++)
        {
            vertices[i]=transform(geometry.Vertices[i].Position,VertexElevationRaw[i]);
            if(vertices[i]!=VertexElevationRaw[i])
                foreach(var id in topology.Vertices[i].IncidentCellIds)dirtyTiles[I(id.Value)]=true;
        }
        var boundaries=Boundaries.ToArray();
        for(int i=0;i<boundaries.Length;i++)
        {
            var e=topology.Edges[i];var old=Boundaries[i];
            int a=I(e.IncidentCellIds[0].Value),b=I(e.IncidentCellIds[1].Value);
            int v=I(e.IncidentVertexIds[0].Value),w=I(e.IncidentVertexIds[1].Value);
            var p=geometry.Vertices[v].Position;var q=geometry.Vertices[w].Position;
            long left=transform(Blend(p,q,0.25),old.Quarter.HeightRaw);
            long mid=transform(new(p.X+q.X,p.Y+q.Y,p.Z+q.Z),old.Midpoint.HeightRaw);
            long right=transform(Blend(p,q,0.75),old.ThreeQuarter.HeightRaw);
            bool changedSamples=left!=old.Quarter.HeightRaw||mid!=old.Midpoint.HeightRaw||
                right!=old.ThreeQuarter.HeightRaw||vertices[v]!=VertexElevationRaw[v]||vertices[w]!=VertexElevationRaw[w];
            if(changedSamples)dirtyTiles[a]=dirtyTiles[b]=true;
            if(!changedSamples&&centers[a]==old.FirstCenterRaw&&centers[b]==old.SecondCenterRaw)continue;
            Crossing At(Crossing original,long h)=>new(h,original.FirstLegRadians,original.SecondLegRadians,
                h-centers[a],centers[b]-h);
            long min=Math.Min(Math.Min(vertices[v],vertices[w]),Math.Min(mid,Math.Min(left,right)));
            long max=Math.Max(Math.Max(vertices[v],vertices[w]),Math.Max(mid,Math.Max(left,right)));
            boundaries[i]=new(e.Id,e.IncidentCellIds[0],e.IncidentCellIds[1],centers[a],centers[b],min,max,
                At(old.Quarter,left),At(old.Midpoint,mid),At(old.ThreeQuarter,right));
        }
        var tiles=Tiles.ToArray();
        for(int i=0;i<tiles.Length;i++)
        {
            if(!dirtyTiles[i])continue;
            var c=topology.Cells[i];var center=geometry.Cells[i].Center;long height=centers[i];
            long min=height,max=height;double sum=0,maximum=0;int count=0;
            void Observe(SphericalPoint3 p,long h)
            {
                double distance=Angle(center,p);
                if(distance<=0)throw new InvalidOperationException("Degenerate radial relief sample.");
                double gradient=Math.Abs(h-height)/distance;
                sum+=gradient;maximum=Math.Max(maximum,gradient);count++;
                min=Math.Min(min,h);max=Math.Max(max,h);
            }
            foreach(var v in c.IncidentVertexIds)
                Observe(geometry.Vertices[I(v.Value)].Position,vertices[I(v.Value)]);
            foreach(var edgeId in c.IncidentEdgeIds)
            {
                var e=topology.Edges[I(edgeId.Value)];var row=boundaries[I(edgeId.Value)];
                var p=geometry.Vertices[I(e.IncidentVertexIds[0].Value)].Position;
                var q=geometry.Vertices[I(e.IncidentVertexIds[1].Value)].Position;
                Observe(Blend(p,q,0.25),row.Quarter.HeightRaw);
                Observe(new(p.X+q.X,p.Y+q.Y,p.Z+q.Z),row.Midpoint.HeightRaw);
                Observe(Blend(p,q,0.75),row.ThreeQuarter.HeightRaw);
            }
            tiles[i]=new(c.Id,height,min,max,sum/count,maximum);
        }
        return new(tiles,boundaries,Array.AsReadOnly(vertices),cuts);
    }
}
