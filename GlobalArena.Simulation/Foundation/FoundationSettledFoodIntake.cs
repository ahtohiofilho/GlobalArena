using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public sealed record FoundationWorkerFoodIntake(PhysicalWorkerId Worker, CommodityId Commodity, ulong ConsumedMicro);

/// <summary>Read-only cycle observation. Actual market deliveries are consumption under
/// the closed-market game rule; individual shares are modeled, not measured.</summary>
public static class FoundationSettledFoodIntake
{
    internal static FoundationWorkerFoodIntake[] Attribute(WorldState opening,
        FoundationTemporalEconomicTurnInputs temporal, FoundationPhysicalGlobalMarginalCoordinationPlan plan,
        IReadOnlyCollection<CommodityId> foods) =>
        AttributeDeliveries(opening, temporal, plan.Candidates.Select(c => (c.Buyer,c.BuyerTile,c.Commodity,c.GoodsMicro)), foods);

    internal static FoundationWorkerFoodIntake[] AttributeAccounting(WorldState opening,
        FoundationTemporalEconomicTurnInputs temporal, IEnumerable<FoundationPhysicalEconomicAccountingLine> lines,
        IReadOnlyCollection<CommodityId> foods) =>
        AttributeDeliveries(opening, temporal, lines.Select(c => (c.Buyer,c.BuyerTile,c.Commodity,c.GoodsMicro)), foods);

    private static FoundationWorkerFoodIntake[] AttributeDeliveries(WorldState opening,
        FoundationTemporalEconomicTurnInputs temporal,
        IEnumerable<(CivilizationId Buyer, PhysicalTacticalTileId BuyerTile, CommodityId Commodity, ulong GoodsMicro)> deliveries,
        IReadOnlyCollection<CommodityId> foods)
        => AttributeByPresence(opening.Workers.Workers,
            temporal.Slices.Select(s => (s.Worker, s.Node, (ulong)s.PresenceMicro)),
            deliveries, foods,
            food => temporal.Production.Where(p => p.Commodity == food)
                .Aggregate(0UL, (sum, p) => checked(sum + p.ProducedMicro)));

    // Shared exact attribution for the native calendar and the accepted
    // SUEF witness. Explicit census/presence and output, no new food law.
    internal static FoundationWorkerFoodIntake[] AttributeByPresence(
        IReadOnlyList<PhysicalWorkerRuntimeRecord> census,
        IEnumerable<(PhysicalWorkerId Worker, PhysicalTacticalTileId Node, ulong PresenceMicro)> slices,
        IEnumerable<(CivilizationId Buyer, PhysicalTacticalTileId BuyerTile, CommodityId Commodity, ulong GoodsMicro)> deliveries,
        IReadOnlyCollection<CommodityId> foods, Func<CommodityId, ulong> produced)
    {
        var owners = census.ToDictionary(w => w.Id, w => w.Owner);
        var presence = slices.GroupBy(s => (Owner: owners[s.Worker], s.Node))
            .ToDictionary(g => g.Key, g => g.GroupBy(s => s.Worker)
                .Select(w => (Worker: w.Key, Time: w.Aggregate(0UL, (sum, s) => checked(sum + s.PresenceMicro))))
                .OrderBy(w => w.Worker.Value).ToArray());
        var foodSet = foods.ToHashSet();
        var totals = owners.Keys.ToDictionary(w => w, w => foods.ToDictionary(c => c, _ => 0UL));
        foreach (var delivery in deliveries.Where(c => foodSet.Contains(c.Commodity))
            .GroupBy(c => (c.Buyer, c.BuyerTile, c.Commodity)))
        {
            ulong quantity = delivery.Aggregate(0UL, (sum, c) => checked(sum + c.GoodsMicro));
            if (!presence.TryGetValue((delivery.Key.Buyer, delivery.Key.BuyerTile), out var workers))
                throw new InvalidOperationException("Food delivery without actual buyer presence.");
            var shares = Split(quantity, workers.Select(w => (w.Worker, w.Time)).ToArray());
            foreach (var share in shares)
                totals[share.Worker][delivery.Key.Commodity] = checked(totals[share.Worker][delivery.Key.Commodity] + share.Quantity);
        }
        var rows = totals.OrderBy(w => w.Key.Value).SelectMany(w => w.Value.OrderBy(c => c.Key.Value)
            .Select(c => new FoundationWorkerFoodIntake(w.Key, c.Key, c.Value))).ToArray();
        foreach (var food in foods)
            if (rows.Where(r => r.Commodity == food).Aggregate(0UL, (sum, r) => checked(sum + r.ConsumedMicro)) !=
                produced(food))
                throw new InvalidOperationException("Individual food attribution did not conserve settled crop output.");
        return rows;
    }

