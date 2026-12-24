namespace GlobalArena.World;

// Detached hydraulic replay from the same candidate balance, soil and
// inland wet faces. No new route, water tile, or vessel admission.
public static class SuefLakeHydraulicReplay
{
    public sealed record Terminal(int Link,StrategicEdgeId Edge,StrategicVertexId Vertex,
        StrategicCellId Receiver,long LevelSumRaw,bool Ocean,bool NominalLand,bool Frozen,
        SuefRiverMouthApproach.Reading Approach);
    public sealed record BankContact(int Link,StrategicEdgeId Edge,StrategicCellId Bank,int Basin,
        decimal FirstWetFraction);
    public sealed record Reading(IReadOnlyDictionary<int,SuefRiverHydraulicGeometry.Reading> Rivers,
        SuefRiverTransverseGeometry.Reading? Sections,IReadOnlyList<Terminal> Terminals,
        IReadOnlyList<BankContact> InlandBankContacts,int MissingReceiver,int AmbiguousReceiver,int NoPositiveWater);

    public static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate)
    {
        var topology=world.Topology;var geo=world.Geography;var graph=geo.Graph;
        var corners=graph.CornerNodes!;
        var rivers=candidate.Consumers.Rivers;var retention=candidate.Consumers.Retention;
        var soil=candidate.Consumers.Soil;var wet=candidate.Support.WetFaces;
        var modeled=candidate.Connectivity.Select(r=>r.Basin).ToHashSet();
        var nominal=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var stages=retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var owners=geo.Basins.Basins.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id)))
            .ToDictionary(x=>x.Node,x=>x.Basin);
        var seaContacts=retention.Balance.Flows.Where(f=>f.Raw>0&&graph.Links[f.Link].SeaContact)
            .Select(f=>f.From).ToHashSet();
        var terminals=new List<Terminal>();var contacts=new List<BankContact>();
        int missing=0,ambiguous=0,dry=0;
        StrategicEdge Edge(StrategicEdgeId id)=>topology.Edges[checked((int)id.Value-1)];
        bool Frozen(StrategicCellId cell)=>geo.Tiles[checked((int)cell.Value-1)].TemperatureRaw<=
            FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw;
        bool Land(StrategicCellId cell)=>SuefTerrainClassifier.Surface(soil[checked((int)cell.Value-1)].Terrain)==
            FoundationFineSurfaceKind.Land;
        bool Tier(StrategicCellId cell,StrategicVertexId vertex,int node)=>
            corners.TryGetValue((vertex,cell),out int actual)&&actual==node;

        foreach(var reach in rivers.Rivers.OrderBy(r=>r.Flow.Link))
        {
            var flow=reach.Flow;var link=graph.Links[flow.Link];var edge=Edge(reach.Edge!.Value);
            var from=graph.Nodes[flow.From];var to=graph.Nodes[flow.To];
            bool forward=from.Vertex==edge.IncidentVertexIds[0];
            // Witness the first positive-depth interval on each actually
            // occupied longitudinal bank. This is not yet a new river
            // termination rule; do not follow the channel into lake water.
            foreach(var cell in edge.IncidentCellIds.Where(c=>!link.Bank.HasValue||link.Bank.Value==c))
            {
                if(!Tier(cell,from.Vertex,flow.From)||!Tier(cell,to.Vertex,flow.To))continue;
                var bank=world.Relief.Bank(edge.Id,cell);
                for(int step=0;step<4;step++)
                {
                    int q=forward?step:3-step;
                    if(!wet.TryGetValue(new(cell,edge.Id,q),out var row))continue;
                    long a=checked(row.LevelSumRaw-2L*bank.At(forward?q:q+1));
                    long b=checked(row.LevelSumRaw-2L*bank.At(forward?q+1:q));
                    if(a<=0&&b<=0)continue;
                    decimal start=a>=0?0m:-(decimal)a/((decimal)b-a);
                    contacts.Add(new(flow.Link,edge.Id,cell,row.Basin,(step+start)/4m));
                    break;
                }
            }

            bool ocean=to.Coast||seaContacts.Contains(flow.To);
            var mouth=rivers.Mouths[flow.Link];
            bool lake=mouth.Lake&&mouth.Link==flow.Link;
            if(!ocean&&!lake)continue;
            if(!to.Vertex.IsValid){missing++;continue;}
            var receivers=new List<Terminal>();
            bool candidateReceiver=false;
            foreach(var cell in topology.Vertices[checked((int)to.Vertex.Value-1)].IncidentCellIds)
            {
                if(!Tier(cell,to.Vertex,flow.To)||geo.Ocean.Contains(cell)!=ocean)continue;
                long level;
                if(ocean)level=checked(2L*geo.SeaLevelRaw);
                else if(nominal.TryGetValue(cell,out var retained)&&!modeled.Contains(retained.Basin))
                    level=stages[retained.Basin]; // legacy-only basin
                else
                {
                    // The shared field, not nominal land/water, admits
                    // the radial receiver. Require the node's own basin.
                    if(!owners.TryGetValue(flow.To,out int basin)||!modeled.Contains(basin))continue;
                    var radial=topology.Cells[checked((int)cell.Value-1)].IncidentEdgeIds.Select(Edge)
                        .Where(e=>e.IncidentVertexIds.Contains(to.Vertex))
                        .Select(e=>new SuefRetainedLakeFringe.LakeFace(cell,e.Id,
                            e.IncidentVertexIds[0]==to.Vertex?0:3));
                    if(!radial.Any(k=>wet.TryGetValue(k,out var row)&&row.Basin==basin))continue;
                    level=stages[basin];
                }
                candidateReceiver=true;
                var approach=SuefRiverMouthApproach.ReadAtStage(world,cell,to.Vertex,level);
                if(!approach.HasPositiveWater)continue;
                receivers.Add(new(flow.Link,edge.Id,to.Vertex,cell,level,ocean,Land(cell),Frozen(cell),approach));
            }
            if(receivers.Count==0){if(candidateReceiver)dry++;else missing++;continue;}
            if(receivers.Count>1){ambiguous++;continue;}
            terminals.Add(receivers[0]);
        }
        var longitudinal=SuefRiverHydraulicGeometry.Read(topology,world.Geometry,geo,rivers);
        var sections=world.CalibratedAquatic is { } calibration?
            SuefRiverTransverseGeometry.Read(world,calibration.Dimensions,rivers,soil):null;
        return new(longitudinal,sections,terminals.AsReadOnly(),contacts.AsReadOnly(),missing,ambiguous,dry);
    }
}
