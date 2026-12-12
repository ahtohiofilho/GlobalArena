using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Explicit lab opt-in for one owner. Limit examined adjacent candidates,
// not merely successful quotes. At most one selected move globally.
internal sealed record SuefAutomaticMigrationPolicy(CivilizationId Owner,ulong HorizonMicro,
    ulong MinimumCashMoneyMicro,int MaxCandidateChecks);

internal static class SuefAutomaticMigrationPlanner
{
    internal static SuefFounderStep[] Plan(Session physical,SuefFirstEconomicPublication? previous,
        SuefBoundNaturalLogistics provider,FoundationActivityCommodityDemandPolicy demand,
        SuefPhysicalCalendarPolicy time,IReadOnlySet<PhysicalTacticalTileId> affected,bool explicitTrigger)
    {
        if(provider.AutomaticMigration is not { } policy || previous is null ||
            (!explicitTrigger && affected.Count==0)) return Array.Empty<SuefFounderStep>();
        var state=physical.Current;
        if(state.EdgeTravels.Pending.Count!=0) return Array.Empty<SuefFounderStep>();
        var cash=GlobalArenaMoneyScale.FromMoneyMicro(policy.MinimumCashMoneyMicro);
        if(state.Treasury.Get(policy.Owner).CashScaled<cash) return Array.Empty<SuefFounderStep>();
        var primary=provider.PrimaryProduction!;
        var topology=provider.Geography.Surface.Source.World.PhysicalTopology;
        // Current unit sight only, not stale discovery or commercial sight
        // masquerading as a movement grant. Restrict lab decisions to nodes
        // without foreign residents: no rival census/production forecasts.
        var visible=SuefVisibilitySnapshot.Build(state,provider.Geography,previous).For(policy.Owner).UnitVisible.ToHashSet();
        var foreign=state.Workers.Workers.Where(w=>w.Owner!=policy.Owner && w.TacticalTileId.HasValue)
            .Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var people=state.Workers.Workers.Where(w=>w.Owner==policy.Owner &&
            w.Activity==PhysicalWorkerActivity.Producing && w.TacticalTileId.HasValue &&
            visible.Contains(w.TacticalTileId.Value) && !foreign.Contains(w.TacticalTileId.Value))
            .OrderBy(w=>w.Id.Value).ToArray();
        if(people.Length==0) return Array.Empty<SuefFounderStep>();
        int offset=(int)(state.Revision%(ulong)people.Length);
        int checkedCount=0;
        SuefMarginalMigrationAssessment? best=null;
        foreach(var worker in people.Skip(offset).Concat(people.Take(offset)))
        {
            var source=worker.TacticalTileId!.Value;
            foreach(var cell in topology.Cells[checked((int)source.FineStrategicCellId.Value-1)].AdjacentCellIds.OrderBy(c=>c.Value))
            {
                var target=new PhysicalTacticalTileId(topology.Parameters,cell);
                if(!explicitTrigger && !affected.Contains(source) && !affected.Contains(target)) continue;
                if(checkedCount>=policy.MaxCandidateChecks)
                    return best is null?Array.Empty<SuefFounderStep>():new[]{best.Step};
                checkedCount++;
                if(!visible.Contains(target) || foreign.Contains(target)) continue;
                var step=new SuefFounderStep(policy.Owner,worker.Id,source,target);
                try { physical.QuoteTimedStep(step); }
                catch(ArgumentException) { continue; } // ordinary illegal or unknown crossing
                if(primary.QuoteWithCapital(state,worker.Owner,target,worker.Occupation!.Value,worker.Commodity).WholeTurnOutput==0UL) continue;
                var assessment=SuefMarginalMigrationAssessment.Evaluate(physical,previous,provider,demand,time,step,policy.HorizonMicro,cash);
                if(!assessment.CashReserveSatisfied || assessment.Score is not { } score || score.IncrementalMoneyNumerator.Sign<=0) continue;
                if(best is null || score.IncrementalMoneyNumerator>best.Score!.IncrementalMoneyNumerator)
                    best=assessment;
            }
        }
        return best is null?Array.Empty<SuefFounderStep>():new[]{best.Step};
    }
}
