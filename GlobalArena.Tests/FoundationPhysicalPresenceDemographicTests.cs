using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationPhysicalPresenceDemographicTests
{
    private static (WorldState State,
        FoundationActivityCommodityDemandPolicy Demand,
        CivilizationId[] Owners) Fixture()
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)),
            workersPerCivilization: 1);
        var state = host.Session.Snapshot;
        var goods = new[] { new CommodityId(1U), new CommodityId(2U) };
        var policy = new FoundationActivityCommodityDemandPolicy(
            goods,
            Enum.GetValues<FoundationPhysicalDemandProfile>()
                .SelectMany(profile => goods.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(
                        profile, item, 1_000_000UL))));
        return (state, policy, state.Civilizations.Civilizations.ToArray());
    }

    [Fact]
    public void GlobalPoolAllowsSevenBirthsInOneOwnerAndZeroInSixOthers()
    {
        // Seven synthetic owners, eleven opening workers each. All eligible
        // positive weights belong to one owner: no owner quota is permitted.
        var rows = Enumerable.Range(0, 77).Select(i =>
            (Worker: new PhysicalWorkerId((ulong)i + 1UL),
             Weight: i < 11 ? (ulong)i + 1UL : 0UL)).ToArray();
        var a = FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
            rows, 7, "seven-owner-fixture", 13UL);
        var b = FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
            rows.Reverse(), 7, "seven-owner-fixture", 13UL);
        Assert.Equal(7, a.Count);
        Assert.Equal(7, a.Distinct().Count());
        Assert.All(a, id => Assert.InRange(id.Value, 1UL, 11UL));
        Assert.Equal(a.ToArray(), b.ToArray());
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
                rows, 7, "seven-owner-fixture", 12UL));
    }

    [Fact]
    public void GlobalPoolStopsOnExhaustionAndDoesNotBootstrapZeroWeights()
    {
        var rows = Enumerable.Range(1, 7).Select(i =>
            (Worker: new PhysicalWorkerId((ulong)i), Weight: i == 2 || i == 4 ? 5UL : 0UL)).ToArray();
        var selected = FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
            rows, 7, "exhaustion-fixture", 13UL);
        Assert.Equal(new ulong[] { 2UL, 4UL }, selected.Select(id => id.Value).OrderBy(v => v).ToArray());
        Assert.Empty(FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
            rows.Select(r => (r.Worker, 0UL)), 7, "zero-fixture", 13UL));
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
                rows.Append(rows[0]), 7, "duplicate-fixture", 13UL));
    }

    [Fact]
    public void GlobalPoolUsesIndividualWeightsWithoutOwnerNormalization()
    {
        var rows = new[] { (new PhysicalWorkerId(1UL), 1UL), (new PhysicalWorkerId(2UL), 9UL) };
        int heavy = Enumerable.Range(13, 1000).Count(t =>
            FoundationPhysicalPresenceDemographicProjector.SelectGlobalAutomaticParents(
                rows, 1, "individual-weight-fixture", (ulong)t).Single().Value == 2UL);
        Assert.InRange(heavy, 840, 960);
    }

    [Fact]
    public void FortyPercentTravelAndSixtyPercentWorkPreserveTimeAndSplitDemand()
    {
        var (world, policy, owners) = Fixture();
        var traveler = world.Workers.Workers.Single(w =>
            w.Activity == PhysicalWorkerActivity.Traveling);
        var original = traveler.TacticalTileId!.Value;
        var target = new PhysicalTacticalTileId(
            original.FineGoldbergParameters,
            new StrategicCellId(original.FineStrategicCellId.Value + 1UL));
        var arrival = FoundationPhysicalPresenceDemographicProjector
            .ArrivalWithinTurn(traveler.Id, original, target, 400_000U);
        Assert.Equal(2, arrival.Count);
        Assert.Equal(400_000U, arrival[0].PresenceMicro);
        Assert.Equal(0U, arrival[0].ProductiveEffortMicro);
        Assert.Equal(600_000U, arrival[1].PresenceMicro);
        Assert.Equal(600_000U, arrival[1].ProductiveEffortMicro);

        var staying = world.Workers.Workers.Single(w => w.Id != traveler.Id);
        var schedule = arrival.Concat(new[]
        {
            new FoundationWorkerTemporalNodeSlice(staying.Id,
                staying.TacticalTileId!.Value, 1_000_000U, 1_000_000U,
                PhysicalWorkerActivity.Producing)
        }).ToArray();
        var hash = new CanonicalWorldStateHasher().Compute(world);
        var a = FoundationPhysicalPresenceDemographicProjector.Project(
            world, schedule, policy);
        var b = FoundationPhysicalPresenceDemographicProjector.Project(
            world, schedule.Reverse().ToArray(), policy);
        Assert.Equal(2_000_000UL, a.WorkerTurnMicro);
        Assert.Equal(a.ScheduleDigest, b.ScheduleDigest);
        Assert.Equal(a.Buckets, b.Buckets);
        Assert.Equal(a.Demand, b.Demand);
        Assert.Equal(400_000UL, a.Buckets.Single(x =>
            x.Owner == traveler.Owner && x.Node == original).PresenceMicro);
        Assert.Equal(600_000UL, a.Buckets.Single(x =>
            x.Owner == traveler.Owner && x.Node == target).PresenceMicro);
        Assert.Equal(600_000UL, a.Buckets.Single(x =>
            x.Owner == traveler.Owner && x.Node == target).ProductiveEffortMicro);
        Assert.Equal(400_000UL, a.Demand.Single(x =>
            x.Owner == traveler.Owner && x.Node == original &&
            x.Commodity == new CommodityId(1U)).DemandMicro);
        Assert.Equal(600_000UL, a.Demand.Single(x =>
            x.Owner == traveler.Owner && x.Node == target &&
            x.Commodity == new CommodityId(1U)).DemandMicro);
        Assert.Equal(4_000_000UL, a.Demand.Aggregate(0UL,
            (sum, x) => checked(sum + x.DemandMicro)));

        var births = FoundationPhysicalPresenceDemographicProjector.PlanBirths(
            world, a, owners, turn: 17);
        var replay = FoundationPhysicalPresenceDemographicProjector.PlanBirths(
            world, b, owners.Reverse().ToArray(), turn: 17);
        Assert.Equal(births.Births, replay.Births);
        Assert.Equal(2, births.Births.Count);
        Assert.All(births.Births, x =>
            Assert.Contains(a.Buckets, row =>
                row.Owner == x.Owner && row.Node == x.NatalNode));
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(world));
    }

    [Fact]
    public void ExplicitZeroDemandFollowsNoWorkerWhileFoodFollowsActualPresence()
    {
        var (world,_,_)=Fixture();
        var traveler=world.Workers.Workers.Single(w=>w.Activity==PhysicalWorkerActivity.Traveling);
        var from=traveler.TacticalTileId!.Value;
        var to=new PhysicalTacticalTileId(from.FineGoldbergParameters,
            new StrategicCellId(from.FineStrategicCellId.Value+1UL));
        var staying=world.Workers.Workers.Single(w=>w.Id!=traveler.Id);
        var schedule=FoundationPhysicalPresenceDemographicProjector.ArrivalWithinTurn(traveler.Id,from,to,400_000U)
            .Append(new FoundationWorkerTemporalNodeSlice(staying.Id,staying.TacticalTileId!.Value,
                1_000_000U,1_000_000U,PhysicalWorkerActivity.Producing)).ToArray();
        var items=Enumerable.Range(1,20).Select(i=>new CommodityId((uint)i)).ToArray();
        var reference=new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile=>items.Select(item=>
                new FoundationActivityCommodityDemandCoefficient(profile,item,1_250_000UL))));
        var candidate=SuefProgressiveWorkerDemand.FoodOnly(reference);
        var a=FoundationPhysicalPresenceDemographicProjector.Project(world,schedule,reference,retainWorkerDemand:true);
        var b=FoundationPhysicalPresenceDemographicProjector.Project(world,schedule,candidate,retainWorkerDemand:true);
        var replay=FoundationPhysicalPresenceDemographicProjector.Project(world,schedule.Reverse().ToArray(),
            candidate,retainWorkerDemand:true);
        Assert.Equal(a.Buckets.ToArray(),b.Buckets.ToArray());
        Assert.Equal(a.ScheduleDigest,b.ScheduleDigest);
        Assert.Equal(a.WorkerTurnMicro,b.WorkerTurnMicro);
        Assert.Equal(a.Demand.Where(r=>r.Commodity.Value is >=3U and <=8U).ToArray(),b.Demand.ToArray());
        Assert.Equal(a.WorkerDemandContributions!.Where(r=>r.Commodity.Value is >=3U and <=8U).ToArray(),
            b.WorkerDemandContributions!.ToArray());
        Assert.Equal(b.Demand.ToArray(),replay.Demand.ToArray());
        Assert.Equal(b.WorkerDemandContributions!.ToArray(),replay.WorkerDemandContributions!.ToArray());
        Assert.Equal(15_000_000UL,b.Demand.Aggregate(0UL,(sum,row)=>checked(sum+row.DemandMicro)));
    }

    [Fact]
    public void RetainedIndividualDemandExactlyReconcilesAndPreservesExistingRounding()
    {
        var (world, policy, _) = Fixture();
        var traveler = world.Workers.Workers.Single(w => w.Activity == PhysicalWorkerActivity.Traveling);
        var staying = world.Workers.Workers.Single(w => w.Id != traveler.Id);
        var from = traveler.TacticalTileId!.Value;
        var to = new PhysicalTacticalTileId(from.FineGoldbergParameters,
            new StrategicCellId(from.FineStrategicCellId.Value + 1UL));
        // The same worker's two fragments at the departure node must be
        // accumulated before the existing per-worker/node/item floor.
        var schedule = new[]
        {
            new FoundationWorkerTemporalNodeSlice(traveler.Id, from, 1U, 0U, PhysicalWorkerActivity.Traveling),
            new FoundationWorkerTemporalNodeSlice(traveler.Id, from, 399_999U, 0U, PhysicalWorkerActivity.Traveling),
            new FoundationWorkerTemporalNodeSlice(traveler.Id, to, 600_000U, 600_000U, PhysicalWorkerActivity.Producing),
            new FoundationWorkerTemporalNodeSlice(staying.Id, staying.TacticalTileId!.Value,
                1_000_000U, 1_000_000U, PhysicalWorkerActivity.Producing)
        };
        var fractional = new FoundationActivityCommodityDemandPolicy(policy.Commodities,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile =>
                policy.Commodities.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(profile, item, 3UL))));
        var original = FoundationPhysicalPresenceDemographicProjector.Project(world, schedule, fractional);
        var audited = FoundationPhysicalPresenceDemographicProjector.Project(world, schedule, fractional, retainWorkerDemand: true);
        var reversed = FoundationPhysicalPresenceDemographicProjector.Project(world, schedule.Reverse().ToArray(),
            fractional, retainWorkerDemand: true);
        Assert.Null(original.WorkerDemandContributions);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<FoundationWorkerDemandContribution>>(audited.WorkerDemandContributions);
        Assert.Equal(6, rows.Count);
        Assert.Equal(rows.ToArray(), reversed.WorkerDemandContributions!.ToArray());
        Assert.Equal(original.Demand.ToArray(), audited.Demand.ToArray());
        Assert.Equal(original.ScheduleDigest, audited.ScheduleDigest);
        Assert.Equal(original.BaselineIdentity, audited.BaselineIdentity);
        Assert.Equal(original.WorkerTurnMicro, audited.WorkerTurnMicro);
        Assert.All(rows.Where(r => r.Worker == traveler.Id), r => Assert.Equal(1UL, r.DemandMicro));
        Assert.All(rows.Where(r => r.Worker == staying.Id), r => Assert.Equal(3UL, r.DemandMicro));
        Assert.All(rows, r => Assert.Equal(world.Workers.Workers.Single(w => w.Id == r.Worker).Owner, r.Owner));
        var grouped = rows.GroupBy(r => (r.Owner, r.Node, r.Commodity))
            .Select(g => new FoundationPhysicalPresenceDemand(g.Key.Owner, g.Key.Node, g.Key.Commodity,
                g.Aggregate(0UL, (sum, r) => checked(sum + r.DemandMicro))))
            .OrderBy(r => r.Owner.Value).ThenBy(r => r.Node.FineStrategicCellId.Value)
            .ThenBy(r => r.Commodity.Value).ToArray();
        Assert.Equal(original.Demand.ToArray(), grouped);
    }

    [Fact]
    public void BirthCanOccurAtNonCityTransitNodeWithoutChangingTheBirthBudget()
    {
        var (world, policy, owners) = Fixture();
        var traveler = world.Workers.Workers.Single(w =>
            w.Activity == PhysicalWorkerActivity.Traveling);
        var from = traveler.TacticalTileId!.Value;
        var to = new PhysicalTacticalTileId(
            from.FineGoldbergParameters,
            new StrategicCellId(from.FineStrategicCellId.Value + 1UL));
        var other = world.Workers.Workers.Single(w => w.Id != traveler.Id);
        var schedule = FoundationPhysicalPresenceDemographicProjector
            .ArrivalWithinTurn(traveler.Id, from, to, 400_000U)
            .Append(new FoundationWorkerTemporalNodeSlice(
                other.Id, other.TacticalTileId!.Value,
                1_000_000U, 1_000_000U, PhysicalWorkerActivity.Producing))
            .ToArray();
        var presence = FoundationPhysicalPresenceDemographicProjector.Project(
            world, schedule, policy);

        bool atTransit = Enumerable.Range(1, 150)
            .Select(turn => FoundationPhysicalPresenceDemographicProjector
                .PlanBirths(world, presence, owners, (ulong)turn))
            .Any(plan => plan.Births.Any(x =>
                x.Owner == traveler.Owner && x.NatalNode == to &&
                x.NatalCity is null));
        Assert.True(atTransit,
            "A passing worker must make a noncity node eligible for birth.");
        Assert.All(Enumerable.Range(1, 12), turn =>
            Assert.Equal(owners.Length,
                FoundationPhysicalPresenceDemographicProjector.PlanBirths(
                    world, presence, owners, (ulong)turn).Births.Count));
    }

    [Fact]
    public void RejectsIncompleteTimeInventedPeopleOrInvalidEffort()
    {
        var (world, policy, owners) = Fixture();
        var person = world.Workers.Workers.First();
        var tile = person.TacticalTileId!.Value;
        var full = world.Workers.Workers.Select(w =>
            new FoundationWorkerTemporalNodeSlice(
                w.Id, w.TacticalTileId!.Value, 1_000_000U, 0U,
                PhysicalWorkerActivity.Traveling)).ToArray();

        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.Project(
                world, full.Skip(1).ToArray(), policy));
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.Project(
                world, full.Append(full[0]).ToArray(), policy));
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.Project(
                world, full.Select(x => x.Worker == person.Id
                    ? x with { ProductiveEffortMicro = 1U }
                    : x).ToArray(), policy));
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.Project(
                world, full.Select(x => x.Worker == person.Id
                    ? x with { Worker = new PhysicalWorkerId(999UL) }
                    : x).ToArray(), policy));
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.ArrivalWithinTurn(
                person.Id, tile, tile, 400_000U));
        var valid = FoundationPhysicalPresenceDemographicProjector.Project(
            world, full, policy);
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.PlanBirths(
                world, valid, new[] { owners[0], owners[0] }, 1UL));
        Assert.Throws<ArgumentException>(() =>
            FoundationPhysicalPresenceDemographicProjector.PlanBirths(
                world, valid, owners, 0UL));
    }
}
