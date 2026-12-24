namespace GlobalArena.World;

// Detached physical/presentation projection of the conserved inland
// wet-face field. The triangle is (center, bank start, bank end).
// No route permission, fog disclosure, or published mesh is implied.
public static class SuefLakeWetFaceGeometry
{
    public readonly record struct Point(decimal U,decimal V);
    public sealed record Face(long RelativeLevelSumRaw,bool Frozen,long AreaMicro,
        IReadOnlyList<Point> Polygon,SuefGeometricWater.Section Outer,
        SuefGeometricWater.Section RadialStart,SuefGeometricWater.Section RadialEnd);
    public readonly record struct Contact(StrategicEdgeId Edge,int Quarter,StrategicCellId First,
        StrategicCellId Second,SuefGeometricWater.Section Cut);
    public sealed record Reading(IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,Face> Faces,
        IReadOnlyList<Contact> Contacts);

    // Positive-depth clipping in local barycentric coordinates, rather
    // than in the display's rounded and vertically exaggerated space.
    public static IReadOnlyList<Point> Clip(long a,long b,long c,long level)
    {
        var points=new[]{new Point(0m,0m),new Point(1m,0m),new Point(0m,1m)};
        var heights=new[]{a,b,c};
        var result=new List<Point>(4);
        void Add(Point p)
        {
            if(result.Count==0||result[^1]!=p)result.Add(p);
        }
        for(int i=0;i<3;i++)
        {
            int j=(i+1)%3;
            bool wet=heights[i]<level,next=heights[j]<level;
            if(wet)Add(points[i]);
            if(wet!=next)
            {
                decimal f=((decimal)level-heights[i])/((decimal)heights[j]-heights[i]);
                Add(new(points[i].U+(points[j].U-points[i].U)*f,
                    points[i].V+(points[j].V-points[i].V)*f));
            }
        }
        if(result.Count>1&&result[0]==result[^1])result.RemoveAt(result.Count-1);
        return Array.AsReadOnly(result.ToArray());
    }

    public static decimal AreaFraction(IReadOnlyList<Point> polygon)
    {
        decimal twice=0m;
        for(int i=0;i<polygon.Count;i++)
        {
            var a=polygon[i];var b=polygon[(i+1)%polygon.Count];
            twice+=a.U*b.V-a.V*b.U;
        }
        // The entire unit reference triangle has twice-area 1.
        return Math.Abs(twice);
    }

    public static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate)
    {
        var topology=world.Topology;var geometry=world.Geometry;var relief=world.Relief;
        var wet=candidate.Support.WetFaces;
        long sea=checked(2L*world.Geography.SeaLevelRaw);
        var faces=new Dictionary<SuefRetainedLakeFringe.LakeFace,Face>();
        var contacts=new List<Contact>();
        var owners=world.Geography.Basins.Basins.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id)))
            .ToDictionary(x=>x.Node,x=>x.Basin);
        bool Owns(StrategicCellId cell,StrategicVertexId vertex,int basin)=>
            world.Geography.Graph.CornerNodes!.TryGetValue((vertex,cell),out int node)&&
            owners.TryGetValue(node,out int owner)&&owner==basin;
        long? reference=world.CalibratedAquatic?.Dimensions.NavigationDepthMicro;
        SuefGeometricWater.Section Cut(long width,long a,long b,long c,long d)=>reference is { } r?
            SuefGeometricWater.MeasureEffective(width,a,b,c,d,r):SuefGeometricWater.Measure(width,a,b,c,d);
        foreach(var p in wet.OrderBy(p=>p.Key.Cell.Value).ThenBy(p=>p.Key.Edge.Value).ThenBy(p=>p.Key.Quarter))
        {
            var k=p.Key;var row=p.Value;int q=k.Quarter;
            var edge=topology.Edges[checked((int)k.Edge.Value-1)];
            var u=geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
            var v=geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
            var center=geometry.GetCell(k.Cell).Center;
            var bank=relief.Bank(k.Edge,k.Cell);
            long a=checked(2L*relief.Center(k.Cell)),b=checked(2L*bank.At(q)),c=checked(2L*bank.At(q+1));
            long level=row.LevelSumRaw;
            long da=checked(level-a),db=checked(level-b),dc=checked(level-c);
            long full= SuefGeometricCrossing.EdgeChordMicro(u,v);
            long width=full*(q+1)/4-full*q/4;
            long radialStart=SuefGeometricCrossing.RadialRunMicro(center,u,v,q);
            long radialEnd=SuefGeometricCrossing.RadialRunMicro(center,u,v,q+1);
            bool frozen=world.Geography.Tiles[checked((int)k.Cell.Value-1)].TemperatureRaw<=
                FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw;
            faces.Add(k,new(checked(level-sea),frozen,row.AreaMicro,Clip(a,b,c,level),
                Cut(width,db,dc,db,dc),Cut(radialStart,da,db,da,db),Cut(radialEnd,da,dc,da,dc)));
            foreach(var other in edge.IncidentCellIds)
            {
                if(other.Value<=k.Cell.Value||!wet.TryGetValue(k with {Cell=other},out var far)||
                    far.Basin!=row.Basin||far.LevelSumRaw!=level)continue;
                if(!edge.IncidentVertexIds.All(vtx=>Owns(k.Cell,vtx,row.Basin)&&Owns(other,vtx,row.Basin)))continue;
                var opposite=relief.Bank(k.Edge,other);
                long f0=checked(level-2L*opposite.At(q)),f1=checked(level-2L*opposite.At(q+1));
                // Strict positive-length overlap on the two actual banks.
                if(!SuefLakeStageConnectivity.WetOverlap(level,b,c,
                    checked(2L*opposite.At(q)),checked(2L*opposite.At(q+1))))continue;
                contacts.Add(new(k.Edge,q,k.Cell,other,Cut(width,db,dc,f0,f1)));
            }
        }
        return new(new System.Collections.ObjectModel.ReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,Face>(faces),
            Array.AsReadOnly(contacts.ToArray()));
    }
}
