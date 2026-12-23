namespace GlobalArena.World;

// Shared, conservative retained-lake fringe. The input may be the full
// physical world or a disclosed subset. This is not a new equilibrium solve.
public static class SuefRetainedLakeFringe
{
    public readonly record struct LakeFace(StrategicCellId Cell,StrategicEdgeId Edge,int Quarter);
    public readonly record struct LakeStage(StrategicCellId Source,int Basin,double LevelRaw,bool Frozen);
    public sealed record BankRow(StrategicEdgeId Edge,StrategicVertexId From,StrategicVertexId To,
        SuefFaultBankRelief.Profile RelativeHeight,int? FromBasin,int? ToBasin);
    public sealed record Tile(StrategicCellId Cell,SuefTerrainKind Terrain,long? RelativeElevationRaw,
        int? RetainedBasin,double? RelativeWaterLevelRaw,IReadOnlyList<BankRow> Banks);

    public static IReadOnlyDictionary<LakeFace,LakeStage> Read(SuefPreparedFaultWorld world)
        =>Read(world,false);

    // At spill, use the existing maximum footprint rather than the
    // previously solved lake class. Non-ocean non-lake cells remain land.
    internal static IReadOnlyDictionary<LakeFace,LakeStage> Read(SuefPreparedFaultWorld world,bool atSpill)
        =>Read(world,world.Retention,world.Soil,atSpill);

