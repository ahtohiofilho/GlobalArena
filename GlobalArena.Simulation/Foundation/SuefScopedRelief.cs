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

    private IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefRetainedLakeFringe.LakeStage>? _lakeFringe;
    internal IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefRetainedLakeFringe.LakeStage> LakeFringe=>
        _lakeFringe??=SuefRetainedLakeFringe.Read(Tiles.Values.Select(t=>new SuefRetainedLakeFringe.Tile(
            t.State.Tile.FineStrategicCellId,t.State.Terrain,t.RelativeElevationRaw,t.RetainedBasin,t.RelativeWaterLevelRaw,
            t.ReliefBanks.Select(b=>new SuefRetainedLakeFringe.BankRow(b.Edge.FineStrategicEdgeId,b.From,b.To,
                b.RelativeHeight,b.FromBasin,b.ToBasin)).ToArray())));
    internal static bool WetBankOverlap(double level,long a0,long a1,long b0,long b1)
        =>SuefRetainedLakeFringe.WetBankOverlap(level,a0,a1,b0,b1);
}
