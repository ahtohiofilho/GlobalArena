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
    private readonly Dictionary<StrategicEdgeId,StrategicCellId[]> _incident;

    internal SuefScopedRelief(SuefPlayerMap source)
    {
        if(source.FaultReview is not null||source.Tiles.Any(t=>t.ReliefBanks.Count!=t.Boundary.Count))
            throw new ArgumentException("Require scoped bank projection.");
        Tiles=source.Tiles.ToDictionary(t=>t.State.Tile.FineStrategicCellId);
        var positions=source.PhysicalVertices.ToDictionary(v=>v.Id,v=>v.Position);
        int bankCount=source.Tiles.Sum(t=>t.ReliefBanks.Count);
        _banks=new(bankCount);
        // An edge has at most two disclosed banks. Avoid a planet-wide
        // LINQ grouping, per-group sorting and a second grouping for
        // incident cells. Preserve first encounter order for Edges and
        // ascending cell order for Incident and wall orientation.
        var pairs=new Dictionary<StrategicEdgeId,(StrategicCellId First,StrategicCellId Second,
            SuefMapReliefBank A,SuefMapReliefBank B,int Count)>(bankCount/2);
        foreach(var tile in Tiles)
            foreach(var bank in tile.Value.ReliefBanks)
            {
                var edge=bank.Edge.FineStrategicEdgeId;
                _banks.Add((tile.Key,edge),bank);
                if(!pairs.TryGetValue(edge,out var pair))
                    pairs.Add(edge,(tile.Key,default,bank,default!,1));
                else
                {
                    if(pair.Count!=1)throw new InvalidOperationException("Expected two incident disclosed banks.");
                    pairs[edge]=(pair.First,tile.Key,pair.A,bank,2);
                }
            }
        var edges=new Dictionary<StrategicEdgeId,SuefMapReliefBank[]>(pairs.Count);
        _incident=new(pairs.Count);
        var splits=new List<(StrategicEdgeId Edge,StrategicCellId First,StrategicCellId Second,
            SuefMapReliefBank A,SuefMapReliefBank B)>();
        var corners=new Dictionary<StrategicVertexId,List<long>>();
        foreach(var entry in pairs)
        {
            var p=entry.Value;
            if(p.Count==1)
            {
                edges.Add(entry.Key,new[]{p.A});
                _incident.Add(entry.Key,new[]{p.First});
                continue;
            }
            edges.Add(entry.Key,new[]{p.A,p.B});
            var first=p.First;var second=p.Second;var a=p.A;var b=p.B;
            if(first.Value>second.Value){(first,second)=(second,first);(a,b)=(b,a);}
            _incident.Add(entry.Key,new[]{first,second});
            if(a.From!=b.From||a.To!=b.To)throw new InvalidOperationException("Bank endpoints disagree.");
            if(a.RelativeHeight==b.RelativeHeight)continue;
            splits.Add((entry.Key,first,second,a,b));
            corners.TryAdd(a.From,new List<long>());
            corners.TryAdd(a.To,new List<long>());
        }
        Edges=edges;
        // Only split edges need junction levels. Gather all disclosed
        // incident heights at those endpoints, including unsplit banks.
        // BuildStrip retains the same distinct/sorted height policy.
        if(corners.Count!=0)
            foreach(var bank in _banks.Values)
            {
                if(corners.TryGetValue(bank.From,out var start))start.Add(bank.RelativeHeight.At(0));
                if(corners.TryGetValue(bank.To,out var end))end.Add(bank.RelativeHeight.At(4));
            }
        var walls=new Dictionary<StrategicEdgeId,SuefFaultWallGeometry.Wall>(splits.Count);
        foreach(var split in splits)
        {
            var a=split.A;var b=split.B;
            walls.Add(split.Edge,SuefFaultWallGeometry.BuildStrip(split.Edge,split.First,split.Second,
                positions[a.From],positions[a.To],a.RelativeHeight,b.RelativeHeight,corners[a.From],corners[a.To]));
        }
        Walls=walls;
    }
    internal StrategicCellId[] Incident(StrategicEdgeId edge)=>_incident[edge];
    internal SuefMapReliefBank Bank(StrategicCellId cell,StrategicEdgeId edge)=>_banks[(cell,edge)];

    private IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefRetainedLakeFringe.LakeStage>? _lakeFringe;
    internal IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefRetainedLakeFringe.LakeStage> LakeFringe=>
        _lakeFringe??=SuefRetainedLakeFringe.Read(Tiles.Values.Select(t=>new SuefRetainedLakeFringe.Tile(
            t.State.Tile.FineStrategicCellId,t.State.Terrain,t.RelativeElevationRaw,t.RetainedBasin,t.RelativeWaterLevelRaw,
            t.ReliefBanks.Select(b=>new SuefRetainedLakeFringe.BankRow(b.Edge.FineStrategicEdgeId,b.From,b.To,
                b.RelativeHeight,b.FromBasin,b.ToBasin)).ToArray())));
    internal static bool WetBankOverlap(double level,long a0,long a1,long b0,long b1)
        =>SuefRetainedLakeFringe.WetBankOverlap(level,a0,a1,b0,b1);
}
