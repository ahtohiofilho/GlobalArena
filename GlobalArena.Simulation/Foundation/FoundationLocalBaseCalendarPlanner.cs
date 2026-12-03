using System.Numerics;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One local ranking per stationary automatic suffix. No financial
/// evaluation, demand projection, route search, or hypothetical market.
/// The old experimental allocator remains available for historical replay.</summary>
internal static class FoundationLocalBaseCalendarPlanner
{
    internal static IReadOnlyList<CivilizationObservedMarketPrice>? ReadHistory(WorldState opening) =>
        opening.Treasury.LocalPriceHistory;

    internal static FoundationPersistentWorkerSlice[] Plan(WorldState opening,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationAuthoritativeEconomicSettlementPolicy policy,
        IReadOnlyList<FoundationPersistentWorkerSlice> calendar,
        IReadOnlyList<FoundationBaseMarginalInterval> intervals,
        FoundationAgriculturalProductionPolicy agriculture, FoundationMineralProductionPolicy? minerals = null,
        FoundationInventoryDemandProjector? allocationInventory = null)
    {
        if (agriculture.BasicResourceCommodities.Any(c => !policy.Demand.Commodities.Contains(c)))
            throw new InvalidOperationException("Every basic resource requires explicit market demand.");
        if (minerals is not null && (!ReferenceEquals(geography, minerals.Geography) ||
            opening.WorldBinding != minerals.WorldBinding || agriculture.BasicResources is null ||
            !agriculture.BasicResourceCommodities.Select(c => c.Value).OrderBy(v => v).SequenceEqual(new uint[] { 1U, 2U }) ||
            !agriculture.Commodities.Select(c => c.Value).OrderBy(v => v).SequenceEqual(Enumerable.Range(3, 6).Select(v => (uint)v)) ||
            !policy.Demand.Commodities.Select(c => c.Value).OrderBy(v => v).SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v)) ||
            !policy.Cargo.Commodities.Select(c => c.Value).OrderBy(v => v).SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v))))
            throw new InvalidOperationException("Mineral allocation requires signed geography and the complete twenty-item policy.");
        var ordered = calendar.OrderBy(s => s.StartMicro).ThenBy(s => s.Worker.Value).ToArray();
        var indices = ordered.Select((s, i) => (s, i))
            .ToDictionary(x => (x.s.Worker, x.s.StartMicro), x => x.i);
        var workers = opening.Workers.Workers.ToDictionary(w => w.Id);
        var prices = (ReadHistory(opening) ?? Array.Empty<CivilizationObservedMarketPrice>())
            .ToDictionary(p => (p.Node, p.Commodity), p => p.PriceMicro);
        bool marginal = policy.UseExperimentalLocalMarginalAllocation;
        // This explicit experimental local proxy requires positive,
        // occupation-independent demand, not a fixed numerical calibration.
        // Demand must not depend on the occupation we choose.
        var demand = new Dictionary<(PhysicalTacticalTileId, CommodityId), ulong>();
        var totalSupply = new Dictionary<(PhysicalTacticalTileId, CommodityId), ulong>();
        var ownSupply = new Dictionary<(CivilizationId, PhysicalTacticalTileId, CommodityId), ulong>();
        void Reserve(CivilizationId owner, PhysicalTacticalTileId node, CommodityId item, ulong goods)
        {
            var marketKey = (node, item);
            var ownKey = (owner, node, item);
            totalSupply[marketKey] = checked(totalSupply.GetValueOrDefault(marketKey) + goods);
            ownSupply[ownKey] = checked(ownSupply.GetValueOrDefault(ownKey) + goods);
        }
        if (marginal)
        {
            if (minerals is null || allocationInventory is null ||
                policy.Demand.Commodities.Any(item =>
                {
                    var intensities = Enum.GetValues<FoundationPhysicalDemandProfile>()
                        .Select(profile => policy.Demand.IntensityMicroPerWorker(profile, item)).ToArray();
                    return intensities.Any(value => value == 0UL) || intensities.Distinct().Count() != 1;
                }))
                throw new InvalidOperationException("Marginal allocation experiment requires positive occupation-independent demand.");
            // Presence is the complete actual time calendar, including
            // movement and construction, before automatic occupation choices.
            var schedule = ordered.Select(s => new FoundationWorkerTemporalNodeSlice(
                s.Worker, s.Node, s.DurationMicro,
                s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U,
                s.Activity, s.Occupation)).ToArray();
            var presence = FoundationPhysicalPresenceDemographicProjector.Project(opening, schedule, policy.Demand);
            foreach (var row in presence.Demand.Concat(allocationInventory.Project(opening)))
            {
                var key = (row.Node, row.Commodity);
                demand[key] = checked(demand.GetValueOrDefault(key) + row.DemandMicro);
            }
            foreach (var g in ordered.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
                .GroupBy(s => (s.Worker, s.Node, s.Occupation, s.Crop, s.Mineral)))
            {
                var person = workers[g.Key.Worker];
                var quote = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(opening, person,
                    g.Key.Node, g.Key.Occupation, g.Key.Crop, agriculture, g.Key.Mineral, minerals);
                ulong effort = g.Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro));
                Reserve(person.Owner, g.Key.Node, quote.Commodity,
                    FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening, person, quote.WholeTurnOutput, effort));
            }
        }
        var reservations = new Dictionary<(CivilizationId, PhysicalTacticalTileId),
            Dictionary<(PhysicalWorkerOccupation, byte?, FoundationMineralId?), uint>>();
        foreach (var interval in intervals.OrderBy(i => i.Worker.Value).ThenBy(i => i.StartMicro))
        {
            var index = indices[(interval.Worker, interval.StartMicro)];
            var idle = ordered[index];
            var worker = workers[idle.Worker];
            if (idle.Activity != PhysicalWorkerActivity.Other || idle.Occupation != PhysicalWorkerOccupation.Unassigned ||
                idle.ProjectId.HasValue || idle.ProductiveProjectId.HasValue || idle.Crop.HasValue || idle.Mineral.HasValue || idle.DurationMicro == 0U)
                throw new InvalidOperationException("Only available stationary effort can be allocated.");
            if (geography.SurfaceAtIndex(checked((int)idle.Node.FineStrategicCellId.Value - 1)) != FoundationFineSurfaceKind.Land)
                continue;
            var key = (worker.Owner, idle.Node);
            if (!reservations.TryGetValue(key, out var counts))
            {
                counts = new();
                reservations.Add(key, counts);
            }
            var eligible = FoundationBaseMarginalRevenueEvaluator.EligibleActivities(
                worker, idle, incidence, geography, policy, agriculture, null);
            if (agriculture.BasicResources is not null)
            {
                eligible.RemoveAll(c => c.Role is PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining);
                eligible.Add((PhysicalWorkerOccupation.Forestry, null, PhysicalWorkerActivity.Producing));
                eligible.Add((PhysicalWorkerOccupation.Mining, null, PhysicalWorkerActivity.Producing));
            }
            var choices = eligible.Select(c => (c.Role, c.Crop, Mineral: (FoundationMineralId?)null)).ToList();
            if (minerals is not null)
                foreach (var item in minerals.AvailableAt(idle.Node))
                    if (minerals.ResolvePrimitive(idle.Node, item.Mineral).WholeTurnOutput > 0UL)
                        choices.Add((PhysicalWorkerOccupation.Mining, null, item.Mineral));
            var candidates = choices.Select(choice =>
            {
                var output = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(opening, worker,
                    idle.Node, choice.Role, choice.Crop, agriculture, choice.Mineral, minerals);
                ulong goods = FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening, worker, output.WholeTurnOutput, idle.DurationMicro);
                ulong? observed = prices.TryGetValue((idle.Node, output.Commodity), out var price) ? price : null;
                var profile = choice.Role switch
                {
                    PhysicalWorkerOccupation.Agriculture => FoundationPhysicalDemandProfile.AgricultureProduction,
                    PhysicalWorkerOccupation.Forestry => FoundationPhysicalDemandProfile.ForestryProduction,
                    _ => FoundationPhysicalDemandProfile.MiningProduction
                };
                ulong reference = minerals is null ? FoundationSettledLocalPriceSnapshot.InitialReferencePriceMicro :
                    observed.HasValue ? 0UL : FoundationLocalBaseRevenueRanker.EstimateUnobservedPrice(
                        policy.Demand.IntensityMicroPerWorker(profile, output.Commodity),
                        worker.DemandMultiplierMicro, output.WholeTurnOutput);
                return new FoundationLocalBaseCandidate(choice.Role, choice.Crop, goods, observed, reference)
                    { Mineral = choice.Mineral };
            }).ToArray();
            FoundationLocalBaseCandidate? selected;
            if (!marginal)
                selected = FoundationLocalBaseRevenueRanker.SelectForCalendar(candidates, counts, minerals is not null);
            else
            {
                selected = null;
                BigInteger best = BigInteger.Zero;
                foreach (var candidate in candidates.OrderBy(c => c.Occupation).ThenBy(c => c.Crop).ThenBy(c => c.Mineral))
                {
                    var item = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(opening, worker,
                        idle.Node, candidate.Occupation, candidate.Crop, agriculture, candidate.Mineral, minerals).Commodity;
                    var score = LocalMarginalGross(demand.GetValueOrDefault((idle.Node, item)),
                        totalSupply.GetValueOrDefault((idle.Node, item)),
                        ownSupply.GetValueOrDefault((worker.Owner, idle.Node, item)), candidate.PotentialGoodsMicro);
                    if (score > best)
                    {
                        best = score;
                        selected = candidate;
                    }
                }
                if (selected is not null)
                {
                    var item = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(opening, worker,
                        idle.Node, selected.Occupation, selected.Crop, agriculture, selected.Mineral, minerals).Commodity;
                    Reserve(worker.Owner, idle.Node, item, selected.PotentialGoodsMicro);
                }
            }
            if (selected is null) continue;
            ordered[index] = idle with { Activity = PhysicalWorkerActivity.Producing,
                Occupation = selected.Occupation, Crop = selected.Crop, Mineral = selected.Mineral };
            var activity = (selected.Occupation, selected.Crop, selected.Mineral);
            counts[activity] = checked(counts.GetValueOrDefault(activity) + 1U);
        }
        return ordered;
    }

    // Counterfactual gross receipt difference at one shared local market.
    // No remote demand, freight or price history is inferred; not settlement.
    // Use the exact continuous sqrt(D/Q) curve with canonical integer quotes.
    internal static BigInteger LocalMarginalGross(ulong demand, ulong total, ulong own, ulong added)
    {
        if (own > total) throw new ArgumentException("Own supply exceeds total local supply.");
        if (added == 0UL || demand == 0UL) return BigInteger.Zero;
        BigInteger Price(ulong goods) => goods == 0UL ? BigInteger.Zero :
            FoundationInfrastructureCapitalResponse.IntegerSquareRoot((BigInteger)demand * 1_000_000UL * 1_000_000UL / goods);
        return (BigInteger)checked(own + added) * Price(checked(total + added)) - (BigInteger)own * Price(total);
    }
}
