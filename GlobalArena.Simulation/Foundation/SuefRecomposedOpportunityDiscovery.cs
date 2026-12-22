using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefRecomposedDiscoveryRequest(CivilizationId Owner,int Turns,BigInteger MinimumCashScaled,
    BigInteger MarginScaled,SuefTileFinalistObjective Objective,int MaxNativeCloses,
    bool EnableMigration=true,bool EnableGrowth=true,ulong ProductiveInvestmentMoneyMicro=0,
    bool PlanningInputsChanged=false,ulong LogisticsInvestmentMoneyMicro=0,bool EnableConversion=false);

internal sealed record SuefRecomposedDiscoveryReceipt(SuefRecomposedFirstPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefRecomposedFinalistReceipt? Decision,
    SuefFounderStep? Migration,SuefTileInvestmentNomination? Investment,bool GrowthNominated,
    int RemainingMigrations,int RemainingInvestments,bool GrowthPending,int NextFamilyLimit,
    SuefTileLogisticsInvestmentNomination? Logistics,int RemainingLogistics,
    SuefTileConversionNomination? Conversion,int RemainingConversions);

internal sealed partial class SuefRecomposedFirstPublication
{
    // Private immutable scheduling metadata: not canonical state, no
    // cached monetary estimates or preselected lottery outcomes.
    private sealed record DiscoverySchedule(SuefRecomposedDiscoveryRequest Request,
        SuefFounderStep[] Migrations,SuefTileInvestmentNomination[] Investments,SuefTileLogisticsInvestmentNomination[] Logistics,SuefTileConversionNomination[] Conversions,bool GrowthPending,
        bool Refresh,int LastFamily,SuefTileDiscoveryCapacity Capacity,SuefMarketSignals Signals,ulong Cycle);
    private DiscoverySchedule? _discoverySchedule;

    private static void RequireDiscoveryRequest(WorldState opening,SuefRecomposedDiscoveryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if(!opening.Civilizations.Civilizations.Contains(request.Owner)||request.Turns<2||
            request.MinimumCashScaled.Sign<0||request.MarginScaled.Sign<0||
            request.MaxNativeCloses<=0||!Enum.IsDefined(request.Objective))
            throw new ArgumentException("Require owner, horizon, reserve, margin and native close budget.");
    }

    internal SuefRecomposedDiscoveryReceipt AdvanceWithDiscoveredFinalists(SuefRecomposedDiscoveryRequest request)
    {
        RequireDiscoveryRequest(State,request);
        return AdvanceWithDiscoveredFinalistsCore(request,_discoverySchedule);
    }

