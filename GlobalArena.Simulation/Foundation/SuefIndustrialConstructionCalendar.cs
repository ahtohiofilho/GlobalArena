using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefIndustrialFundingOrder(CivilizationId Owner,PhysicalTacticalTileId Node,
    SuefIndustrialFamily Family,ulong MoneyMicro);
internal sealed record SuefIndustrialWorkOrder(PhysicalWorkerId Worker,ulong ProjectId);

internal static class SuefIndustrialConstructionCalendar
{
    internal static void Reserve(Session fork,SuefBoundNaturalLogistics provider,
        IReadOnlyList<SuefIndustrialFundingOrder> orders)
    {
        if(orders.Count==0)return;
        ulong rate=provider.IndustrialWorkMoneyMicro??throw new InvalidOperationException("Industrial construction disabled.");
        ReserveCore(fork,rate,orders,o=>
        {
            if(provider.IndustrialMaintenance is { } maintenance && !maintenance.Supports(o.Family))
                throw new ArgumentException("Industrial family is not admitted by this maintenance policy.");
            if(SuefIndustrialFamilies.IsMilitary(o.Family) &&
                (provider.IndustrialMaintenance?.Supports(o.Family)!=true || provider.IndustrialEffects is null ||
                    !SuefMilitaryIndustry.IsSite(fork,provider.Geography,o.Owner,o.Node,o.Family)))
                throw new InvalidOperationException("Military industry requires a maintained policy and admitted site.");
        });
    }

    internal static void ReserveRecomposed(Session fork,SuefRecomposedCalendarProvider provider,
        IReadOnlyList<SuefIndustrialFundingOrder> orders)
    {
        if(orders.Count==0)return;
        ulong rate=provider.IndustrialConstructionRate??throw new InvalidOperationException("Recomposed industrial construction disabled.");
        if(fork.Current.WorldBinding!=provider.Binding||!fork.Current.Treasury.HasClosedEconomicCycle)
            throw new InvalidOperationException("Require actual bound closed opening for industry.");
        ReserveCore(fork,rate,orders,o=>
        {
            if(!SuefMilitaryIndustry.IsRecomposedSite(fork,provider,o.Owner,o.Node,o.Family))
                throw new InvalidOperationException("Require admitted military industrial site; civilian processing stays implicit.");
        });
    }

    private static void ReserveCore(Session fork,ulong rate,IReadOnlyList<SuefIndustrialFundingOrder> orders,
        Action<SuefIndustrialFundingOrder> requireSite)
    {
        var projects=fork.Current.Treasury.SuefIndustrialProjects.ToList();
        ulong last=projects.Select(p=>p.Id).DefaultIfEmpty(0UL).Max();
        foreach(var o in orders)
        {
            if(o is null || o.MoneyMicro==0UL || !Enum.IsDefined(o.Family) ||
                !fork.Current.Civilizations.Civilizations.Contains(o.Owner) ||
                !fork.KnownLand(o.Owner).Land.Contains(o.Node))
                throw new ArgumentException("Industrial funding requires own known land and positive capital.");
            requireSite(o);
            var progress=FoundationConstructionWorkPolicy.Quote(o.MoneyMicro,rate);
            last=checked(last+1UL);
            projects.Add(new(o.Owner,last,o.Node,o.Family,o.MoneyMicro,progress.RequiredEffortMicro,0UL,false));
        }
        fork.ApplyVerifiedIndustrialProjects(projects);
    }

    internal static void Work(Session fork,IReadOnlyList<SuefIndustrialWorkOrder> orders,
        Dictionary<PhysicalWorkerId,uint> cursor,List<FoundationPersistentWorkerSlice> timeline)
    {
        if(orders.Count==0)return;
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var people=fork.Current.Workers.Workers.ToDictionary(w=>w.Id);
        var projects=fork.Current.Treasury.SuefIndustrialProjects.ToDictionary(p=>p.Id);
        foreach(var o in orders)
        {
            if(!people.TryGetValue(o.Worker,out var person) ||
                person.Activity is PhysicalWorkerActivity.Traveling or PhysicalWorkerActivity.Military ||
                cursor[o.Worker]>=whole || !projects.TryGetValue(o.ProjectId,out var project) ||
                project.Activated || person.Owner!=project.Owner || person.TacticalTileId!=project.Node)
                throw new InvalidOperationException("Industrial work requires an available resident worker and own pending project.");
        }
        foreach(var group in orders.GroupBy(o=>o.ProjectId).OrderBy(g=>g.Key))
        {
            var p=projects[group.Key];
            var team=group.Select(o=>o.Worker).OrderBy(w=>w.Value).ToArray();
            var progress=new FoundationConstructionProgress(p.FundedMoneyMicro,p.RequiredWorkMicro,p.CompletedWorkMicro);
            var (spent,total)=SuefTerrestrialConstructionCalendar.Allocate(team,cursor,progress);
            ulong done=checked(p.CompletedWorkMicro+total);
            projects[p.Id]=p with {CompletedWorkMicro=done,Activated=done==p.RequiredWorkMicro};
            foreach(var worker in team)
            {
                if(spent[worker]==0UL)continue;
                uint duration=checked((uint)spent[worker]);
                timeline.Add(new(worker,p.Node,cursor[worker],duration,PhysicalWorkerActivity.Other,
                    PhysicalWorkerOccupation.Unassigned,null){IndustrialProjectId=p.Id});
                cursor[worker]=checked(cursor[worker]+duration);
            }
        }
        fork.ApplyVerifiedIndustrialProjects(projects.Values.ToArray());
    }
}

internal static class SuefIndustrialOrderEncoding
{
    internal static void Write(BinaryWriter w,IReadOnlyList<SuefIndustrialFundingOrder> funding,
        IReadOnlyList<SuefIndustrialWorkOrder> work)
    {
        w.Write(funding.Count);
        foreach(var o in funding)
        {w.Write(o.Owner.Value);w.Write(o.Node.FineStrategicCellId.Value);w.Write((uint)o.Family);w.Write(o.MoneyMicro);}
        w.Write(work.Count);
        foreach(var o in work){w.Write(o.Worker.Value);w.Write(o.ProjectId);}
    }
    internal static (SuefIndustrialFundingOrder[] Funding,SuefIndustrialWorkOrder[] Work) Read(
        BinaryReader r,GoldbergParameters physical,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var funding=new SuefIndustrialFundingOrder[count];
        for(int i=0;i<count;i++)funding[i]=new(new CivilizationId(r.ReadUInt64()),
            new PhysicalTacticalTileId(physical,new StrategicCellId(r.ReadUInt64())),
            (SuefIndustrialFamily)r.ReadUInt32(),r.ReadUInt64());
        count=r.ReadInt32();requireCount(count);
        var work=new SuefIndustrialWorkOrder[count];
        for(int i=0;i<count;i++)work[i]=new(new PhysicalWorkerId(r.ReadUInt64()),r.ReadUInt64());
        return (funding,work);
    }
}
