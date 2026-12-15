using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefProvincialCapitalKind { Productive, GroundLogistics, CoastalTerminal, RiverBank }

// Twice money-micro preserves exact halves even for odd-valued road
// stock. Pending funding is separate from installed surviving stock.
internal sealed record SuefProvincialCapitalAmounts(BigInteger CommissionedTwiceMicro,
    BigInteger SurvivingTwiceMicro,BigInteger PendingTwiceMicro)
{
    internal BigInteger LostTwiceMicro=>CommissionedTwiceMicro-SurvivingTwiceMicro;
    internal static SuefProvincialCapitalAmounts Share(ulong commissioned,ulong surviving,ulong pending,int halves)
    {
        if(surviving>commissioned || halves is not (1 or 2))
            throw new ArgumentException("Require valid stock and one or two half-shares.");
        return new((BigInteger)commissioned*halves,(BigInteger)surviving*halves,(BigInteger)pending*halves);
    }
    internal static SuefProvincialCapitalAmounts Sum(IEnumerable<SuefProvincialCapitalAmounts> rows)
        =>rows.Aggregate(new SuefProvincialCapitalAmounts(0,0,0),(a,b)=>new(
            a.CommissionedTwiceMicro+b.CommissionedTwiceMicro,a.SurvivingTwiceMicro+b.SurvivingTwiceMicro,
            a.PendingTwiceMicro+b.PendingTwiceMicro));
}

internal sealed record SuefProvincialCapitalShare(SuefCapitalAssetKey Asset,SuefProvincialCapitalKind Kind,
    PhysicalTacticalTileId Node,StrategicCellId? Province,SuefProvincialCapitalAmounts Amounts);
internal sealed record SuefProvincialCapitalRow(CivilizationId Owner,StrategicCellId? Province,
    SuefProvincialCapitalKind Kind,SuefProvincialCapitalAmounts Amounts);
