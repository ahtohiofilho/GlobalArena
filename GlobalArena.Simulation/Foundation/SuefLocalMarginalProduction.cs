using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Cheap local physical comparison, not a market forecast. Freeze the
// opening's stationary resident workforce, installed stock and prior H.
// No world fork, route search, market clearing or hypothetical cash.
internal static class SuefLocalMarginalProduction
{
    internal sealed record Goods(CommodityId Item,BigInteger Before,BigInteger After,
        BigInteger? ObservedGrossDeltaNumerator,BigInteger? ObservedGrossDeltaDenominator)
    {
        internal BigInteger Delta=>After-Before;
    }
    internal sealed record Alternative(SuefWorkerContextChoice Choice,BigInteger PressureNumerator,
        IReadOnlyList<Goods> Goods,IReadOnlyList<SuefLevelTerritorialClaimAudit.WorkerOutput> Workers);
    internal sealed record Reading(WorldStateHash Opening,PhysicalTacticalTileId Node,
        BigInteger PressureDenominator,BigInteger BaselinePressureNumerator,
        IReadOnlyList<SuefLevelTerritorialClaimAudit.WorkerOutput> Baseline,
        IReadOnlyList<Alternative> Alternatives);

    internal static Reading Compare(SuefProvinceStationaryPublication opening,SuefRecomposedCalendarProvider provider,
        CivilizationId owner,PhysicalWorkerId worker,IEnumerable<SuefWorkerContextChoice> alternatives)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(alternatives);
        if(!provider.ContinuousTerritorialExperiment||opening.State.WorldBinding!=provider.Binding||
            !opening.Specialization.MultipleTargets)
            throw new ArgumentException("Require bound experimental session.");
        var state=opening.State;
        var choices=alternatives.Take(SuefMarginalActionOracle.MaximumAlternatives+1).ToArray();
        if(choices.Length==0||choices.Length>SuefMarginalActionOracle.MaximumAlternatives||
            choices.Distinct().Count()!=choices.Length)
            throw new ArgumentException("Require bounded distinct alternatives.");
        var person=state.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(person?.TacticalTileId is not { } node)
            throw new ArgumentException("Require owned worker on a physical tile.");
        var allowed=opening.WorkerContextChoices(owner,worker);
        if(choices.Any(c=>c is null||c.Action!=SuefWorkerContextAction.Produce||c.Worker!=worker||
            c.Target.Node!=node||!allowed.Contains(c)||!c.Affordable))
            throw new ArgumentException("Require current local Produce choices.");
        var residents=state.Workers.Workers.Where(w=>w.TacticalTileId==node).ToArray();
        var projects=state.ProductiveInfrastructure.Projects.Where(p=>p.Target.Node==node).ToArray();
        // Do not inspect or return foreign productive details. Until a
        // disclosure-safe model exists, mixed-title or moving residents
        // are outside this first frozen-site evaluator.
        if(residents.Any(w=>w.Owner!=owner||
            w.Activity is not (PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing))||
            projects.Any(p=>p.Investor!=owner||!p.IsActivated)||
            state.EdgeTravels.Pending.Any(p=>residents.Any(w=>w.Id==p.Worker)))
            throw new ArgumentException("Require owned stationary developed site without pending productive work.");

        var stocks=projects.GroupBy(p=>p.Target).Select(g=>{
            var asset=state.ProductiveInfrastructure.Read(g.Key);
            if(asset.ReservedOwner!=owner)throw new InvalidOperationException("Unexpected local asset title.");
            return new SuefTerritorialClaimAudit.Stock(owner,g.Key,asset.ActivatedCapitalMoneyMicro,
                SuefCapitalRead.Productive(state,asset),asset.ReferenceMoneyMicro);
        }).ToArray();
        var dry=SuefSharedSurfaceGeography.Read(provider.World,node.FineStrategicCellId).Dry;
        var sales=SuefOwnEconomicReading.Report(opening,owner).Sales.ToDictionary(s=>s.Commodity);
        ulong effort=FoundationTileProductivityLaw.Whole;
        SuefTerritorialClaimAudit.Use? ReadUse(PhysicalWorkerRuntimeRecord resident,
            PhysicalWorkerOccupation role,CommodityId item)
        {
            var input=provider.Primary.TileProductivityInputs(state,owner,node,role,item);
            if(!SuefProductiveInfrastructureAdmission.Allows(input))return null;
            BigInteger h=state.HumanEfficiency is {AppliesToProduction:true} ledger?
                ledger.ReadProductionEfficiency(resident,state.Treasury.LastSettledEconomicCycleOrdinal):effort;
            return new(resident.Id,owner,FoundationTerritorialProductionPolicy.Target(node,role,item),
                role,item,effort,effort*h,input.Natural);
        }
        var baselineUses=residents.Where(w=>w.Activity==PhysicalWorkerActivity.Producing)
            .Select(w=>ReadUse(w,w.Occupation!.Value,w.Commodity)).OfType<SuefTerritorialClaimAudit.Use>().ToArray();
        SuefContinuousTerritorialClaimAudit.Tile Evaluate(IEnumerable<SuefTerritorialClaimAudit.Use> uses)
            =>SuefContinuousTerritorialClaimAudit.Evaluate(provider.AgriculturalLadder!,provider.TerritorialReferenceArea,
                provider.TerritorialIntensity!,stocks,uses,_=>dry).Single();
        var baseline=Evaluate(baselineUses);
        var before=baseline.Workers.GroupBy(w=>w.Item).ToDictionary(g=>g.Key,
            g=>g.Aggregate(BigInteger.Zero,(s,w)=>s+w.Goods));
        var rows=new List<Alternative>();
        foreach(var choice in choices)
        {
            var changed=ReadUse(person,choice.Occupation,choice.Commodity)??
                throw new InvalidOperationException("Admitted choice has no surviving productive input.");
            var next=Evaluate(baselineUses.Where(w=>w.Worker!=worker).Append(changed));
            var after=next.Workers.GroupBy(w=>w.Item).ToDictionary(g=>g.Key,
                g=>g.Aggregate(BigInteger.Zero,(s,w)=>s+w.Goods));
            var goods=before.Keys.Concat(after.Keys).Distinct().OrderBy(c=>c.Value).Select(item=>{
                var b=before.GetValueOrDefault(item);var a=after.GetValueOrDefault(item);
                var sale=sales.GetValueOrDefault(item);
                // Exact signed ratio at the owner's last observed gross
                // unit value. Missing price is unknown, not free or zero.
                return new Goods(item,b,a,sale is {SoldMicro.Sign:>0}?(a-b)*sale.GrossScaled:null,
                    sale is {SoldMicro.Sign:>0}?sale.SoldMicro:null);
            }).ToArray();
            if(next.Response.PressureDenominator!=baseline.Response.PressureDenominator)
                throw new InvalidOperationException("Changed reference surface.");
            rows.Add(new(choice,next.Response.TotalPressureNumerator,Array.AsReadOnly(goods),next.Workers));
        }
        return new(opening.Hash,node,baseline.Response.PressureDenominator,baseline.Response.TotalPressureNumerator,
            baseline.Workers,rows.AsReadOnly());
    }
}
