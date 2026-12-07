using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

/// <summary>Detached counterfactual on one signed, unfunded geography.
/// No market allocation, history publication, or changes to live coefficients.</summary>
public sealed class FoundationRiverCorridorCalibrationTests
{
    private readonly ITestOutputHelper _output;
    public FoundationRiverCorridorCalibrationTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void SameEndpointsSeparateNaturalAccessAndLongitudinalCongestion()
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var seller = new CivilizationId(1UL);
        // R246C11 interactive Autonomy profile; identical primitive costs,
        // finite reference loads, continuous crossing resistance and law.
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(1_000_000UL, 500_000UL),
            new(25_000UL, 100_000UL), 10_000UL, true);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL, true);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            world, incidence, fine, operating, money);
        var snapshot = host.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, identity)
            .DeployInitialFineFirstPhysicalTransport(natural.Transport, world, incidence, fine, identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(new[]
            {
                (seller, 0UL), (new CivilizationId(2UL), 0UL)
            }));
        var before = new CanonicalWorldStateHasher().Compute(snapshot);
        const long referenceFlow = 1_000_000L;
        const ulong referenceCargo = 500_000UL;
        var sensitivity = new FoundationLogisticsSensitivityReferences(50_000, 1_000_000, 500_000);
        var potential = FoundationCanonicalRiverCapacityPreview.Generate(
            world, incidence, fine, operating, money, referenceFlow, referenceCargo);
        var opening = FoundationLogisticsResourceCongestionPreview.FromSnapshot(
            potential, snapshot, world, incidence, fine, operating, money, seller, sensitivity);
        var graph = opening.Graph;
        Assert.All(opening.Profiles, p => Assert.Equal(0UL, p.ActivatedCapitalMoneyMicro));
        var banks = graph.Topology.BankAccesses.Where(p => p.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .OrderBy(p => p.Land.Value).ThenBy(p => p.Water.Ordinal).ToArray();
        var riverAdj = graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.RiverEdge && l.B.Kind == FoundationMixedLocationKind.RiverEdge)
            .SelectMany(l => new[] { (From: l.A, To: l.B), (From: l.B, To: l.A) })
            .GroupBy(x => x.From).ToDictionary(g => g.Key, g => g.Select(x => x.To)
                .OrderBy(x => x.Ordinal).ToArray());
        // Select a connected river-only witness independently of its price.
        // Require a real ground-only fallback and distinct ground endpoints.
        // The fixed river witness is not asserted to be the cheapest river route.
        (FoundationAquaticBankAccess Origin, FoundationAquaticBankAccess Destination,
            FoundationMixedLocation[] Walk) SelectPair()
        {
            foreach (var origin in banks)
            {
                var start = FoundationMixedLocation.Water(origin.Water);
                var previous = new Dictionary<FoundationMixedLocation, FoundationMixedLocation>();
                var depth = new Dictionary<FoundationMixedLocation, int> { [start] = 0 };
                var q = new Queue<FoundationMixedLocation>();
                q.Enqueue(start);
                while (q.TryDequeue(out var at))
                {
                    if (!riverAdj.TryGetValue(at, out var neighbors)) continue;
                    foreach (var next in neighbors)
                    {
                        if (depth.ContainsKey(next)) continue;
                        depth.Add(next, depth[at] + 1);
                        previous.Add(next, at);
                        q.Enqueue(next);
                    }
                }
                foreach (var destination in banks.Where(b => b.Land != origin.Land &&
                    depth.GetValueOrDefault(FoundationMixedLocation.Water(b.Water)) > 0)
                    .OrderByDescending(b => depth[FoundationMixedLocation.Water(b.Water)]))
                {
                    var from = FoundationMixedLocation.Ground(origin.Land);
                    var to = FoundationMixedLocation.Ground(destination.Land);
                    if (graph.FindRoute(from, to, groundOnly: true) is null) continue;
                    var water = new List<FoundationMixedLocation>();
                    for (var node = FoundationMixedLocation.Water(destination.Water);; node = previous[node])
                    {
                        water.Add(node);
                        if (node == start) break;
                    }
                    water.Reverse();
                    return (origin, destination, new[] { from }.Concat(water).Append(to).ToArray());
                }
            }
            throw new InvalidOperationException("Fixture has no longitudinal river pair with a ground fallback.");
        }
        var pair = SelectPair();
        var commodity = new CommodityId(1U);
        var virgin = opening.Profiles.Where(p => p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing)
            .ToDictionary(p => p.Resource.Primary, p =>
                FoundationGroundUseConsolidationPreview.Quote(p.ForwardFreeHalfMicro, 250_000U,
                    FoundationGroundUseConsolidationPreview.ShareScale) - p.ForwardFreeHalfMicro);

        Dictionary<(FoundationMixedLocation, FoundationMixedLocation), FoundationSpillMixedLink> Links(
            FoundationSpillMixedFreightPreview g) => g.Links
            .SelectMany(l => new[] { (Key: (l.A, l.B), Link: l), (Key: (l.B, l.A), Link: l) })
            .ToDictionary(x => x.Key, x => x.Link);
        var baseLinks = Links(graph);
        FoundationMixedDirectedCargoLoad[] Directed(ulong cargo) => pair.Walk.Zip(pair.Walk.Skip(1),
            (from, to) => new FoundationMixedDirectedCargoLoad(from, to, baseLinks[(from, to)].Kind,
                commodity, cargo)).ToArray();
        (ulong Access, ulong River) Fixed(FoundationSpillMixedFreightPreview g)
        {
            var links = Links(g);
            ulong access = 0, river = 0;
            foreach (var (from, to) in pair.Walk.Zip(pair.Walk.Skip(1)))
            {
                var l = links[(from, to)];
                Assert.Equal(0UL, l.SellerTariffHalfMicro);
                ulong cost = l.A == from ? l.AtoBHalfMicro : l.BtoAHalfMicro;
                if (l.Kind == FoundationMixedFreightLinkKind.PortAccess) access = checked(access + cost);
                else
                {
                    Assert.Equal(FoundationMixedFreightLinkKind.Aquatic, l.Kind);
                    Assert.Equal(FoundationMixedLocationKind.RiverEdge, from.Kind);
                    Assert.Equal(FoundationMixedLocationKind.RiverEdge, to.Kind);
                    river = checked(river + cost);
                }
            }
            return (access, river);
        }
        FoundationCoastalRouteResult Solve(FoundationSpillMixedFreightPreview g, bool rivers)
        {
            var index = new FoundationMaritimeLegIndex(g, snapshot, 25_000UL, 20UL,
                FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, rivers);
            return Assert.IsType<FoundationDirectAutonomySearchResult>(
                new FoundationDirectAutonomyRoutePreview(index).FindRoute(pair.Origin.Land, pair.Destination.Land)).Route;
        }
        // Scale the common flow reference cargo, not the rounded capacity
        // of individual reaches. Only longitudinal capacities may change.
        var scales = new[] { 10UL, 100UL }.Select(multiplier =>
        {
            ulong scaledCargo = checked(referenceCargo * multiplier);
            var reaches = FoundationLogisticsResourceCongestionPreview.OperationalReaches(
                graph, referenceFlow, scaledCargo);
            var profiles = opening.Profiles.Select(p =>
                p.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach
                    ? p with { NaturalReferenceCargoMicro = reaches[p.Resource.Primary].NaturalReferenceCargoMicro }
                    : p).ToArray();
            foreach (var (original, scaled) in opening.Profiles.Zip(profiles))
            {
                Assert.Equal(original, scaled with { NaturalReferenceCargoMicro = original.NaturalReferenceCargoMicro });
                if (original.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach)
                    Assert.True(scaled.NaturalReferenceCargoMicro >= original.NaturalReferenceCargoMicro);
                else Assert.Equal(original, scaled);
            }
            return (Multiplier: multiplier, ReferenceCargo: scaledCargo, Profiles: profiles);
        }).ToArray();

        var fixedFree = Fixed(graph);
        Assert.True(fixedFree.Access > 0 && fixedFree.River > 0);
        var baselineAll = Solve(graph, true);
        var baselineWithout = Solve(graph, false);
        Assert.True(baselineAll.CostHalfMicro <= baselineWithout.CostHalfMicro);
        Assert.True(baselineAll.CostHalfMicro <= checked(fixedFree.Access + fixedFree.River));
        _output.WriteLine($"R246D1 base origin={pair.Origin.Land.Value} destination={pair.Destination.Land.Value} " +
            $"river_links={pair.Walk.Length - 3} access={fixedFree.Access} river={fixedFree.River} " +
            $"best={baselineAll.CostHalfMicro} no_river={baselineWithout.CostHalfMicro} " +
            $"no_river_ground_steps={baselineWithout.Steps.Count(s => s.GroundLink is not null)} " +
            $"no_river_sea_halves={baselineWithout.Steps.Aggregate(0UL, (sum,s) => checked(sum + (s.MaritimeLeg?.DistanceHalfEdges ?? 0UL)))}");

        foreach (ulong cargo in new ulong[] { 0, 250_000, 500_000, 1_000_000, 2_000_000 })
        {
            var loads = cargo == 0 ? Array.Empty<FoundationLogisticsResourceLoad>() :
                FoundationLogisticsResourceLoadPreview.Project(potential, graph, Directed(cargo)).ToArray();
            if (cargo > 0)
            {
                Assert.Equal(2, loads.Count(x => x.Resource.Kind == FoundationLogisticsResourceKind.RiverBankAccess));
                Assert.Contains(loads, x => x.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
                Assert.All(loads, l => Assert.Equal(cargo, l.CargoMicro));
            }
            // One next-turn relaxation from zero history, not equilibrium or
            // observed trade. Same exogenous route cargo in all three arms.
            var next = FoundationLogisticsResourceCongestionPreview.Next(opening.Profiles, loads, 4);
            FoundationSpillMixedFreightPreview Arm(Func<FoundationLogisticsResourceKind, bool> include)
            {
                var sparse = next.Where(q => include(q.Profile.Resource.Kind) &&
                    (q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0))
                    .ToDictionary(q => q.Profile.Resource, q =>
                        (q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro));
                return graph.WithOpeningCongestion(opening.Profiles, sparse, referenceFlow, referenceCargo, virgin);
            }
            var accessOnly = Fixed(Arm(k => k == FoundationLogisticsResourceKind.RiverBankAccess));
            var riverOnly = Fixed(Arm(k => k == FoundationLogisticsResourceKind.RiverHalfReach));
            var full = Arm(_ => true);
            var combined = Fixed(full);
            Assert.Equal(fixedFree.River, accessOnly.River);
            Assert.Equal(fixedFree.Access, riverOnly.Access);
            Assert.Equal(accessOnly.Access, combined.Access);
            Assert.Equal(riverOnly.River, combined.River);
            Assert.True(combined.Access >= fixedFree.Access && combined.River >= fixedFree.River);
            if (cargo == 0) Assert.Equal(fixedFree, combined);
            var best = Solve(full, true);
            var noRiver = Solve(full, false);
            Assert.True(best.CostHalfMicro <= noRiver.CostHalfMicro);
            Assert.True(best.CostHalfMicro <= checked(combined.Access + combined.River));
            var halfQuotes = next.Where(q => q.ObservedCargoMicro > 0 &&
                q.Profile.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach).ToArray();
            _output.WriteLine($"R246D1 cargo={cargo} base_access={fixedFree.Access} base_river={fixedFree.River} " +
                $"access_add={combined.Access - fixedFree.Access} river_add={combined.River - fixedFree.River} " +
                $"river_min_capacity={(halfQuotes.Length == 0 ? 0UL : halfQuotes.Min(q => q.EffectiveReferenceCargoMicro))} " +
                $"river_max_capacity={(halfQuotes.Length == 0 ? 0UL : halfQuotes.Max(q => q.EffectiveReferenceCargoMicro))} " +
                $"fixed={checked(combined.Access + combined.River)} best={best.CostHalfMicro} no_river={noRiver.CostHalfMicro} " +
                $"best_river={(best.Steps.Any(s => s.MaritimeLeg is { } m && m.RiverPhysicalHalfMicro > 0) ? 1 : 0)}");

            // No longitudinal resources, not a zero coefficient.
            var simplifiedProfiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
                graph, snapshot, sensitivity, referenceFlow, referenceCargo, includeRiverHalfReaches: false);
            Assert.Equal(opening.Profiles.Where(p => p.Resource.Kind != FoundationLogisticsResourceKind.RiverHalfReach).ToArray(),
                simplifiedProfiles.ToArray());
            var simplifiedLoads = cargo == 0 ? Array.Empty<FoundationLogisticsResourceLoad>() :
                FoundationLogisticsResourceLoadPreview.ProjectAuditedGraph(graph, Directed(cargo), false).ToArray();
            Assert.Equal(loads.Where(r => r.Resource.Kind != FoundationLogisticsResourceKind.RiverHalfReach).ToArray(), simplifiedLoads);
            var simplifiedNext = FoundationLogisticsResourceCongestionPreview.Next(simplifiedProfiles, simplifiedLoads, 4);
            Assert.Equal(next.Where(q => q.Profile.Resource.Kind != FoundationLogisticsResourceKind.RiverHalfReach).ToArray(),
                simplifiedNext.ToArray());
            var simplifiedSparse = simplifiedNext.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                .ToDictionary(q => q.Profile.Resource, q => (q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro));
            var simplifiedGraph = graph.WithOpeningCongestion(simplifiedProfiles, simplifiedSparse,
                referenceFlow, referenceCargo, virgin, includeRiverHalfReaches: false);
            Assert.Equal(Arm(k => k == FoundationLogisticsResourceKind.RiverBankAccess).Links.ToArray(), simplifiedGraph.Links.ToArray());
            var simplifiedFixed = Fixed(simplifiedGraph);
            Assert.Equal(fixedFree.River, simplifiedFixed.River);
            Assert.Equal(combined.Access, simplifiedFixed.Access);
            var simplifiedBest = Solve(simplifiedGraph, true);
            Assert.True(simplifiedBest.CostHalfMicro <= best.CostHalfMicro);
            Assert.Equal(noRiver.CostHalfMicro, Solve(simplifiedGraph, false).CostHalfMicro);
            _output.WriteLine($"R246D3 cargo={cargo} river_add=0 access_add={simplifiedFixed.Access - fixedFree.Access} fixed={checked(simplifiedFixed.Access + simplifiedFixed.River)} best={simplifiedBest.CostHalfMicro} no_river={noRiver.CostHalfMicro} profiles={simplifiedProfiles.Count} omitted_profiles={opening.Profiles.Count - simplifiedProfiles.Count}");

            // Matched counterfactual: same history (zero), cargo and actual
            // physical witness. Only river reference capacity is changed.
            ulong lastRiver = combined.River, lastBest = best.CostHalfMicro;
            foreach (var scale in scales)
            {
                var scaledNext = FoundationLogisticsResourceCongestionPreview.Next(scale.Profiles, loads, 4);
                var originalByKey = next.ToDictionary(q => q.Profile.Resource);
                foreach (var q in scaledNext)
                {
                    var original = originalByKey[q.Profile.Resource];
                    Assert.Equal(original.ObservedCargoMicro, q.ObservedCargoMicro);
                    if (q.Profile.Resource.Kind != FoundationLogisticsResourceKind.RiverHalfReach)
                        Assert.Equal(original, q);
                    else
                    {
                        Assert.True(q.ForwardNextSurchargeHalfMicro <= original.ForwardNextSurchargeHalfMicro);
                        Assert.True(q.ReverseNextSurchargeHalfMicro <= original.ReverseNextSurchargeHalfMicro);
                    }
                }
                var sparse = scaledNext.Where(q =>
                        q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                    .ToDictionary(q => q.Profile.Resource, q =>
                        (q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro));
                var scaledGraph = graph.WithOpeningCongestion(scale.Profiles, sparse,
                    referenceFlow, scale.ReferenceCargo, virgin);
                var fixedScaled = Fixed(scaledGraph);
                Assert.Equal(combined.Access, fixedScaled.Access);
                Assert.True(fixedFree.River <= fixedScaled.River && fixedScaled.River <= lastRiver);
                var scaledBest = Solve(scaledGraph, true);
                var scaledWithout = Solve(scaledGraph, false);
                Assert.Equal(noRiver.CostHalfMicro, scaledWithout.CostHalfMicro);
                Assert.True(scaledBest.CostHalfMicro <= lastBest);
                Assert.True(scaledBest.CostHalfMicro <= checked(fixedScaled.Access + fixedScaled.River));
                if (cargo == 0)
                {
                    Assert.Equal(combined, fixedScaled);
                    Assert.Equal(best.CostHalfMicro, scaledBest.CostHalfMicro);
                }
                var scaledHalves = scaledNext.Where(q => q.ObservedCargoMicro > 0 &&
                    q.Profile.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach).ToArray();
                _output.WriteLine($"R246D2 cargo={cargo} scale={scale.Multiplier} ref_cargo={scale.ReferenceCargo} " +
                    $"access_add={fixedScaled.Access - fixedFree.Access} river_add={fixedScaled.River - fixedFree.River} " +
                    $"river_min_capacity={(scaledHalves.Length == 0 ? 0UL : scaledHalves.Min(q => q.EffectiveReferenceCargoMicro))} " +
                    $"river_max_capacity={(scaledHalves.Length == 0 ? 0UL : scaledHalves.Max(q => q.EffectiveReferenceCargoMicro))} " +
                    $"fixed={checked(fixedScaled.Access + fixedScaled.River)} best={scaledBest.CostHalfMicro} no_river={scaledWithout.CostHalfMicro} " +
                    $"best_river={(scaledBest.Steps.Any(s => s.MaritimeLeg is { } m && m.RiverPhysicalHalfMicro > 0) ? 1 : 0)}");
                lastRiver = fixedScaled.River;
                lastBest = scaledBest.CostHalfMicro;
            }
        }
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(snapshot));
    }
}
