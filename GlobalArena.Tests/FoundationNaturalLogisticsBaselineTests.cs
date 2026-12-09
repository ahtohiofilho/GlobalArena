using System.Globalization;
using System.Diagnostics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

/// <summary>R247A: read-only, signed geography baseline, not a proposed
/// gameplay coefficient or a market equilibrium. Quantile groups are only
/// descriptive, never routing classifications.</summary>
public sealed class FoundationNaturalLogisticsBaselineTests
{
    private readonly ITestOutputHelper _output;
    public FoundationNaturalLogisticsBaselineTests(ITestOutputHelper output) => _output = output;
    private sealed record Ground(ulong Id, long Moisture, long Temperature,
        long HeightDifference, long Flow, string RiverKind, bool Ice,
        ulong Base, ulong Active, ulong Construction, ulong Candidate);

    // One joint exploratory vector, not individually calibrated parameters.
    private static readonly FoundationNaturalLogisticsCostPreview Candidate =
        new(100_000UL, 250_000UL, 100_000UL, 400_000UL, 400_000UL);

    // Competing joint vector, not a final calibration. Higher asymptotic
    // drainage resistance and relief; lower basal level to offset them.
    private static readonly FoundationNaturalLogisticsCostPreview Progressive =
        new(80_000UL, 300_000UL, 100_000UL, 600_000UL, 400_000UL, true);

