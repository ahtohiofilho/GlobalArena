using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationTechnicalProductionCatalogTests
{
    private readonly ITestOutputHelper _output;
    public FoundationTechnicalProductionCatalogTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void CandidateIsCompleteAndRetainsPrimitiveAccess()
    {
        var profiles = FoundationTechnicalProductionCatalog.Profiles;
        Assert.Equal(Enumerable.Range(1, 20).Select(i => (uint)i), profiles.Select(p => p.Commodity.Value));
        foreach (var p in profiles)
        {
            Assert.Equal(p, FoundationTechnicalProductionCatalog.For(p.Commodity));
            Assert.InRange(p.PrimitiveEfficiencyMicro, 1U, 1_000_000U);
            Assert.True(p.ReferenceCapitalMoneyMicro > 0UL);
            Assert.Equal((ulong)p.PrimitiveEfficiencyMicro, p.Output(1_000_000UL, 0UL));
            Assert.True(p.Output(1_000_000UL, p.ReferenceCapitalMoneyMicro) > p.Output(1_000_000UL, 0UL));
            Assert.Equal(0UL, p.Output(0UL, ulong.MaxValue));
        }
        Assert.Single(profiles.Where(p => p.Commodity.Value is >= 3U and <= 8U)
            .Select(p => p.ReferenceCapitalMoneyMicro).Distinct());
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationTechnicalProductionCatalog.For(default));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationTechnicalProductionCatalog.For(new CommodityId(21U)));
    }

    [Fact]
    public void IndustrialScaleAuditSpansSixOrdersOfMagnitude()
    {
        // Equal geographical reference, not equal actual tile productivity.
        // Demand parity uses the one-producer D*Q diagnostic, not market price.
        ulong[] investments = { 0UL, 1UL, 10UL, 100UL, 1_000UL, 10_000UL, 100_000UL, 1_000_000UL };
        foreach (var profile in FoundationTechnicalProductionCatalog.Profiles)
        {
            ulong prior = 0UL;
            foreach (ulong investment in investments)
            {
                ulong q = profile.Output(1_000_000UL, investment * 1_000_000UL);
                Assert.True(q >= prior && q > 0UL);
                prior = q;
                ulong parityDemand = checked((1_000_000_000_000UL + q - 1UL) / q);
                _output.WriteLine($"R238E1D2_SCALE item={profile.Commodity.Value} investment={investment} output={q} parity_demand={parityDemand}");
            }
            Assert.True(profile.Output(1_000_000UL, profile.ReferenceCapitalMoneyMicro) >= 1_000_000UL);
            Assert.True(profile.Output(1_000_000UL, checked(100UL * profile.ReferenceCapitalMoneyMicro)) >= 10_000_000UL);
        }
        // Candidate calibration checks, not gameplay admission thresholds.
        var oil = FoundationTechnicalProductionCatalog.For(new CommodityId(15U));
        var uranium = FoundationTechnicalProductionCatalog.For(new CommodityId(20U));
        Assert.InRange(oil.Output(1_000_000UL, 7_000_000UL), 1UL, 30_000UL);
        Assert.InRange(uranium.Output(1_000_000UL, 7_000_000UL), 1UL, 3_000UL);
        Assert.InRange(uranium.Output(1_000_000UL, 10_000_000_000UL), 1UL, 101_000UL);
        Assert.True(uranium.Output(1_000_000UL, 1_000_000_000_000UL) >= 1_000_000UL);
    }

    [Theory]
    [InlineData(2, 20261012)]
    [InlineData(2, 20261014)]
    [InlineData(3, 20261012)]
    [InlineData(3, 20261014)]
    public void AuditCandidateOnActualSignedGeography(int coarseM, int seedNumber)
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed((ulong)seedNumber), WorldGenerationVersion.Initial,
                new GoldbergParameters(coarseM, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, host.Incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, host.Incidence, fine);
        var binding = RuntimeWorldBinding.FromFineFirst(world, host.Incidence, fine, identity);
        var crops = CropCatalog.All.ToDictionary(c => c.Id, c => new CommodityId((uint)c.Id + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, host.Incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var minerals = new FoundationMineralProductionPolicy(world, host.Incidence, fine, binding, 1_000_000UL);
        var profiles = FoundationTechnicalProductionCatalog.Profiles;
        var before = host.StateHash;
        var winners = new int[3, 3];
        var positive = new int[20];
        var minima = Enumerable.Repeat(ulong.MaxValue, 20).ToArray();
        var maxima = new ulong[20];
        int land = 0, cultivable = 0, empty = 0;
        foreach (var cell in host.Incidence.FineTopology.Cells)
        {
            int index = checked((int)cell.Id.Value - 1);
            var node = new PhysicalTacticalTileId(fine.FineParameters, cell.Id);
            var geo = new ulong[20];
            geo[0] = agriculture.LimitForestryByClimate(node, 1_000_000UL);
            geo[1] = agriculture.LimitStoneByRelief(node, 1_000_000UL);
            foreach (var crop in crops)
                geo[checked((int)crop.Value.Value - 1)] = agriculture.Resolve(node, crop.Key).WholeTurnOutput;
            foreach (var mineral in FoundationMineralCommodityCatalog.Minerals)
            {
                var quote = minerals.Resolve(node, mineral);
                geo[checked((int)quote.Commodity.Value - 1)] = quote.WholeTurnOutputMicro;
            }
            if (fine.SurfaceAtIndex(index) != FoundationFineSurfaceKind.Land)
            {
                Assert.All(geo, g => Assert.Equal(0UL, g));
                continue;
            }
            land++;
            if (geo.Skip(2).Take(6).Any(g => g > 0UL)) cultivable++;
            for (int j = 0; j < profiles.Count; j++)
            {
                ulong q0 = profiles[j].Output(geo[j], 0UL);
                ulong q8 = profiles[j].Output(geo[j], 8_000_000UL);
                ulong qRef = profiles[j].Output(geo[j], profiles[j].ReferenceCapitalMoneyMicro);
                ulong qIndustrial = profiles[j].Output(geo[j], 1_000_000_000_000UL);
                Assert.True(qRef >= geo[j]);
                Assert.True(qIndustrial >= q8);
                Assert.True(q8 >= q0);
                if (geo[j] == 0UL) { Assert.Equal(0UL, q8); Assert.Equal(0UL, qIndustrial); }
                if (j >= 8 && geo[j] > 0UL) Assert.True(q0 > 0UL);
                if (q0 > 0UL)
                {
                    positive[j]++;
                    minima[j] = Math.Min(minima[j], q0);
                    maxima[j] = Math.Max(maxima[j], q0);
                }
            }
            if (geo.All(g => g == 0UL)) { empty++; continue; }
            // Diagnostic only: with P=sqrt(D/O) and one hypothetical local
            // producer, squared gross revenue is D*Q. No transport, actual
            // observed prices, infrastructure demand or market settlement.
            // Three comparisons: zero capital, equal $2, equal $8 on
            // each candidate's own activity (not a simultaneous investment).
            for (int scenario = 0; scenario < 3; scenario++)
            {
                ulong capital = scenario == 0 ? 0UL : scenario == 1 ? 2_000_000UL : 8_000_000UL;
                int best = -1;
                UInt128 score = 0;
                for (int j = 0; j < profiles.Count; j++)
                {
                    ulong q = profiles[j].Output(geo[j], capital);
                    UInt128 candidate = (UInt128)q *
                        FoundationIndependentCommodityDemand.PrimitiveIntensityMicro(profiles[j].Commodity);
                    if (candidate > score) { score = candidate; best = j; }
                }
                if (best >= 0) winners[scenario, best < 2 ? 1 : best < 8 ? 0 : 2]++;
            }
        }
        Assert.Equal(fine.LandTileCount, land);
        Assert.True(cultivable > 0);
        Assert.Equal(before, host.StateHash);
        for (int scenario = 0; scenario < 3; scenario++)
            _output.WriteLine($"R238E1D_RANK fine={coarseM * 6} seed={seedNumber} scenario={scenario} land={land} cultivable={cultivable} empty={empty} food={winners[scenario,0]} basic={winners[scenario,1]} mineral={winners[scenario,2]}");
        for (int j = 0; j < profiles.Count; j++)
            _output.WriteLine($"R238E1D_ITEM fine={coarseM * 6} seed={seedNumber} item={j+1} positive={positive[j]} min={(positive[j] == 0 ? 0UL : minima[j])} max={maxima[j]}");
    }

    [Theory]
    [InlineData(250_000UL, 2_000_000UL)]
    [InlineData(500_000UL, 4_000_000UL)]
    [InlineData(1_000_000UL, 4_000_000UL)]
    public void RetainPrimitiveFreightAndReferenceAtUnitEfficiency(ulong natural, ulong reference)
    {
        Assert.Equal(natural, FoundationInfrastructureCapitalResponse.ProjectUnitCost(natural, 0UL, reference, 1_000_000U));
        Assert.Equal(natural / 2UL, FoundationInfrastructureCapitalResponse.ProjectUnitCost(natural, 3UL * reference, reference, 1_000_000U));
    }
}
