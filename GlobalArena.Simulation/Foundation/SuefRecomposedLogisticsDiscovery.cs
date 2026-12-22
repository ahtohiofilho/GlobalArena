using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed partial class SuefRecomposedFirstPublication
{
    // Site identity is edge plus optional bank, NOT just the edge.
    // Only locally resident labor and known endpoints can nominate work.
    // Admission is still repeated by the native finalist and calendar.
    internal SuefTileLogisticsInvestmentNomination[] DiscoverLogisticsFinalists(
        CivilizationId owner,ulong moneyMicro,BigInteger minimumCashScaled)
    {
        if(!State.Civilizations.Civilizations.Contains(owner)||minimumCashScaled.Sign<0)
            throw new ArgumentException("Require actual owner and nonnegative reserve.");
        if(moneyMicro==0UL||_provider.ConstructionRate is not { } rate||moneyMicro>rate||
            !State.Treasury.HasClosedEconomicCycle||
            State.Treasury.Get(owner).CashScaled-GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro)<minimumCashScaled)
            return Array.Empty<SuefTileLogisticsInvestmentNomination>();

        var topology=_provider.World.Topology;
        var known=_accepted.Knowledge(owner).KnownTiles.Select(n=>n.FineStrategicCellId).ToHashSet();
        var crossings=_accepted.KnownLand(owner).Crossings.Select(c=>c.Edge).ToHashSet();
        var projects=State.Constructions.Projects.ToLookup(p=>(p.Edge,p.SuefRiverBank));
        var candidates=new Dictionary<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank),PhysicalWorkerRuntimeRecord>();
        BigInteger H(PhysicalWorkerRuntimeRecord w)=>State.HumanEfficiency is {AppliesToProduction:true} h?
            h.ReadProductionEfficiency(w,State.Treasury.LastSettledEconomicCycleOrdinal):FoundationTileProductivityLaw.Whole;
        foreach(var group in State.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .GroupBy(w=>w.TacticalTileId!.Value))
        {
            if(group.Any(w=>w.Owner!=owner||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))continue;
            var node=group.Key;
            var land=node.FineStrategicCellId;
            if(!known.Contains(land)||_provider.World.SurfaceAt(land)!=FoundationFineSurfaceKind.Land)continue;
            var builder=group.OrderBy(H).ThenBy(w=>w.Id.Value).First();
            foreach(var edgeId in topology.Cells[checked((int)land.Value-1)].IncidentEdgeIds)
            {
                var ends=topology.Edges[checked((int)edgeId.Value-1)].IncidentCellIds;
                var other=ends.Single(c=>c!=land);
                if(!known.Contains(other))continue;
                var edge=new PhysicalTacticalEdgeId(topology.Parameters,edgeId);
                if(!_provider.Logistics.HasFinanceableEdge(edge))continue;
                var surface=_provider.World.SurfaceAt(other);
                if(surface==FoundationFineSurfaceKind.OpenWater||crossings.Contains(edge))
                    Add(edge,null,builder);
                if(crossings.Contains(edge)&&_provider.Logistics.HasNavigableRiverBank(edge,land))
                    Add(edge,land,builder);
            }
        }

        void Add(PhysicalTacticalEdgeId edge,StrategicCellId? bank,PhysicalWorkerRuntimeRecord builder)
        {
            var key=(edge,bank);
            var existing=projects[key];
            if(existing.Any(p=>!p.IsActivated||p.Investor!=owner))return;
            BigInteger commissioned=existing.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro);
            if(commissioned+moneyMicro>ulong.MaxValue)return;
            if(candidates.TryGetValue(key,out var incumbent))
            {
                int order=H(builder).CompareTo(H(incumbent));
                if(order>0||(order==0&&builder.Id.Value>=incumbent.Id.Value))return;
            }
            candidates[key]=builder;
        }
        return candidates.OrderBy(p=>p.Key.Edge.FineStrategicEdgeId.Value)
            .ThenBy(p=>p.Key.Bank?.Value??0UL)
            .Select(p=>new SuefTileLogisticsInvestmentNomination(
                new SuefEdgeFundingOrder(owner,p.Key.Edge,moneyMicro){RiverBank=p.Key.Bank},p.Value.Id)).ToArray();
    }
}
