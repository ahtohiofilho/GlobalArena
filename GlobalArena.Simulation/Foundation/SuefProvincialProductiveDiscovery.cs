using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvincialProductiveDiscoveryReading(ulong SourceCycle,CivilizationId Owner,
    int EligibleSites,int ReservationPreviews,IReadOnlyList<SuefProvincialProductiveCandidate> Candidates);

// Initial discovery: invest in the productive pool already used by
// a resident. No world search, new occupation, expansion, or new title.
// Funding sizes are explicit independent alternatives, not a budget split.
internal static class SuefProvincialProductiveDiscovery
{
    internal static SuefProvincialProductiveDiscoveryReading Discover(SuefConsecutiveEconomicSession session,
        SuefProvincialInvestmentPolicy policy,IReadOnlyList<ulong> fundingSizes,int maxSites,int maxCandidates)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(policy.Provinces);
        ArgumentNullException.ThrowIfNull(fundingSizes);
        var opening=session.Current;
        var publication=session.LatestAccepted;
        var provider=session.CurrentProvider;
        var permissions=policy.Provinces.ToArray();
        var sizes=fundingSizes.ToArray();
        if(maxSites<=0 || maxCandidates<=0 || sizes.Length==0 || sizes.Length>maxCandidates ||
            sizes.Any(m=>m==0UL) || sizes.Distinct().Count()!=sizes.Length ||
            !opening.Civilizations.Civilizations.Contains(policy.Owner) ||
            permissions.Any(p=>p is null || !p.Province.IsValid || !provider.Geography.Boards.ContainsKey(p.Province)) ||
            permissions.Select(p=>p.Province).Distinct().Count()!=permissions.Length)
            throw new ArgumentException("Require explicit bounded distinct sizes and valid provincial investment permissions.");
        if(publication is null || !ReferenceEquals(publication.State,opening) ||
            !opening.Treasury.HasClosedEconomicCycle || publication.Maintenance is null ||
            provider.PrimaryProduction is not {Minerals:not null} primary ||
            provider.TerritorialProduction is null || provider.InventoryDemand is null ||
            !provider.SettleExperimentalMaintenance || provider.AutomaticIdleAllocation ||
            provider.AutomaticMigration is not null || provider.LocalNutritionAllocationBudget.HasValue ||
            provider.CapitalLossPreviewPolicy is {ApplyExperimentalLoss:true} ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision || opening.EdgeTravels.Pending.Count!=0 ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate)
            throw new InvalidOperationException("Require a stationary territorial investment forecast opening.");

        var enabled=permissions.Where(p=>p.AllowProductive && p.MaxMoneyMicro>0UL).ToDictionary(p=>p.Province);
        var existing=opening.ProductiveInfrastructure.Projects.Select(p=>p.Target).ToHashSet();
        var sites=opening.Workers.Workers.Where(w=>w.Owner==policy.Owner && w.Activity==PhysicalWorkerActivity.Producing &&
            enabled.ContainsKey(w.CellId))
            .Select(w=>(Worker:w,Target:FoundationTerritorialProductionPolicy.Target(w.TacticalTileId!.Value,
                w.Occupation!.Value,w.Commodity)))
            .Where(s=>!existing.Contains(s.Target))
            .GroupBy(s=>(s.Worker.CellId,s.Target))
            .Select(g=>g.OrderBy(s=>s.Worker.Id.Value).First())
            .OrderBy(s=>s.Worker.CellId.Value).ThenBy(s=>s.Target.Node.FineStrategicCellId.Value)
            .ThenBy(s=>s.Target.Activity).ThenBy(s=>s.Target.Mineral).ToArray();
        if(sites.Length>maxSites)
            throw new InvalidOperationException("Productive discovery site budget exceeded.");

        var cash=opening.Treasury.Get(policy.Owner).CashScaled-
            GlobalArenaMoneyScale.FromMoneyMicro(policy.MinimumCashReserveMoneyMicro);
        var plans=new List<(StrategicCellId Province,SuefProductiveFundingOrder Funding,PhysicalWorkerId Builder)>();
        foreach(var site in sites)
        {
            if(!primary.SupportsTarget(site.Target))continue;
            var permission=enabled[site.Worker.CellId];
            foreach(var money in sizes.OrderBy(m=>m))
            {
                // Check the sub-turn condition without overflowing a work
                // quote for an amount that this forecast cannot support.
                if(money>policy.MaxMoneyMicro || money>permission.MaxMoneyMicro ||
                    GlobalArenaMoneyScale.FromMoneyMicro(money)>cash ||
                    (BigInteger)money*FoundationConstructionWorkPolicy.WorkMicroPerWholeUnit>
                        (BigInteger)rate*(FoundationConstructionWorkPolicy.WorkMicroPerWholeUnit-1UL))
                    continue;
                if(plans.Count==maxCandidates)
                    throw new InvalidOperationException("Productive discovery candidate budget exceeded.");
                plans.Add((site.Worker.CellId,new(policy.Owner,site.Target,money),site.Worker.Id));
            }
        }

        // All bounds are checked before the first native reservation
        // preview. No catch-and-ignore of title or invariant failures.
        var frozenPolicy=policy with {Provinces=Array.AsReadOnly(permissions)};
        var candidates=plans.Select(p=>new SuefProvincialProductiveCandidate(
            SuefProvincialInvestmentDraft.Prepare(session,frozenPolicy,new[]{
                new SuefProvincialInvestmentProposal(p.Province,Productive:p.Funding)}),p.Builder)).ToArray();
        if(!ReferenceEquals(opening,session.Current) || !ReferenceEquals(publication,session.LatestAccepted))
            throw new InvalidOperationException("Opening changed during productive discovery.");
        return new(opening.Revision,policy.Owner,sites.Length,candidates.Length,Array.AsReadOnly(candidates));
    }
}