    internal static IReadOnlyDictionary<LakeFace,LakeStage> Read(SuefPreparedFaultWorld world,
        SuefTierRetentionFootprintLab.Result retention,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,bool atSpill)
    {
        var geo=world.Geography;
        var sea=geo.SeaLevelRaw;
        var retained=(atSpill?retention.Spill:retention.Retained)
            .Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var stages=atSpill?geo.Basins.Basins.ToDictionary(b=>b.Id,b=>b.LevelSumRaw):
            retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var owners=geo.Basins.Basins.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id))).ToDictionary(x=>x.Node,x=>x.Basin);
        int? Basin(StrategicCellId cell,StrategicVertexId v)=>geo.Graph.CornerNodes!.TryGetValue((v,cell),out int node)&&
            owners.TryGetValue(node,out int basin)?basin:null;
        return Read(world.Topology.Cells.Select(c=>{
            int? basin=retained.TryGetValue(c.Id,out var lake)?lake.Basin:null;
            var banks=c.IncidentEdgeIds.OrderBy(e=>e.Value).Select(id=>{
                var edge=world.Topology.Edges[checked((int)id.Value-1)];
                var u=edge.IncidentVertexIds[0];var v=edge.IncidentVertexIds[1];
                var p=world.Relief.Bank(id,c.Id);
                return new BankRow(id,u,v,new(p.At(0)-sea,p.At(1)-sea,p.At(2)-sea,p.At(3)-sea,p.At(4)-sea),
                    Basin(c.Id,u),Basin(c.Id,v));
            }).ToArray();
            var terrain=soil[checked((int)c.Id.Value-1)].Terrain;
            if(atSpill&&!geo.Ocean.Contains(c.Id))
                terrain=lake is not null?lake.Terrain:SuefTerrainKind.FrozenMountain; // land identity only
            return new Tile(c.Id,terrain,
                world.Relief.Center(c.Id)-sea,basin,basin.HasValue?stages[basin.Value]/2d-sea:null,banks);
        }));
    }

    // Positive common interval on the two actual bank segments. A point
    // contact at the stage or a high opposing fault bank is not passage.
    public static bool WetBankOverlap(double level,long a0,long a1,long b0,long b1)
    {
        double lo=0d,hi=1d;
        bool Clip(long start,long end)
        {
            double x=level-start,y=level-end;
            if(x<=0d&&y<=0d)return false;
            if(x<=0d)lo=Math.Max(lo,-x/(y-x));
            else if(y<=0d)hi=Math.Min(hi,x/(x-y));
            return lo<hi;
        }
        return Clip(a0,a1)&&Clip(b0,b1)&&lo<hi;
    }

    public static IReadOnlyDictionary<LakeFace,LakeStage> Read(IEnumerable<Tile> tiles)
    {
        var Tiles=tiles.ToDictionary(t=>t.Cell);
        var banks=Tiles.Values.SelectMany(t=>t.Banks.Select(b=>(Cell:t.Cell,Bank:b)))
            .ToDictionary(x=>(x.Cell,x.Bank.Edge),x=>x.Bank);
        var incident=banks.Keys.GroupBy(k=>k.Item2).ToDictionary(g=>g.Key,g=>g.Select(k=>k.Item1).OrderBy(c=>c.Value).ToArray());
        BankRow Bank(StrategicCellId cell,StrategicEdgeId edge)=>banks[(cell,edge)];
        StrategicCellId[] Incident(StrategicEdgeId edge)=>incident[edge];
        var result=new Dictionary<LakeFace,LakeStage>();
        var pending=new PriorityQueue<(LakeFace Face,LakeStage Stage,int Distance),(double Level,int Distance,ulong Source)>();
        bool Land(StrategicCellId id)=>SuefTerrainClassifier.Surface(Tiles[id].Terrain)==FoundationFineSurfaceKind.Land;
        bool Anchored(BankRow b,LakeStage stage)=>
            (b.FromBasin==stage.Basin&&b.RelativeHeight.At(0)<stage.LevelRaw)||
            (b.ToBasin==stage.Basin&&b.RelativeHeight.At(4)<stage.LevelRaw);
        bool InternalBank(BankRow b,LakeStage stage)=>
            b.FromBasin==stage.Basin&&b.ToBasin==stage.Basin;
        void Push(LakeFace face,LakeStage stage,int distance)
        {
            // A submerged face is not enough: it must have an anchor
            // in this actual basin. Do not flood lower downstream terrain
            // from a higher reservoir that is already spilling.
            if(!result.ContainsKey(face)&&Anchored(Bank(face.Cell,face.Edge),stage))
                pending.Enqueue((face,stage,distance),(-stage.LevelRaw,distance,stage.Source.Value));
        }
        void Across(LakeFace face,LakeStage stage,int distance)
        {
            var source=Bank(face.Cell,face.Edge);
            // Conservative full bank identity. An edge crossing a basin
            // boundary cannot certify a horizontal retained surface.
            if(!InternalBank(source,stage))return;
            var a=source.RelativeHeight;
            foreach(var other in Incident(face.Edge))
            {
                if(other==face.Cell||!Land(other))continue;
                var target=Bank(other,face.Edge);
                if(!InternalBank(target,stage))continue;
                var b=target.RelativeHeight;
                int q=face.Quarter;
                if(WetBankOverlap(stage.LevelRaw,a.At(q),a.At(q+1),b.At(q),b.At(q+1)))
                    Push(new(other,face.Edge,q),stage,distance);
            }
        }
        // Seed only from disclosed retained lakes, never from a sea-level
        // fallback or a guessed depression. The same stage can continue
        // across several land cells; there is no arbitrary one-ring limit.
        foreach(var row in Tiles.OrderBy(p=>p.Key.Value))
        {
            var t=row.Value;
            if(t.RetainedBasin is not int basin||t.RelativeWaterLevelRaw is not double level||
                t.Terrain is not (SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater))continue;
            var stage=new LakeStage(row.Key,basin,level,t.Terrain==SuefTerrainKind.FrozenWater);
            foreach(var bank in t.Banks)
                for(int q=0;q<4;q++)Across(new(row.Key,bank.Edge,q),stage,1);
        }
        while(pending.TryDequeue(out var item,out _))
        {
            var (face,stage,distance)=item;
            if(!result.TryAdd(face,stage))continue;
            var tile=Tiles[face.Cell];
            var bank=Bank(face.Cell,face.Edge);
            long center=tile.RelativeElevationRaw??throw new InvalidOperationException("Missing physical land center.");
            bool WetRadial(int sample)=>Math.Min(center,bank.RelativeHeight.At(sample))<stage.LevelRaw;
            void Around(int sample,int nextQuarter,StrategicVertexId vertex)
            {
                if(!WetRadial(sample))return;
                if(nextQuarter is >=0 and <4)
                {
                    Push(face with {Quarter=nextQuarter},stage,distance+1);
                    return;
                }
                if((vertex==bank.From?bank.FromBasin:bank.ToBasin)!=stage.Basin)return;
                var next=tile.Banks.Single(b=>b.Edge!=face.Edge&&
                    (b.From==vertex||b.To==vertex));
                Push(new(face.Cell,next.Edge,next.From==vertex?0:3),stage,distance+1);
            }
            Around(face.Quarter,face.Quarter-1,bank.From);
            Around(face.Quarter+1,face.Quarter+1,bank.To);
            Across(face,stage,distance+1);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<LakeFace,LakeStage>(result);
    }

}
