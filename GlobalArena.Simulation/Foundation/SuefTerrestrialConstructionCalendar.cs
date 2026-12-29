using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Ground, coastal and river-bank construction after each worker's movement prefix.
/// Use existing neutral work and progress law; share simultaneous completion
/// equally, with deterministic micro-unit rounding. Completed projects
/// commission in the verified runtime transition; no additional debit,
/// production or travel during construction.
/// Orders are explicitly supplied each turn, not persistent worker intent.</summary>
internal static class SuefTerrestrialConstructionCalendar
{
    internal static void Apply(Session fork,IReadOnlyList<FoundationConstructionWorkerAssignment> assignments,
        Dictionary<PhysicalWorkerId,uint> cursor,List<FoundationPersistentWorkerSlice> timeline,
        IReadOnlySet<PhysicalTacticalTileId>? capitalizedTiles=null)
    {
        if(assignments.Count==0) return;
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var people=fork.Current.Workers.Workers.ToDictionary(w=>w.Id);
        var projects=fork.Current.Constructions.Projects.ToDictionary(p=>p.Id);
        var seen=new HashSet<PhysicalWorkerId>();
        foreach(var assignment in assignments)
        {
            if(assignment is null || !seen.Add(assignment.Worker) ||
                !people.TryGetValue(assignment.Worker,out var worker) ||
                worker.Activity is PhysicalWorkerActivity.Traveling or PhysicalWorkerActivity.Military ||
                cursor[worker.Id]>=whole || worker.TacticalTileId is not { } tile ||
                !projects.TryGetValue(assignment.ProjectId,out var project) ||
                project.IsComplete || project.IsActivated || worker.Owner!=project.Investor ||
                !fork.IsKnownConstructionSite(worker.Owner,project.Edge,tile,project.SuefRiverBank))
                throw new InvalidOperationException("Construction needs one owned unfinished incident project and available worker time.");
        }
        foreach(var group in assignments.GroupBy(a=>a.ProjectId).OrderBy(g=>g.Key))
        {
            var project=projects[group.Key];
            var team=group.Select(a=>a.Worker).OrderBy(w=>w.Value).ToArray();
            // Each builder's own bank/site determines the collection
            // budget. Mixed wild and capitalized teams share the same
            // deterministic native allocator, without a second market.
            var ends=capitalizedTiles is null?null:team.ToDictionary(id=>id,id=>
                capitalizedTiles.Contains(people[id].TacticalTileId!.Value)?whole:cursor[id]+(whole-cursor[id])/2U);
            var (spent,total)=Allocate(team,cursor,new FoundationConstructionProgress(project.FundedMoneyMicro,
                project.RequiredWorkMicro,project.CompletedWorkMicro),ends);
            var starts=team.ToDictionary(w=>w,w=>cursor[w]);
            if(total>0UL) fork.RecordVerifiedTerrestrialWork(project.Id,total);
            foreach(var id in team)
            {
                if(spent[id]==0UL) continue; // completed before this worker arrives
                uint duration=checked((uint)spent[id]);
                timeline.Add(new(id,people[id].TacticalTileId!.Value,starts[id],duration,
                    PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,project.Id));
                cursor[id]=checked(starts[id]+duration);
            }
        }
    }

