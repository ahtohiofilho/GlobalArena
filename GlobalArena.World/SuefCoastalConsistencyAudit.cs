namespace GlobalArena.World;

// Detached audit only. Start from the nominal ocean's displayed wet
// faces and follow exactly the existing planar terrain's wet passages.
// No global face graph, new water source, or change to world identity.
public static class SuefCoastalConsistencyAudit
{
    public sealed record Reading(IReadOnlySet<SuefRetainedLakeFringe.LakeFace> Reached,
        IReadOnlyDictionary<StrategicCellId,long> LandAreaMicro,int NonLandFaces,
        int LakeOverlapFaces,int SeedFaces,long MaximumLandDepthRaw);

    // Reuse the existing barycentric clipper and actual bank heights.
    // The new sparse field is limited to nominal land; existing nominal
    // water locations and their hydraulic inventories remain unchanged.
    public static IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>
        ProjectLand(SuefPreparedFaultWorld world)
    {
        var audit=Read(world);
        long sea=checked(2L*world.Geography.SeaLevelRaw);
        var result=new Dictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>();
        long? reference=world.CalibratedAquatic?.Dimensions.NavigationDepthMicro;
        SuefGeometricWater.Section Cut(long run,long a,long b)=>reference is { } depth?
            SuefGeometricWater.MeasureEffective(run,a,b,depth):SuefGeometricWater.Measure(run,a,b);
        foreach(var group in audit.Reached.Where(k=>audit.LandAreaMicro.ContainsKey(k.Cell))
            .GroupBy(k=>k.Cell).OrderBy(g=>g.Key.Value))
        {
            var cell=group.Key;
            var weights=SuefGeometricProductiveArea.FaceAreaWeights(world.Topology,world.Geometry,cell);
            var center=world.Geometry.GetCell(cell).Center;
            bool frozen=world.Geography.Tiles[checked((int)cell.Value-1)].TemperatureRaw<=
                FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw;
            foreach(var k in group.OrderBy(k=>k.Edge.Value).ThenBy(k=>k.Quarter))
            {
                var edge=world.Topology.Edges[checked((int)k.Edge.Value-1)];
                var u=world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
                var v=world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
                var p=world.Relief.Bank(k.Edge,cell);int q=k.Quarter;
                long a=checked(2L*world.Relief.Center(cell)),b=checked(2L*p.At(q)),c=checked(2L*p.At(q+1));
                long da=checked(sea-a),db=checked(sea-b),dc=checked(sea-c);
                long width=SuefGeometricCrossing.EdgeChordMicro(u,v);
                long area=new SuefLakeFaceHypsometry.Face(a,b,c,weights[k.Edge][q]).AreaAt(sea);
                result.Add(k,new(0L,frozen,area,SuefLakeWetFaceGeometry.Clip(a,b,c,sea),
                    Cut(width*(q+1)/4-width*q/4,db,dc),
                    Cut(SuefGeometricCrossing.RadialRunMicro(center,u,v,q),da,db),
                    Cut(SuefGeometricCrossing.RadialRunMicro(center,u,v,q+1),da,dc)));
            }
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,
            SuefLakeWetFaceGeometry.Face>(result);
    }

    public static Reading Read(SuefPreparedFaultWorld world)
    {
        var topology=world.Topology;var relief=world.Relief;
        var ocean=world.Geography.Ocean;long level=world.Geography.SeaLevelRaw;
        var reached=new HashSet<SuefRetainedLakeFringe.LakeFace>();
        var queue=new Queue<SuefRetainedLakeFringe.LakeFace>();
        StrategicEdge Edge(StrategicEdgeId id)=>topology.Edges[checked((int)id.Value-1)];
        StrategicCell Cell(StrategicCellId id)=>topology.Cells[checked((int)id.Value-1)];
        void Admit(SuefRetainedLakeFringe.LakeFace key)
        {
            if(!ocean.Contains(key.Cell)&&reached.Add(key))queue.Enqueue(key);
        }
        bool Across(StrategicEdgeId edge,StrategicCellId a,StrategicCellId b,int q)
        {
            var p=relief.Bank(edge,a);var r=relief.Bank(edge,b);
            return SuefLakeStageConnectivity.WetOverlap(level,p.At(q),p.At(q+1),r.At(q),r.At(q+1));
        }

        foreach(var e in topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(ocean.Contains(a)==ocean.Contains(b))continue;
            var dry=ocean.Contains(a)?b:a;
            for(int q=0;q<4;q++)
                if(Across(e.Id,a,b,q))Admit(new(dry,e.Id,q));
        }
        int seeds=reached.Count;
        while(queue.TryDequeue(out var k))
        {
            var edge=Edge(k.Edge);var p=relief.Bank(k.Edge,k.Cell);
            long center=relief.Center(k.Cell);
            int q=k.Quarter;
            var other=edge.IncidentCellIds[0]==k.Cell?edge.IncidentCellIds[1]:edge.IncidentCellIds[0];
            if(!ocean.Contains(other)&&Across(k.Edge,k.Cell,other,q))Admit(k with {Cell=other});
            if(q>0&&(center<level||p.At(q)<level))Admit(k with {Quarter=q-1});
            if(q<3&&(center<level||p.At(q+1)<level))Admit(k with {Quarter=q+1});
            void Around(int endpoint)
            {
                var vertex=edge.IncidentVertexIds[endpoint];
                foreach(var eid in Cell(k.Cell).IncidentEdgeIds)
                {
                    if(eid==k.Edge)continue;
                    var e=Edge(eid);
                    int index=e.IncidentVertexIds[0]==vertex?0:e.IncidentVertexIds[1]==vertex?4:-1;
                    if(index<0)continue;
                    var far=relief.Bank(eid,k.Cell);
                    if(SuefLakeStageConnectivity.WetOverlap(level,center,p.At(endpoint*4),center,far.At(index)))
                        Admit(new(k.Cell,eid,index==0?0:3));
                }
            }
            if(q==0)Around(0);
            if(q==3)Around(1);
        }
        var areas=new Dictionary<StrategicCellId,long>();
        int nonLand=0,overlap=0;long maximum=0;
        var lakes=world.ConservedLakes?.WetGeometry.Faces;
        foreach(var group in reached.GroupBy(k=>k.Cell))
        {
            if(world.SurfaceAt(group.Key)!=FoundationFineSurfaceKind.Land)
            {
                nonLand+=group.Count();continue;
            }
            var weights=SuefGeometricProductiveArea.FaceAreaWeights(topology,world.Geometry,group.Key);
            long sum=0;
            foreach(var k in group)
            {
                var p=relief.Bank(k.Edge,k.Cell);
                long a=relief.Center(k.Cell),b=p.At(k.Quarter),c=p.At(k.Quarter+1);
                long floor=Math.Min(a,Math.Min(b,c));
                if(floor>=level)throw new InvalidOperationException("Sea reach admitted a dry face.");
                maximum=Math.Max(maximum,checked(level-floor));
                if(lakes?.ContainsKey(k)==true)overlap++;
                sum+=weights[k.Edge][k.Quarter]*(long)SuefGeometricProductiveArea.WetAreaMicro(a,b,c,level)/1_000_000L;
            }
            areas.Add(group.Key,sum);
        }
        return new(reached,new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId,long>(areas),
            nonLand,overlap,seeds,maximum);
    }
}
