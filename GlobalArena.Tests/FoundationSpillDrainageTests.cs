using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSpillDrainageTests
{
    [Fact]
    public void R243TDirectionalRatesArePositiveBoundedAndPreserveThermalCandidates()
    {
        const ulong baseRate = 25_000UL;
        Assert.Equal(new FoundationRiverDirectionalRate(baseRate, baseRate),
            FoundationRiverDirectionalFreightPreview.Quote(baseRate, 0));
        Assert.Equal(new FoundationRiverDirectionalRate(18_182UL, 40_000UL),
            FoundationRiverDirectionalFreightPreview.Quote(baseRate, 800_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationRiverDirectionalFreightPreview.Quote(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationRiverDirectionalFreightPreview.Quote(baseRate, -1));
        Assert.Throws<OverflowException>(() => FoundationRiverDirectionalFreightPreview.Quote(ulong.MaxValue, 1));
        Assert.Equal(new FoundationRiverDirectionalRate(ulong.MaxValue, ulong.MaxValue),
            FoundationRiverDirectionalFreightPreview.Quote(ulong.MaxValue, 0));
        var previous = FoundationRiverDirectionalFreightPreview.Quote(baseRate, 0);
        foreach (long head in Enumerable.Range(1, 2000).Select(i => (long)i * 1000).Append(long.MaxValue))
        {
            var rate = FoundationRiverDirectionalFreightPreview.Quote(baseRate, head);
            Assert.InRange(rate.DownstreamUnitCostMicro, 16_667UL, baseRate);
            Assert.InRange(rate.UpstreamUnitCostMicro, baseRate, 50_000UL);
            Assert.True(rate.DownstreamUnitCostMicro <= previous.DownstreamUnitCostMicro);
            Assert.True(rate.UpstreamUnitCostMicro >= previous.UpstreamUnitCostMicro);
            previous = rate;
        }
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        var sourceRows = thermal.Readings.ToArray();
        var rates = FoundationRiverDirectionalFreightPreview.Generate(thermal, baseRate);
        Assert.Equal(thermal.SourceIdentity, rates.SourceIdentity);
        Assert.Equal(baseRate, rates.StillWaterUnitCostMicro);
        Assert.Equal(sourceRows, thermal.Readings.ToArray());
        Assert.Equal(sourceRows.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate).ToArray(),
            rates.Readings.Select(r => r.River).ToArray());
        Assert.Equal(176, rates.Readings.Count);
        Assert.Equal(rates.Readings.ToArray(), FoundationRiverDirectionalFreightPreview.Generate(thermal, baseRate).Readings.ToArray());
        foreach (var r in rates.Readings)
        {
            long head = r.River.Hydraulic.HeadDropSumRaw;
            Assert.Equal(FoundationRiverDirectionalFreightPreview.Quote(baseRate, head), r.Rate);
            Assert.InRange(r.Rate.DownstreamUnitCostMicro, 16_667UL, baseRate);
            Assert.InRange(r.Rate.UpstreamUnitCostMicro, baseRate, 50_000UL);
            if (head == 0) Assert.Equal(new FoundationRiverDirectionalRate(baseRate, baseRate), r.Rate);
        }
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243T_PASS candidates={rates.Readings.Count} flat={rates.Readings.Count(r => r.River.Hydraulic.HeadDropSumRaw == 0)} min_down={rates.Readings.Min(r => r.Rate.DownstreamUnitCostMicro)} max_up={rates.Readings.Max(r => r.Rate.UpstreamUnitCostMicro)} base_rate={baseRate} state_preserved=true");
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R243SThermalNavigationPreservesRiverMaskAndHydraulicFlow(ulong seed)
    {
        const long reference = FoundationSpillNavigation.NavigationReferenceFlowRaw;
        const int scale = FoundationFineRiverThermalNavigation.Scale;
        Assert.Equal(0.0, FoundationFineRiverThermalNavigation.FlowProtectionRaw(0));
        Assert.Equal(25_000.0, FoundationFineRiverThermalNavigation.FlowProtectionRaw(reference));
        Assert.InRange(FoundationFineRiverThermalNavigation.FlowProtectionRaw(long.MaxValue),
            49_999.0, 50_000.0);
        Assert.InRange(FoundationFineRiverThermalNavigation.Availability(-900_000, 10 * reference), 0.0, 0.001);
        Assert.Equal(scale, FoundationFineRiverThermalNavigation.AvailabilityMicro(0, reference));
        foreach (long flow in new long[] { 0, reference, 10 * reference })
        {
            double prior = -1;
            for (long t = -scale; t <= scale; t += 5000)
            {
                double factor = FoundationFineRiverThermalNavigation.Availability(t, flow);
                Assert.InRange(factor, 0.0, 1.0);
                Assert.True(factor >= prior);
                Assert.True(FoundationFineRiverThermalNavigation.Availability(t, flow + reference) >= factor);
                prior = factor;
            }
        }
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        var repeat = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        var hydraulic = FoundationSpillNavigation.Generate(thermal.Drainage);
        Assert.Equal(hydraulic.ToArray(), thermal.Readings.Select(r => r.Hydraulic).ToArray());
        Assert.Equal(thermal.Readings.ToArray(), repeat.Readings.ToArray());
        Assert.Equal(thermal.Drainage.CoastalRunoffRaw, repeat.Drainage.CoastalRunoffRaw);
        Assert.Equal(thermal.SourceIdentity, repeat.SourceIdentity);
        foreach (var r in thermal.Readings)
        {
            var row = r.Hydraulic;
            var edge = incidence.FineTopology.Edges[checked((int)row.Edge.Flow.Edge.Value - 1)];
            Assert.Equal(edge.IncidentCellIds.Sum(id => geography.FineTemperatureRaw[checked((int)id.Value - 1)]) / 2.0,
                r.BankTemperatureRaw);
            Assert.InRange(r.AvailabilityMicro, 0, scale);
            Assert.InRange(r.EffectiveSuitabilityRaw, 0.0, row.SuitabilityRaw);
            Assert.Equal(row.Kind == FoundationFineRiverKind.NotCanonized,
                r.Kind == FoundationFineRiverKind.NotCanonized);
            Assert.True(r.Kind != FoundationFineRiverKind.NavigableCandidate ||
                row.Kind == FoundationFineRiverKind.NavigableCandidate);
            Assert.Equal(row.Kind, FoundationFineRiverThermalNavigation.Classify(row, scale));
            if (row.Kind == FoundationFineRiverKind.NavigableCandidate)
                Assert.Equal(FoundationFineRiverKind.River, FoundationFineRiverThermalNavigation.Classify(row, 0));
            bool passes = (Int128)row.Edge.Flow.FlowRaw * 800_000 * r.AvailabilityMicro >=
                (Int128)reference * (800_000 + (Int128)3 * row.HeadDropSumRaw) * scale;
            Assert.Equal(row.Kind == FoundationFineRiverKind.NavigableCandidate && passes,
                r.Kind == FoundationFineRiverKind.NavigableCandidate);
        }
        int rivers = thermal.Readings.Count(r => r.Kind != FoundationFineRiverKind.NotCanonized);
        int candidates = hydraulic.Count(r => r.Kind == FoundationFineRiverKind.NavigableCandidate);
        int available = thermal.Readings.Count(r => r.Kind == FoundationFineRiverKind.NavigableCandidate);
        if (seed == 20261012UL)
        {
            Assert.Equal(526, rivers);
            Assert.Equal(176, candidates);
        }
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243S_PASS seed={seed} rivers={rivers} hydraulic_candidates={candidates} thermal_candidates={available} cold_restricted={candidates - available} runoff={thermal.Drainage.CoastalRunoffRaw} state_preserved=true");
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R243RContinuousNavigationOnThermalSpillGraph(ulong seed)
    {
        Assert.Equal(0.0, FoundationSpillNavigation.Suitability(0, 0));
        Assert.Equal(1_000_000.0, FoundationSpillNavigation.Suitability(1_000_000, 0));
        Assert.True(FoundationSpillNavigation.Suitability(2_000_000, 400_000) >
            FoundationSpillNavigation.Suitability(1_000_000, 400_000));
        Assert.True(FoundationSpillNavigation.Suitability(1_000_000, 0) >
            FoundationSpillNavigation.Suitability(1_000_000, 400_000));
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydro = FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true,
            thermalProfile: FoundationThermalRunoffProfile.R243Q);
        var basin = FoundationFineSpillBasinDrainage.Generate(hydro);
        var rows = FoundationSpillNavigation.Generate(basin);
        Assert.Equal(basin.Edges.Count, rows.Count);
        Assert.Equal(basin.Edges.ToArray(), rows.Select(r => r.Edge).ToArray());
        Assert.Equal(rows.ToArray(), FoundationSpillNavigation.Generate(basin).ToArray());
        var topology = incidence.FineTopology;
        foreach (var r in rows)
        {
            var f = r.Edge.Flow;
            Assert.True(r.HeadDropSumRaw >= 0);
            Assert.Equal(basin.SpillLevelsSumRaw[f.From] - basin.SpillLevelsSumRaw[f.To], r.HeadDropSumRaw);
            Assert.InRange(r.SuitabilityRaw, 0.0, (double)f.FlowRaw);
            var edge = topology.Edges[checked((int)f.Edge.Value - 1)];
            Assert.Contains(f.From, edge.IncidentVertexIds);
            Assert.Contains(f.To, edge.IncidentVertexIds);
            Assert.All(edge.IncidentCellIds, id => Assert.True(
                geography.FineElevationRaw[checked((int)id.Value - 1)] > geography.SeaLevelRaw));
            bool nav = (Int128)f.FlowRaw * 800_000 >=
                (Int128)FoundationSpillNavigation.NavigationReferenceFlowRaw * (800_000 + (Int128)3 * r.HeadDropSumRaw);
            var expected = f.FlowRaw < FoundationSpillNavigation.RiverMinimumFlowRaw
                ? FoundationFineRiverKind.NotCanonized : nav
                ? FoundationFineRiverKind.NavigableCandidate : FoundationFineRiverKind.River;
            Assert.Equal(expected, r.Kind);
        }
        var canonical = rows.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized).ToArray();
        var navigable = canonical.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate).ToArray();
        if (seed == 20261012UL) Assert.Equal(526, canonical.Length);
        long coastLevel = checked(2L * geography.SeaLevelRaw);
        int mouths = navigable.Count(r => basin.SpillLevelsSumRaw[r.Edge.Flow.To] == coastLevel &&
            topology.Vertices[checked((int)r.Edge.Flow.To.Value - 1)].IncidentCellIds.Any(c =>
                geography.FineElevationRaw[checked((int)c.Value - 1)] <= geography.SeaLevelRaw));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243R_PASS seed={seed} canonical={canonical.Length} navigable={navigable.Length} flat={canonical.Count(r => r.HeadDropSumRaw == 0)} flat_nav={navigable.Count(r => r.HeadDropSumRaw == 0)} mouths={mouths} state_preserved=true");
    }

    [Fact]
    public void R243QColderCenterPreservesColdTailAndRecoversRunoff()
    {
        const long scale = FoundationThermalRunoff.Scale;
        const FoundationThermalRunoffProfile profile = FoundationThermalRunoffProfile.R243Q;
        Assert.Equal(-675_000L, FoundationThermalRunoff.R243QCenterRaw);
        Assert.Equal(0.5, FoundationThermalRunoff.LiquidFraction(FoundationThermalRunoff.R243QCenterRaw, profile));
        Assert.InRange(FoundationThermalRunoff.LiquidFraction(-900_000, profile), 0.0, 0.00013);
        Assert.InRange(FoundationThermalRunoff.LiquidFraction(-700_000, profile), 0.26, 0.27);
        Assert.InRange(FoundationThermalRunoff.LiquidFraction(-550_000, profile), 0.99, 1.0);
        double previous = -1;
        for (long t = -scale; t <= scale; t += 1000)
        {
            double fraction = FoundationThermalRunoff.LiquidFraction(t, profile);
            Assert.InRange(fraction, 0.0, 1.0);
            Assert.True(fraction >= previous);
            Assert.True(fraction >= FoundationThermalRunoff.LiquidFraction(t));
            previous = fraction;
        }

        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var original = FoundationFineHydrology.Generate(world, incidence, geography);
        var p = FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true);
        var q = FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true,
            thermalProfile: profile);
        Assert.Equal(original.SourceIdentity, q.SourceIdentity);
        long retained = 0, pRetained = 0, liquid = 0, moistureTotal = 0;
        for (int i = 0; i < q.Fields.Count; i++)
        {
            long moisture = geography.FineMoistureRaw[i];
            Assert.Equal(moisture, q.ClimateMoisture.GetRawValue(i));
            Assert.Equal(p.Fields.GetDownstreamNodeIndex(i), q.Fields.GetDownstreamNodeIndex(i));
            if (q.Fields.LandWater.GetKind(i) != StrategicLandWaterKind.Land) continue;
            long local = q.Fields.WaterAvailability.GetRawValue(i);
            long held = q.RetainedRunoff.GetRawValue(i);
            Assert.Equal(moisture, local + held);
            Assert.InRange(local, p.Fields.WaterAvailability.GetRawValue(i), moisture);
            Assert.Equal(FoundationThermalRunoff.LiquidRaw(moisture, geography.FineTemperatureRaw[i], profile), local);
            retained += held;
            pRetained += p.RetainedRunoff.GetRawValue(i);
            liquid += local;
            moistureTotal += moisture;
        }
        Assert.True(retained > 0 && retained < pRetained);
        Assert.Equal(moistureTotal, liquid + retained);
        Assert.Equal(liquid, Enumerable.Range(0, q.Fields.Count)
            .Where(i => q.Fields.GetDownstreamNodeIndex(i) is null).Sum(i => q.Fields.FlowAccumulation.GetRawValue(i)));
        var raw = FoundationFineBoundaryHydrology.Generate(q);
        Assert.Equal(liquid, raw.Vertices.Sum(v => v.LocalRunoffRaw));
        Assert.Equal(liquid, raw.Vertices.Where(v => v.Downstream is null).Sum(v => v.AccumulatedRunoffRaw));
        var spill = FoundationFineSpillDrainage.Generate(q);
        Assert.Equal(liquid, spill.Vertices.Where(v => v.Downstream is null).Sum(v => v.AccumulatedRunoffRaw));
        var b0 = FoundationFineSpillBasinDrainage.Generate(original);
        var bp = FoundationFineSpillBasinDrainage.Generate(p);
        var bq = FoundationFineSpillBasinDrainage.Generate(q);
        Assert.Equal(liquid, bq.CoastalRunoffRaw);
        var zero = b0.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow.FlowRaw);
        var previousFlows = bp.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow.FlowRaw);
        Assert.Equal(zero.Count, bq.Edges.Count);
        Assert.All(bq.Edges, e => Assert.InRange(e.Flow.FlowRaw, previousFlows[e.Flow.Edge], zero[e.Flow.Edge]));
        Assert.Equal(b0.Basins.SelectMany(b => b.PotentialWholeTiles).OrderBy(x => x.Value).ToArray(),
            bq.Basins.SelectMany(b => b.PotentialWholeTiles).OrderBy(x => x.Value).ToArray());
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243Q_PASS original={moistureTotal} p_retained={pRetained} q_retained={retained} original_rivers={b0.Edges.Count(e => e.Flow.FlowRaw >= 500_000L)} p_rivers={bp.Edges.Count(e => e.Flow.FlowRaw >= 500_000L)} q_rivers={bq.Edges.Count(e => e.Flow.FlowRaw >= 500_000L)} state_preserved=true");
    }

    [Fact]
    public void R243PThermalResponseAndSameWorldConservation()
    {
        const long scale = FoundationThermalRunoff.Scale;
        Assert.Equal(0.5, FoundationThermalRunoff.LiquidFraction(FoundationThermalRunoff.CenterRaw));
        double previous = -1;
        for (long temperature = -scale; temperature <= scale; temperature += 1000)
        {
            double fraction = FoundationThermalRunoff.LiquidFraction(temperature);
            Assert.InRange(fraction, 0.0, 1.0);
            Assert.True(fraction >= previous);
            previous = fraction;
        }
        Assert.InRange(FoundationThermalRunoff.LiquidFraction(FoundationLandClimateResponse.FullSnowRaw), 0.04, 0.05);
        Assert.InRange(FoundationThermalRunoff.LiquidFraction(FoundationLandClimateResponse.SnowStartsRaw), 0.95, 0.96);
        Assert.Equal(0L, FoundationThermalRunoff.LiquidRaw(0, -scale));
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var baseline = FoundationFineHydrology.Generate(world, incidence, geography);
        var cold = FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true);
        Assert.Equal(baseline.SourceIdentity, cold.SourceIdentity);
        Assert.False(baseline.ThermalRunoffEnabled);
        Assert.True(cold.ThermalRunoffEnabled);
        long original = 0, liquid = 0, retained = 0, downstreamTerminals = 0;
        for (int i = 0; i < cold.Fields.Count; i++)
        {
            long moisture = geography.FineMoistureRaw[i];
            Assert.Equal(moisture, cold.ClimateMoisture.GetRawValue(i));
            Assert.Equal(baseline.Fields.GetDownstreamNodeIndex(i), cold.Fields.GetDownstreamNodeIndex(i));
            if (cold.Fields.GetDownstreamNodeIndex(i) is null)
                downstreamTerminals += cold.Fields.FlowAccumulation.GetRawValue(i);
            if (cold.Fields.LandWater.GetKind(i) != StrategicLandWaterKind.Land) continue;
            long local = cold.Fields.WaterAvailability.GetRawValue(i);
            long held = cold.RetainedRunoff.GetRawValue(i);
            Assert.Equal(moisture, local + held);
            Assert.Equal(FoundationThermalRunoff.LiquidRaw(moisture, geography.FineTemperatureRaw[i]), local);
            original += moisture;
            liquid += local;
            retained += held;
        }
        Assert.True(retained > 0);
        Assert.Equal(original, liquid + retained);
        Assert.Equal(liquid, downstreamTerminals);
        var raw = FoundationFineBoundaryHydrology.Generate(cold);
        var baseRaw = FoundationFineBoundaryHydrology.Generate(baseline);
        Assert.Equal(liquid, raw.Vertices.Sum(v => v.LocalRunoffRaw));
        Assert.Equal(liquid, raw.Vertices.Where(v => v.Downstream is null).Sum(v => v.AccumulatedRunoffRaw));
        Assert.Equal(baseRaw.Edges.Select(e => (e.Edge, e.From, e.To)).ToArray(),
            raw.Edges.Select(e => (e.Edge, e.From, e.To)).ToArray());
        var spill = FoundationFineSpillDrainage.Generate(cold);
        var basins = FoundationFineSpillBasinDrainage.Generate(cold);
        var baseBasins = FoundationFineSpillBasinDrainage.Generate(baseline);
        Assert.Equal(liquid, spill.Vertices.Where(v => v.Downstream is null).Sum(v => v.AccumulatedRunoffRaw));
        Assert.Equal(liquid, basins.CoastalRunoffRaw);
        Assert.Equal(baseBasins.Basins.SelectMany(b => b.PotentialWholeTiles).OrderBy(x => x.Value).ToArray(),
            basins.Basins.SelectMany(b => b.PotentialWholeTiles).OrderBy(x => x.Value).ToArray());
        var baseFlows = baseBasins.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow.FlowRaw);
        Assert.All(basins.Edges, e => Assert.InRange(e.Flow.FlowRaw, 0L, baseFlows[e.Flow.Edge]));
        Assert.Equal(basins.Edges.ToArray(), FoundationFineSpillBasinDrainage.Generate(
            FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true)).Edges.ToArray());
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243P_PASS original={original} liquid={liquid} retained={retained} baseline_rivers={baseBasins.Edges.Count(e => e.Flow.FlowRaw >= 500_000L)} thermal_rivers={basins.Edges.Count(e => e.Flow.FlowRaw >= 500_000L)} state_preserved=true");
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R243MCompareRawAndSpillDrainageWithoutChangingWorld(ulong seed)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydro = FoundationFineHydrology.Generate(world, incidence, geography);
        var raw = FoundationFineBoundaryHydrology.Generate(hydro);
        var spill = FoundationFineSpillDrainage.Generate(hydro);
        var repeat = FoundationFineSpillDrainage.Generate(hydro);
        Assert.Equal(raw.SourceIdentity, spill.SourceIdentity);
        Assert.Equal(spill.Vertices.ToArray(), repeat.Vertices.ToArray());
        Assert.Equal(spill.Edges.ToArray(), repeat.Edges.ToArray());
        var topology = incidence.FineTopology;
        var rawBy = raw.Vertices.ToDictionary(v => v.Vertex);
        var by = spill.Vertices.ToDictionary(v => v.Vertex);
        var outgoing = spill.Edges.ToDictionary(e => e.Flow.From);
        var incoming = spill.Edges.GroupBy(e => e.Flow.To)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Flow.FlowRaw));
        Assert.Equal(raw.Vertices.Count(v => v.Kind != FoundationBoundaryHydrologyVertexKind.Marine), by.Count);
        Assert.Equal(by.Count, spill.Vertices.Select(v => v.EscapeRank).Distinct().Count());
        Assert.Equal(spill.Edges.Count, spill.Edges.Select(e => e.Flow.Edge).Distinct().Count());
        foreach (var v in spill.Vertices)
        {
            var original = rawBy[v.Vertex];
            Assert.Equal(original.LocalRunoffRaw, v.LocalRunoffRaw);
            Assert.True(v.RetentionPotentialSumRaw >= 0L);
            Assert.Equal(v.LocalRunoffRaw + incoming.GetValueOrDefault(v.Vertex), v.AccumulatedRunoffRaw);
            if (original.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            {
                Assert.Null(v.Downstream);
                Assert.Equal(2L * geography.SeaLevelRaw, v.SpillLevelSumRaw);
                Assert.False(outgoing.ContainsKey(v.Vertex));
                continue;
            }
            Assert.NotNull(v.Downstream);
            var e = outgoing[v.Vertex];
            var downstream = by[e.Flow.To];
            Assert.Equal(v.Downstream!.Value, e.Flow.To);
            Assert.True(downstream.EscapeRank < v.EscapeRank);
            Assert.Equal(v.AccumulatedRunoffRaw, e.Flow.FlowRaw);
            var physical = topology.Edges[checked((int)e.Flow.Edge.Value - 1)];
            Assert.Contains(v.Vertex, physical.IncidentVertexIds);
            Assert.Contains(e.Flow.To, physical.IncidentVertexIds);
            Assert.All(physical.IncidentCellIds, cell =>
                Assert.True(geography.FineElevationRaw[checked((int)cell.Value - 1)] > geography.SeaLevelRaw));
            Assert.Equal(physical.IncidentCellIds.Sum(cell =>
                geography.FineElevationRaw[checked((int)cell.Value - 1)]), e.BankSillSumRaw);
            Assert.Equal(Math.Max(downstream.SpillLevelSumRaw, e.BankSillSumRaw), v.SpillLevelSumRaw);
            // Bellman minimax inequality over all physically eligible exits.
            foreach (var edgeId in topology.Vertices[checked((int)v.Vertex.Value - 1)].IncidentEdgeIds)
            {
                var edge = topology.Edges[checked((int)edgeId.Value - 1)];
                if (!edge.IncidentCellIds.All(c => geography.FineElevationRaw[checked((int)c.Value - 1)] > geography.SeaLevelRaw))
                    continue;
                var neighbor = by[edge.IncidentVertexIds.Single(id => id != v.Vertex)];
                long sill = edge.IncidentCellIds.Sum(c => geography.FineElevationRaw[checked((int)c.Value - 1)]);
                Assert.True(v.SpillLevelSumRaw <= Math.Max(neighbor.SpillLevelSumRaw, sill));
            }
        }
        long total = raw.Vertices.Sum(v => v.LocalRunoffRaw);
        long rawCoast = raw.Vertices.Where(v => v.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            .Sum(v => v.AccumulatedRunoffRaw);
        long rawSink = raw.Vertices.Where(v => v.Kind == FoundationBoundaryHydrologyVertexKind.InlandSink)
            .Sum(v => v.AccumulatedRunoffRaw);
        long spillCoast = spill.Vertices.Where(v => v.Downstream is null).Sum(v => v.AccumulatedRunoffRaw);
        Assert.Equal(total, checked(rawCoast + rawSink));
        Assert.Equal(total, spillCoast);
        const long minimum = 500_000L;
        int rawCanon = raw.Edges.Count(e => e.FlowRaw >= minimum);
        int spillCanon = spill.Edges.Count(e => e.Flow.FlowRaw >= minimum);
        int rawMouths = raw.Edges.Count(e => e.FlowRaw >= minimum &&
            rawBy[e.To].Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet);
        int spillMouths = spill.Edges.Count(e => e.Flow.FlowRaw >= minimum &&
            rawBy[e.Flow.To].Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet);
        int adverse = spill.Edges.Count(e => rawBy[e.Flow.From].ElevationSumRaw <= rawBy[e.Flow.To].ElevationSumRaw);
        int changed = spill.Edges.Count(e => !raw.Edges.Any(r => r.Edge == e.Flow.Edge && r.From == e.Flow.From));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243M_COMPARE seed={seed} total={total} raw_coast={rawCoast} raw_sink={rawSink} spill_coast={spillCoast} raw_canonical={rawCanon} spill_canonical={spillCanon} raw_mouths={rawMouths} spill_mouths={spillMouths} spill_edges={spill.Edges.Count} changed_directions={changed} retention_vertices={spill.Vertices.Count(v => v.RetentionPotentialSumRaw > 0L)} adverse_raw_height={adverse} state_preserved=true");
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R243NConnectedRetentionComponentsHaveOneExternalOutlet(ulong seed)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydro = FoundationFineHydrology.Generate(world, incidence, fine);
        var spill = FoundationFineSpillDrainage.Generate(hydro);
        var graph = FoundationFineSpillBasinDrainage.Generate(hydro);
        var repeat = FoundationFineSpillBasinDrainage.Generate(hydro);
        Assert.Equal(spill.SourceIdentity, graph.SourceIdentity);
        Assert.Equal(graph.Edges.ToArray(), repeat.Edges.ToArray());
        Assert.Equal(graph.Edges.Count, spill.Edges.Count);
        Assert.Equal(graph.Edges.Count, graph.Edges.Select(e => e.Flow.Edge).Distinct().Count());
        Assert.Equal(spill.Vertices.Sum(v => v.LocalRunoffRaw), graph.CoastalRunoffRaw);
        Assert.Equal(graph.Basins.Count, repeat.Basins.Count);
        var by = spill.Vertices.ToDictionary(v => v.Vertex);
        var outgoing = graph.Edges.ToDictionary(e => e.Flow.From);
        var incoming = graph.Edges.GroupBy(e => e.Flow.To)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Flow.FlowRaw));
        var topo = incidence.FineTopology;
        var seen = new HashSet<StrategicVertexId>();
        int merged = 0, tiles = 0;
        foreach (var (basin, copy) in graph.Basins.Zip(repeat.Basins))
        {
            Assert.Equal(basin.Id, copy.Id);
            Assert.Equal(basin.OutletEdge, copy.OutletEdge);
            Assert.Equal(basin.Vertices.ToArray(), copy.Vertices.ToArray());
            Assert.Equal(basin.PotentialWholeTiles.ToArray(), copy.PotentialWholeTiles.ToArray());
            var members = basin.Vertices.ToHashSet();
            Assert.All(members, v =>
            {
                Assert.True(seen.Add(v));
                Assert.Equal(basin.SpillLevelSumRaw, by[v].SpillLevelSumRaw);
            });
            int retained = members.Count(v => by[v].RetentionPotentialSumRaw > 0L);
            Assert.True(retained > 0);
            if (retained > 1) merged++;
            var exit = Assert.Single(graph.Edges, e => members.Contains(e.Flow.From) && !members.Contains(e.Flow.To));
            Assert.Equal(basin.OutletEdge, exit.Flow.Edge);
            Assert.Equal(basin.OutletFrom, exit.Flow.From);
            Assert.Equal(basin.OutletTo, exit.Flow.To);
            Assert.True(by[exit.Flow.To].SpillLevelSumRaw < basin.SpillLevelSumRaw);
            Assert.True(exit.BankSillSumRaw <= basin.SpillLevelSumRaw);
            foreach (var tile in basin.PotentialWholeTiles)
            {
                var cell = topo.Cells[checked((int)tile.Value - 1)];
                Assert.All(cell.IncidentVertexIds, v => Assert.Contains(v, members));
                Assert.True(2L * fine.FineElevationRaw[checked((int)tile.Value - 1)] < basin.SpillLevelSumRaw);
            }
            tiles += basin.PotentialWholeTiles.Count;
        }
        Assert.All(spill.Vertices.Where(v => v.RetentionPotentialSumRaw > 0L), v => Assert.Contains(v.Vertex, seen));
        foreach (var v in spill.Vertices)
        {
            if (!outgoing.TryGetValue(v.Vertex, out var edge))
            {
                Assert.Null(v.Downstream);
                continue;
            }
            Assert.Equal(v.LocalRunoffRaw + incoming.GetValueOrDefault(v.Vertex), edge.Flow.FlowRaw);
            var physical = topo.Edges[checked((int)edge.Flow.Edge.Value - 1)];
            Assert.Contains(edge.Flow.From, physical.IncidentVertexIds);
            Assert.Contains(edge.Flow.To, physical.IncidentVertexIds);
            Assert.True(by[edge.Flow.To].SpillLevelSumRaw <= v.SpillLevelSumRaw);
        }
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243N_PASS seed={seed} components={graph.Basins.Count} multiple_retention_components={merged} potential_whole_tiles={tiles} canonical={graph.Edges.Count(e => e.Flow.FlowRaw >= 500_000L)} coastal_runoff={graph.CoastalRunoffRaw} state_preserved=true");
    }
}
