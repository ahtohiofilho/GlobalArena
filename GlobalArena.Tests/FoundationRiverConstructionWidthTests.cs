using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationRiverConstructionWidthTests
{
    private static FoundationMonetaryConstructionPolicy Money(bool enabled) =>
        new(2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL, enabled);

    [Fact]
    public void WidthSurchargeIsUnboundedContinuousInModelAndExactInMoney()
    {
        var policy = Money(true);
        Assert.Equal(0UL, policy.RiverConstructionSurchargeMoneyMicro(0));
        Assert.Equal(20_000UL, policy.RiverConstructionSurchargeMoneyMicro(100));
        Assert.Equal(200_000UL, policy.RiverConstructionSurchargeMoneyMicro(10_000));
        Assert.Equal(2_000_000UL, policy.RiverConstructionSurchargeMoneyMicro(1_000_000));
        Assert.Equal(4_000_000UL, policy.RiverConstructionSurchargeMoneyMicro(4_000_000));
        Assert.Equal(20_000_000UL, policy.RiverConstructionSurchargeMoneyMicro(100_000_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => policy.RiverConstructionSurchargeMoneyMicro(-1));
        Assert.Equal(0UL, Money(false).RiverConstructionSurchargeMoneyMicro(1_000_000));
        Assert.Throws<ArgumentException>(() => new FoundationMonetaryConstructionPolicy(2, 2, 6, 1, true));
        ulong previous = 0;
        foreach (long flow in new long[] { 1, 100, 499_999, 500_000, 500_001, 999_999, 1_000_000, 1_000_001, long.MaxValue })
        {
            ulong actual = policy.RiverConstructionSurchargeMoneyMicro(flow);
            Assert.True(actual >= previous);
            BigInteger square = (BigInteger)2_000_000 * 2_000_000 * flow / 1_000_000;
            Assert.True((BigInteger)actual * actual <= square);
            Assert.True(((BigInteger)actual + 1) * ((BigInteger)actual + 1) > square);
            previous = actual;
        }
    }

    [Fact]
    public void SignedDrainageChangesOnlyConstructionReferenceAndLeavesNaturalMixedFreightIntact()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL), new(25_000UL, 100_000UL), 10_000UL);
        var baseline = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, Money(false));
        var width = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, Money(true));
        var repeated = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, Money(true));
        Assert.Equal(width.Transport.Edges.ToArray(), repeated.Transport.Edges.ToArray());
        var graph = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, operating, Money(false));
        var candidate = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, operating, Money(true));
        Assert.Equal(graph.Links.ToArray(), candidate.Links.ToArray());
        var readings = graph.Thermal.Readings.ToDictionary(r => r.Hydraulic.Edge.Flow.Edge);
        int invisible = 0, visible = 0, zero = 0, slowerCapital = 0;
        foreach (var pair in baseline.Transport.Edges.Zip(width.Transport.Edges))
        {
            var old = pair.First;
            var now = pair.Second;
            long flow = readings.TryGetValue(old.Edge.FineStrategicEdgeId, out var reading) ? reading.Hydraulic.Edge.Flow.FlowRaw : 0;
            ulong surcharge = Money(true).RiverConstructionSurchargeMoneyMicro(flow);
            Assert.Equal(old with { NaturalConstructionCostMoneyMicro = checked(old.NaturalConstructionCostMoneyMicro!.Value + surcharge) }, now);
            if (surcharge == 0UL) { zero++; continue; }
            if (reading.Kind == FoundationFineRiverKind.NotCanonized) invisible++; else visible++;
            ulong i = 4_000_000UL;
            ulong oldCost = FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(old, i);
            ulong newCost = FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(now, i);
            Assert.True(newCost >= oldCost);
            if (newCost > oldCost) slowerCapital++;
        }
        Assert.True(invisible > 0 && visible > 0 && zero > 0 && slowerCapital > 0);
        // Seed the actual signed transport ledger and ensure the mixed
        // snapshot graph accepts and rederives its monetary references.
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var opening = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(width.Transport, world, incidence, fine, signature)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                demo.Session.Snapshot.Civilizations.Civilizations.Select(c => (c, 0UL))));
        var seller = opening.Civilizations.Civilizations.First();
        var actual = FoundationSpillMixedFreightPreview.FromSnapshot(opening, world, incidence, fine, operating, Money(true), seller);
        var replay = FoundationSpillMixedFreightPreview.FromSnapshot(opening, world, incidence, fine, operating, Money(true), seller);
        Assert.Equal(actual.Links.ToArray(), replay.Links.ToArray());
        Assert.Throws<InvalidOperationException>(() =>
            FoundationSpillMixedFreightPreview.FromSnapshot(opening, world, incidence, fine, operating, Money(false), seller));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R245A_WIDTH_PASS invisible={invisible} visible={visible} zero={zero} capital_response={slowerCapital} natural_freight_unchanged=true");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R245BRealFundedRiverCrossingActivatesAndReplaysWithLowerReturnOnSameCapital(bool continuousResistance)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var hydrology = FoundationFineRiverThermalNavigation.Generate(world, incidence, fine);
        // A controlled opening for the same physical crossing in both arms.
        // Select a genuine navigable river, not a fabricated watercourse.
        var reading = hydrology.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)
            .OrderByDescending(r => r.Hydraulic.Edge.Flow.FlowRaw)
            .ThenBy(r => r.Hydraulic.Edge.Flow.Edge.Value).First();
        var crossing = incidence.FineTopology.Edges[checked((int)reading.Hydraulic.Edge.Flow.Edge.Value - 1)];
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var home = crossing.IncidentCellIds[0];
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, home);
        var region = incidence.TileIncidences[checked((int)home.Value - 1)].IncidentCoarseCellIds[0];
        var worker = demo.Session.Snapshot.Workers.Workers.First(w => w.Activity == PhysicalWorkerActivity.Producing);
        var census = demo.Session.Snapshot.Workers.Workers.Select(w => w.Id == worker.Id
            ? w.WithTacticalLocationAndActivity(node, region, PhysicalWorkerActivity.Producing) : w);
        var prepared = demo.Session.Snapshot.WithWorkers(new PhysicalWorkerRuntimeState(census,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r245b-real-funded-crossing", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            prepared.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL), new(25_000UL, 100_000UL), 10_000UL);
        if (continuousResistance)
            operating = new FoundationNaturalTransportSeedingPolicy(operating.Land, operating.Coast,
                operating.Sea, operating.LandSlopeCostMicroPerNormalizedElevation, true);
        const ulong investment = 1_600_000UL;
        var hasher = new CanonicalWorldStateHasher();
        var results = new List<(ulong Reference, ulong Natural, ulong Active)>();
        foreach (bool enabled in new[] { false, true })
        {
            var gameplay = new FoundationGameplayEconomicConfiguration(operating, Money(enabled), policy,
                prepared.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)));
            var signed = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(prepared, world, incidence, fine,
                signature, gameplay);
            var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(signed)
                .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
                .DeployInitialWorkerOrders();
            var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy, fine, signature,
                persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                mixedSettlement: new(world, gameplay));
            ulong Quote(WorldState state) => FoundationSpillMixedFreightPreview.FromSnapshot(
                state, world, incidence, fine, operating, Money(enabled), worker.Owner).Links
                .Single(link => link.GroundEdge == crossing.Id).AtoBHalfMicro;
            var row = beginning.Transport.Edges.Single(e => e.Edge == edge);
            ulong natural = Quote(beginning);
            ulong Cross(ulong rate) => continuousResistance
                ? FoundationRiverTransverseResistance.Apply(rate, reading.Hydraulic.Edge.Flow.FlowRaw)
                : checked(4UL * rate);
            Assert.Equal(2UL * Cross(row.FreePhysicalCostMicroPerWholeCargoUnit), natural);
            var state = beginning;
            for (ulong cycle = 1; cycle <= 2; cycle++)
            {
                var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
                ISimulationCommand[] commands = cycle == 1
                    ? new ISimulationCommand[] { new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL),
                        worker.Owner, edge, investment, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }) }
                    : Array.Empty<ISimulationCommand>();
                var resolved = phase.Resolve(new TurnResolutionInput(state, commands, context), state);
                var next = resolved.ResultingWorldState;
                var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
                Assert.True(sale.UsesMixedFreight);
                Assert.Equal(cycle, next.Treasury.LastSettledEconomicCycleOrdinal);
                Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(state, resolved.EventLog, context)));
                var project = Assert.Single(next.Constructions.Projects);
                Assert.Equal(investment, project.FundedMoneyMicro);
                Assert.Equal(investment, project.RequiredWorkMicro);
                Assert.Equal(cycle == 1 ? 1_000_000UL : investment, project.CompletedWorkMicro);
                Assert.Equal(cycle == 2, project.IsActivated);
                var funding = resolved.Events.OfType<FoundationFundedWorkerIntentEvent>().ToArray();
                Assert.Equal(cycle == 1 ? 1 : 0, funding.Length);
                if (cycle == 1) Assert.Equal(investment, funding[0].MoneyMicro);
                Assert.Equal(state.Treasury.Get(worker.Owner).CashScaled
                    - (cycle == 1 ? GlobalArenaMoneyScale.FromMoneyMicro(investment) : BigInteger.Zero)
                    + sale.Credits.Single(c => c.Civilization == worker.Owner).CashCreditScaled,
                    next.Treasury.Get(worker.Owner).CashScaled);
                var committed = next.Transport.Edges.Single(e => e.Edge == edge);
                Assert.Equal(cycle == 1 ? 0UL : investment, committed.CommittedInvestmentMoneyMicro.GetValueOrDefault());
                Assert.Equal(row.NaturalConstructionCostMoneyMicro, committed.NaturalConstructionCostMoneyMicro);
                if (cycle == 1) Assert.Equal(natural, Quote(next));
                state = next;
            }
            ulong active = Quote(state);
            Assert.Equal(2UL * Cross(FoundationInfrastructureCapitalResponse.ProjectUnitCost(
                row.FreePhysicalCostMicroPerWholeCargoUnit, investment, row.NaturalConstructionCostMoneyMicro!.Value)), active);
            Assert.True(active < natural);
            results.Add((row.NaturalConstructionCostMoneyMicro.Value, natural, active));
            Console.WriteLine($"GA_NEXT_R245B_FUNDED_PASS continuous={continuousResistance} width={enabled} edge={crossing.Id.Value} flow={reading.Hydraulic.Edge.Flow.FlowRaw} reference={row.NaturalConstructionCostMoneyMicro} investment={investment} natural_half_micro={natural} active_half_micro={active} cycles=2 debit=true replay=true");
        }
        Assert.Equal(results[0].Natural, results[1].Natural);
        Assert.True(results[1].Reference > results[0].Reference);
        Assert.True(results[1].Active > results[0].Active);
        Assert.Equal(before, hasher.Compute(demo.Session.Snapshot));
    }
}
