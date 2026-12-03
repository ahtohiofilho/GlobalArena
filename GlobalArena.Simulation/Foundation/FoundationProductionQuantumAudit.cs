using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Read-only native QA over actual calendar groups and opening technical
/// quotes. The minimum-positive-H probe never changes the canonical ledger,
/// market, calendar, treasury or subsequent nutrition.</summary>
public static class FoundationProductionQuantumAudit
{
    public sealed record Reading(int Groups, int PositiveQuoteGroups,
        int ZeroQuoteGroups, int ZeroEfficiencyGroups, int ActualQuantizedGroups,
        int MinimumHQuantizedGroups, int MinimumHFullTurnZeroGroups,
        int BoundaryProbes, BigInteger MinPositiveQuoteMicro,
        BigInteger MaxMinimumHDurationMicro, BigInteger ActualGoodsMicro,
        int ZeroFoodWorkersWithPositiveWorldFood, BigInteger WorldFoodMicro);

    public static Reading Evaluate(WorldState opening,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,
        FoundationAgriculturalProductionPolicy agriculture,
        FoundationMineralProductionPolicy minerals,
        IReadOnlyList<FoundationWorkerFoodIntake> food, ulong settledGoodsMicro)
    {
        var ledger = opening.HumanEfficiency ??
            throw new InvalidOperationException("Quantum audit requires a canonical efficiency ledger.");
        const ulong micro = 1_000_000UL;
        const ulong minimumH = 1_000UL;
        if (!ledger.AppliesToProduction || ledger.SubsistenceMicroPerWholeGood != micro ||
            ledger.SourceCycle != opening.Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Quantum audit requires the active canonical conversion and preceding ledger.");
        var workers = opening.Workers.Workers.ToDictionary(w => w.Id);
        int groups = 0, positive = 0, zeroQuote = 0, zeroH = 0, actualZero = 0,
            stressZero = 0, stressFullZero = 0, probes = 0;
        BigInteger minQuote = 0, maxDuration = 0, actualTotal = 0;
        BigInteger denominator = (BigInteger)micro * micro;
        foreach (var g in timeline.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
            .GroupBy(s => (s.Worker, s.Node, s.Occupation, s.Crop, s.Mineral)))
        {
            var worker = workers[g.Key.Worker];
            ulong time = g.Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro));
            if (time == 0UL || time > micro)
                throw new InvalidOperationException("Invalid productive group duration.");
            var quote = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(
                opening, worker, g.Key.Node, g.Key.Occupation, g.Key.Crop, agriculture,
                g.Key.Mineral, minerals).WholeTurnOutput;
            var h = ledger.ReadProductionEfficiency(worker, opening.Treasury.LastSettledEconomicCycleOrdinal);
            if (!h.IsZero && h < minimumH)
                throw new InvalidOperationException("Positive canonical H below proved intake boundary.");
            var numerator = (BigInteger)quote * time * h;
            var actual = FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening, worker, quote, time);
            if ((BigInteger)actual != numerator / denominator)
                throw new InvalidOperationException("Native output differs from exact grouped floor.");
            BigInteger sliceNumerator = g.Aggregate(BigInteger.Zero,
                (sum, s) => sum + (BigInteger)quote * s.DurationMicro * h);
            if (sliceNumerator != numerator)
                throw new InvalidOperationException("Identical slices must conserve unrounded work.");
            actualTotal += actual;
            groups++;
            if (h.IsZero) zeroH++;
            if (quote == 0UL) { zeroQuote++; continue; }
            positive++;
            if (minQuote.IsZero || quote < minQuote) minQuote = quote;
            if (!h.IsZero && actual == 0UL) actualZero++;
            BigInteger perTime = (BigInteger)quote * minimumH;
            BigInteger threshold = (denominator + perTime - 1) / perTime;
            if (threshold > maxDuration) maxDuration = threshold;
            if (FoundationRootNutritionFixedPoint.ProjectGoods(quote, time, minimumH).IsZero)
                stressZero++;
            if (threshold > micro)
            {
                stressFullZero++;
                if (!FoundationRootNutritionFixedPoint.ProjectGoods(quote, micro, minimumH).IsZero)
                    throw new InvalidOperationException("Unexpected full-turn stress output.");
            }
            else
            {
                ulong first = checked((ulong)threshold);
                if (!FoundationRootNutritionFixedPoint.ProjectGoods(quote, first - 1UL, minimumH).IsZero ||
                    FoundationRootNutritionFixedPoint.ProjectGoods(quote, first, minimumH).Sign <= 0)
                    throw new InvalidOperationException("Real quote first-quantum boundary mismatch.");
                probes++;
            }
        }
        if (actualTotal != settledGoodsMicro)
            throw new InvalidOperationException("Grouped audit differs from actual settled goods.");
        var foodGroups = food.GroupBy(r => r.Worker).ToDictionary(g => g.Key, g =>
            g.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro));
        if (!foodGroups.Keys.ToHashSet().SetEquals(workers.Keys))
            throw new InvalidOperationException("Food audit differs from opening census.");
        BigInteger worldFood = foodGroups.Values.Aggregate(BigInteger.Zero, (sum, f) => sum + f);
        int zeroFood = worldFood.IsZero ? 0 : foodGroups.Values.Count(f => f.IsZero);
        return new(groups, positive, zeroQuote, zeroH, actualZero, stressZero,
            stressFullZero, probes, minQuote, maxDuration, actualTotal, zeroFood, worldFood);
    }
}