    internal static void ApplyProductive(Session fork,IReadOnlyList<FoundationProductiveWorkerAssignment> assignments,
        Dictionary<PhysicalWorkerId,uint> cursor,List<FoundationPersistentWorkerSlice> timeline,
        IReadOnlySet<PhysicalTacticalTileId>? capitalizedTiles=null)
    {
        if(assignments.Count==0) return;
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var people=fork.Current.Workers.Workers.ToDictionary(w=>w.Id);
        var projects=fork.Current.ProductiveInfrastructure.Projects.ToDictionary(p=>p.Id);
        var seen=new HashSet<PhysicalWorkerId>();
        foreach(var assignment in assignments)
        {
            if(assignment is null || !seen.Add(assignment.Worker) ||
                !people.TryGetValue(assignment.Worker,out var worker) ||
                worker.Activity is PhysicalWorkerActivity.Traveling or PhysicalWorkerActivity.Military ||
                cursor[worker.Id]>=whole || !projects.TryGetValue(assignment.ProjectId,out var project) ||
                project.IsComplete || project.IsActivated || worker.Owner!=project.Investor ||
                worker.TacticalTileId!=project.Target.Node)
                throw new InvalidOperationException("Productive work requires own pending project at actual worker node.");
        }
        foreach(var group in assignments.GroupBy(a=>a.ProjectId).OrderBy(g=>g.Key))
        {
            var project=projects[group.Key];
            var team=group.Select(a=>a.Worker).OrderBy(w=>w.Value).ToArray();
            // Provisional automatic baseline, not a player-specified cap:
            // reserve half the available residual time for natural collection
            // on wild tiles. On capitalized tiles use the entire remainder.
            // Completion can release additional time; no food guarantee.
            var ends=capitalizedTiles is not null&&!capitalizedTiles.Contains(project.Target.Node)?
                team.ToDictionary(id=>id,id=>cursor[id]+(whole-cursor[id])/2U):null;
            var (spent,total)=Allocate(team,cursor,new FoundationConstructionProgress(project.StructuralCapitalMoneyMicro,
                project.RequiredWorkMicro,project.CompletedWorkMicro),ends);
            if(total>0UL) fork.RecordVerifiedProductiveWork(project.Id,total);
            foreach(var id in team)
            {
                if(spent[id]==0UL) continue;
                uint duration=checked((uint)spent[id]);
                timeline.Add(new(id,project.Target.Node,cursor[id],duration,
                    PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null)
                    { ProductiveProjectId=project.Id });
                cursor[id]=checked(cursor[id]+duration);
            }
        }
    }

    // Same deterministic neutral construction effort for both asset domains.
    internal static (Dictionary<PhysicalWorkerId,ulong> Spent,ulong Total) Allocate(
        PhysicalWorkerId[] team,Dictionary<PhysicalWorkerId,uint> cursor,FoundationConstructionProgress initial,
        IReadOnlyDictionary<PhysicalWorkerId,uint>? ends=null)
    {
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var starts=team.ToDictionary(w=>w,w=>cursor[w]);
        var spent=team.ToDictionary(w=>w,_=>0UL);
        if(ends is not null&&(ends.Count!=team.Length||team.Any(w=>!ends.TryGetValue(w,out uint end)||end<starts[w]||end>whole)))
            throw new ArgumentException("Construction work interval must fit available worker time.");
        var boundaries=(ends is null?starts.Values.Append(whole):starts.Values.Concat(ends.Values).Append(whole))
            .Distinct().OrderBy(t=>t).ToArray();
        var progress=initial;
        // Neutral individual productivity is exactly one work micro per
        // time micro under the existing native law. No new coefficient.
        if(FoundationConstructionWorkPolicy.NeutralIndividualProductivityMicro!=whole)
            throw new InvalidOperationException("Explicit non-neutral construction time conversion required.");
        ulong total=0;
        for(int i=0;i+1<boundaries.Length&&!progress.IsComplete;i++)
        {
            uint from=boundaries[i],to=boundaries[i+1];
            var active=team.Where(w=>starts[w]<=from&&(ends is null||ends[w]>from)).ToArray();
            if(active.Length==0)continue;
            ulong capacity=checked((ulong)active.Length*(to-from));
            var result=progress.Apply(capacity);
            ulong each=result.UsedEffortMicro/(ulong)active.Length;
            ulong remainder=result.UsedEffortMicro%(ulong)active.Length;
            for(int j=0;j<active.Length;j++)
                spent[active[j]]=checked(spent[active[j]]+each+((ulong)j<remainder?1UL:0UL));
            total=checked(total+result.UsedEffortMicro);
            progress=result.Progress;
        }
        return (spent,total);
    }
}

// Typed assignment: project IDs are local to their native ledger.
internal sealed record FoundationProductiveWorkerAssignment(PhysicalWorkerId Worker,ulong ProjectId);
