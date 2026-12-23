using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Renderer input index: no prepared planet, topology, hidden-bank lookup
// or donor elevation. The same wall triangulation serves review and play.
internal sealed class SuefScopedRelief
{
    internal IReadOnlyDictionary<StrategicCellId,SuefMapTile> Tiles {get;}
    internal IReadOnlyDictionary<StrategicEdgeId,SuefFaultWallGeometry.Wall> Walls {get;}
    internal IReadOnlyDictionary<StrategicEdgeId,SuefMapReliefBank[]> Edges {get;}
    private readonly Dictionary<(StrategicCellId,StrategicEdgeId),SuefMapReliefBank> _banks;
    internal SuefScopedRelief(SuefPlayerMap source)
    {
        if(source.FaultReview is not null||source.Tiles.Any(t=>t.ReliefBanks.Count!=t.Boundary.Count))
            throw new ArgumentException("Require scoped bank projection.");
        Tiles=source.Tiles.ToDictionary(t=>t.State.Tile.FineStrategicCellId);
        var positions=source.PhysicalVertices.ToDictionary(v=>v.Id,v=>v.Position);
        _banks=Tiles.SelectMany(t=>t.Value.ReliefBanks.Select(b=>(Cell:t.Key,Bank:b)))
            .ToDictionary(x=>(x.Cell,x.Bank.Edge.FineStrategicEdgeId),x=>x.Bank);
        var groups=_banks.GroupBy(p=>p.Key.Item2).ToArray();
        Edges=groups.ToDictionary(g=>g.Key,g=>g.Select(x=>x.Value).ToArray());
        var corners=_banks.Values.SelectMany(b=>new[]{(b.From,H:b.RelativeHeight.At(0)),(b.To,H:b.RelativeHeight.At(4))})
            .ToLookup(p=>p.Item1,p=>p.H);
        var walls=new Dictionary<StrategicEdgeId,SuefFaultWallGeometry.Wall>();
        foreach(var group in groups)
        {
            var banks=group.OrderBy(p=>p.Key.Item1.Value).ToArray();
            if(banks.Length==1)continue; // no hidden opposite bank
            if(banks.Length!=2)throw new InvalidOperationException("Expected two incident disclosed banks.");
            var a=banks[0].Value;var b=banks[1].Value;
            if(a.From!=b.From||a.To!=b.To)throw new InvalidOperationException("Bank endpoints disagree.");
            if(a.RelativeHeight==b.RelativeHeight)continue;
            walls.Add(group.Key,SuefFaultWallGeometry.BuildStrip(group.Key,banks[0].Key.Item1,banks[1].Key.Item1,
                positions[a.From],positions[a.To],a.RelativeHeight,b.RelativeHeight,corners[a.From],corners[a.To]));
        }
        Walls=walls;
    }
    internal StrategicCellId[] Incident(StrategicEdgeId edge)=>_banksByEdge[edge];
    private Dictionary<StrategicEdgeId,StrategicCellId[]>? _incident;
    private Dictionary<StrategicEdgeId,StrategicCellId[]> _banksByEdge=>_incident??=
        _banks.Keys.GroupBy(k=>k.Item2).ToDictionary(g=>g.Key,g=>g.Select(k=>k.Item1).OrderBy(c=>c.Value).ToArray());
    internal SuefMapReliefBank Bank(StrategicCellId cell,StrategicEdgeId edge)=>_banks[(cell,edge)];

    // Only the disclosed physical fan is used. The stage comes from an
    // actual retained lake; the fringe is a presentation, not a new lake
    // tile, port, productive-area correction or hydrological source.
    internal readonly record struct LakeFace(StrategicCellId Cell,StrategicEdgeId Edge,int Quarter);
    internal readonly record struct LakeStage(StrategicCellId Source,int Basin,double LevelRaw,bool Frozen);
    private IReadOnlyDictionary<LakeFace,LakeStage>? _lakeFringe;
    internal IReadOnlyDictionary<LakeFace,LakeStage> LakeFringe=>_lakeFringe??=ReadLakeFringe();

    // Positive common interval on the two actual bank segments. A point
    // contact at the stage or a high opposing fault bank is not passage.
    internal static bool WetBankOverlap(double level,long a0,long a1,long b0,long b1)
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

    private IReadOnlyDictionary<LakeFace,LakeStage> ReadLakeFringe()
    {
        var result=new Dictionary<LakeFace,LakeStage>();
        var pending=new PriorityQueue<(LakeFace Face,LakeStage Stage,int Distance),(double Level,int Distance,ulong Source)>();
        bool Land(StrategicCellId id)=>SuefTerrainClassifier.Surface(Tiles[id].State.Terrain)==FoundationFineSurfaceKind.Land;
        bool Anchored(SuefMapReliefBank b,LakeStage stage)=>
            (b.FromBasin==stage.Basin&&b.RelativeHeight.At(0)<stage.LevelRaw)||
            (b.ToBasin==stage.Basin&&b.RelativeHeight.At(4)<stage.LevelRaw);
        bool InternalBank(SuefMapReliefBank b,LakeStage stage)=>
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
                t.State.Terrain is not (SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater))continue;
            var stage=new LakeStage(row.Key,basin,level,t.State.Terrain==SuefTerrainKind.FrozenWater);
            foreach(var bank in t.ReliefBanks)
                for(int q=0;q<4;q++)Across(new(row.Key,bank.Edge.FineStrategicEdgeId,q),stage,1);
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
                var next=tile.ReliefBanks.Single(b=>b.Edge.FineStrategicEdgeId!=face.Edge&&
                    (b.From==vertex||b.To==vertex));
                Push(new(face.Cell,next.Edge.FineStrategicEdgeId,next.From==vertex?0:3),stage,distance+1);
            }
            Around(face.Quarter,face.Quarter-1,bank.From);
            Around(face.Quarter+1,face.Quarter+1,bank.To);
            Across(face,stage,distance+1);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<LakeFace,LakeStage>(result);
    }

}
