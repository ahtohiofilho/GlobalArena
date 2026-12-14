using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefLocalGrowthShadowEvidence
{
    CompleteConditional,NoAcceptedClose,UnsupportedProfile,NonPrimitiveCensus,
    NonStationaryEvidence,SharedNode,NonLocalReceipts,InstalledDemandOutsideNode
}
internal sealed record SuefLocalGrowthShadowReading(SuefLocalGrowthShadowEvidence Evidence,
    SuefLocalGrowthReassessment? Estimate,SuefLocalGrowthForward? Forward=null);

// Read-only adapter over the actual accepted opening. This does not replace
// the live AI guard itself or authorize a purchase. Local receipts in the last
// close support a conditional isolated forecast, not proof of future isolation.
internal static class SuefLocalGrowthShadow
{
    internal static SuefLocalGrowthShadowReading Read(SuefConsecutiveEconomicSession session,
        FoundationActivityCommodityDemandPolicy demand,CivilizationId owner,bool forecastPurchase=false)
    {
        var opening=session.Current;var prior=session.LatestAccepted;var provider=session.CurrentProvider;
        SuefLocalGrowthShadowReading Missing(SuefLocalGrowthShadowEvidence reason)=>new(reason,null);
        if(!opening.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Unknown owner.");
        if(prior is null || !ReferenceEquals(prior.State,opening))
            return Missing(SuefLocalGrowthShadowEvidence.NoAcceptedClose);
        if(provider.InventoryDemand is not { } inventory || !provider.SettleExperimentalMaintenance ||
            !provider.AutomaticIdleAllocation || provider.PrimaryProduction is not { } primary ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition)
            return Missing(SuefLocalGrowthShadowEvidence.UnsupportedProfile);
        var people=opening.Workers.Workers.Where(w=>w.Owner==owner).ToArray();
        if(people.Length!=1) return Missing(SuefLocalGrowthShadowEvidence.NonPrimitiveCensus);
        var w=people[0];
        if(w.TacticalTileId is not { } node || w.Activity!=PhysicalWorkerActivity.Producing ||
            w.Occupation is null || opening.EdgeTravels.Pending.Any(p=>p.Owner==owner) ||
            !SuefPurchasedGrowthAdmission.EligibleParents(opening,provider.Geography,owner).Any(p=>p.Worker==w.Id))
            return Missing(SuefLocalGrowthShadowEvidence.NonStationaryEvidence);
        if(opening.Workers.Workers.Any(x=>x.Owner!=owner && x.TacticalTileId==node))
            return Missing(SuefLocalGrowthShadowEvidence.SharedNode);
        var history=prior.Witness.Timeline.Where(x=>x.Worker==w.Id).ToArray();
        if(history.Length==0 || history.Any(x=>x.Node!=node || x.Activity!=PhysicalWorkerActivity.Producing) ||
            history.Aggregate(0UL,(sum,x)=>checked(sum+x.DurationMicro))!=1_000_000UL)
            return Missing(SuefLocalGrowthShadowEvidence.NonStationaryEvidence);
        if(prior.Witness.Lines.Any(l=>(l.Seller==owner || l.Buyer==owner || l.SourceTile==node || l.BuyerTile==node) &&
            (l.Seller!=owner || l.Buyer!=owner || l.SourceTile!=node || l.BuyerTile!=node ||
                l.PhysicalFreightScaled.Sign!=0 || l.ExternalTollsScaled.Sign!=0)))
            return Missing(SuefLocalGrowthShadowEvidence.NonLocalReceipts);
        // Activation initially excludes ongoing or commissioned own projects:
        // the two-close forecast does not predict construction/degradation.
        if(forecastPurchase && (opening.ProductiveInfrastructure.Projects.Any(p=>p.Investor==owner) ||
            opening.Constructions.Projects.Any(p=>p.Investor==owner)))
            return Missing(SuefLocalGrowthShadowEvidence.UnsupportedProfile);
        var installed=SuefInstalledDemand.Project(opening,provider,inventory).Demand;
        if(installed.Any(d=>d.Owner==owner && d.Node!=node))
            return Missing(SuefLocalGrowthShadowEvidence.InstalledDemandOutsideNode);
        if(installed.Any(d=>d.Node==node && d.Owner!=owner))
            return Missing(SuefLocalGrowthShadowEvidence.SharedNode);
        primary.Require(opening,demand);
        var rows=new List<SuefLocalGrowthCommodity>();
        var choices=new List<SuefLocalGrowthChoice>();
        var h=nutrition.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal);
        foreach(var item in demand.Commodities.OrderBy(i=>i.Value))
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL) return Missing(SuefLocalGrowthShadowEvidence.UnsupportedProfile);
            var role=SuefLocalGrowthSurplus.Role(item);
            ulong output=primary.QuoteWithCapital(opening,owner,node,role,item).WholeTurnOutput;
            ulong goods=item==w.Commodity?checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(output,1_000_000UL,h)):0UL;
            ulong ownDemand=checked((ulong)((UInt128)w.DemandMultiplierMicro*values[0]/1_000_000U));
            if(ownDemand==0UL) return Missing(SuefLocalGrowthShadowEvidence.UnsupportedProfile);
            ulong assetDemand=installed.Where(d=>d.Owner==owner && d.Node==node && d.Commodity==item)
                .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro));
            rows.Add(new(item,ownDemand,assetDemand,values[0],goods));
            choices.Add(new(role,item,output));
        }
        var newborn=new PhysicalWorkerId(checked(opening.Workers.Workers.Max(x=>x.Id.Value)+1UL));
        var result=SuefLocalGrowthSurplus.EvaluateSingleFounderReassessment(rows,choices,w.Id,newborn,w.Commodity,h,
            nutrition.SubsistenceMicroPerWholeGood,nutrition.BetaNumerator,nutrition.BetaDenominator);
        var forward=forecastPurchase?SuefLocalGrowthSurplus.ForecastSingleFounder(rows,choices,w.Id,newborn,w.Commodity,h,
            nutrition.SubsistenceMicroPerWholeGood,nutrition.BetaNumerator,nutrition.BetaDenominator):null;
        return new(SuefLocalGrowthShadowEvidence.CompleteConditional,result,forward);
    }
}