    // Largest remainder per buyer/node/food, sorted stable worker identity for ties.
    public static IReadOnlyList<(PhysicalWorkerId Worker, ulong Quantity)> Split(ulong quantity,
        IReadOnlyList<(PhysicalWorkerId Worker, ulong Time)> workers)
    {
        if (workers.Count == 0 || workers.Any(w => !w.Worker.IsValid || w.Time == 0) ||
            workers.Select(w => w.Worker).Distinct().Count() != workers.Count)
            throw new ArgumentException("Food attribution requires unique workers with positive presence.");
        ulong time = workers.Aggregate(0UL, (sum, w) => checked(sum + w.Time));
        var shares = workers.Select(w => {
            UInt128 n = (UInt128)quantity * w.Time;
            return (w.Worker, Quantity: (ulong)(n / time), Remainder: n % time);
        }).OrderByDescending(w => w.Remainder).ThenBy(w => w.Worker.Value).ToArray();
        ulong left = quantity - shares.Aggregate(0UL, (sum, w) => checked(sum + w.Quantity));
        return Array.AsReadOnly(shares.Select((w, i) => (w.Worker, checked(w.Quantity + ((ulong)i < left ? 1UL : 0UL))))
            .OrderBy(w => w.Worker.Value).ToArray());
    }

    public static CanonicalNutritionCandidateResult Evaluate(PhysicalWorkerId worker,
        IReadOnlyList<FoundationWorkerFoodIntake> settled, IReadOnlyDictionary<CommodityId, double> conversions,
        CanonicalNutritionCandidateParameters parameters, Func<double, double>? sufficiency = null)
    {
        ArgumentNullException.ThrowIfNull(settled);
        ArgumentNullException.ThrowIfNull(conversions);
        var foods = settled.Where(r => r.Worker == worker).ToArray();
        if (!worker.IsValid || conversions.Count != 6 || foods.Length != 6 ||
            foods.Any(r => !conversions.ContainsKey(r.Commodity)))
            throw new ArgumentException("Nutrition requires six explicit settled foods and conversions.");
        return new CanonicalNutritionCandidateEvaluator().Evaluate(1.0,
            foods.Select(r => new CanonicalNutritionFoodIntake(r.Commodity, r.ConsumedMicro, conversions[r.Commodity])),
            parameters, sufficiency);
    }

    // Diagnostic only. Equal S conversions and beta=0.44 are explicit
    // test inputs, not biological constants or a production configuration.
    internal static void ObserveRootNutrition(ulong cycle, WorldState opening,
        IReadOnlyList<FoundationWorkerFoodIntake> settled)
    {
        var workers = opening.Workers.Workers.ToDictionary(w => w.Id, w => w.Owner);
        var groups = settled.GroupBy(r => r.Worker).ToDictionary(g => g.Key, g => g.ToArray());
        if (!groups.Keys.ToHashSet().SetEquals(workers.Keys))
            throw new InvalidOperationException("Nutrition evidence does not cover opening workers.");
        var evaluator = new CanonicalNutritionCandidateEvaluator();
        foreach (var owner in workers.GroupBy(w => w.Value).OrderBy(g => g.Key.Value))
        {
            var results = owner.OrderBy(w => w.Key.Value).Select(w =>
            {
                var food = groups[w.Key];
                if (!food.Select(r => r.Commodity.Value).OrderBy(v => v)
                    .SequenceEqual(Enumerable.Range(3, 6).Select(v => (uint)v)))
                    throw new InvalidOperationException("Expected six settled crops per worker.");
                var reading = evaluator.EvaluateRoot(1, food.Select(r =>
                    new CanonicalNutritionFoodIntake(r.Commodity, r.ConsumedMicro, 0.000001)), 0.44);
                var fixedReading = FoundationRootNutritionFixedPoint.Evaluate(
                    FoundationRootNutritionFixedPoint.Micro, food.Select(r =>
                        new FoundationRootNutritionInput(r.Commodity, r.ConsumedMicro, 1_000_000UL)),
                    11UL, 25UL);
                double exactFloor = (double)fixedReading.EfficiencyMicro / FoundationRootNutritionFixedPoint.Micro;
                if (exactFloor - reading.HumanEfficiency > 1e-10 ||
                    reading.HumanEfficiency - exactFloor > 0.0000010001)
                    throw new InvalidOperationException("Fixed-point root differs from the diagnostic reference.");
                var effort = FoundationRootNutritionFixedPoint.WorkFromPriorClose(cycle,
                    checked(cycle + 1UL), 1_000_000UL, fixedReading);
                if (effort != fixedReading.EfficiencyMicro * 1_000_000UL)
                    throw new InvalidOperationException("Full-turn effective work mismatch.");
                return reading;
            }).ToArray();
            Console.WriteLine($"GA_NEXT_R240N3_FIXED cycle={cycle} owner={owner.Key.Value} workers={results.Length} parity=true next_cycle_only=true shadow=true");
            Console.WriteLine(FormattableString.Invariant($"GA_NEXT_R240N1_ROOT cycle={cycle} owner={owner.Key.Value} workers={results.Length} zero={results.Count(r => r.FoodPerWorkerTurn == 0)} min_h={results.Min(r => r.HumanEfficiency):R} mean_h={results.Average(r => r.HumanEfficiency):R} max_h={results.Max(r => r.HumanEfficiency):R} shadow=true"));
        }
    }
}