    [Fact]
    public void JointCandidateIsSymmetricContinuousAndSeparatesTransferFromCrossing()
    {
        Assert.Equal(100_000UL, Candidate.Ground(0, 1_000_000, 0, 1_000_000, 0, 0));
        Assert.Equal(450_000UL, Candidate.Access(0, 1_000_000, 0));
        Assert.Equal(200_000UL, Candidate.Ground(1_000_000, 1_000_000, -1_000_000, 1_000_000, 0, 0));
        Assert.Equal(200_000UL, Candidate.Ground(0, 0, 0, 0, 0, 0));
        Assert.Equal(Candidate.Ground(-123_456, 333_333, 456_789, 666_666, 90_000, 123_456),
            Candidate.Ground(456_789, 666_666, -123_456, 333_333, 90_000, 123_456));
        ulong previous = 0;
        foreach (long q in new[] { 0L, 1L, 10_000L, 499_999L, 500_000L, 500_001L,
            999_999L, 1_000_000L, 1_000_001L, 4_000_000L, long.MaxValue })
        {
            ulong next = Candidate.Transverse(q);
            Assert.True(next >= previous);
            previous = next;
        }
        Assert.InRange(Candidate.Transverse(500_001) - Candidate.Transverse(499_999), 0UL, 1UL);
        Assert.InRange(Candidate.Transverse(1_000_001) - Candidate.Transverse(999_999), 0UL, 1UL);
        Assert.Throws<ArgumentOutOfRangeException>(() => Candidate.Transverse(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Candidate.Access(0, -1, 0));
        Assert.Equal(0UL, Progressive.Transverse(0));
        Assert.Equal(300_000UL, Progressive.Transverse(1_000_000));
        Assert.Equal(960_000UL, Progressive.Transverse(4_000_000));
        Assert.True(Progressive.Transverse(10_000) < Candidate.Transverse(10_000));
        Assert.True(Progressive.Transverse(long.MaxValue) > Progressive.Transverse(4_000_000));
        Assert.InRange(Progressive.Transverse(1_000_001) - Progressive.Transverse(999_999), 0UL, 2UL);
    }

    [Theory]
    [InlineData(20261012UL, 3)]
    [InlineData(20261013UL, 3)]
    [InlineData(20261014UL, 3)]
    public void NaturalCostDistributionSeparatesDrainageClimateAndAccess(ulong seed, int m)
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(m, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var hash = new CanonicalWorldStateHasher().Compute(host.Snapshot);
        // Explicit R244J launcher with LogisticsMode=Autonomy, which clears
        // the older R234A coastal environment flag. Do not substitute 1.0.
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, 100_000UL), 10_000UL, true);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL, true);
        var inventory = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            world, incidence, fine, operating, money).Transport.Edges
            .ToDictionary(x => x.Edge.FineStrategicEdgeId);
        var graph = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, operating, money);
        var hydro = graph.Thermal.Readings.ToDictionary(x => x.Hydraulic.Edge.Flow.Edge);
        var ground = new List<Ground>();
        foreach (var link in graph.Links.Where(x => x.GroundEdge.HasValue))
        {
            var id = link.GroundEdge!.Value;
            var edge = incidence.FineTopology.Edges[checked((int)id.Value - 1)];
            int a = checked((int)edge.IncidentCellIds[0].Value - 1);
            int b = checked((int)edge.IncidentCellIds[1].Value - 1);
            var asset = inventory[id];
            ulong basal = asset.FreePhysicalCostMicroPerWholeCargoUnit;
            long flow = hydro.TryGetValue(id, out var reading) ? reading.Hydraulic.Edge.Flow.FlowRaw : 0L;
            ulong expected = FoundationRiverTransverseResistance.Apply(basal, flow);
            Assert.Equal(checked(2UL * expected), link.AtoBHalfMicro);
            Assert.Equal(link.AtoBHalfMicro, link.BtoAHalfMicro);
            Assert.True(expected >= basal);
            ground.Add(new(id.Value,
                (fine.FineMoistureRaw[a] + fine.FineMoistureRaw[b]) / 2,
                (fine.FineTemperatureRaw[a] + fine.FineTemperatureRaw[b]) / 2,
                Math.Abs(fine.FineElevationRaw[a] - fine.FineElevationRaw[b]),
                flow, flow == 0 ? "zero" : reading!.Kind.ToString(),
                fine.SurfaceAtIndex(a) == FoundationFineSurfaceKind.FirmSeaIce ||
                fine.SurfaceAtIndex(b) == FoundationFineSurfaceKind.FirmSeaIce,
                basal, expected, asset.NaturalConstructionCostMoneyMicro!.Value,
                Candidate.Ground(fine.FineTemperatureRaw[a], fine.FineMoistureRaw[a],
                    fine.FineTemperatureRaw[b], fine.FineMoistureRaw[b],
                    Math.Abs(fine.FineElevationRaw[a] - fine.FineElevationRaw[b]), flow)));
        }
        Assert.NotEmpty(ground);
        Assert.Equal(ground.Count, ground.Select(x => x.Id).Distinct().Count());
        Assert.Contains(ground, x => x.Flow == 0);
        Assert.Contains(ground, x => x.Flow > 0);
        string F(double n) => n.ToString("F3", CultureInfo.InvariantCulture);
        void Report(string group, IEnumerable<Ground> source)
        {
            var rows = source.ToArray();
            if (rows.Length == 0)
            {
                _output.WriteLine($"R247A seed={seed} G={m} group={group} n=0");
                return;
            }
            var rates = rows.Select(x => x.Active).OrderBy(x => x).ToArray();
            ulong P(int percentile) => rates[(int)((long)(rates.Length - 1) * percentile / 100)];
            _output.WriteLine($"R247A seed={seed} G={m} group={group} n={rows.Length} " +
                $"moisture={F(rows.Average(x => (double)x.Moisture))} temperature={F(rows.Average(x => (double)x.Temperature))} " +
                $"height_delta={F(rows.Average(x => (double)x.HeightDifference))} flow={F(rows.Average(x => (double)x.Flow))} " +
                $"base={F(rows.Average(x => (double)x.Base))} active={F(rows.Average(x => (double)x.Active))} " +
                $"ratio={F(rows.Average(x => (double)x.Active) / rows.Average(x => (double)x.Base))} " +
                $"p10={P(10)} p50={P(50)} p90={P(90)} p99={P(99)} max={rates[^1]} " +
                $"above_coast500={rows.Count(x => x.Active > 500_000UL)} above_coast1000={rows.Count(x => x.Active > 1_000_000UL)} " +
                $"construction={F(rows.Average(x => (double)x.Construction))}");
            var trial = rows.Select(x => x.Candidate).OrderBy(x => x).ToArray();
            ulong TrialP(int percentile) => trial[(int)((long)(trial.Length - 1) * percentile / 100)];
            _output.WriteLine($"R247B seed={seed} G={m} group={group} n={rows.Length} " +
                $"legacy={F(rows.Average(x => (double)x.Base))} current={F(rows.Average(x => (double)x.Active))} " +
                $"candidate={F(trial.Average(x => (double)x))} p10={TrialP(10)} p50={TrialP(50)} " +
                $"p90={TrialP(90)} p99={TrialP(99)} max={trial[^1]} above_coast500={trial.Count(x => x > 500_000UL)}");
        }
        Report("all_ground", ground);
        foreach (var group in ground.GroupBy(x => x.RiverKind).OrderBy(x => x.Key))
            Report(group.Key, group);
        Report("geological_land", ground.Where(x => !x.Ice));
        Report("ice_touching", ground.Where(x => x.Ice));
        // Descriptive ranks only: exclude sea ice from land climate cohorts,
        // tie by canonical edge id, retain actual observed group means.
        var land = ground.Where(x => !x.Ice).ToArray();
        Assert.NotEmpty(land);
        void Quartiles(string field, Func<Ground, long> selector)
        {
            var sorted = land.OrderBy(selector).ThenBy(x => x.Id).ToArray();
            for (int i = 0; i < 4; i++)
            {
                int start = sorted.Length * i / 4, end = sorted.Length * (i + 1) / 4;
                Report($"{field}_q{i + 1}", sorted.Skip(start).Take(end - start));
            }
        }
        Quartiles("moisture", x => x.Moisture);
        Quartiles("temperature", x => x.Temperature);
        Quartiles("slope_proxy", x => x.HeightDifference);
        var ports = graph.Links.Where(x => x.PortAccess.HasValue).ToArray();
        foreach (var group in ports.GroupBy(x => x.PortAccess!.Value.Water.Kind))
        {
            Assert.All(group, x => Assert.Equal(1_000_000UL, x.AtoBHalfMicro));
            _output.WriteLine($"R247A seed={seed} G={m} access={group.Key} n={group.Count()} rate=500000");
        }
        // River shore elevation is approximated by the mean of both land
        // centers; coast by the sea level. Neither is measured bank grade.
        ulong TrialAccess(FoundationAquaticBankAccess access,
            FoundationNaturalLogisticsCostPreview? model = null)
        {
            int landIndex = checked((int)access.Land.Value - 1);
            long height = fine.FineElevationRaw[landIndex];
            long delta;
            if (access.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            {
                var edge = incidence.FineTopology.Edges[checked((int)access.Water.Ordinal - 1)];
                int a = checked((int)edge.IncidentCellIds[0].Value - 1);
                int b = checked((int)edge.IncidentCellIds[1].Value - 1);
                delta = Math.Abs(fine.FineElevationRaw[a] - fine.FineElevationRaw[b]) / 2;
            }
            else delta = Math.Max(0L, height - fine.SeaLevelRaw);
            return (model ?? Candidate).Access(fine.FineTemperatureRaw[landIndex], fine.FineMoistureRaw[landIndex], delta);
        }
        foreach (var group in ports.GroupBy(x => x.PortAccess!.Value.Water.Kind))
        {
            var rates = group.Select(x => TrialAccess(x.PortAccess!.Value)).OrderBy(x => x).ToArray();
            _output.WriteLine($"R247B seed={seed} G={m} access={group.Key} n={rates.Length} " +
                $"current=500000 candidate={F(rates.Average(x => (double)x))} min={rates[0]} max={rates[^1]}");
        }
        var groundById = ground.ToDictionary(x => x.Id);
        int pairs = 0, oldFerryCheaper = 0, newFerryCheaper = 0;
        foreach (var banks in ports.Where(x => x.PortAccess!.Value.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.PortAccess!.Value.Water.Ordinal))
        {
            var accesses = banks.Select(x => x.PortAccess!.Value).ToArray();
            Assert.Equal(2, accesses.Length);
            var crossing = groundById[banks.Key];
            pairs++;
            if (1_000_000UL < crossing.Active) oldFerryCheaper++;
            if (checked(TrialAccess(accesses[0]) + TrialAccess(accesses[1])) < crossing.Candidate) newFerryCheaper++;
        }
        _output.WriteLine($"R247B seed={seed} G={m} ferry_pairs={pairs} current_cheaper={oldFerryCheaper} candidate_cheaper={newFerryCheaper}");
        var sea = graph.Links.Where(x => x.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            x.A.Kind == FoundationMixedLocationKind.SeaTile && x.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray();
        Assert.NotEmpty(sea);
        Assert.All(sea, x => Assert.Equal(50_000UL, x.AtoBHalfMicro));
        _output.WriteLine($"R247A seed={seed} G={m} access=open_sea n={sea.Length} rate=25000");
        var rivers = graph.Directional.Readings;
        if (rivers.Count > 0)
            _output.WriteLine($"R247A seed={seed} G={m} access=longitudinal_river n={rivers.Count} " +
                $"down_mean={F(rivers.Average(x => (double)x.Rate.DownstreamUnitCostMicro))} " +
                $"up_mean={F(rivers.Average(x => (double)x.Rate.UpstreamUnitCostMicro))}");
        // Price a second joint vector against precisely the same edges.
        ulong TrialGround(StrategicEdgeId id, FoundationNaturalLogisticsCostPreview model)
        {
            var edge = incidence.FineTopology.Edges[checked((int)id.Value - 1)];
            int a = checked((int)edge.IncidentCellIds[0].Value - 1);
            int b = checked((int)edge.IncidentCellIds[1].Value - 1);
            return model.Ground(fine.FineTemperatureRaw[a], fine.FineMoistureRaw[a],
                fine.FineTemperatureRaw[b], fine.FineMoistureRaw[b],
                Math.Abs(fine.FineElevationRaw[a] - fine.FineElevationRaw[b]), groundById[id.Value].Flow);
        }
        _output.WriteLine($"R247D seed={seed} coarse_m={m} fine_m={incidence.Refinement.FineParameters.M} " +
            $"fine_cells={incidence.FineTopology.Cells.Count} fine_edges={incidence.FineTopology.Edges.Count}");
        var progressiveRates = graph.Links.Where(x => x.GroundEdge.HasValue)
            .ToDictionary(x => x.GroundEdge!.Value.Value, x => TrialGround(x.GroundEdge!.Value, Progressive));
        void Compare(string cohort, IEnumerable<Ground> source)
        {
            var rows = source.ToArray();
            if (rows.Length == 0) return;
            var rates = rows.Select(x => progressiveRates[x.Id]).OrderBy(x => x).ToArray();
            _output.WriteLine($"R247C seed={seed} group={cohort} n={rows.Length} " +
                $"current={F(rows.Average(x => (double)x.Active))} smooth={F(rows.Average(x => (double)x.Candidate))} " +
                $"progressive={F(rates.Average(x => (double)x))} p50={rates[(rates.Length-1)/2]} p90={rates[(rates.Length-1)*9/10]}");
        }
        Compare("all", ground);
        Compare("ice", ground.Where(x => x.Ice));
        foreach (var cohort in ground.GroupBy(x => x.RiverKind)) Compare(cohort.Key, cohort);
        foreach (var group in ports.GroupBy(x => x.PortAccess!.Value.Water.Kind))
            _output.WriteLine($"R247C seed={seed} access={group.Key} n={group.Count()} " +
                $"progressive={F(group.Average(x => (double)TrialAccess(x.PortAccess!.Value, Progressive)))}");
        int progressiveFerries = ports.Where(x => x.PortAccess!.Value.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.PortAccess!.Value.Water.Ordinal)
            .Count(g => g.Aggregate(0UL, (total, x) => checked(total + TrialAccess(x.PortAccess!.Value, Progressive))) <
                progressiveRates[g.Key]);
        _output.WriteLine($"R247C seed={seed} ferry_pairs={pairs} current={oldFerryCheaper} smooth={newFerryCheaper} progressive={progressiveFerries}");

        // Counterfactual equal TOTAL monetary capital and equal cargo on
        // each alternative. Direct crossing receives all capital; ferry
        // divides it between the two access resources. Water distance is
        // zero for a same-reach ferry. No fictional funded snapshot.
        var bankPairs = ports.Where(x => x.PortAccess!.Value.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.PortAccess!.Value.Water.Ordinal)
            .Select(g => (Crossing: groundById[g.Key], Banks: g.Select(x => x.PortAccess!.Value).ToArray()))
            .ToArray();
        Assert.Equal(pairs, bankPairs.Length);
        ulong Quote(ulong natural, ulong capital, ulong reference, ulong capacity, uint sensitivity, ulong cargo)
        {
            ulong free = FoundationInfrastructureCapitalResponse.ProjectUnitCost(natural, capital, reference);
            ulong effectiveCapacity = FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(
                capacity, capital, reference);
            ulong target = FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                free, cargo, effectiveCapacity, sensitivity, capital, reference);
            Assert.True(target >= free);
            if (capital == 0) Assert.Equal(natural, free);
            if (cargo == 0) Assert.Equal(free, target);
            return target;
        }
        foreach (var arm in new[] { "current", "smooth", "progressive" })
        foreach (ulong capital in new[] { 0UL, 4_000_000UL, 36_000_000UL })
        foreach (ulong cargo in new[] { 0UL, 250_000UL, 500_000UL, 1_000_000UL, 2_000_000UL })
        {
            // Compare currently supported ground funding versus a natural
            // ferry, and a separate hypothetical equally funded ferry.
            int naturalWins = 0, equalWins = 0;
            double crossingSum = 0, naturalFerrySum = 0, equalFerrySum = 0;
            foreach (var pair in bankPairs)
            {
                ulong natural = arm == "current" ? pair.Crossing.Active :
                    arm == "smooth" ? pair.Crossing.Candidate : progressiveRates[pair.Crossing.Id];
                ulong crossingRate = Quote(natural, capital, pair.Crossing.Construction,
                    operating.Land.CargoMicroAtReferenceLoad, 50_000U, cargo);
                ulong BankRate(FoundationAquaticBankAccess bank) => arm == "current"
                    ? operating.Coast.FreePhysicalCostMicroPerWholeCargoUnit
                    : TrialAccess(bank, arm == "smooth" ? Candidate : Progressive);
                ulong ferry = pair.Banks.Aggregate(0UL, (total, bank) => checked(total +
                    Quote(BankRate(bank), 0UL, 4_000_000UL,
                        operating.Coast.CargoMicroAtReferenceLoad, 1_000_000U, cargo)));
                ulong equallyFunded = pair.Banks.Aggregate(0UL, (total, bank) => checked(total +
                    Quote(BankRate(bank), capital / 2, 4_000_000UL,
                        operating.Coast.CargoMicroAtReferenceLoad, 1_000_000U, cargo)));
                if (capital == 0) Assert.Equal(ferry, equallyFunded);
                if (ferry < crossingRate) naturalWins++;
                if (equallyFunded < crossingRate) equalWins++;
                crossingSum += crossingRate; naturalFerrySum += ferry; equalFerrySum += equallyFunded;
            }
            if (capital == 0 && cargo == 0)
                Assert.Equal(arm == "current" ? oldFerryCheaper : arm == "smooth" ? newFerryCheaper : progressiveFerries,
                    naturalWins);
            _output.WriteLine($"R247D seed={seed} arm={arm} capital={capital} cargo={cargo} pairs={pairs} " +
                $"cross_mean={F(crossingSum / pairs)} natural_ferry_mean={F(naturalFerrySum / pairs)} " +
                $"equal_ferry_mean={F(equalFerrySum / pairs)} natural_ferry_wins={naturalWins} equal_ferry_wins={equalWins}");
        }

        // Signed, unfunded seller graph, not an altered economic snapshot.
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var snapshot = host.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, identity)
            .DeployInitialFineFirstPhysicalTransport(
                FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, money).Transport,
                world, incidence, fine, identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                host.Snapshot.Civilizations.Civilizations.Select(c => (c, 0UL))));
        var signedHash = new CanonicalWorldStateHasher().Compute(snapshot);
        var current = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot, world, incidence, fine,
            operating, money, snapshot.Civilizations.Civilizations.First());
        var smooth = current.WithPrimitiveNaturalResearchRates(id => groundById[id.Value].Candidate,
            access => TrialAccess(access));
        var progressive = current.WithPrimitiveNaturalResearchRates(id => progressiveRates[id.Value],
            access => TrialAccess(access, Progressive));
        foreach (var candidate in new[] { smooth, progressive })
        {
            Assert.Equal(current.Locations.ToArray(), candidate.Locations.ToArray());
            Assert.Equal(current.Links.Count, candidate.Links.Count);
            foreach (var (a, b) in current.Links.Zip(candidate.Links))
                Assert.Equal(a, b with { AtoBHalfMicro = a.AtoBHalfMicro, BtoAHalfMicro = a.BtoAHalfMicro });
            Assert.Equal(current.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic).ToArray(),
                candidate.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic).ToArray());
        }
        // Select endpoints by topology/flow, not by cost or winner.
        var riverBanks = ports.Select(x => x.PortAccess!.Value)
            .Where(x => x.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.Water.Ordinal).ToDictionary(g => g.Key, g => g.OrderBy(x => x.Land.Value).ToArray());
        var endpoints = new List<(string Kind, StrategicCellId From, StrategicCellId To)>();
        if (riverBanks.Count > 0)
        {
            var largest = riverBanks.OrderByDescending(g => groundById[g.Key].Flow).ThenBy(g => g.Key).First().Value;
            endpoints.Add(("largest_crossing", largest[0].Land, largest[1].Land));
            var riverAdj = current.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                l.A.Kind == FoundationMixedLocationKind.RiverEdge && l.B.Kind == FoundationMixedLocationKind.RiverEdge)
                .SelectMany(l => new[] { (From:l.A.Ordinal, To:l.B.Ordinal), (From:l.B.Ordinal, To:l.A.Ordinal) })
                .GroupBy(l => l.From).ToDictionary(g => g.Key, g => g.Select(l => l.To).OrderBy(x => x).ToArray());
            foreach (var origin in riverBanks.Keys.OrderBy(x => x))
            {
                var distance = new Dictionary<ulong, int> { [origin] = 0 };
                var queue = new Queue<ulong>(); queue.Enqueue(origin);
                while (queue.TryDequeue(out ulong at))
                    if (riverAdj.TryGetValue(at, out var neighbors))
                        foreach (ulong next in neighbors)
                            if (distance.TryAdd(next, distance[at] + 1)) queue.Enqueue(next);
                var destination = distance.Where(x => x.Value >= 2 && riverBanks.ContainsKey(x.Key) &&
                    riverBanks[x.Key][0].Land != riverBanks[origin][0].Land)
                    .OrderByDescending(x => x.Value).ThenBy(x => x.Key).FirstOrDefault();
                if (destination.Value < 2) continue;
                endpoints.Add(("river_corridor", riverBanks[origin][0].Land, riverBanks[destination.Key][0].Land));
                break;
            }
        }
        // Ocean counterpart to the same-reach ferry: two beaches on a
        // common sea tile, zero longitudinal sea distance. Compare every
        // real adjacent land pair, then audit one adjacent and one two-step
        // terrestrial detour (if present), selected by topology alone.
        var groundPairs = current.Links.Where(l => l.GroundEdge.HasValue)
            .ToDictionary(l => (Math.Min(l.A.Ordinal,l.B.Ordinal), Math.Max(l.A.Ordinal,l.B.Ordinal)),
                l => l.GroundEdge!.Value.Value);
        var groundAdj = current.Links.Where(l => l.GroundEdge.HasValue)
            .SelectMany(l => new[] { (From:l.A.Ordinal, To:l.B.Ordinal), (From:l.B.Ordinal, To:l.A.Ordinal) })
            .GroupBy(x => x.From).ToDictionary(g => g.Key, g => g.Select(x => x.To).ToHashSet());
        int coastPairs = 0, currentShortcuts = 0, smoothShortcuts = 0, progressiveShortcuts = 0;
        bool addedAdjacent = false, addedDetour = false;
        foreach (var seaTile in ports.Select(l => l.PortAccess!.Value)
            .Where(p => p.Water.Kind == FoundationAquaticLocationKind.SeaTile)
            .GroupBy(p => p.Water.Ordinal).OrderBy(g => g.Key))
        {
            var beaches = seaTile.OrderBy(p => p.Land.Value).ToArray();
            for (int i = 0; i < beaches.Length; i++)
            for (int j = i + 1; j < beaches.Length; j++)
            {
                var a = beaches[i]; var b = beaches[j];
                var key = (a.Land.Value, b.Land.Value);
                if (groundPairs.TryGetValue(key, out ulong edgeId))
                {
                    coastPairs++;
                    if (2UL * operating.Coast.FreePhysicalCostMicroPerWholeCargoUnit < groundById[edgeId].Active) currentShortcuts++;
                    if (checked(TrialAccess(a) + TrialAccess(b)) < groundById[edgeId].Candidate) smoothShortcuts++;
                    if (checked(TrialAccess(a, Progressive) + TrialAccess(b, Progressive)) < progressiveRates[edgeId]) progressiveShortcuts++;
                    if (!addedAdjacent)
                    {
                        endpoints.Add(("ocean_adjacent", a.Land, b.Land));
                        addedAdjacent = true;
                    }
                }
                else if (!addedDetour && groundAdj.TryGetValue(a.Land.Value, out var aa) &&
                    groundAdj.TryGetValue(b.Land.Value, out var bb) && aa.Overlaps(bb))
                {
                    endpoints.Add(("ocean_two_ground_steps", a.Land, b.Land));
                    addedDetour = true;
                }
            }
        }
        Assert.True(coastPairs > 0);
        _output.WriteLine($"R247D seed={seed} ocean_adjacent_pairs={coastPairs} current_shortcuts={currentShortcuts} " +
            $"smooth_shortcuts={smoothShortcuts} progressive_shortcuts={progressiveShortcuts} two_step_case={addedDetour}");
        Assert.NotEmpty(endpoints);
        foreach (var (name, candidate) in new[] { ("current", current), ("smooth", smooth), ("progressive", progressive) })
        {
            var index = new FoundationMaritimeLegIndex(candidate, snapshot, 25_000UL, 20UL,
                FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, true);
            var withoutRiver = new FoundationMaritimeLegIndex(candidate, snapshot, 25_000UL, 20UL,
                FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, false);
            var solver = new FoundationDirectAutonomyRoutePreview(index);
            var fallbackSolver = new FoundationDirectAutonomyRoutePreview(withoutRiver);
            foreach (var (kind, from, to) in endpoints)
            foreach (var (a, b) in new[] { (from, to), (to, from) })
            {
                var route = Assert.IsType<FoundationDirectAutonomySearchResult>(solver.FindRoute(a,b)).Route;
                var fallback = fallbackSolver.FindRoute(a,b);
                var groundFallback = candidate.FindRoute(FoundationMixedLocation.Ground(a),
                    FoundationMixedLocation.Ground(b), groundOnly: true);
                if (groundFallback is not null) Assert.True(route.CostHalfMicro <= groundFallback.CostHalfMicro);
                if (fallback is not null) Assert.True(route.CostHalfMicro <= fallback.Route.CostHalfMicro);
                var audit = FoundationMixedRouteAuditor.AuditAutonomy(index, "r247c-cargo",
                    new[] { new FoundationAutonomyDeliveryEvidence(1UL, new CommodityId(1U), 1_000_000UL,
                        "r247c-cargo", FoundationMixedLocation.Ground(a), FoundationMixedLocation.Ground(b), route) });
                Assert.Equal(1_000_000UL, audit.DeliveredCargoMicro);
                Assert.Equal(0, audit.ExternalTollsScaled.Sign);
                var receipt = Assert.Single(audit.Deliveries);
                int riverSteps = receipt.Steps.Count(s => s.From.Kind == FoundationMixedLocationKind.RiverEdge ||
                    s.To.Kind == FoundationMixedLocationKind.RiverEdge);
                int seaSteps = receipt.Steps.Count(s => s.From.Kind == FoundationMixedLocationKind.SeaTile ||
                    s.To.Kind == FoundationMixedLocationKind.SeaTile);
                _output.WriteLine($"R247C seed={seed} route={kind} arm={name} from={a.Value} to={b.Value} " +
                    $"cost_half={route.CostHalfMicro} no_river_half={fallback?.Route.CostHalfMicro.ToString() ?? "unreachable"} " +
                    $"river_steps={riverSteps} sea_steps={seaSteps} ground_steps={receipt.Steps.Count(s => s.GroundEdge.HasValue)}");
                if (kind.StartsWith("ocean_", StringComparison.Ordinal))
                    _output.WriteLine($"R247D seed={seed} route={kind} arm={name} from={a.Value} to={b.Value} " +
                        $"best_half={route.CostHalfMicro} ground_only_half={groundFallback?.CostHalfMicro.ToString() ?? "unreachable"} " +
                        $"river_steps={riverSteps} sea_steps={seaSteps} ground_steps={receipt.Steps.Count(s => s.GroundEdge.HasValue)}");
            }
        }
        // R247E: keep R247C ground and ocean exactly fixed, expand
        // only the drainage graph. Test actual route decisions, including
        // endpoints immediately beyond the old navigability cut.
        var timer = Stopwatch.StartNew();
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        var procedural = progressive.WithProceduralNavigationResearch(world, incidence, fine,
            operating, money, a => TrialAccess(a, Progressive));
        long buildBytes = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        timer.Stop();
        var raw = procedural.Directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value);
        Assert.Equal(graph.Thermal.Readings.Count(r => r.Hydraulic.Edge.Flow.FlowRaw > 0 && r.AvailabilityMicro > 0), raw.Count);
        Assert.Equal(progressive.Links.Where(l => l.A.Kind != FoundationMixedLocationKind.RiverEdge &&
            l.B.Kind != FoundationMixedLocationKind.RiverEdge).ToArray(),
            procedural.Links.Where(l => l.A.Kind != FoundationMixedLocationKind.RiverEdge &&
            l.B.Kind != FoundationMixedLocationKind.RiverEdge).ToArray());
        int implicitCount = raw.Values.Count(r => r.River.Kind == FoundationFineRiverKind.NotCanonized);
        Assert.True(implicitCount > 0);
        _output.WriteLine($"R247E seed={seed} old_nodes={progressive.Locations.Count} new_nodes={procedural.Locations.Count} " +
            $"old_links={progressive.Links.Count} new_links={procedural.Links.Count} implicit={implicitCount} " +
            $"build_ms={F(timer.Elapsed.TotalMilliseconds)} build_bytes={buildBytes}");
        foreach (var reading in raw.Values.GroupBy(r => r.River.Kind))
            _output.WriteLine($"R247E seed={seed} kind={reading.Key} n={reading.Count()} " +
                $"down_min={reading.Min(r => r.Rate.DownstreamUnitCostMicro)} down_max={reading.Max(r => r.Rate.DownstreamUnitCostMicro)}");
        // R247T: authoritative base-rate expansion (no primitive research
        // curves). Nonriver signed quotes must survive, including real title.
        var authoritativeExpanded = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,
            operating,money, current.QuotedSeller!.Value,proceduralRiverNavigation:true);
        bool RiverLink(FoundationSpillMixedLink link) =>
            link.A.Kind == FoundationMixedLocationKind.RiverEdge || link.B.Kind == FoundationMixedLocationKind.RiverEdge;
        Assert.Equal(current.Links.Where(l => !RiverLink(l)).ToArray(),
            authoritativeExpanded.Links.Where(l => !RiverLink(l)).ToArray());
        Assert.Equal(procedural.Directional.Readings.Select(x => (x.River.Hydraulic.Edge.Flow.Edge,x.Rate)).ToArray(),
            authoritativeExpanded.Directional.Readings.Select(x => (x.River.Hydraulic.Edge.Flow.Edge,x.Rate)).ToArray());
        var fundedEdge = current.Links.First(l => l.GroundEdge.HasValue && l.InventoryEdge.HasValue);
        var investor = snapshot.Civilizations.Civilizations.First(c => c != current.QuotedSeller!.Value);
        var fundedOpening = host.Snapshot.PromoteFineFirstBeforeTransport(world,incidence,fine,identity)
            .DeployInitialFineFirstPhysicalTransport(
                FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world,incidence,fine,operating,money).Transport,
                world,incidence,fine,identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                snapshot.Civilizations.Civilizations.Select(c => (c,1_000_000_000_000UL))));
        ulong spend = checked(3UL*fundedOpening.Transport.Edges.Single(e =>
            e.Edge == fundedEdge.InventoryEdge!.Value).NaturalConstructionCostMoneyMicro!.Value);
        var funded = fundedOpening.RecordMonetaryInfrastructureInvestment(investor,fundedEdge.InventoryEdge!.Value,spend);
        var fundedLegacy = FoundationSpillMixedFreightPreview.FromSnapshot(funded,world,incidence,fine,operating,money,current.QuotedSeller!.Value);
        var fundedExpanded = FoundationSpillMixedFreightPreview.FromSnapshot(funded,world,incidence,fine,operating,money,current.QuotedSeller!.Value,
            proceduralRiverNavigation:true);
        Assert.Equal(fundedLegacy.Links.Where(l => !RiverLink(l)).ToArray(),
            fundedExpanded.Links.Where(l => !RiverLink(l)).ToArray());
        Assert.Equal(investor,fundedExpanded.Links.Single(l => l.InventoryEdge == fundedEdge.InventoryEdge).InfrastructureOwner);
        var invisibleBank = authoritativeExpanded.Links.First(l => l.PortAccess is { } port &&
            port.Water.Kind == FoundationAquaticLocationKind.RiverEdge && raw[port.Water.Ordinal].River.Kind == FoundationFineRiverKind.NotCanonized);
        var hiddenPort = invisibleBank.PortAccess!.Value;
        ulong bankPremium = FoundationRiverDirectionalFreightPreview.ProceduralExcess(raw[hiddenPort.Water.Ordinal].River,
            operating.Sea.FreePhysicalCostMicroPerWholeCargoUnit);
        Assert.Equal(checked(2UL*operating.Coast.FreePhysicalCostMicroPerWholeCargoUnit+bankPremium),invisibleBank.AtoBHalfMicro);
        var bankRows = new[] {new FoundationMixedDirectedCargoLoad(invisibleBank.A,invisibleBank.B,invisibleBank.Kind,new CommodityId(1U),500_000UL)};
        var bankGeometry = Assert.Single(FoundationMixedTradeGeometry.Project(authoritativeExpanded,incidence,bankRows));
        Assert.Equal(500_000UL,bankGeometry.TotalCargoMicro);
        Assert.Contains(new[] {bankGeometry.A,bankGeometry.B},a => a.Kind == FoundationMixedTradeAnchorKind.RiverMidpoint && a.Ordinal == hiddenPort.Water.Ordinal);
        var bankResource = Assert.Single(FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(authoritativeExpanded,bankRows));
        Assert.Equal(FoundationLogisticsResourceKind.RiverBankAccess,bankResource.Resource.Kind);
        Assert.Equal(500_000UL,bankResource.CargoMicro);
        _output.WriteLine($"R247T seed={seed} implicit_reaches={implicitCount} bank={hiddenPort.Water.Ordinal} premium={bankPremium} geometry=true funded_quotes=true");
        var authoritativeProgressive = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,
            operating,money,current.QuotedSeller!.Value,proceduralRiverNavigation:true,progressiveNaturalCosts:true);
        Assert.Throws<ArgumentException>(() => FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,
            operating,money,current.QuotedSeller!.Value,progressiveNaturalCosts:true));
        Assert.Equal(authoritativeExpanded.Locations.ToArray(),authoritativeProgressive.Locations.ToArray());
        Assert.Equal(authoritativeExpanded.Directional.Readings.ToArray(),authoritativeProgressive.Directional.Readings.ToArray());
        Assert.Equal(authoritativeExpanded.Links.Count,authoritativeProgressive.Links.Count);
        for (int i = 0; i < authoritativeExpanded.Links.Count; i++)
        {
            var oldLink = authoritativeExpanded.Links[i];
            var newLink = authoritativeProgressive.Links[i];
            Assert.Equal(oldLink,newLink with { AtoBHalfMicro = oldLink.AtoBHalfMicro, BtoAHalfMicro = oldLink.BtoAHalfMicro });
            if (newLink.GroundEdge is { } groundEdgeId)
                Assert.Equal(checked(2UL * TrialGround(groundEdgeId,Progressive)),newLink.AtoBHalfMicro);
            else if (newLink.PortAccess is { } access)
            {
                ulong excess = access.Water.Kind == FoundationAquaticLocationKind.RiverEdge
                    ? FoundationRiverDirectionalFreightPreview.ProceduralExcess(raw[access.Water.Ordinal].River,
                        operating.Sea.FreePhysicalCostMicroPerWholeCargoUnit) : 0UL;
                Assert.Equal(checked(2UL * TrialAccess(access,Progressive) + excess),newLink.AtoBHalfMicro);
            }
            else Assert.Equal(oldLink,newLink);
            if (newLink.GroundEdge.HasValue || newLink.PortAccess.HasValue)
                Assert.Equal(newLink.AtoBHalfMicro,newLink.BtoAHalfMicro);
        }
        var coastEdge = authoritativeExpanded.Links.First(l => l.InventoryEdge.HasValue &&
            l.PortAccess is { } coastAccess && coastAccess.Water.Kind == FoundationAquaticLocationKind.SeaTile);
        ulong coastSpend = checked(3UL * funded.Transport.Edges.Single(e =>
            e.Edge == coastEdge.InventoryEdge!.Value).NaturalConstructionCostMoneyMicro!.Value);
        var bothFunded = funded.RecordMonetaryInfrastructureInvestment(investor,coastEdge.InventoryEdge!.Value,coastSpend);
        var fundedProgressive = FoundationSpillMixedFreightPreview.FromSnapshot(bothFunded,world,incidence,fine,
            operating,money,current.QuotedSeller!.Value,proceduralRiverNavigation:true,progressiveNaturalCosts:true);
        foreach (var fundedLink in new[] { fundedEdge, coastEdge })
        {
            var asset = bothFunded.Transport.Edges.Single(e => e.Edge == fundedLink.InventoryEdge!.Value);
            var actual = fundedProgressive.Links.Single(l => l.InventoryEdge == fundedLink.InventoryEdge);
            var primitive = authoritativeProgressive.Links.Single(l => l.InventoryEdge == fundedLink.InventoryEdge);
            ulong expectedRate = FoundationInfrastructureCapitalResponse.ProjectUnitCost(primitive.AtoBHalfMicro / 2UL,
                asset.CommittedInvestmentMoneyMicro!.Value,asset.NaturalConstructionCostMoneyMicro!.Value);
            Assert.Equal(checked(2UL * expectedRate),actual.AtoBHalfMicro);
            Assert.True(actual.AtoBHalfMicro < primitive.AtoBHalfMicro);
            Assert.Equal(investor,actual.InfrastructureOwner);
            Assert.Equal(checked(2UL * asset.ExternalTariffMicroPerWholeCargoUnit),actual.SellerTariffHalfMicro);
            Assert.Equal(asset.CargoMicroAtReferenceLoad,actual.ReferenceCargoMicro);
        }
        var reduced = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,
            operating,money,current.QuotedSeller!.Value,proceduralRiverNavigation:true,progressiveNaturalCosts:true,reducedTransferCosts:true);
        Assert.Throws<ArgumentException>(() => FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,
            operating,money,current.QuotedSeller!.Value,reducedTransferCosts:true));
        Assert.Equal(authoritativeProgressive.Locations.ToArray(),reduced.Locations.ToArray());
        Assert.Equal(authoritativeProgressive.Directional.Readings.ToArray(),reduced.Directional.Readings.ToArray());
        Assert.Equal(authoritativeProgressive.WithPrimitiveTransferReductionResearch(200_000UL).Links.ToArray(),reduced.Links.ToArray());
        var fundedReduced = FoundationSpillMixedFreightPreview.FromSnapshot(bothFunded,world,incidence,fine,
            operating,money,current.QuotedSeller!.Value,proceduralRiverNavigation:true,progressiveNaturalCosts:true,reducedTransferCosts:true);
        Assert.Equal(fundedProgressive.Links.Count,fundedReduced.Links.Count);
        foreach (var (oldLink,newLink) in fundedProgressive.Links.Zip(fundedReduced.Links))
        {
            if (oldLink.PortAccess is not { } access)
            {
                Assert.Equal(oldLink,newLink);
                continue;
            }
            Assert.Equal(oldLink,newLink with { AtoBHalfMicro=oldLink.AtoBHalfMicro,BtoAHalfMicro=oldLink.BtoAHalfMicro });
            Assert.True(newLink.AtoBHalfMicro < oldLink.AtoBHalfMicro);
            Assert.Equal(newLink.AtoBHalfMicro,newLink.BtoAHalfMicro);
            var primitiveReduced = reduced.Links.Single(l=>l.PortAccess == access);
            if (oldLink.InventoryEdge is { } reducedInventoryEdge)
            {
                var asset = bothFunded.Transport.Edges.Single(e=>e.Edge==reducedInventoryEdge);
                ulong investment = asset.CommittedInvestmentMoneyMicro ?? 0UL;
                ulong expected = investment==0UL ? primitiveReduced.AtoBHalfMicro :
                    checked(2UL*FoundationInfrastructureCapitalResponse.ProjectUnitCost(primitiveReduced.AtoBHalfMicro/2UL,
                        investment,asset.NaturalConstructionCostMoneyMicro!.Value));
                Assert.Equal(expected,newLink.AtoBHalfMicro);
            }
            else Assert.Equal(primitiveReduced,newLink);
        }
        _output.WriteLine($"R247Y seed={seed} transfer=200000 matched_detached=true funded_coast=true preserved_ground_water=true");
        _output.WriteLine($"R247U seed={seed} links={authoritativeProgressive.Links.Count} funded_ground=true funded_coast=true untouched_water=true");
        var oldIds = progressive.Directional.Readings.Select(r => r.River.Hydraulic.Edge.Flow.Edge.Value).ToHashSet();
        var boundaries = procedural.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.RiverEdge && l.B.Kind == FoundationMixedLocationKind.RiverEdge &&
            oldIds.Contains(l.A.Ordinal) != oldIds.Contains(l.B.Ordinal)).ToArray();
        Assert.NotEmpty(boundaries);
        var boundary = boundaries.OrderBy(l => l.A.Ordinal).ThenBy(l => l.B.Ordinal).First();
        var oldReach = oldIds.Contains(boundary.A.Ordinal) ? boundary.A.Ordinal : boundary.B.Ordinal;
        var newReach = oldIds.Contains(boundary.A.Ordinal) ? boundary.B.Ordinal : boundary.A.Ordinal;
        StrategicCellId Bank(ulong reach) => procedural.Topology.BankAccesses
            .Where(a => a.Water.Kind == FoundationAquaticLocationKind.RiverEdge && a.Water.Ordinal == reach)
            .OrderBy(a => a.Land.Value).First().Land;
        var oldBank = Bank(oldReach);
        var newBank = procedural.Topology.BankAccesses
            .Where(a => a.Water.Kind == FoundationAquaticLocationKind.RiverEdge && a.Water.Ordinal == newReach &&
                a.Land != oldBank).OrderBy(a => a.Land.Value).First().Land;
        endpoints.Add(("old_cut", oldBank, newBank));
        // Existing bank/ground congestion remains unchanged (zero history).
        // C adds only one lagged longitudinal update from the actual B
        // witness, for a small identical exogenous delivery. No load on
        // rejected alternatives and no equilibrium claim.
        var profiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
            procedural, snapshot, new(50_000U, 1_000_000U, 500_000U),
            1_000_000L, 500_000UL, true);
        foreach (var (kind, a, b) in endpoints)
        {
            FoundationDirectAutonomySearchResult Solve(FoundationSpillMixedFreightPreview g, string arm,
                out FoundationMixedRouteAuditResult audit)
            {
                var watch = Stopwatch.StartNew();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var index = new FoundationMaritimeLegIndex(g, snapshot, 25_000UL, 20UL,
                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, true);
                var result = Assert.IsType<FoundationDirectAutonomySearchResult>(
                    new FoundationDirectAutonomyRoutePreview(index).FindRoute(a,b));
                watch.Stop();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                audit = FoundationMixedRouteAuditor.AuditAutonomy(index, "r247e-cargo",
                    new[] { new FoundationAutonomyDeliveryEvidence(1UL, new CommodityId(1U), 250_000UL,
                        "r247e-cargo", FoundationMixedLocation.Ground(a), FoundationMixedLocation.Ground(b), result.Route) });
                Assert.Equal(250_000UL, audit.DeliveredCargoMicro);
                var steps = Assert.Single(audit.Deliveries).Steps;
                var used = steps.SelectMany(x => new[] { x.From, x.To })
                    .Where(x => x.Kind == FoundationMixedLocationKind.RiverEdge)
                    .Select(x => x.Ordinal).Distinct().ToArray();
                _output.WriteLine($"R247E seed={seed} route={kind} arm={arm} cost={result.Route.CostHalfMicro} " +
                    $"river_reaches={used.Length} beyond_old_cut={used.Count(id => !oldIds.Contains(id))} " +
                    $"invisible={used.Count(id => raw[id].River.Kind == FoundationFineRiverKind.NotCanonized)} " +
                    $"min_flow={(used.Length == 0 ? 0 : used.Min(id => raw[id].River.Hydraulic.Edge.Flow.FlowRaw))} " +
                    $"water_labels={result.ExpandedWaterLabels} arcs={result.ExaminedPhysicalArcs} " +
                    $"ms={F(watch.Elapsed.TotalMilliseconds)} bytes={allocated}");
                return result;
            }
            var control = Solve(progressive, "A_cut", out _);
            var natural = Solve(procedural, "B_natural", out var receipt);
            if (kind == "old_cut")
            {
                // R247L: actual audited winner, not imposed route usage.
                // Use 0.5 cargo as an explicit ocean learning fixture,
                // independent of (unbounded) ocean congestion capacity.
                var learning = FoundationUniversalUseConsolidationPreview.References(procedural,profiles,500_000UL);
                var actual = FoundationUniversalUseConsolidationPreview.Project(procedural,receipt.Loads);
                var noMemory = new Dictionary<FoundationUseConsolidationKey,uint>();
                var memory = FoundationUniversalUseConsolidationPreview.Next(learning,actual,noMemory,2);
                Assert.All(memory.Keys,k => Assert.Contains(k,actual.Keys));
                Assert.All(memory.Values,p => Assert.InRange(p,0U,999_999U));
                _output.WriteLine($"R247L seed={seed} audited_resources={actual.Count} memory_rows={memory.Count} " +
                    $"sea_memory={memory.Keys.Count(k => k.Kind == FoundationUseConsolidationKind.OpenSeaEdge)} " +
                    $"river_memory={memory.Keys.Count(k => k.Kind == FoundationUseConsolidationKind.RiverHalfReach)}");
                // Explicit projection-only stress fixture, not market evidence:
                // opposite traffic on a genuine ocean edge must share one key.
                var seaLink = procedural.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                    l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile);
                var oceanLoad = FoundationUniversalUseConsolidationPreview.Project(procedural,new[] {
                    new FoundationMixedDirectedCargoLoad(seaLink.A,seaLink.B,seaLink.Kind,new CommodityId(1U),250_000UL),
                    new FoundationMixedDirectedCargoLoad(seaLink.B,seaLink.A,seaLink.Kind,new CommodityId(2U),250_000UL) });
                var ocean = Assert.Single(oceanLoad);
                Assert.Equal(FoundationUseConsolidationKind.OpenSeaEdge,ocean.Key.Kind);
                Assert.Equal(500_000UL,ocean.Value);
                Assert.Equal(500_000UL,learning[ocean.Key]);
                var oceanMemory = FoundationUniversalUseConsolidationPreview.Next(learning,oceanLoad,noMemory,2);
                Assert.Equal(750_000U,oceanMemory[ocean.Key]);
                // Compare virgin and zero-amplitude prices on the same
                // graph; then apply one real learned ocean edge. No
                // nonlinear sea quote or geometric distance is changed.
                var zeroCongestion = new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>();
                var unchanged = procedural.WithUniversalConsolidationResearch(profiles,noMemory,zeroCongestion,0U,
                    1_000_000L,500_000UL);
                Assert.Equal(procedural.Links.ToArray(),unchanged.Links.ToArray());
                var virgin = procedural.WithUniversalConsolidationResearch(profiles,noMemory,zeroCongestion,250_000U,
                    1_000_000L,500_000UL);
                var familiar = procedural.WithUniversalConsolidationResearch(profiles,oceanMemory,zeroCongestion,250_000U,
                    1_000_000L,500_000UL);
                FoundationSpillMixedLink SameEdge(FoundationSpillMixedFreightPreview graph) =>
                    graph.Links.Single(l => l.A == seaLink.A && l.B == seaLink.B);
                Assert.Equal(51_250UL,SameEdge(virgin).AtoBHalfMicro);
                Assert.Equal(50_938UL,SameEdge(familiar).AtoBHalfMicro);
                // R247R: confirm signed surface eligibility throughout the graph,
                // with a real ground-only ice witness and independent congestion.
                FoundationFineSurfaceKind Surface(FoundationMixedLocation n) =>
                    fine.SurfaceAtIndex(checked((int)n.Ordinal-1));
                var iceLinks = procedural.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Ground &&
                    (Surface(l.A) == FoundationFineSurfaceKind.FirmSeaIce || Surface(l.B) == FoundationFineSurfaceKind.FirmSeaIce)).ToArray();
                Assert.NotEmpty(iceLinks);
                Assert.Equal(iceLinks.Length,procedural.Links.Count(l => l.TouchesFirmSeaIce));
                var virginByEnds = virgin.Links.ToDictionary(l => (l.A,l.B));
                foreach (var ice in iceLinks)
                {
                    Assert.True(ice.TouchesFirmSeaIce);
                    var key = new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,ice.GroundEdge!.Value.Value);
                    Assert.Contains(profiles,p => p.Resource == key);
                    Assert.False(learning.ContainsKey(FoundationUniversalUseConsolidationPreview.Finite(key)));
                    Assert.Equal(ice,virginByEnds[(ice.A,ice.B)]);
                }
                var landLink = procedural.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Ground &&
                    Surface(l.A) == FoundationFineSurfaceKind.Land && Surface(l.B) == FoundationFineSurfaceKind.Land);
                Assert.False(landLink.TouchesFirmSeaIce);
                Assert.True(learning.ContainsKey(new(FoundationUseConsolidationKind.GroundCrossing,landLink.GroundEdge!.Value.Value)));
                Assert.True(virginByEnds[(landLink.A,landLink.B)].AtoBHalfMicro > landLink.AtoBHalfMicro);
                Assert.All(procedural.Locations.Where(n => n.Kind == FoundationMixedLocationKind.SeaTile),
                    n => Assert.Equal(FoundationFineSurfaceKind.OpenWater,Surface(n)));
                Assert.All(procedural.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.PortAccess),
                    l => Assert.Equal(FoundationFineSurfaceKind.Land,Surface(l.A.Kind == FoundationMixedLocationKind.GroundTile ? l.A : l.B)));
                var sampleIce = iceLinks[0];
                var iceKey = new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,sampleIce.GroundEdge!.Value.Value);
                var iceRows = new[] {
                    new FoundationMixedDirectedCargoLoad(sampleIce.A,sampleIce.B,sampleIce.Kind,new CommodityId(1U),500_000UL) };
                var iceFinite = Assert.Single(FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(procedural,iceRows));
                Assert.Equal(iceKey,iceFinite.Resource);
                Assert.Equal(500_000UL,iceFinite.CargoMicro);
                Assert.Empty(FoundationUniversalUseConsolidationPreview.Project(procedural,iceRows));
                var icePrior = new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> { [iceKey] = (123UL,123UL) };
                var iceCongested = procedural.WithUniversalConsolidationResearch(profiles,noMemory,icePrior,250_000U,1_000_000L,500_000UL);
                var pricedIce = iceCongested.Links.Single(l => l.A == sampleIce.A && l.B == sampleIce.B);
                Assert.Equal(sampleIce.AtoBHalfMicro+123UL,pricedIce.AtoBHalfMicro);
                Assert.Equal(sampleIce.BtoAHalfMicro+123UL,pricedIce.BtoAHalfMicro);
                Assert.Throws<ArgumentException>(() => procedural.WithUniversalConsolidationResearch(profiles,
                    new Dictionary<FoundationUseConsolidationKey,uint> { [FoundationUniversalUseConsolidationPreview.Finite(iceKey)] = 750_000U },
                    zeroCongestion,250_000U,1_000_000L,500_000UL));
                var iceRoute = Assert.IsType<FoundationSpillMixedRoute>(procedural.FindRoute(sampleIce.A,sampleIce.B,groundOnly:true));
                Assert.NotEmpty(iceRoute.Links);
                Assert.All(iceRoute.Links,l => Assert.Equal(FoundationMixedFreightLinkKind.Ground,l.Kind));
                _output.WriteLine($"R247R seed={seed} ice_crossings={iceLinks.Length} ice_memory=0 finite_cargo={iceFinite.CargoMicro} " +
                    $"ice_base={sampleIce.AtoBHalfMicro} ice_congested={pricedIce.AtoBHalfMicro} ground_path={iceRoute.Links.Count}");
                var pricedIndex = new FoundationMaritimeLegIndex(virgin,snapshot,25_000UL,20UL,
                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,true,allowSeaConsolidation:true);
                // R247Q: verify the real mouth resource in both directions.
                // This is an explicit load projection, not a forced market path.
                var mouthLink = procedural.Links.FirstOrDefault(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                    FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B));
                if (mouthLink is not null)
                {
                    var mouthKey = FoundationUniversalUseConsolidationPreview.MouthSea(mouthLink.A,mouthLink.B);
                    Assert.Equal(mouthKey,FoundationUniversalUseConsolidationPreview.MouthSea(mouthLink.B,mouthLink.A));
                    var mouthLoads = new[] {
                        new FoundationMixedDirectedCargoLoad(mouthLink.A,mouthLink.B,mouthLink.Kind,new CommodityId(1U),250_000UL),
                        new FoundationMixedDirectedCargoLoad(mouthLink.B,mouthLink.A,mouthLink.Kind,new CommodityId(2U),250_000UL) };
                    var finiteMouth = Assert.Single(FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(procedural,mouthLoads));
                    Assert.Equal(FoundationLogisticsResourceKind.RiverHalfReach,finiteMouth.Resource.Kind);
                    Assert.Equal(500_000UL,finiteMouth.CargoMicro);
                    var sharedMouth = FoundationUniversalUseConsolidationPreview.Project(procedural,mouthLoads);
                    Assert.Equal(2,sharedMouth.Count);
                    Assert.Equal(500_000UL,sharedMouth[mouthKey]);
                    Assert.Equal(500_000UL,sharedMouth[FoundationUniversalUseConsolidationPreview.Finite(finiteMouth.Resource)]);
                    Assert.Equal(500_000UL,learning[mouthKey]);
                    var mouthMemory = FoundationUniversalUseConsolidationPreview.Next(learning,
                        new Dictionary<FoundationUseConsolidationKey,ulong> { [mouthKey] = sharedMouth[mouthKey] },noMemory,2);
                    Assert.Equal(750_000U,mouthMemory[mouthKey]);
                    var learnedMouth = procedural.WithUniversalConsolidationResearch(profiles,mouthMemory,zeroCongestion,250_000U,
                        1_000_000L,500_000UL);
                    FoundationSpillMixedLink MouthEdge(FoundationSpillMixedFreightPreview graph) =>
                        graph.Links.Single(l => l.A == mouthLink.A && l.B == mouthLink.B);
                    var virginMouth = MouthEdge(virgin);
                    var familiarMouth = MouthEdge(learnedMouth);
                    Assert.Equal(625UL,virginMouth.MouthSeaConsolidationHalfMicro);
                    Assert.Equal(469UL,familiarMouth.MouthSeaConsolidationHalfMicro);
                    Assert.Equal(156UL,virginMouth.AtoBHalfMicro-familiarMouth.AtoBHalfMicro);
                    Assert.Equal(156UL,virginMouth.BtoAHalfMicro-familiarMouth.BtoAHalfMicro);
                    Assert.Equal(0UL,MouthEdge(unchanged).MouthSeaConsolidationHalfMicro);
                    var mouthPairs = virgin.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                        FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B))
                        .SelectMany(l => pricedIndex.Ports.Where(p => FoundationMixedLocation.Water(p.Water) == l.A)
                            .SelectMany(p => pricedIndex.Ports.Where(q => FoundationMixedLocation.Water(q.Water) == l.B &&
                                q.Land != p.Land).Select(q => (From:p,To:q)))).Take(1).ToArray();
                    foreach (var pair in mouthPairs)
                    {
                        foreach (var (from,to) in new[] {(pair.From,pair.To),(pair.To,pair.From)})
                        {
                            var leg = Assert.IsType<FoundationMaritimeLegQuote>(pricedIndex.Quote(from,to));
                            Assert.Contains(leg.AquaticWitness,l => FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B));
                            ulong distance = 0, memoryCharge = 0, riverCost = 0;
                            var at = FoundationMixedLocation.Water(from.Water);
                            foreach (var link in leg.AquaticWitness)
                            {
                                var next = link.A == at ? link.B : link.A;
                                ulong rate = link.A == at ? link.AtoBHalfMicro : link.BtoAHalfMicro;
                                ulong halves = (at.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL) +
                                    (next.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL);
                                ulong extra = rate-halves*25_000UL;
                                ulong seaPart = halves == 2UL ? extra : link.MouthSeaConsolidationHalfMicro;
                                memoryCharge += seaPart;
                                riverCost += extra-seaPart;
                                distance += halves;
                                at = next;
                            }
                            Assert.Equal(distance,leg.DistanceHalfEdges);
                            Assert.Equal(memoryCharge,leg.SeaConsolidationHalfMicro);
                            Assert.Equal(riverCost,leg.RiverPhysicalHalfMicro);
                            var route = new FoundationCoastalRouteResult(leg.TotalHalfMicro,
                                new[] {new FoundationCoastalRouteStep(from.Land.Value,to.Land.Value,leg.TotalHalfMicro,null,leg)},0,0,0);
                            var audited = FoundationMixedRouteAuditor.AuditAutonomy(pricedIndex,"r247q-cargo",
                                new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                                    "r247q-cargo",FoundationMixedLocation.Ground(from.Land),FoundationMixedLocation.Ground(to.Land),route)});
                            Assert.Equal(250_000UL,audited.DeliveredCargoMicro);
                            var exact = Assert.IsType<FoundationDirectAutonomySearchResult>(
                                new FoundationDirectAutonomyRoutePreview(pricedIndex,new[] {from,to}).FindRoute(from.Land,to.Land));
                            var oracle = Assert.IsType<FoundationCoastalRouteResult>(
                                new FoundationCoastalMultimodalRoutePreview(pricedIndex,new[] {from,to}).FindRoute(from.Land,to.Land));
                            Assert.Equal(oracle.CostHalfMicro,exact.Route.CostHalfMicro);
                            Assert.Equal(250_000UL,FoundationMixedRouteAuditor.AuditAutonomy(pricedIndex,"r247q-cargo",
                                new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                                    "r247q-cargo",FoundationMixedLocation.Ground(from.Land),FoundationMixedLocation.Ground(to.Land),exact.Route)}).DeliveredCargoMicro);
                            _output.WriteLine($"R247Q seed={seed} mouth_distance={distance} sea_memory={memoryCharge} river_cost={riverCost} exact={exact.Route.CostHalfMicro}");
                        }
                    }
                    _output.WriteLine($"R247Q seed={seed} mouth_virgin={virginMouth.MouthSeaConsolidationHalfMicro} " +
                        $"mouth_learned={familiarMouth.MouthSeaConsolidationHalfMicro} pairs={mouthPairs.Length} finite_resources=1 memory_resources=2");
                }
                var pricedSolver = new FoundationDirectAutonomyRoutePreview(pricedIndex);
                var priced = Assert.IsType<FoundationDirectAutonomySearchResult>(pricedSolver.FindRoute(a,b));
                Assert.True(priced.Route.CostHalfMicro >= natural.Route.CostHalfMicro);
                const string pricedUnit = "r247m-cargo";
                FoundationMixedRouteAuditResult AuditPriced(StrategicCellId from,StrategicCellId to,FoundationCoastalRouteResult route) =>
                    FoundationMixedRouteAuditor.AuditAutonomy(pricedIndex,pricedUnit,
                        new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                            pricedUnit,FoundationMixedLocation.Ground(from),FoundationMixedLocation.Ground(to),route)});
                Assert.Equal(250_000UL,AuditPriced(a,b,priced.Route).DeliveredCargoMicro);
                // Genuine coastal terminal pair incident to a sea edge,
                // selected without route cost. Restricted terminal oracle
                // checks the exact frontier against complete-leg pricing.
                var coastalPairs = virgin.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                    l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile)
                    .SelectMany(l => pricedIndex.Ports.Where(p => p.Water.Kind == FoundationAquaticLocationKind.SeaTile &&
                        p.Water.Ordinal == l.A.Ordinal).SelectMany(p => pricedIndex.Ports.Where(q =>
                            q.Water.Kind == FoundationAquaticLocationKind.SeaTile && q.Water.Ordinal == l.B.Ordinal &&
                            q.Land != p.Land).Select(q => (From:p,To:q)))).Take(1).ToArray();
                foreach (var pair in coastalPairs)
                {
                    var leg = Assert.IsType<FoundationMaritimeLegQuote>(pricedIndex.Quote(pair.From,pair.To));
                    Assert.Equal(leg.TotalHalfMicro,pricedIndex.PriceHalfMicro(pair.From,pair.To)!.Value);
                    ulong seaMemory = leg.AquaticWitness.Where(l =>
                        l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile)
                        .Aggregate(0UL,(sum,l) => checked(sum+l.AtoBHalfMicro-50_000UL));
                    seaMemory = leg.AquaticWitness.Aggregate(seaMemory,
                        (sum,l) => checked(sum+l.MouthSeaConsolidationHalfMicro));
                    Assert.Equal(seaMemory,leg.SeaConsolidationHalfMicro);
                    var witnessRoute = new FoundationCoastalRouteResult(leg.TotalHalfMicro,
                        new[] {new FoundationCoastalRouteStep(pair.From.Land.Value,pair.To.Land.Value,
                            leg.TotalHalfMicro,null,leg)},0,0,0);
                    Assert.Equal(250_000UL,AuditPriced(pair.From.Land,pair.To.Land,witnessRoute).DeliveredCargoMicro);
                    var directQuote = Assert.IsType<FoundationDirectAutonomySearchResult>(
                        new FoundationDirectAutonomyRoutePreview(pricedIndex,new[] {pair.From,pair.To})
                            .FindRoute(pair.From.Land,pair.To.Land));
                    var oracle = Assert.IsType<FoundationCoastalRouteResult>(
                        new FoundationCoastalMultimodalRoutePreview(pricedIndex,new[] {pair.From,pair.To})
                            .FindRoute(pair.From.Land,pair.To.Land));
                    Assert.Equal(oracle.CostHalfMicro,directQuote.Route.CostHalfMicro);
                    Assert.Equal(250_000UL,AuditPriced(pair.From.Land,pair.To.Land,directQuote.Route).DeliveredCargoMicro);
                    _output.WriteLine($"R247M seed={seed} sea_distance={leg.DistanceHalfEdges} sea_autonomy={leg.SeaPhysicalHalfMicro} " +
                        $"sea_memory={seaMemory} river_cost={leg.RiverPhysicalHalfMicro} direct={directQuote.Route.CostHalfMicro}");
                }
                _output.WriteLine($"R247M seed={seed} virgin_edge={SameEdge(virgin).AtoBHalfMicro} " +
                    $"learned_edge={SameEdge(familiar).AtoBHalfMicro} original_route={natural.Route.CostHalfMicro} " +
                    $"priced_route={priced.Route.CostHalfMicro} coastal_pairs={coastalPairs.Length}");

            }
            var imposed = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(procedural, receipt.Loads)
                .Where(l => l.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach).ToArray();
            // Restrict to river-half profiles with observed cargo before
            // computing the target; retain all other graph rates.
            var usedKeys = imposed.Select(x => x.Resource).ToHashSet();
            try
            {
                var next = FoundationLogisticsResourceCongestionPreview.Next(
                    profiles.Where(p => usedKeys.Contains(p.Resource)), imposed, 4);
                var sparse = next.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                    .ToDictionary(q => q.Profile.Resource, q => (q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro));
                var loaded = procedural.WithOpeningCongestion(profiles, sparse, 1_000_000L, 500_000UL);
                var congested = Solve(loaded, "C_longitudinal", out _);
                Assert.True(congested.Route.CostHalfMicro >= natural.Route.CostHalfMicro);
                _output.WriteLine($"R247E seed={seed} route={kind} loaded_halves={imposed.Length} changed_halves={sparse.Count}");
            }
            catch (OverflowException)
            {
                // Do not silently saturate an unrepresentable experimental
                // quote. Such a row is an explicit failed numeric hypothesis.
                _output.WriteLine($"R247E seed={seed} route={kind} arm=C_longitudinal unrepresentable=true");
            }
        }
        // R247F: a mouth-to-headwater corridor is a more meaningful
        // opportunity for longitudinal navigation than an adjacent pair
        // straddling the old eligibility boundary. Select by topology only.
        // No price or preferred route is used to pick the sample.
        var upstream = raw.Values.GroupBy(r => r.River.Hydraulic.Edge.Flow.To)
            .ToDictionary(g => g.Key, g => g.Select(r => r.River.Hydraulic.Edge.Flow.Edge.Value)
                .OrderBy(id => id).ToArray());
        var mouths = procedural.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            ((l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.RiverEdge) ||
             (l.B.Kind == FoundationMixedLocationKind.SeaTile && l.A.Kind == FoundationMixedLocationKind.RiverEdge)))
            .Select(l => l.A.Kind == FoundationMixedLocationKind.RiverEdge ? l.A.Ordinal : l.B.Ordinal)
            .Where(oldIds.Contains).Distinct().OrderBy(id => id).ToArray();
        ulong[] corridor = Array.Empty<ulong>();
        foreach (ulong mouth in mouths)
        {
            var queue = new Queue<ulong>();
            var depth = new Dictionary<ulong,int> { [mouth] = 0 };
            var previous = new Dictionary<ulong,ulong>();
            queue.Enqueue(mouth);
            while (queue.TryDequeue(out ulong at))
            {
                if (!upstream.TryGetValue(raw[at].River.Hydraulic.Edge.Flow.From, out var next)) continue;
                foreach (ulong id in next)
                {
                    if (!depth.TryAdd(id, depth[at] + 1)) continue;
                    previous.Add(id,at);
                    queue.Enqueue(id);
                }
            }
            var head = depth.Where(x => !oldIds.Contains(x.Key) &&
                raw[x.Key].River.Kind == FoundationFineRiverKind.NotCanonized)
                .OrderByDescending(x => x.Value).ThenBy(x => x.Key).FirstOrDefault();
            if (head.Value + 1 <= corridor.Length || head.Value == 0) continue;
            var walk = new List<ulong> { head.Key };
            while (walk[^1] != mouth) walk.Add(previous[walk[^1]]);
            walk.Reverse();
            corridor = walk.ToArray();
        }
        if (corridor.Length < 2)
            _output.WriteLine($"R247F seed={seed} corridor=unavailable mouths={mouths.Length}");
        else
        {
            var banksByReach = procedural.Topology.BankAccesses
                .Where(a => a.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
                .GroupBy(a => a.Water.Ordinal).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Land.Value).ToArray());
            var mouthBank = banksByReach[corridor[0]][0];
            int cut = Array.FindIndex(corridor, id => !oldIds.Contains(id));
            int invisible = Array.FindIndex(corridor, id => raw[id].River.Kind == FoundationFineRiverKind.NotCanonized);
            Assert.True(cut > 0 && invisible >= cut);
            // At most twelve equally spaced locations plus both sides of
            // each historical classification boundary. Diagnostic sample,
            // not a threshold or range limit in the solver.
            var positions = Enumerable.Range(1, Math.Min(12,corridor.Length-1))
                .Select(i => i * (corridor.Length-1) / Math.Min(12,corridor.Length-1))
                .Concat(new[] { cut-1,cut,invisible-1,invisible })
                .Where(i => i > 0).Distinct().OrderBy(i => i);
            var selected = positions.Select(i => (Position:i, Access:banksByReach[corridor[i]]
                    .Where(a => a.Land != mouthBank.Land).Select(a => (FoundationAquaticBankAccess?)a).FirstOrDefault()))
                .Where(x => x.Access.HasValue).Select(x => (x.Position, Access:x.Access!.Value))
                .GroupBy(x => x.Access.Land).Select(g => g.First()).ToArray();
            Assert.NotEmpty(selected);
            _output.WriteLine($"R247F seed={seed} corridor_reaches={corridor.Length} mouths={mouths.Length} " +
                $"first_old_cut={cut} first_invisible={invisible} destinations={selected.Length} origin={mouthBank.Land.Value}");
            // R247I: bounded paired performance diagnostic on the same
            // topology-selected OD workload. Fresh index and solver per run,
            // one warm-up per arm, then three alternating paired repetitions.
            // Audit and determinism checks are outside measured intervals.
            var perfDestinations = selected.Select(x => x.Access.Land).ToArray();
            var perfArms = new[] { ("A_cut",progressive), ("B_natural",procedural) };
            var referenceCosts = new Dictionary<(string Arm, StrategicCellId Land),ulong>();
            var referenceWitnesses = new Dictionary<(string Arm, StrategicCellId Land),
                (FoundationMixedLocation From, FoundationMixedLocation To)[]>();
            var perfRows = new List<(string Arm,double PrepareMs,double BatchMs,long PrepareBytes,long BatchBytes)>();
            for (int repetition = 0; repetition <= 3; repetition++)
            {
                for (int slot = 0; slot < perfArms.Length; slot++)
                {
                    var (perfArm,perfGraph) = perfArms[(slot+repetition)%perfArms.Length];
                    var perfWatch = Stopwatch.StartNew();
                    long perfBefore = GC.GetAllocatedBytesForCurrentThread();
                    var perfIndex = new FoundationMaritimeLegIndex(perfGraph,snapshot,25_000UL,20UL,
                        FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,true);
                    var perfSolver = new FoundationDirectAutonomyRoutePreview(perfIndex);
                    perfWatch.Stop();
                    long prepareBytes = GC.GetAllocatedBytesForCurrentThread()-perfBefore;
                    double prepareMs = perfWatch.Elapsed.TotalMilliseconds;
                    perfWatch.Restart();
                    perfBefore = GC.GetAllocatedBytesForCurrentThread();
                    var perfRoutes = perfSolver.FindRoutes(mouthBank.Land,perfDestinations);
                    perfWatch.Stop();
                    long batchBytes = GC.GetAllocatedBytesForCurrentThread()-perfBefore;
                    double batchMs = perfWatch.Elapsed.TotalMilliseconds;
                    long labels = 0, arcs = 0;
                    foreach (var perfDestination in perfDestinations)
                    {
                        var found = Assert.IsType<FoundationDirectAutonomySearchResult>(perfRoutes[perfDestination]);
                        var audit = FoundationMixedRouteAuditor.AuditAutonomy(perfIndex,"r247i-cargo",
                            new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                                "r247i-cargo",FoundationMixedLocation.Ground(mouthBank.Land),
                                FoundationMixedLocation.Ground(perfDestination),found.Route)});
                        Assert.Equal(250_000UL,audit.DeliveredCargoMicro);
                        var witness = Assert.Single(audit.Deliveries).Steps.Select(s => (s.From,s.To)).ToArray();
                        var key = (perfArm,perfDestination);
                        if (repetition == 0)
                        {
                            referenceCosts.Add(key,found.Route.CostHalfMicro);
                            referenceWitnesses.Add(key,witness);
                        }
                        else
                        {
                            Assert.Equal(referenceCosts[key],found.Route.CostHalfMicro);
                            Assert.Equal(referenceWitnesses[key],witness);
                        }
                        labels += found.ExpandedWaterLabels;
                        arcs += found.ExaminedPhysicalArcs;
                    }
                    if (repetition == 0) continue;
                    // R247J: compare the old linear roster membership check
                    // with the exact dictionary lookup, on the same frozen index.
                    // Exclude this isolated micro-measurement from R247I timings.
                    var membershipRoster = perfIndex.Ports.ToHashSet();
                    double membershipLegacyMs = 0, membershipIndexedMs = 0;
                    for (int membershipSlot = 0; membershipSlot < 2; membershipSlot++)
                    {
                        bool membershipLegacy = (membershipSlot+repetition)%2 == 0;
                        var membershipWatch = Stopwatch.StartNew();
                        bool membershipUnknown = membershipLegacy
                            ? membershipRoster.Any(terminal => !perfIndex.Ports.Contains(terminal))
                            : membershipRoster.Any(terminal => !perfIndex.ContainsTerminal(terminal));
                        membershipWatch.Stop();
                        Assert.False(membershipUnknown);
                        if (membershipLegacy) membershipLegacyMs = membershipWatch.Elapsed.TotalMilliseconds;
                        else membershipIndexedMs = membershipWatch.Elapsed.TotalMilliseconds;
                    }
                    _output.WriteLine($"R247J seed={seed} arm={perfArm} rep={repetition} terminals={membershipRoster.Count} " +
                        $"linear_ms={F(membershipLegacyMs)} indexed_ms={F(membershipIndexedMs)}");
                    perfRows.Add((perfArm,prepareMs,batchMs,prepareBytes,batchBytes));
                    _output.WriteLine($"R247I seed={seed} arm={perfArm} rep={repetition} slot={slot} " +
                        $"destinations={perfDestinations.Length} prepare_ms={F(prepareMs)} batch_ms={F(batchMs)} " +
                        $"prepare_bytes={prepareBytes} batch_bytes={batchBytes} " +
                        $"water_labels_sum={labels} arcs_sum={arcs}");
                }
            }
            foreach (var perfGroup in perfRows.GroupBy(x => x.Arm))
            {
                Assert.Equal(3,perfGroup.Count());
                _output.WriteLine($"R247I seed={seed} arm={perfGroup.Key} summary=median " +
                    $"destinations={perfDestinations.Length} nodes={(perfGroup.Key=="A_cut"?progressive:procedural).Locations.Count} " +
                    $"links={(perfGroup.Key=="A_cut"?progressive:procedural).Links.Count} " +
                    $"prepare_ms={F(perfGroup.Select(x => x.PrepareMs).OrderBy(x => x).ElementAt(1))} " +
                    $"batch_ms={F(perfGroup.Select(x => x.BatchMs).OrderBy(x => x).ElementAt(1))} " +
                    $"prepare_bytes={perfGroup.Select(x => x.PrepareBytes).OrderBy(x => x).ElementAt(1)} " +
                    $"batch_bytes={perfGroup.Select(x => x.BatchBytes).OrderBy(x => x).ElementAt(1)}");
            }
            // R247G: topology-only bounded subset, nearest old cut (prefer
            // at/above it) and farthest distinct sampled destination.
            var directionalPositions = new[] {
                selected.OrderBy(x => x.Position < cut ? 1 : 0)
                    .ThenBy(x => Math.Abs(x.Position-cut)).First().Position,
                selected.Max(x => x.Position)
            }.ToHashSet();
            foreach (var (name,g) in new[] { ("A_cut",progressive), ("B_natural",procedural) })
            {
                var watch = Stopwatch.StartNew();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var idx = new FoundationMaritimeLegIndex(g,snapshot,25_000UL,20UL,
                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,true);
                var solver = new FoundationDirectAutonomyRoutePreview(idx);
                watch.Stop();
                _output.WriteLine($"R247F seed={seed} arm={name} phase=prepare ms={F(watch.Elapsed.TotalMilliseconds)} " +
                    $"bytes={GC.GetAllocatedBytesForCurrentThread()-before}");
                watch.Restart(); before = GC.GetAllocatedBytesForCurrentThread();
                var routes = solver.FindRoutes(mouthBank.Land,selected.Select(x => x.Access.Land));
                watch.Stop();
                _output.WriteLine($"R247F seed={seed} arm={name} phase=batch ms={F(watch.Elapsed.TotalMilliseconds)} " +
                    $"bytes={GC.GetAllocatedBytesForCurrentThread()-before}");
                foreach (var (position, target) in selected)
                {
                    var result = Assert.IsType<FoundationDirectAutonomySearchResult>(routes[target.Land]);
                    var audit = FoundationMixedRouteAuditor.AuditAutonomy(idx,"r247f-cargo",
                        new[] { new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                            "r247f-cargo",FoundationMixedLocation.Ground(mouthBank.Land),
                            FoundationMixedLocation.Ground(target.Land),result.Route) });
                    Assert.Equal(250_000UL,audit.DeliveredCargoMicro);
                    var receipt = Assert.Single(audit.Deliveries);
                    var used = receipt.Steps.SelectMany(x => new[] {x.From,x.To})
                        .Where(x => x.Kind == FoundationMixedLocationKind.RiverEdge)
                        .Select(x => x.Ordinal).Distinct().ToArray();
                    var groundOnly = g.FindRoute(FoundationMixedLocation.Ground(mouthBank.Land),
                        FoundationMixedLocation.Ground(target.Land),groundOnly:true);
                    if (groundOnly is not null) Assert.True(result.Route.CostHalfMicro <= groundOnly.CostHalfMicro);
                    // Cheapest single uninterrupted aquatic service between
                    // these exact terminals; it may take another water path.
                    // Do not pretend that the designated river walk wins.
                    var service = idx.Ports.Contains(mouthBank) && idx.Ports.Contains(target)
                        ? idx.Quote(mouthBank,target) : null;
                    if (service is not null)
                        Assert.True(result.Route.CostHalfMicro <= service.TotalHalfMicro);
                    _output.WriteLine($"R247F seed={seed} arm={name} pos={position} dest={target.Land.Value} " +
                        $"target_flow={raw[target.Water.Ordinal].River.Hydraulic.Edge.Flow.FlowRaw} " +
                        $"target_kind={raw[target.Water.Ordinal].River.Kind} best={result.Route.CostHalfMicro} " +
                        $"ground={groundOnly?.CostHalfMicro.ToString() ?? "unreachable"} " +
                        $"single_service={service?.TotalHalfMicro.ToString() ?? "unavailable"} " +
                        $"river_reaches={used.Length} beyond_old_cut={used.Count(id => !oldIds.Contains(id))} " +
                        $"invisible={used.Count(id => raw[id].River.Kind == FoundationFineRiverKind.NotCanonized)} " +
                        $"min_flow={(used.Length==0?0:used.Min(id => raw[id].River.Hydraulic.Edge.Flow.FlowRaw))} " +
                        $"last_river={(used.Length==0?0:used[^1])} ground_steps={receipt.Steps.Count(x=>x.GroundEdge.HasValue)} " +
                        $"water_labels={result.ExpandedWaterLabels} arcs={result.ExaminedPhysicalArcs}");
                    if (!directionalPositions.Contains(position)) continue;
                    // OD direction, not a claim that every physical arc follows
                    // the current. Reverse quote uses the exact same terminals.
                    var reverse = Assert.IsType<FoundationDirectAutonomySearchResult>(
                        solver.FindRoute(target.Land,mouthBank.Land));
                    void DirectionalCase(string direction, StrategicCellId origin, StrategicCellId destination,
                        FoundationAquaticBankAccess embark, FoundationAquaticBankAccess disembark,
                        FoundationDirectAutonomySearchResult baseline)
                    {
                        FoundationMixedRouteAuditResult Audit(FoundationMaritimeLegIndex index,
                            FoundationDirectAutonomySearchResult route, ulong cargo)
                        {
                            var evidence = FoundationMixedRouteAuditor.AuditAutonomy(index,"r247g-cargo",
                                new[] { new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),cargo,
                                    "r247g-cargo",FoundationMixedLocation.Ground(origin),
                                    FoundationMixedLocation.Ground(destination),route.Route) });
                            Assert.Equal(cargo,evidence.DeliveredCargoMicro);
                            return evidence;
                        }
                        void Report(string scenario, ulong cargo, FoundationDirectAutonomySearchResult route,
                            FoundationMixedRouteAuditResult evidence, int halves, int changed)
                        {
                            var witness = Assert.Single(evidence.Deliveries);
                            var reaches = witness.Steps.SelectMany(s => new[] {s.From,s.To})
                                .Where(s => s.Kind == FoundationMixedLocationKind.RiverEdge)
                                .Select(s => s.Ordinal).Distinct().ToArray();
                            _output.WriteLine($"R247G seed={seed} pos={position} arm={name} od={direction} " +
                                $"scenario={scenario} cargo={cargo} cost={route.Route.CostHalfMicro} " +
                                $"river_reaches={reaches.Length} beyond_old_cut={reaches.Count(id => !oldIds.Contains(id))} " +
                                $"invisible={reaches.Count(id => raw[id].River.Kind == FoundationFineRiverKind.NotCanonized)} " +
                                $"min_flow={(reaches.Length==0?0:reaches.Min(id => raw[id].River.Hydraulic.Edge.Flow.FlowRaw))} " +
                                $"last_river={(reaches.Length==0?0:reaches[^1])} ground_steps={witness.Steps.Count(s => s.GroundEdge.HasValue)} " +
                                $"loaded_halves={halves} changed_halves={changed} " +
                                $"water_labels={route.ExpandedWaterLabels} arcs={route.ExaminedPhysicalArcs}");
                        }
                        var groundQuote = g.FindRoute(FoundationMixedLocation.Ground(origin),
                            FoundationMixedLocation.Ground(destination),groundOnly:true);
                        if (groundQuote is not null) Assert.True(baseline.Route.CostHalfMicro <= groundQuote.CostHalfMicro);
                        var aquaticQuote = idx.Ports.Contains(embark) && idx.Ports.Contains(disembark)
                            ? idx.Quote(embark,disembark) : null;
                        if (aquaticQuote is not null) Assert.True(baseline.Route.CostHalfMicro <= aquaticQuote.TotalHalfMicro);
                        _output.WriteLine($"R247G seed={seed} pos={position} arm={name} od={direction} " +
                            $"ground={groundQuote?.CostHalfMicro.ToString() ?? "unreachable"} " +
                            $"single_service={aquaticQuote?.TotalHalfMicro.ToString() ?? "unavailable"}");
                        var baseAudit = Audit(idx,baseline,250_000UL);
                        Report("unloaded",0UL,baseline,baseAudit,0,0);
                        if (name != "B_natural") return;
                        // Independent lagged histories from the same winning
                        // baseline, not serial iterations or forced river loads.
                        foreach (ulong cargo in new[] {250_000UL,1_000_000UL})
                        {
                            var loadAudit = cargo == 250_000UL ? baseAudit : Audit(idx,baseline,cargo);
                            var projected = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(procedural,loadAudit.Loads)
                                .Where(l => l.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach).ToArray();
                            if (projected.Length == 0)
                            {
                                Report("no_longitudinal_load",cargo,baseline,loadAudit,0,0);
                                continue;
                            }
                            var keys = projected.Select(l => l.Resource).ToHashSet();
                            try
                            {
                                var next = FoundationLogisticsResourceCongestionPreview.Next(
                                    profiles.Where(p => keys.Contains(p.Resource)),projected,4);
                                var sparse = next.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                                    .ToDictionary(q => q.Profile.Resource,q => (q.ForwardNextSurchargeHalfMicro,q.ReverseNextSurchargeHalfMicro));
                                var loaded = procedural.WithOpeningCongestion(profiles,sparse,1_000_000L,500_000UL);
                                var loadedIndex = new FoundationMaritimeLegIndex(loaded,snapshot,25_000UL,20UL,
                                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,true);
                                var rerouted = Assert.IsType<FoundationDirectAutonomySearchResult>(
                                    new FoundationDirectAutonomyRoutePreview(loadedIndex).FindRoute(origin,destination));
                                Assert.True(rerouted.Route.CostHalfMicro >= baseline.Route.CostHalfMicro);
                                var loadedGround = loaded.FindRoute(FoundationMixedLocation.Ground(origin),
                                    FoundationMixedLocation.Ground(destination),groundOnly:true);
                                if (loadedGround is not null) Assert.True(rerouted.Route.CostHalfMicro <= loadedGround.CostHalfMicro);
                                Report("lagged",cargo,rerouted,Audit(loadedIndex,rerouted,cargo),projected.Length,sparse.Count);
                            }
                            catch (OverflowException)
                            {
                                _output.WriteLine($"R247G seed={seed} pos={position} arm={name} od={direction} " +
                                    $"scenario=unrepresentable cargo={cargo}");
                            }
                        }
                    }
                    DirectionalCase("mouth_to_head",mouthBank.Land,target.Land,mouthBank,target,result);
                    DirectionalCase("head_to_mouth",target.Land,mouthBank.Land,target,mouthBank,reverse);
                    // R247O: one bounded lagged routing stress case, using
                    // the previously identified switch-sensitive corridor.
                    // Cargo is exogenous; actual winning paths are not.
                    // No market allocation or route-benefit assertion.
                    if (seed == 20261014UL && name == "B_natural" &&
                        position == selected.Max(x => x.Position))
                    {
                        var stressReferences = FoundationUniversalUseConsolidationPreview.References(
                            procedural,profiles,500_000UL);
                        foreach (var (stressArm,stressPenalty) in new[] {("congestion",0U),("combined",250_000U)})
                        {
                            IReadOnlyDictionary<FoundationUseConsolidationKey,uint> stressMemory =
                                new Dictionary<FoundationUseConsolidationKey,uint>();
                            IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> stressCongestion =
                                new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>();
                            IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> stressPreviousLoads =
                                new Dictionary<FoundationUseConsolidationKey,ulong>();
                            (FoundationMixedLocation From,FoundationMixedLocation To)[]? stressPreviousPath = null;
                            int stressSwitches = 0, stressReturns = 0;
                            var stressPaths = new List<(FoundationMixedLocation From,FoundationMixedLocation To)[]>();
                            var stressTotalCost = System.Numerics.BigInteger.Zero;
                            var stressTotalChurn = System.Numerics.BigInteger.Zero;
                            const ulong stressCargo = 1_000_000UL;
                            const string stressUnit = "r247o-cargo";
                            for (int stressCycle = 1; stressCycle <= 8; stressCycle++)
                            {
                                var stressGraph = procedural.WithUniversalConsolidationResearch(
                                    profiles,stressMemory,stressCongestion,stressPenalty,1_000_000L,500_000UL);
                                var stressIndex = new FoundationMaritimeLegIndex(stressGraph,snapshot,25_000UL,20UL,
                                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,true,allowSeaConsolidation:true);
                                var stressWinner = Assert.IsType<FoundationDirectAutonomySearchResult>(
                                    new FoundationDirectAutonomyRoutePreview(stressIndex).FindRoute(mouthBank.Land,target.Land));
                                var stressAudit = FoundationMixedRouteAuditor.AuditAutonomy(stressIndex,stressUnit,
                                    new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),stressCargo,
                                        stressUnit,FoundationMixedLocation.Ground(mouthBank.Land),
                                        FoundationMixedLocation.Ground(target.Land),stressWinner.Route)});
                                Assert.Equal(stressCargo,stressAudit.DeliveredCargoMicro);
                                var stressReceipt = Assert.Single(stressAudit.Deliveries);
                                var stressPath = stressReceipt.Steps.Select(s => (s.From,s.To)).ToArray();
                                bool stressChanged = stressPreviousPath is not null &&
                                    !stressPreviousPath.SequenceEqual(stressPath);
                                int stressPathId = stressPaths.FindIndex(p => p.SequenceEqual(stressPath));
                                if (stressChanged)
                                {
                                    stressSwitches++;
                                    if (stressPathId >= 0) stressReturns++;
                                }
                                if (stressPathId < 0)
                                {
                                    stressPathId = stressPaths.Count;
                                    stressPaths.Add(stressPath);
                                }
                                var stressFinite = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(
                                    procedural,stressAudit.Loads);
                                var stressActual = FoundationUniversalUseConsolidationPreview.Project(
                                    procedural,stressAudit.Loads);
                                var stressNextCongestion = FoundationLogisticsResourceCongestionPreview.NextSparse(
                                    profiles,stressFinite,4,stressCongestion)
                                    .Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                                    .ToDictionary(q => q.Profile.Resource,q => (q.ForwardNextSurchargeHalfMicro,q.ReverseNextSurchargeHalfMicro));
                                var stressNextMemory = stressPenalty == 0 ? stressMemory :
                                    FoundationUniversalUseConsolidationPreview.Next(stressReferences,stressActual,stressMemory,2);
                                var stressChurn = stressPreviousLoads.Keys.Union(stressActual.Keys)
                                    .Aggregate(System.Numerics.BigInteger.Zero,(sum,key) => sum +
                                        System.Numerics.BigInteger.Abs(new System.Numerics.BigInteger(
                                            stressActual.GetValueOrDefault(key))-stressPreviousLoads.GetValueOrDefault(key)));
                                if (stressCycle > 1) stressTotalChurn += stressChurn;
                                stressTotalCost += stressWinner.Route.CostHalfMicro;
                                var stressReaches = stressPath.SelectMany(p => new[] {p.From,p.To})
                                    .Where(n => n.Kind == FoundationMixedLocationKind.RiverEdge)
                                    .Select(n => n.Ordinal).Distinct().ToArray();
                                Assert.All(stressNextMemory.Values,p => Assert.InRange(p,0U,999_999U));
                                if (stressPenalty == 0) Assert.Empty(stressNextMemory);
                                _output.WriteLine($"R247O seed={seed} pos={position} arm={stressArm} cycle={stressCycle} " +
                                    $"cost={stressWinner.Route.CostHalfMicro} path={stressPathId+1} changed={stressChanged} " +
                                    $"river_reaches={stressReaches.Length} ground_steps={stressReceipt.Steps.Count(s => s.GroundEdge.HasValue)} " +
                                    $"churn={stressChurn} memory={stressNextMemory.Count} congestion={stressNextCongestion.Count}");
                                stressPreviousPath = stressPath;
                                stressPreviousLoads = stressActual;
                                stressMemory = stressNextMemory;
                                stressCongestion = stressNextCongestion;
                            }
                            _output.WriteLine($"R247O seed={seed} pos={position} arm={stressArm} summary=8cycles " +
                                $"switches={stressSwitches} returns={stressReturns} distinct_paths={stressPaths.Count} " +
                                $"total_cost={stressTotalCost} transition_churn={stressTotalChurn}");
                        }
                    }
                    // R247H: one pair per seed, chosen by topology before
                    // pricing. Compare identical aggregate cargo in one or
                    // both directions; audit both winners together before
                    // projecting shared longitudinal resource loads.
                    if (name == "B_natural" && position == selected.Max(x => x.Position))
                    {
                        var origin = FoundationMixedLocation.Ground(mouthBank.Land);
                        var destination = FoundationMixedLocation.Ground(target.Land);
                        const string cargoKey = "r247h-cargo";
                        FoundationAutonomyDeliveryEvidence Forward(ulong amount) =>
                            new(1UL,new CommodityId(1U),amount,cargoKey,origin,destination,result.Route);
                        FoundationAutonomyDeliveryEvidence Backward(ulong amount) =>
                            new(2UL,new CommodityId(1U),amount,cargoKey,destination,origin,reverse.Route);
                        foreach (var (scenario, deliveries, total) in new[] {
                            ("up_only",new[] {Forward(1_000_000UL)},1_000_000UL),
                            ("down_only",new[] {Backward(1_000_000UL)},1_000_000UL),
                            ("balanced",new[] {Forward(500_000UL),Backward(500_000UL)},1_000_000UL),
                            ("double",new[] {Forward(1_000_000UL),Backward(1_000_000UL)},2_000_000UL)
                        })
                        {
                            var combined = FoundationMixedRouteAuditor.AuditAutonomy(idx,cargoKey,deliveries);
                            Assert.Equal(total,combined.DeliveredCargoMicro);
                            Assert.Equal(deliveries.Length,combined.Deliveries.Count());
                            var projected = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(procedural,combined.Loads)
                                .Where(l => l.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach).ToArray();
                            var keys = projected.Select(l => l.Resource).ToHashSet();
                            try
                            {
                                var next = FoundationLogisticsResourceCongestionPreview.Next(
                                    profiles.Where(p => keys.Contains(p.Resource)),projected,4);
                                var sparse = next.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                                    .ToDictionary(q => q.Profile.Resource,q => (q.ForwardNextSurchargeHalfMicro,q.ReverseNextSurchargeHalfMicro));
                                _output.WriteLine($"R247H seed={seed} pos={position} scenario={scenario} total={total} " +
                                    $"deliveries={deliveries.Length} loaded_halves={keys.Count} changed_halves={sparse.Count}");
                                var loadedGraph = procedural.WithOpeningCongestion(profiles,sparse,1_000_000L,500_000UL);
                                var jointIndex = new FoundationMaritimeLegIndex(loadedGraph,snapshot,25_000UL,20UL,
                                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,true);
                                var jointSolver = new FoundationDirectAutonomyRoutePreview(jointIndex);
                                foreach (var (od,from,to,baseRoute) in new[] {
                                    ("mouth_to_head",mouthBank.Land,target.Land,result),
                                    ("head_to_mouth",target.Land,mouthBank.Land,reverse)
                                })
                                {
                                    var rerouted = Assert.IsType<FoundationDirectAutonomySearchResult>(jointSolver.FindRoute(from,to));
                                    Assert.True(rerouted.Route.CostHalfMicro >= baseRoute.Route.CostHalfMicro);
                                    var groundQuote = loadedGraph.FindRoute(FoundationMixedLocation.Ground(from),
                                        FoundationMixedLocation.Ground(to),groundOnly:true);
                                    if (groundQuote is not null) Assert.True(rerouted.Route.CostHalfMicro <= groundQuote.CostHalfMicro);
                                    // Probe quotes in both directions even if the
                                    // previous scenario loaded only one of them.
                                    var observed = FoundationMixedRouteAuditor.AuditAutonomy(jointIndex,cargoKey,
                                        new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                                            cargoKey,FoundationMixedLocation.Ground(from),FoundationMixedLocation.Ground(to),rerouted.Route)});
                                    Assert.Equal(250_000UL,observed.DeliveredCargoMicro);
                                    var witness = Assert.Single(observed.Deliveries);
                                    var reaches = witness.Steps.SelectMany(s => new[] {s.From,s.To})
                                        .Where(s => s.Kind == FoundationMixedLocationKind.RiverEdge)
                                        .Select(s => s.Ordinal).Distinct().ToArray();
                                    _output.WriteLine($"R247H seed={seed} pos={position} scenario={scenario} od={od} " +
                                        $"base={baseRoute.Route.CostHalfMicro} cost={rerouted.Route.CostHalfMicro} " +
                                        $"river_reaches={reaches.Length} beyond_old_cut={reaches.Count(id => !oldIds.Contains(id))} " +
                                        $"invisible={reaches.Count(id => raw[id].River.Kind == FoundationFineRiverKind.NotCanonized)} " +
                                        $"ground_steps={witness.Steps.Count(s => s.GroundEdge.HasValue)}");
                                }
                            }
                            catch (OverflowException)
                            {
                                _output.WriteLine($"R247H seed={seed} pos={position} scenario={scenario} total={total} unrepresentable=true");
                            }
                        }
                    }


                }
            }
        }
        // R247K: reuse the signed primitive census. No placement chosen
        // to force trade and no imposed cargo history. A lack of river sales
        // is legitimate evidence, not a failure or a tuning instruction.
        var grain = new CommodityId(1U);
        var wood = new CommodityId(2U);
        var demand = new FoundationActivityCommodityDemandPolicy(new[] {grain,wood},
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p =>
                new[] {grain,wood}.Select(c => new FoundationActivityCommodityDemandCoefficient(p,c,1_000_000UL))));
        var cargoPolicy = new FoundationCommodityCargoConversionPolicy("r247k-cargo",
            new[] {new FoundationCommodityCargoConversion(grain,1_000_000UL),
                new FoundationCommodityCargoConversion(wood,1_000_000UL)});
        var openingBalances = snapshot.Civilizations.Civilizations.Select(c => (c,0UL)).ToArray();
        var config = new FoundationGameplayEconomicConfiguration(operating,money,
            new FoundationAuthoritativeEconomicSettlementPolicy(demand,cargoPolicy,
                snapshot.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c,500U)).ToArray(),
                maxProducerPasses:64),openingBalances);
        // The legacy demo chooses an interior tile without consulting
        // terrain and starts the AI founder traveling. Prepare a separate
        // fixed-census fixture, without changing the signed geography or
        // the original host/snapshot. Preserve valid founder positions.
        // For invalid positions, find nearest real land by unweighted
        // topology (ID-ordered BFS), never by river presence or freight.
        var validLand = incidence.FineTopology.Cells.Where(c =>
            fine.SurfaceAtIndex(checked((int)c.Id.Value-1)) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot(checked((int)c.Id.Value-1)))
            .Select(c => c.Id).ToHashSet();
        Assert.NotEmpty(validLand);
        var fineNeighbors = incidence.FineTopology.Edges
            .SelectMany(e => new[] {
                (From:e.IncidentCellIds[0],To:e.IncidentCellIds[1]),
                (From:e.IncidentCellIds[1],To:e.IncidentCellIds[0]) })
            .GroupBy(e => e.From).ToDictionary(g => g.Key,g => g.Select(e => e.To)
                .Distinct().OrderBy(c => c.Value).ToArray());
        StrategicCellId NearestLand(StrategicCellId start)
        {
            var visited = new HashSet<StrategicCellId> { start };
            var pending = new Queue<StrategicCellId>();
            pending.Enqueue(start);
            while (pending.TryDequeue(out var cell))
            {
                if (validLand.Contains(cell)) return cell;
                foreach (var adjacent in fineNeighbors[cell])
                    if (visited.Add(adjacent)) pending.Enqueue(adjacent);
            }
            throw new InvalidOperationException("No traversable land for primitive market fixture.");
        }
        var marketWorkers = snapshot.Workers.Workers.Select(w =>
        {
            var originalTile = w.TacticalTileId ?? throw new InvalidOperationException(
                "Primitive market fixture requires an explicitly deployed founder.");
            var original = originalTile.FineStrategicCellId;
            var site = NearestLand(original);
            var tile = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,site);
            var regions = incidence.TileIncidences[checked((int)site.Value-1)].IncidentCoarseCellIds;
            var region = regions.Contains(w.CellId) ? w.CellId : regions[0];
            _output.WriteLine($"R247K seed={seed} worker={w.Id.Value} original={original.Value} site={site.Value} " +
                $"relocated={site!=original} original_activity={w.Activity}");
            return w.WithTacticalAssignment(tile,region,PhysicalWorkerActivity.Producing,
                PhysicalWorkerOccupation.Agriculture);
        }).ToArray();
        var marketSnapshot = snapshot.WithWorkers(new PhysicalWorkerRuntimeState(marketWorkers,true,true));
        var marketHash = new CanonicalWorldStateHasher().Compute(marketSnapshot);
        var census = FoundationPhysicalCommodityDemandProjector.Project(marketSnapshot.Workers,demand);
        Assert.Equal(snapshot.Workers.Workers.Count,marketSnapshot.Workers.Workers.Count);
        Assert.All(census.SupplyLots,lot => Assert.Contains(lot.Tile.FineStrategicCellId,validLand));
        Assert.All(census.MarketDemand,row => Assert.Contains(row.Tile.FineStrategicCellId,validLand));
        Assert.Equal(snapshot.Civilizations.Civilizations.Count(),census.SupplyLots.Select(l => l.Owner).Distinct().Count());
        Assert.True(census.TotalActiveCapacityMicroPerTurn > 0);
        var comparison = FoundationRiverShadowMarket.ComparePrimitiveProceduralResearch(marketSnapshot,world,incidence,fine,
            config,census,id => progressiveRates[id.Value],access => TrialAccess(access,Progressive),20UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        foreach (var (marketArm,marketResult) in new[] {("A_cut",comparison.Baseline),("B_natural",comparison.Hydrology)})
        {
            Assert.Equal(census.TotalActiveCapacityMicroPerTurn,marketResult.SoldGoodsMicro);
            Assert.Equal(marketResult.GrossScaled,marketResult.FreightScaled+marketResult.TreasuryCreditScaled);
            Assert.All(marketResult.Sales,s => Assert.True(s.NetScaled.Sign >= 0));
            var beyondSales = marketResult.Sales.Where(s => s.Route.Links.Any(l =>
                (l.A.Kind == FoundationMixedLocationKind.RiverEdge && !oldIds.Contains(l.A.Ordinal)) ||
                (l.B.Kind == FoundationMixedLocationKind.RiverEdge && !oldIds.Contains(l.B.Ordinal)))).ToArray();
            var invisibleSales = beyondSales.Where(s => s.Route.Links.Any(l =>
                (l.A.Kind == FoundationMixedLocationKind.RiverEdge && raw[l.A.Ordinal].River.Kind == FoundationFineRiverKind.NotCanonized) ||
                (l.B.Kind == FoundationMixedLocationKind.RiverEdge && raw[l.B.Ordinal].River.Kind == FoundationFineRiverKind.NotCanonized))).ToArray();
            if (marketArm == "A_cut") Assert.Empty(beyondSales);
            var auditedLoads = Assert.IsAssignableFrom<IReadOnlyList<FoundationLogisticsResourceLoad>>(marketResult.AuditedResourceLoads);
            _output.WriteLine($"R247K seed={seed} arm={marketArm} supply_lots={census.SupplyLots.Count} " +
                $"sales={marketResult.Sales.Count} sold={marketResult.SoldGoodsMicro} remote={marketResult.RemoteGoodsMicro} river={marketResult.RiverGoodsMicro} " +
                $"beyond_sales={beyondSales.Length} invisible_sales={invisibleSales.Length} resources={auditedLoads.Count} " +
                $"river_halves={auditedLoads.Count(l => l.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach)} " +
                $"gross={marketResult.GrossScaled} freight={marketResult.FreightScaled} net={marketResult.NetScaled} credit={marketResult.TreasuryCreditScaled}");
        }
        // R247N: bounded temporal stress fixture on the last of the
        // existing seeds. Complementary production at two real sites
        // chosen from topology alone, not winner costs. Keep census fixed;
        // neither delivery, route nor remote trade is imposed.
        if (seed == 20261014UL)
        {
            var riverPair = procedural.Topology.BankAccesses.Where(x =>
                x.Water.Kind == FoundationAquaticLocationKind.RiverEdge && validLand.Contains(x.Land))
                .GroupBy(x => x.Water.Ordinal).OrderBy(g => g.Key)
                .Select(g => g.Select(x => x.Land).Distinct().OrderBy(x => x.Value).ToArray())
                .First(g => g.Length >= 2);
            var firstSite = riverPair[0];
            var secondSite = riverPair[1];
            var pairedWorkers = marketSnapshot.Workers.Workers.Select((w,i) =>
            {
                var site = i == 0 ? firstSite : secondSite;
                var tile = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,site);
                var region = incidence.TileIncidences[checked((int)site.Value-1)].IncidentCoarseCellIds[0];
                return new PhysicalWorkerRuntimeRecord(w.Id,w.Owner,region,i == 0 ? grain : wood,
                    w.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,w.DemandMultiplierMicro,tile,
                    i == 0 ? PhysicalWorkerOccupation.Agriculture : PhysicalWorkerOccupation.Forestry);
            }).ToArray();
            var pairedSnapshot = marketSnapshot.WithWorkers(new PhysicalWorkerRuntimeState(pairedWorkers,true,true));
            var pairedHash = new CanonicalWorldStateHasher().Compute(pairedSnapshot);
            var pairedInputs = FoundationPhysicalCommodityDemandProjector.Project(pairedSnapshot.Workers,demand);
            Assert.Equal(2,pairedInputs.SupplyLots.Count);
            foreach (var (temporalArm,penalty) in new[] {("congestion",0U),("combined",250_000U)})
            {
                var history = FoundationRiverShadowMarket.EvaluatePrimitiveConsolidationResearch(
                    pairedSnapshot,world,incidence,fine,config,pairedInputs,id => progressiveRates[id.Value],
                    access => TrialAccess(access,Progressive),20UL,FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,
                    new(50_000U,1_000_000U,500_000U),1_000_000L,500_000UL,500_000UL,6,4,2,penalty);
                Assert.Equal(6,history.Count);
                Assert.Empty(history[0].OpeningMemory);
                Assert.Empty(history[0].OpeningCongestion);
                for (int cycleIndex = 0; cycleIndex < history.Count; cycleIndex++)
                {
                    var closed = history[cycleIndex];
                    Assert.Equal(pairedInputs.TotalActiveCapacityMicroPerTurn,closed.Market.SoldGoodsMicro);
                    Assert.Equal(closed.Market.GrossScaled,closed.Market.FreightScaled+closed.Market.TreasuryCreditScaled);
                    Assert.All(closed.Market.Sales,s => Assert.True(s.NetScaled.Sign >= 0));
                    if (penalty == 0) Assert.Empty(closed.NextMemory);
                    if (cycleIndex > 0)
                    {
                        var priorCycle = history[cycleIndex-1];
                        Assert.Equal(priorCycle.NextMemory.ToArray(),closed.OpeningMemory.ToArray());
                        Assert.Equal(priorCycle.NextCongestion.ToArray(),closed.OpeningCongestion.ToArray());
                    }
                    Assert.All(closed.NextMemory.Values,p => Assert.InRange(p,0U,999_999U));
                    _output.WriteLine($"R247N seed={seed} arm={temporalArm} cycle={closed.Cycle} " +
                        $"sites={firstSite.Value}/{secondSite.Value} sold={closed.Market.SoldGoodsMicro} " +
                        $"remote={closed.Market.RemoteGoodsMicro} river={closed.Market.RiverGoodsMicro} " +
                        $"freight={closed.Market.FreightScaled} net={closed.Market.NetScaled} " +
                        $"resources={closed.Loads.Count} changed={closed.ChangedResources} churn={closed.AbsoluteCargoChange} " +
                        $"memory={closed.NextMemory.Count} congestion={closed.NextCongestion.Count} " +
                        $"sea_memory={closed.NextMemory.Keys.Count(k => k.Kind == FoundationUseConsolidationKind.OpenSeaEdge)} " +
                        $"river_memory={closed.NextMemory.Keys.Count(k => k.Kind == FoundationUseConsolidationKind.RiverHalfReach)}");
                }
            }
            // R247P: actual worker-time production inputs, not census capacities.
            // Explicit test timeline (no authoritative scheduler/journal close).
            FoundationTemporalEconomicTurnInputs Temporal(uint effort)
            {
                var timeline = new List<FoundationPersistentWorkerSlice>();
                foreach (var worker in pairedWorkers)
                {
                    var tile = worker.TacticalTileId!.Value;
                    if (effort > 0)
                        timeline.Add(new(worker.Id,tile,0U,effort,PhysicalWorkerActivity.Producing,
                            worker.Occupation!.Value,null));
                    if (effort < 1_000_000U)
                        timeline.Add(new(worker.Id,tile,effort,1_000_000U-effort,PhysicalWorkerActivity.Other,
                            worker.Occupation!.Value,null));
                }
                return FoundationTemporalEconomicTurnProjector.ProjectPersistent(pairedSnapshot,timeline,demand);
            }
            FoundationConsolidationShadowCycle? priorCloseR247P = null;
            foreach (uint effort in new[] {1_000_000U,500_000U,0U,1_000_000U})
            {
                var temporal = Temporal(effort);
                var closed = FoundationRiverShadowMarket.EvaluateTemporalConsolidationResearch(
                    pairedSnapshot,world,incidence,fine,config,temporal,id => progressiveRates[id.Value],
                    access => TrialAccess(access,Progressive),20UL,FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,
                    new(50_000U,1_000_000U,500_000U),1_000_000L,500_000UL,500_000UL,4,2,250_000U,priorCloseR247P);
                Assert.Equal((priorCloseR247P?.Cycle ?? 0)+1,closed.Cycle);
                Assert.Equal(temporal.TotalProductionMicro,closed.Market.SoldGoodsMicro);
                Assert.Equal((ulong)pairedWorkers.Length*1_000_000UL,temporal.TotalPresenceMicro);
                Assert.Equal(closed.Market.GrossScaled,closed.Market.FreightScaled+closed.Market.TreasuryCreditScaled);
                Assert.False(temporal.IsCommitted);
                if (priorCloseR247P is not null)
                {
                    Assert.Equal(priorCloseR247P.NextMemory.ToArray(),closed.OpeningMemory.ToArray());
                    Assert.Equal(priorCloseR247P.NextCongestion.ToArray(),closed.OpeningCongestion.ToArray());
                }
                if (effort == 0)
                {
                    Assert.Empty(closed.Market.Sales);
                    Assert.Empty(closed.Loads);
                    Assert.All(closed.NextMemory,kv => Assert.True(kv.Value >= closed.OpeningMemory[kv.Key]));
                    Assert.All(closed.NextCongestion,kv =>
                    {
                        var openingQuote = closed.OpeningCongestion[kv.Key];
                        Assert.True(kv.Value.Forward <= openingQuote.Forward);
                        Assert.True(kv.Value.Reverse <= openingQuote.Reverse);
                    });
                }
                _output.WriteLine($"R247P seed={seed} cycle={closed.Cycle} effort={effort} " +
                    $"produced={temporal.TotalProductionMicro} sold={closed.Market.SoldGoodsMicro} " +
                    $"remote={closed.Market.RemoteGoodsMicro} river={closed.Market.RiverGoodsMicro} " +
                    $"memory={closed.NextMemory.Count} congestion={closed.NextCongestion.Count} churn={closed.AbsoluteCargoChange}");
                priorCloseR247P = closed;
            }
            Assert.Equal(pairedHash,new CanonicalWorldStateHasher().Compute(pairedSnapshot));
        }
        Assert.Equal(marketHash, new CanonicalWorldStateHasher().Compute(marketSnapshot));
        Assert.Equal(signedHash, new CanonicalWorldStateHasher().Compute(snapshot));
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(host.Snapshot));
    }
}
