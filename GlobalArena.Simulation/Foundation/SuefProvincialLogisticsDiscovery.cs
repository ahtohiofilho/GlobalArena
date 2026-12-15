using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvincialLogisticsCandidate(SuefProvincialInvestmentDraft Draft,PhysicalWorkerId Builder);
internal sealed record SuefProvincialLogisticsDiscoveryReading(ulong SourceCycle,CivilizationId Owner,
    int EligibleSites,int ReservationPreviews,IReadOnlyList<SuefProvincialLogisticsCandidate> Candidates);

// Initial local road discovery: known land crossings connecting existing
// market destinations, with a producing resident at a permitted endpoint.
// No hidden geography search, expansion, or investment in existing assets.
internal static class SuefProvincialLogisticsDiscovery
{
    internal static SuefProvincialLogisticsDiscoveryReading Discover(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefProvincialInvestmentPolicy policy,IReadOnlyList<ulong> fundingSizes,
        int maxSites,int maxCandidates)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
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
        _=paths.Read(session);
        if(publication is null || !ReferenceEquals(publication.State,opening) ||
            !opening.Treasury.HasClosedEconomicCycle || publication.Maintenance is null ||
            provider.PrimaryProduction is not {Minerals:not null} ||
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
            throw new InvalidOperationException("Require stationary territorial logistics forecast opening.");

        var enabled=permissions.Where(p=>p.AllowLogistics && p.MaxMoneyMicro>0UL).ToDictionary(p=>p.Province);
        var existing=opening.Constructions.Projects.Where(p=>!p.SuefRiverBank.HasValue).Select(p=>p.Edge).ToHashSet();
        var destinations=paths.Nodes.ToHashSet();
        var anchors=opening.Workers.Workers.Where(w=>w.Owner==policy.Owner && w.Activity==PhysicalWorkerActivity.Producing &&
            enabled.ContainsKey(w.CellId)).ToLookup(w=>w.TacticalTileId!.Value);
        var sites=new Dictionary<(StrategicCellId Province,PhysicalTacticalEdgeId Edge),PhysicalWorkerId>();
        if(anchors.Count!=0)
            foreach(var crossing in session.KnownGroundCrossings(policy.Owner))
            {
                if(existing.Contains(crossing.Edge) || !destinations.Contains(crossing.A) || !destinations.Contains(crossing.B))
                    continue;
                foreach(var worker in anchors[crossing.A].Concat(anchors[crossing.B]))
                {
                    var key=(worker.CellId,crossing.Edge);
                    if(sites.TryGetValue(key,out var old))
                    {
                        if(worker.Id.Value<old.Value)sites[key]=worker.Id;
                        continue;
                    }
                    if(sites.Count==maxSites)
                        throw new InvalidOperationException("Logistics discovery site budget exceeded.");
                    sites.Add(key,worker.Id);
                }
            }
        var cash=opening.Treasury.Get(policy.Owner).CashScaled-
            GlobalArenaMoneyScale.FromMoneyMicro(policy.MinimumCashReserveMoneyMicro);
        var plans=new List<(StrategicCellId Province,SuefEdgeFundingOrder Funding,PhysicalWorkerId Builder)>();
        foreach(var site in sites.OrderBy(s=>s.Key.Province.Value).ThenBy(s=>s.Key.Edge.FineStrategicEdgeId.Value))
            foreach(var money in sizes.OrderBy(m=>m))
            {
                if(money>policy.MaxMoneyMicro || money>enabled[site.Key.Province].MaxMoneyMicro ||
                    GlobalArenaMoneyScale.FromMoneyMicro(money)>cash ||
                    (BigInteger)money*FoundationConstructionWorkPolicy.WorkMicroPerWholeUnit>
                        (BigInteger)rate*(FoundationConstructionWorkPolicy.WorkMicroPerWholeUnit-1UL))
                    continue;
                if(plans.Count==maxCandidates)
                    throw new InvalidOperationException("Logistics discovery candidate budget exceeded.");
                plans.Add((site.Key.Province,new(policy.Owner,site.Key.Edge,money),site.Value));
            }

        // No conditional graph captures until actual candidate evaluation.
        // Each independent alternative still passes native reservation.
        var frozenPolicy=policy with {Provinces=Array.AsReadOnly(permissions)};
        var candidates=plans.Select(p=>new SuefProvincialLogisticsCandidate(
            SuefProvincialInvestmentDraft.Prepare(session,frozenPolicy,new[]{
                new SuefProvincialInvestmentProposal(p.Province,Ground:p.Funding)}),p.Builder)).ToArray();
        if(!ReferenceEquals(opening,session.Current) || !ReferenceEquals(publication,session.LatestAccepted))
            throw new InvalidOperationException("Opening changed during logistics discovery.");
        return new(opening.Revision,policy.Owner,sites.Count,candidates.Length,Array.AsReadOnly(candidates));
    }
}
