using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefWorkerContextAction { Cultivate, ContinueConstruction, Upgrade, Produce, BuildRoad, ContinueRoad }

// Owner-scoped, opening-specific choices for a contextual worker HUD.
// Money is the exact incremental debit, not the nominal capital or a
// user-entered amount. Work is required effort, not a promised ETA.
internal sealed record SuefWorkerContextChoice(PhysicalWorkerId Worker,SuefWorkerContextAction Action,
    FoundationProductiveTarget Target,PhysicalWorkerOccupation Occupation,CommodityId Commodity,
    int? NextLevel,ulong MoneyMicro,ulong WorkMicro,ulong? ProjectId,bool Affordable)
{
    internal PhysicalTacticalEdgeId? RoadEdge {get;init;}
    internal PhysicalTacticalTileId? RoadNeighbor {get;init;}
}

internal static class SuefWorkerContextChoices
{
    internal static IReadOnlyList<SuefWorkerContextChoice> Read(WorldState opening,
        SuefRecomposedCalendarProvider provider,FoundationTileSpecializationState specialization,
        CivilizationId owner,PhysicalWorkerId worker)
    {
        if(!provider.ExplicitProductionAdmission)
            return Array.Empty<SuefWorkerContextChoice>();
        var person=opening.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(person?.TacticalTileId is not { } node||
            person.Activity is not (PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing)||
            opening.EdgeTravels.Pending.Any(p=>p.Worker==worker))
            return Array.Empty<SuefWorkerContextChoice>();
        var result=new List<SuefWorkerContextChoice>();
        var primary=provider.Primary;
        var projects=opening.ProductiveInfrastructure.Projects.Where(p=>p.Target.Node==node).ToArray();
        var residents=opening.Workers.Workers.Where(w=>w.TacticalTileId==node).ToArray();
        var selection=provider.ContinuousTerritorialExperiment?specialization.ReadTarget(new(node,FoundationProductiveActivity.Agriculture)):specialization.Read(node);
        bool ownSite=residents.All(w=>w.Owner==owner);
        var cash=opening.Treasury.HasClosedEconomicCycle?opening.Treasury.Get(owner).CashScaled:System.Numerics.BigInteger.Zero;

        // The crop alternatives share the agricultural capital pool.
        // Prefer the established crop, otherwise the best natural crop.
        var crop=selection?.Occupation==PhysicalWorkerOccupation.Agriculture?selection.Item:
            primary.Crops.Values.OrderByDescending(c=>primary.Quote(node,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
        var candidates=new List<(FoundationProductiveTarget Target,PhysicalWorkerOccupation Role,CommodityId Item)>
        {
            (new(node,FoundationProductiveActivity.Agriculture),PhysicalWorkerOccupation.Agriculture,crop)
        };
        foreach(var item in provider.PaidPrimaryLadders.Keys.OrderBy(c=>c.Value))
        {
            var role=item.Value==1U?PhysicalWorkerOccupation.Forestry:PhysicalWorkerOccupation.Mining;
            candidates.Add((FoundationTerritorialProductionPolicy.Target(node,role,item),role,item));
        }
        foreach(var candidate in candidates)
        {
            var (target,role,item)=candidate;
            if(!primary.SupportsTarget(target))continue;
            if(opening.ProductiveInfrastructure.IsInitialized&&
                SuefProductiveInfrastructureAdmission.Allows(opening,primary,owner,node,role,item)&&
                residents.Where(w=>w.Id!=worker&&w.Activity==PhysicalWorkerActivity.Producing)
                    .All(w=>w.Occupation==role&&w.Commodity==item||
                        provider.ContinuousTerritorialExperiment&&FoundationTerritorialProductionPolicy.Target(node,w.Occupation!.Value,w.Commodity)!=target))
                result.Add(new(worker,SuefWorkerContextAction.Produce,target,role,item,null,0UL,0UL,null,true));

            // Preserve existing specialization and foreign-site restrictions
            // for construction, independently from individual work intent.
            if(!ownSite||(!provider.ContinuousTerritorialExperiment&&selection is not null&&!specialization.UsesCapital(target)))continue;
            var local=projects.Where(p=>p.Target==target).ToArray();
            if(local.Any(p=>p.Investor!=owner))continue;
            var pending=local.SingleOrDefault(p=>!p.IsActivated);
            if(pending is not null)
            {
                if(!pending.IsComplete)
                    result.Add(new(worker,SuefWorkerContextAction.ContinueConstruction,target,role,item,
                        null,0UL,pending.RemainingWorkMicro,pending.Id,true));
                continue;
            }
            if(target.Activity==FoundationProductiveActivity.Agriculture&&local.Length==0)
            {
                // Virgin cultivation has no cash debit; no speculative
                // project ID is exposed before the real calendar reserves it.
                if(selection is null&&projects.Length==0&&provider.LaborCultivation is { } labor)
                    result.Add(new(worker,SuefWorkerContextAction.Cultivate,target,role,item,
                        1,0UL,labor.RequiredWorkMicro,null,true));
                continue;
            }
            if(provider.ConstructionRate is not { } rate)continue;
            var quote=target.Activity==FoundationProductiveActivity.Agriculture?
                (provider.AgriculturalLadder is null?null:provider.QuoteAgriculturalUpgrade(opening,owner,target)):
                provider.QuotePaidPrimaryUpgrade(opening,owner,target);
            if(quote is not null)
                result.Add(new(worker,SuefWorkerContextAction.Upgrade,target,role,item,quote.NextLevel,
                    quote.AdditionalMoneyMicro,FoundationConstructionWorkPolicy.RequiredWorkMicro(quote.AdditionalMoneyMicro,rate),
                    null,cash>=GlobalArenaMoneyScale.FromMoneyMicro(quote.AdditionalMoneyMicro)));
        }
        return result.AsReadOnly();
    }
}
