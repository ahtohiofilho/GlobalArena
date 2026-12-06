using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationGroundEdgeTravelTimeProjectorTests
{
    private static (WorldState World, PhysicalWorkerRuntimeRecord Worker,
        PhysicalTacticalTileId Destination,
        PhysicalTacticalWorkerMoveEventExecutor Validator) Fixture()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 1);
        var worker = demo.Session.Snapshot.Workers.Workers.First(w =>
            w.Activity == PhysicalWorkerActivity.Producing);
        var fine = FoundationFineFirstPhysicalGeography.Generate(
            demo.Session.GeneratedWorld, demo.Incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(
            demo.Session.GeneratedWorld, demo.Incidence, fine);
        var validator = new PhysicalTacticalWorkerMoveEventExecutor(
            demo.Session.GeneratedWorld, demo.Incidence, fine, signature);
        var location = worker.TacticalTileId!.Value;
        var adjacent = demo.Incidence.FineTopology.Edges
            .Where(edge => edge.IncidentCellIds.Contains(
                location.FineStrategicCellId))
            .Select(edge => edge.IncidentCellIds.Single(
                id => id != location.FineStrategicCellId))
            .Where(id => fine.CanTraverseOnFoot(checked((int)id.Value - 1)))
            .Select(id => new PhysicalTacticalTileId(
                demo.Incidence.Refinement.FineParameters, id))
            .First(tile =>
            {
                try { return validator.CheckEdge(location, tile).HasValue; }
                catch (InvalidOperationException) { return false; }
            });
        var seeded = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            demo.Session.GeneratedWorld, demo.Incidence, fine,
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(1_000UL, 1_000_000UL),
                new FoundationNaturalTransportCostBand(5_000UL, 500_000UL),
                new FoundationNaturalTransportCostBand(25_000UL, 100_000UL),
                10_000UL),
            new FoundationMonetaryConstructionPolicy(
                2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL));
        var bound = demo.Session.Snapshot.DeployInitialPhysicalTransport(
            seeded.Transport, demo.Session.GeneratedWorld, demo.Incidence);
        return (bound, worker, adjacent, validator);
    }

    [Fact]
    public void ExistingActualInfrastructureAndPhysicalEdgeProvideDurationForR165()
    {
        var (world, person, to, validator) = Fixture();
        Assert.True(world.Transport.IsInitialized);
        var hash = new CanonicalWorldStateHasher().Compute(world);
        var policy = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var (travel, reading) = FoundationGroundEdgeTravelTimeProjector.Start(
            world, person, to, validator, policy);
        Assert.Equal(validator.CheckEdge(person.TacticalTileId!.Value, to),
            reading.Edge);
        Assert.Equal(travel.Crossing, reading.Edge);
        Assert.Equal(reading.ImprovedCrossingTimeMicro,
            travel.RemainingTravelMicro);
        Assert.Equal(1_400_000UL,
            reading.NaturalCrossingTimeMicro);
        Assert.True(reading.ImprovedCrossingTimeMicro > 0UL);
        Assert.True(reading.ImprovedCrossingTimeMicro <=
            reading.NaturalCrossingTimeMicro);
        var first = FoundationFractionalEdgeTravelProjector.Advance(
            travel, person, validator);
        Assert.Equal(1_000_000U,
            first.TimeSlices.Sum(x => x.PresenceMicro));
        if (travel.RemainingTravelMicro > 1_000_000UL)
        {
            Assert.NotNull(first.ContinuingTravel);
            var second = FoundationFractionalEdgeTravelProjector.Advance(
                first.ContinuingTravel!, person, validator);
            Assert.True(second.Arrived);
            Assert.Equal(to, second.PhysicalTileAfterTurn);
            Assert.Equal(1_000_000U,
                second.TimeSlices.Sum(x => x.PresenceMicro));
        }
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(world));
    }

    [Fact]
    public void InvestedCrossingIsFasterWithoutCargoTariffOrOwnershipDependency()
    {
        var (world, person, to, validator) = Fixture();
        var id = validator.CheckEdge(person.TacticalTileId!.Value, to)!.Value;
        var raw = world.Transport.Edges.Single(e => e.Edge == id);
        const ulong reference = 1_000_000UL;
        var natural = raw with
        {
            NaturalConstructionCostMoneyMicro = reference,
            CommittedInvestmentMoneyMicro = 0UL
        };
        var policy = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var a = FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(
            natural, policy);
        var b = FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(
            natural with
            {
                CommittedInvestmentMoneyMicro = 3_000_000UL
            }, policy);
        var c = FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(
            natural with
            {
                CommittedInvestmentMoneyMicro = 15_000_000UL
            }, policy);
        Assert.Equal(1_400_000UL, a.ImprovedCrossingTimeMicro);
        Assert.True(b.ImprovedCrossingTimeMicro < a.ImprovedCrossingTimeMicro);
        Assert.True(c.ImprovedCrossingTimeMicro <= b.ImprovedCrossingTimeMicro);
        Assert.Equal(b.ImprovedCrossingTimeMicro,
            FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(
                natural with
                {
                    CommittedInvestmentMoneyMicro = 3_000_000UL,
                    ExternalTariffMicroPerWholeCargoUnit = 800_000UL,
                    CargoMicroAtReferenceLoad =
                        checked(natural.CargoMicroAtReferenceLoad + 1UL),
                    InfrastructureOwner = person.Owner,
                    OwnershipKind = PhysicalTransportOwnershipKind.Owned
                }, policy).ImprovedCrossingTimeMicro);
        Assert.Equal(b,
            FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(
                natural with { CommittedInvestmentMoneyMicro = 3_000_000UL },
                policy));
    }

    [Fact]
    public void ForeignWorkerOrInvalidPolicyCannotStart()
    {
        var (world, worker, to, validator) = Fixture();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationGroundEdgeTravelTimeProjector.Start(
                world, worker, to, validator,
                new FoundationGroundEdgeTravelTimePolicy(0UL)));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationGroundEdgeTravelTimeProjector.Start(
                world, new PhysicalWorkerRuntimeRecord(
                    worker.Id, worker.Owner, worker.CellId,
                    worker.Commodity, worker.OutputMicroPerTurn + 1UL,
                    worker.Activity, worker.DemandMultiplierMicro,
                    worker.TacticalTileId, worker.Occupation),
                to, validator,
                new FoundationGroundEdgeTravelTimePolicy(1_000_000UL)));
        Assert.Throws<ArgumentException>(() =>
            FoundationGroundEdgeTravelTimeProjector.Start(
                world, worker, worker.TacticalTileId!.Value, validator,
                new FoundationGroundEdgeTravelTimePolicy(1_000_000UL)));
    }

    [Fact]
    public void R245DAllRiverFlowsChangeWalkingTimeAndPersistedCrossingsReplay()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, fine);
        var baseTime = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var time = baseTime.BindContinuousRiverResistance(world, incidence, fine, signature);
        var validator = new PhysicalTacticalWorkerMoveEventExecutor(world, incidence, fine, signature);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL,1_000_000UL),new(500_000UL,500_000UL),new(25_000UL,100_000UL),10_000UL,true);
        var money = new FoundationMonetaryConstructionPolicy(2_000_000UL,4_000_000UL,6_000_000UL,1_000_000UL,true);
        var seed = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world,incidence,fine,operating,money);
        var rows = seed.Transport.Edges.ToDictionary(e=>e.Edge);
        var flows = thermal.Readings.ToDictionary(r=>r.Hydraulic.Edge.Flow.Edge);
        int invisible=0,visible=0,zero=0;
        foreach(var edge in incidence.FineTopology.Edges)
        {
            var id = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters,edge.Id);
            var row = rows[id];
            long flow = flows.TryGetValue(edge.Id,out var reading) ? reading.Hydraulic.Edge.Flow.FlowRaw : 0L;
            var quote = FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(row,time);
            ulong expected = FoundationRiverTransverseResistance.Apply(baseTime.NaturalCrossingTimeMicro,flow);
            Assert.Equal(expected,quote.NaturalCrossingTimeMicro);
            Assert.Equal(expected,quote.ImprovedCrossingTimeMicro);
            if(flow==0L) { zero++; continue; }
            if(reading.Kind==FoundationFineRiverKind.NotCanonized) invisible++; else visible++;
            var funded = row with { CommittedInvestmentMoneyMicro = 1_600_000UL };
            Assert.True(FoundationGroundEdgeTravelTimeProjector.FromInfrastructure(funded,time).ImprovedCrossingTimeMicro<expected);
            ulong cost = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row);
            Assert.Equal(FoundationRiverTransverseResistance.Apply(cost,flow),time.ApplyRiverResistance(id,cost));
        }
        Assert.True(invisible>0 && visible>0 && zero>0);

        // Real bank-to-bank crossing, directly booked to exercise the travel
        // journal independently of whether a cheaper detour is preferred.
        var river = thermal.Readings.Where(r=>r.Kind==FoundationFineRiverKind.NavigableCandidate)
            .OrderByDescending(r=>r.Hydraulic.Edge.Flow.FlowRaw).ThenBy(r=>r.Hydraulic.Edge.Flow.Edge.Value).First();
        var crossing = incidence.FineTopology.Edges[checked((int)river.Hydraulic.Edge.Flow.Edge.Value-1)];
        var source = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,crossing.IncidentCellIds[0]);
        var destination = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,crossing.IncidentCellIds[1]);
        var region = incidence.TileIncidences[checked((int)source.FineStrategicCellId.Value-1)].IncidentCoarseCellIds[0];
        var worker = demo.Session.Snapshot.Workers.Workers.First(w=>w.Activity==PhysicalWorkerActivity.Producing);
        var census = demo.Session.Snapshot.Workers.Workers.Select(w=>w.Id==worker.Id
            ? w.WithTacticalLocationAndActivity(source,region,PhysicalWorkerActivity.Producing) : w);
        var opening = demo.Session.Snapshot.WithWorkers(new PhysicalWorkerRuntimeState(census,
                tacticalLocationsAuthoritative:true,occupationsAuthoritative:true))
            .PromoteFineFirstBeforeTransport(world,incidence,fine,signature)
            .DeployInitialFineFirstPhysicalTransport(seed.Transport,world,incidence,fine,signature);
        opening=FoundationPersistedEdgeTravelTransitions.DeployEmpty(opening).DeployInitialWorkerOrders();
        var router = new FoundationConstructionApproachRouter(world,incidence,fine,signature,time);
        var route=router.PlanMove(opening,worker.Id,destination);
        Assert.Equal(FoundationConstructionApproachStatus.RouteAvailable,route.Status);
        BigInteger sum=0;
        for(int i=1;i<route.Path.Count;i++)
            sum+=FoundationGroundEdgeTravelTimeProjector.Quote(opening,validator,route.Path[i-1],route.Path[i],time).ImprovedCrossingTimeMicro;
        Assert.Equal(sum,route.RemainingTravelMicro);
        var direct=FoundationGroundEdgeTravelTimeProjector.Quote(opening,validator,source,destination,time);
        Assert.Equal(direct,FoundationGroundEdgeTravelTimeProjector.Quote(opening,validator,destination,source,time));
        Assert.True(sum<=direct.ImprovedCrossingTimeMicro);
        var hasher=new CanonicalWorldStateHasher();
        var (state,start)=FoundationPersistedEdgeTravelTransitions.StartAndAdvance(opening,worker.Id,destination,validator,time);
        Assert.Equal(hasher.Compute(state),hasher.Compute(FoundationPersistedEdgeTravelTransitions.ReplayStartAndAdvance(opening,start,destination,validator,time)));
        Assert.True(direct.ImprovedCrossingTimeMicro>baseTime.NaturalCrossingTimeMicro);
        var pending=Assert.Single(state.EdgeTravels.Pending);
        Assert.Equal(direct.ImprovedCrossingTimeMicro-1_000_000UL,pending.RemainingMicro);
        Assert.Throws<InvalidOperationException>(()=>FoundationPersistedEdgeTravelTransitions.ReplayStartAndAdvance(opening,start,destination,validator,baseTime));
        ulong turns=1;
        while(state.EdgeTravels.Pending.Any(p=>p.Worker==worker.Id))
        {
            var prior=state;
            var result=FoundationPersistedEdgeTravelTransitions.Advance(prior,worker.Id,validator);
            state=result.State;
            Assert.Equal(hasher.Compute(state),hasher.Compute(FoundationPersistedEdgeTravelTransitions.ReplayAdvance(prior,result.Receipt,validator)));
            turns++;
            Assert.True(turns<=1+(direct.ImprovedCrossingTimeMicro-1)/1_000_000UL);
        }
        Assert.Equal(destination,state.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
        Assert.Equal(1+(direct.ImprovedCrossingTimeMicro-1)/1_000_000UL,turns);
        Console.WriteLine($"GA_NEXT_R245D_MOVEMENT_PASS invisible={invisible} visible={visible} zero={zero} direct_time={direct.ImprovedCrossingTimeMicro} route_time={sum} turns={turns} replay=true");
    }
}
