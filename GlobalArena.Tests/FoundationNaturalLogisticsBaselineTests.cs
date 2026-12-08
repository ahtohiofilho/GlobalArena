using System.Globalization;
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
        ulong TrialAccess(FoundationAquaticBankAccess access)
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
            return Candidate.Access(fine.FineTemperatureRaw[landIndex], fine.FineMoistureRaw[landIndex], delta);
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
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(host.Snapshot));
    }
}