    private SuefRecomposedDiscoveryReceipt AdvanceWithDiscoveredFinalistsCore(
        SuefRecomposedDiscoveryRequest request,DiscoverySchedule? previous)
    {
        RequireDiscoveryRequest(State,request);
        var opening=State;var owner=request.Owner;
        var none=Array.Empty<SuefFounderStep>();
        var normalized=request with {PlanningInputsChanged=false};
        bool changed=previous is null||previous.Request!=normalized||request.PlanningInputsChanged;
        var capacity=changed?new SuefTileDiscoveryCapacity(5):previous!.Capacity;
        int last=changed?-1:previous!.LastFamily;
        var migrations=new List<SuefFounderStep>();
        var investments=new List<SuefTileInvestmentNomination>();
        var logistics=new List<SuefTileLogisticsInvestmentNomination>();
        var conversions=new List<SuefTileConversionNomination>();
        bool growthPending=false,refresh=changed;
        SuefMarketSignals? signals=null;
        SuefFounderStep? move=null;SuefTileInvestmentNomination? investment=null;bool birth=false;
        SuefTileLogisticsInvestmentNomination? logisticsPick=null;
        SuefTileConversionNomination? conversionPick=null;
        SuefRecomposedDiscoveryReceipt Publish(SuefTerritorialAutomationStatus status,SuefRecomposedFinalistReceipt? decision=null)
        {
            var next=decision?.Publication??Advance(none);
            next._discoverySchedule=new(normalized,migrations.ToArray(),investments.ToArray(),logistics.ToArray(),conversions.ToArray(),growthPending,
                refresh,last,capacity,signals??GrowthSignals(),next.State.Revision);
            return new(next,status,decision,move,investment,birth,migrations.Count,investments.Count,
                growthPending,capacity.FamilyLimit,logisticsPick,logistics.Count,conversionPick,conversions.Count);
        }
        if(!request.EnableMigration&&!request.EnableGrowth&&!request.EnableConversion&&request.ProductiveInvestmentMoneyMicro==0UL&&request.LogisticsInvestmentMoneyMicro==0UL)
            return Publish(SuefTerritorialAutomationStatus.DisabledScope);
        if(!_provider.SettleMaintenance||Maintenance is null||opening.EdgeTravels.Pending.Count!=0||
            opening.Constructions.Projects.Any(p=>!p.IsActivated)||opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
        {
            refresh=true;
            return Publish(SuefTerritorialAutomationStatus.UnsupportedProfile);
        }
        if(!opening.Workers.Workers.Any(w=>w.Owner==owner))
            return Publish(SuefTerritorialAutomationStatus.NoCandidates);

        var cash=opening.Treasury.Get(owner).CashScaled;
        var residents=opening.Workers.Workers.ToLookup(w=>w.TacticalTileId!.Value);
        var own=residents.Where(g=>g.All(w=>w.Owner==owner)).ToArray();
        var physical=Fork();
        ulong horizon=checked((ulong)request.Turns*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn);
        // Discover only own occupied sites and scout-authorized adjacent
        // land, never a sweep of the complete planetary geography.
        var liveMoves=new List<SuefFounderStep>();
        if(request.EnableMigration&&cash>=request.MinimumCashScaled)
        {
            var adjacency=physical.KnownLand(owner).Crossings.SelectMany(c=>new[]{(At:c.A,To:c.B),(At:c.B,To:c.A)})
                .Distinct().ToLookup(c=>c.At,c=>c.To);
            var visited=_provider.Primary.Minerals is null?null:opening.SuefExploration!.Observations
                .Where(o=>o.Owner==owner).SelectMany(o=>o.VisitedTiles).ToHashSet();
            foreach(var group in own)
                foreach(var worker in group)
                    foreach(var target in adjacency[group.Key])
                    {
                        if(residents[target].Any(w=>w.Owner!=owner))continue;
                        // Avoid pricing unexplored mineral opportunities in
                        // a counterfactual. A visited tile is locally assessed.
                        if(visited is not null&&!visited.Contains(target))continue;
                        var step=new SuefFounderStep(owner,worker.Id,group.Key,target);
                        PhysicalTacticalEdgeId edge;
                        try{edge=physical.RequireKnownTimedEdge(step);}
                        catch(ArgumentException){continue;}
                        if(_time.DurationPhysicalMicro(_provider.GroundEffort(edge))<horizon)liveMoves.Add(step);
                    }
        }
        var liveInvestments=new List<SuefTileInvestmentNomination>();
        ulong amount=request.ProductiveInvestmentMoneyMicro;
        if(amount>0UL&&_provider.ConstructionRate is { } rate&&amount<=rate&&
            cash-GlobalArenaMoneyScale.FromMoneyMicro(amount)>=request.MinimumCashScaled)
        {
            var ledger=opening.ProductiveInfrastructure.IsInitialized?opening.ProductiveInfrastructure:
                FoundationProductiveInfrastructureRuntimeState.CreateEmpty(_provider.Primary.CapitalReferences());
            BigInteger H(PhysicalWorkerRuntimeRecord w)=>opening.HumanEfficiency is {AppliesToProduction:true} h?
                h.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal):FoundationTileProductivityLaw.Whole;
            foreach(var group in own)
            {
                var selection=Specialization.Read(group.Key);
                if(selection is null||!group.Any(w=>w.Activity==PhysicalWorkerActivity.Producing))continue;
                var target=FoundationTerritorialProductionPolicy.Target(group.Key,selection.Occupation,selection.Item);
                if(!_provider.Primary.SupportsTarget(target))continue;
                var stock=ledger.Read(target);
                if(stock.PendingCapitalMoneyMicro!=0UL||(stock.ReservedOwner.HasValue&&stock.ReservedOwner!=owner)||
                    amount>ulong.MaxValue-stock.ActivatedCapitalMoneyMicro)continue;
                var builder=group.OrderBy(H).ThenBy(w=>w.Id.Value).First();
                liveInvestments.Add(new(builder.CellId,new SuefProductiveFundingOrder(owner,target,amount),builder.Id));
            }
        }
        var orderedConversions=request.EnableConversion?DiscoverConversionFinalists(owner,request.MinimumCashScaled):
            Array.Empty<SuefTileConversionNomination>();
        var orderedLogistics=DiscoverLogisticsFinalists(owner,request.LogisticsInvestmentMoneyMicro,request.MinimumCashScaled);
        var orderedMoves=liveMoves.OrderBy(m=>m.Worker.Value).ThenBy(m=>m.Target.FineStrategicCellId.Value).ToArray();
        var orderedInvestments=liveInvestments.OrderBy(i=>i.Funding.Target.Node.FineStrategicCellId.Value).ToArray();
        var price=_provider.PurchasedGrowth;
        bool CanGrow(WorldState s)=>request.EnableGrowth&&price is not null&&s.PurchasedDemography.IsInitialized&&
            s.Treasury.HasClosedEconomicCycle&&price.QuoteBatchWithinBudget(s.PurchasedDemography.Get(owner),1UL,
                BigInteger.Max(BigInteger.Zero,s.Treasury.Get(owner).CashScaled-request.MinimumCashScaled)/
                    GlobalArenaMoneyScale.ExactScaledPerMoneyMicro).HasValue;
        bool liveGrowth=CanGrow(opening)&&SuefPurchasedGrowthAdmission.EligibleParentsRecomposed(opening,_provider.World,owner).Length!=0;
        signals=GrowthSignals();
        var prior=Close.Physical.Beginning;
        var threshold=_provider.MarketEventThresholdBasisPoints;
        // A changed economic observation requests another sweep only
        // after the finite pending tail has been drained.
        if(!changed)
        {
            // An intervening owner's close may contain economic changes
            // not visible in the immediately preceding close. Refresh
            // after draining the reauthorized finite tail, not before.
            refresh=previous!.Refresh||previous.Cycle!=opening.Revision;
            var market=threshold>0U?signals.ChangedNodes(previous.Signals,threshold):Array.Empty<PhysicalTacticalTileId>();
            var nodes=own.Select(g=>g.Key).ToHashSet();
            var before=prior.Workers.Workers.Where(w=>w.Owner==owner).ToArray();
            var after=opening.Workers.Workers.Where(w=>w.Owner==owner).ToArray();
            bool affordability=prior.Treasury.IsInitialized&&(
                (prior.Treasury.Get(owner).CashScaled>=request.MinimumCashScaled)!=(cash>=request.MinimumCashScaled)||
                (prior.Treasury.Get(owner).CashScaled-request.MinimumCashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(amount))!=
                    (cash-request.MinimumCashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(amount)));
            bool logisticsAffordability=request.LogisticsInvestmentMoneyMicro>0UL&&prior.Treasury.IsInitialized&&
                (prior.Treasury.Get(owner).CashScaled-request.MinimumCashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(request.LogisticsInvestmentMoneyMicro))!=
                (cash-request.MinimumCashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(request.LogisticsInvestmentMoneyMicro));
            refresh|=!before.SequenceEqual(after)||affordability||logisticsAffordability||CanGrow(prior)!=liveGrowth||
                GrowthLocalEvents().Concat(market).Any(nodes.Contains);
            if(prior.HumanEfficiency is {AppliesToProduction:true} oldH&&opening.HumanEfficiency is {AppliesToProduction:true} newH)
            {
                var oldPeople=before.ToDictionary(w=>w.Id);
                refresh|=after.Any(w=>oldPeople.TryGetValue(w.Id,out var old)&&SuefAiGrowthEventGate.MaterialNutritionChange(
                    oldH.ReadProductionEfficiency(old,prior.Treasury.LastSettledEconomicCycleOrdinal),
                    newH.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal),threshold));
            }
            var liveMoveSet=orderedMoves.ToHashSet();
            migrations.AddRange(previous.Migrations.Where(liveMoveSet.Contains));
            // Builder may change with nutrition; retain the pending site
            // and reauthorize its current least-cost resident.
            var remainingSites=previous.Investments.Select(i=>i.Funding.Target.Node).ToHashSet();
            investments.AddRange(orderedInvestments.Where(i=>remainingSites.Contains(i.Funding.Target.Node)));
            var remainingAssets=previous.Logistics.Select(i=>(i.Funding.Edge,i.Funding.RiverBank)).ToHashSet();
            logistics.AddRange(orderedLogistics.Where(i=>remainingAssets.Contains((i.Funding.Edge,i.Funding.RiverBank))));
            var liveConversions=orderedConversions.ToHashSet();
            conversions.AddRange(previous.Conversions.Where(liveConversions.Contains));
            growthPending=previous.GrowthPending&&liveGrowth;
        }
        if(migrations.Count==0&&investments.Count==0&&logistics.Count==0&&conversions.Count==0&&!growthPending&&refresh)
        {
            migrations.AddRange(orderedMoves);investments.AddRange(orderedInvestments);logistics.AddRange(orderedLogistics);conversions.AddRange(orderedConversions);
            growthPending=liveGrowth;refresh=false;
        }
        var families=new List<int>();
        int? first=null;
        for(int i=1;i<=5&&families.Count<capacity.FamilyLimit;i++)
        {
            int family=(last+i)%5;
            bool available=family==0?migrations.Count!=0:family==1?investments.Count!=0:family==2?growthPending:family==3?logistics.Count!=0:conversions.Count!=0;
            if(!available)continue;
            first??=family;
            bool includesGrowth=birth||family==2;
            long minimum=(long)request.Turns*(families.Count+2)+(includesGrowth?1L:0L);
            if(minimum>request.MaxNativeCloses)continue;
            families.Add(family);
            if(family==0)move=migrations[0];
            else if(family==1)investment=investments[0];
            else if(family==2)birth=true;
            else if(family==3)logisticsPick=logistics[0];
            else conversionPick=conversions[0];
        }
        void Consume(int family)
        {
            if(family==0)migrations.RemoveAt(0);
            else if(family==1)investments.RemoveAt(0);
            else if(family==2)growthPending=false;
            else if(family==3)logistics.RemoveAt(0);
            else conversions.RemoveAt(0);
            last=family;
        }
        if(families.Count==0)
        {
            if(first is { } blocked)
            {
                Consume(blocked);
                return Publish(SuefTerritorialAutomationStatus.BudgetDeferred);
            }
            return Publish(SuefTerritorialAutomationStatus.QuietOpening);
        }
        SuefRecomposedFinalistReceipt decision;
        try
        {
            decision=AdvanceWithFinalists(new(owner,request.Turns,request.MinimumCashScaled,
                request.MarginScaled,request.Objective,request.MaxNativeCloses,move,investment,birth,logisticsPick,conversionPick));
        }
        catch(SuefTileShortlistBudgetExceededException)
        {
            capacity=capacity.AfterRefusal(families.Count);
            // No repeated native forecast in this opening. Retain the
            // unreviewed tail; rotate past an impossible singleton.
            if(families.Count==1)Consume(families[0]);else last=families[0];
            return Publish(SuefTerritorialAutomationStatus.BudgetDeferred);
        }
        foreach(int family in families)Consume(family);
        if(decision.Selected is not null)refresh=true;
        return Publish(SuefTerritorialAutomationStatus.Planned,decision);
    }
}