internal sealed record SuefProvincialCapital(ulong SourceCycle,IReadOnlyList<SuefProvincialCapitalShare> Shares,
    IReadOnlyList<SuefProvincialCapitalRow> Provinces)
{
    internal static SuefProvincialCapital Capture(SuefConsecutiveEconomicSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        var publication=session.LatestAccepted;
        var provider=session.CurrentProvider;
        var geography=provider.Geography;
        var topology=geography.Surface.Source.World.PhysicalTopology;
        var commissioned=SuefSurvivingCapitalLedger.Commissioned(state.Constructions,state.ProductiveInfrastructure);
        var pending=state.Constructions.Projects.Where(p=>!p.IsActivated)
            .Select(p=>(Asset:new SuefCapitalAssetKey(p.Investor,null,p.Edge,p.SuefRiverBank),Money:p.FundedMoneyMicro))
            .Concat(state.ProductiveInfrastructure.Projects.Where(p=>!p.IsActivated)
                .Select(p=>(Asset:new SuefCapitalAssetKey(p.Investor,p.Target,null,null),Money:p.FundedMoneyMicro)))
            .GroupBy(p=>p.Asset).ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,p)=>checked(sum+p.Money)));
        var assets=commissioned.Keys.Concat(pending.Keys).Distinct().ToArray();
        if(assets.Any(a=>!a.IsValid || !state.Civilizations.Civilizations.Contains(a.Owner)) ||
            assets.GroupBy(a=>(a.Target,a.Edge,a.RiverBank)).Any(g=>g.Count()!=1) ||
            (state.SuefCapitalTracking is { } ledger &&
                (ledger.SourceCycle!=state.Revision || ledger.Entries.Any(e=>!commissioned.ContainsKey(e.Asset)))))
            throw new InvalidOperationException("Capital inventory requires valid canonical title and loss evidence.");
        // Resolve from current owner presence, otherwise only a unique
        // board. This is a snapshot, not historical market attribution.
        var boards=geography.Boards;
        var residents=state.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .GroupBy(w=>(w.Owner,w.TacticalTileId!.Value))
            .ToDictionary(g=>g.Key,g=>g.Select(w=>w.CellId).Distinct().ToArray());
        var provinces=new Dictionary<(CivilizationId,PhysicalTacticalTileId),StrategicCellId?>();
        StrategicCellId? Region(CivilizationId owner,PhysicalTacticalTileId node)
        {
            if(!provinces.TryGetValue((owner,node),out var province))
            {
                var candidates=residents.TryGetValue((owner,node),out var occupied)?occupied:
                    boards.Where(b=>b.Value.Contains(node.FineStrategicCellId)).Select(b=>b.Key).Take(2).ToArray();
                if(candidates.Any(c=>!boards.TryGetValue(c,out var board)||!board.Contains(node.FineStrategicCellId)))
                    throw new InvalidOperationException("Invalid resident province for capital attribution.");
                province=candidates.Length==1?candidates[0]:null;
                provinces.Add((owner,node),province);
            }
            return province;
        }
        bool Land(StrategicCellId id)=>geography.Surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
        var edgeIds=assets.Where(a=>a.Edge.HasValue).Select(a=>a.Edge!.Value.FineStrategicEdgeId).ToHashSet();
        var edges=topology.Edges.Where(e=>edgeIds.Contains(e.Id)).ToDictionary(e=>e.Id);
        var shares=new List<SuefProvincialCapitalShare>();
        foreach(var asset in assets.OrderBy(a=>a.Owner.Value).ThenBy(a=>a.Target?.Node.FineStrategicCellId.Value??0UL)
            .ThenBy(a=>a.Target?.Activity).ThenBy(a=>a.Target?.Mineral)
            .ThenBy(a=>a.Edge?.FineStrategicEdgeId.Value??0UL).ThenBy(a=>a.RiverBank?.Value??0UL))
        {
            ulong gross=commissioned.GetValueOrDefault(asset);
            ulong surviving=SuefCapitalRead.Surviving(state,asset,gross);
            ulong reserved=pending.GetValueOrDefault(asset);
            int start=shares.Count;
            void Add(StrategicCellId id,SuefProvincialCapitalKind kind,int halves)
            {
                if(!Land(id))throw new InvalidOperationException("Capital share requires a land anchor.");
                var node=new PhysicalTacticalTileId(topology.Parameters,id);
                shares.Add(new(asset,kind,node,Region(asset.Owner,node),
                    SuefProvincialCapitalAmounts.Share(gross,surviving,reserved,halves)));
            }
            if(asset.Target is { } target)
            {
                if(target.Node.FineGoldbergParameters!=topology.Parameters)
                    throw new InvalidOperationException("Foreign productive asset.");
                Add(target.Node.FineStrategicCellId,SuefProvincialCapitalKind.Productive,2);
            }
            else if(asset.Edge is { } edge)
            {
                if(edge.FineGoldbergParameters!=topology.Parameters || !edges.TryGetValue(edge.FineStrategicEdgeId,out var physical))
                    throw new InvalidOperationException("Foreign or unknown logistical asset.");
                var a=physical.IncidentCellIds[0];var b=physical.IncidentCellIds[1];
                if(asset.RiverBank is { } bank)
                {
                    if(!physical.IncidentCellIds.Contains(bank) || !provider.HasNavigableRiverBank(edge,bank))
                        throw new InvalidOperationException("Invalid river bank asset.");
                    Add(bank,SuefProvincialCapitalKind.RiverBank,2);
                }
                else if(Land(a)&&Land(b))
                {
                    Add(a,SuefProvincialCapitalKind.GroundLogistics,1);
                    Add(b,SuefProvincialCapitalKind.GroundLogistics,1);
                }
                else if((Land(a)&&geography.Surface.SurfaceAt(b)==FoundationFineSurfaceKind.OpenWater) ||
                    (Land(b)&&geography.Surface.SurfaceAt(a)==FoundationFineSurfaceKind.OpenWater))
                    Add(Land(a)?a:b,SuefProvincialCapitalKind.CoastalTerminal,2);
                else throw new InvalidOperationException("Invalid logistical land anchor.");
            }
            if(SuefProvincialCapitalAmounts.Sum(shares.Skip(start).Select(share=>share.Amounts))!=
                SuefProvincialCapitalAmounts.Share(gross,surviving,reserved,2))
                throw new InvalidOperationException("Provincial capital shares did not conserve the asset.");
        }
        var rows=shares.GroupBy(s=>(s.Asset.Owner,s.Province,s.Kind))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Province?.Value??0UL).ThenBy(g=>g.Key.Kind)
            .Select(g=>new SuefProvincialCapitalRow(g.Key.Owner,g.Key.Province,g.Key.Kind,
                SuefProvincialCapitalAmounts.Sum(g.Select(s=>s.Amounts)))).ToArray();
        if(!ReferenceEquals(state,session.Current) || !ReferenceEquals(publication,session.LatestAccepted))
            throw new InvalidOperationException("Opening changed during provincial capital capture.");
        return new(state.Revision,shares.AsReadOnly(),Array.AsReadOnly(rows));
    }
}
