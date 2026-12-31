using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationMaritimeAutonomyTests
{
    [Fact]
    public void StationaryCoastalScaleCompetesWithoutLandShortcutOrCapabilityUpgrade()
    {
        // Small independent corridor: four sea links, only two paid
        // terminals, known but isolated intermediate coastal land.
        var origin=new StrategicCellId(1UL);
        var destination=new StrategicCellId(2UL);
        var beach=new StrategicCellId(3UL);
        var rivalBeach=new StrategicCellId(4UL);
        FoundationAquaticLocation W(ulong id)=>FoundationAquaticLocation.Sea(new StrategicCellId(id));
        FoundationMixedLocation Water(ulong id)=>FoundationMixedLocation.Water(W(id));
        var start=new FoundationAquaticBankAccess(origin,W(10UL));
        var finish=new FoundationAquaticBankAccess(destination,W(14UL));
        var scaleAccess=new FoundationAquaticBankAccess(beach,W(12UL));
        var otherAccess=new FoundationAquaticBankAccess(rivalBeach,W(12UL));
        var locations=new[]{origin,destination,beach,rivalBeach}.Select(FoundationMixedLocation.Ground)
            .Concat(Enumerable.Range(10,5).Select(x=>Water((ulong)x))).ToArray();
        FoundationSpillMixedLink Port(FoundationAquaticBankAccess p)=>new(
            FoundationMixedLocation.Ground(p.Land),FoundationMixedLocation.Water(p.Water),
            FoundationMixedFreightLinkKind.PortAccess,100UL,100UL,1000UL,PortAccess:p);
        var sea=Enumerable.Range(10,4).Select(x=>new FoundationSpillMixedLink(
            Water((ulong)x),Water((ulong)x+1UL),FoundationMixedFreightLinkKind.Aquatic,200UL,200UL,1000UL)).ToArray();
        var links=new[]{Port(start),Port(finish)}.Concat(sea).ToArray();
        var f=2UL*FoundationMaritimeAutonomyPreview.CapabilityScale;
        ulong Quote(ulong d,ulong cap)=>FoundationMaritimeAutonomyPreview.Quote(100UL,d,2UL,cap,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        SuefCoastalScaleQuote Stop(FoundationAquaticBankAccess p,ulong rate,ulong tariff=0UL)=>
            new(p,new PhysicalTacticalEdgeId(new GoldbergParameters(3,0),new StrategicEdgeId(p.Land.Value)),
                new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,p.Land.Value,p.Water.Ordinal),
                rate,tariff,tariff==0UL?null:new CivilizationId(2UL),1000UL,100UL,300UL);
        var stop=Stop(scaleAccess,100UL,50UL);
        FoundationDirectAutonomyRoutePreview Search(params SuefCoastalScaleQuote[] stops)=>
            new(locations,links,new[]{start,finish}.ToHashSet(),true,100UL,
                p=>p==start?f:FoundationMaritimeAutonomyPreview.CapabilityScale,Quote,stops);
        var continuous=Search().FindRoute(origin,destination)!.Route;
        Assert.Equal(200UL+Quote(8UL,f),continuous.CostHalfMicro);
        var result=Search(Stop(otherAccess,200UL),stop).FindRoute(origin,destination)!.Route;
        var leg=Assert.Single(result.Steps).MaritimeLeg!;
        Assert.Equal(200UL+150UL+2UL*Quote(4UL,f),result.CostHalfMicro);
        Assert.True(result.CostHalfMicro<continuous.CostHalfMicro);
        Assert.Equal(f,leg.OriginCapabilityMicro);
        Assert.Equal(8UL,leg.DistanceHalfEdges);
        Assert.Equal(2UL*Quote(4UL,f),leg.SeaPhysicalHalfMicro);
        Assert.Equal(50UL,leg.TariffHalfMicro);
        Assert.Equal(sea,leg.AquaticWitness.ToArray());
        Assert.Equal(new FoundationCoastalScaleWitness(2,scaleAccess,100UL,50UL),Assert.Single(leg.CoastalScales));
        Assert.Equal(result.CostHalfMicro,leg.TotalHalfMicro);
        Assert.Null(Search(stop).FindRoute(origin,beach));
        Assert.Equal(result.CostHalfMicro,Search(stop).FindRoutes(origin,new[]{beach,destination})[destination]!.Route.CostHalfMicro);
        Assert.Empty(Assert.Single(Search(Stop(scaleAccess,1000UL)).FindRoute(origin,destination)!.Route.Steps).MaritimeLeg!.CoastalScales);
        var reverse=Assert.Single(Search(stop).FindRoute(destination,origin)!.Route.Steps).MaritimeLeg!;
        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale,reverse.OriginCapabilityMicro);
        Assert.Single(reverse.CoastalScales);
        Assert.Throws<ArgumentException>(()=>Search(stop,stop));
        Assert.Throws<ArgumentException>(()=>Search(Stop(new FoundationAquaticBankAccess(beach,W(99UL)),100UL)));
        Assert.Throws<ArgumentException>(()=>Search(Stop(scaleAccess,0UL)));
    }

    [Fact]
    public void CoastalScaleCalibrationRetainsEconomicThresholdAndSharedCongestionResponse()
    {
        // Same relative references as the G48 primitive fixture, not
        // canonical gameplay constants. One crossing = 1m half-money,
        // sea half-edge = 100k, autonomy reference = four half-edges.
        const ulong seaRate=100_000UL, crossing=1_000_000UL, autonomy=4UL;
        const ulong cargoReference=1_000_000UL;
        var law=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
        ulong primitive=FoundationMaritimeAutonomyPreview.CapabilityScale;
        ulong funded=2UL*primitive;
        var origin=new StrategicCellId(1UL);
        var destination=new StrategicCellId(2UL);
        var beach=new StrategicCellId(3UL);
        FoundationAquaticLocation W(ulong id)=>FoundationAquaticLocation.Sea(new StrategicCellId(id));
        FoundationMixedLocation Water(ulong id)=>FoundationMixedLocation.Water(W(id));
        ulong Quote(ulong d,ulong cap)=>FoundationMaritimeAutonomyPreview.Quote(seaRate,d,autonomy,cap,law);
        var stopAccess=new FoundationAquaticBankAccess(beach,W(13UL));
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
            beach.Value,stopAccess.Water.Ordinal);
        var profile=new FoundationLogisticsResourceProfile(resource,crossing,crossing,cargoReference,1_000_000U);
        ulong StopRate(ulong load)=>Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
            new[]{profile},new[]{new FoundationLogisticsResourceLoad(resource,load)},4U)).ForwardNextRateHalfMicro;

        FoundationCoastalRouteResult Search(int edges,ulong cap,ulong? stopRate)
        {
            var start=new FoundationAquaticBankAccess(origin,W(10UL));
            var finish=new FoundationAquaticBankAccess(destination,W(10UL+(ulong)edges));
            var access=new FoundationAquaticBankAccess(beach,W(10UL+(ulong)edges/2UL));
            var locations=new[]{origin,destination,beach}.Select(FoundationMixedLocation.Ground)
                .Concat(Enumerable.Range(10,edges+1).Select(x=>Water((ulong)x))).ToArray();
            FoundationSpillMixedLink Port(FoundationAquaticBankAccess p)=>new(
                FoundationMixedLocation.Ground(p.Land),FoundationMixedLocation.Water(p.Water),
                FoundationMixedFreightLinkKind.PortAccess,crossing,crossing,cargoReference,PortAccess:p);
            var links=new[]{Port(start),Port(finish)}.Concat(Enumerable.Range(10,edges).Select(x=>
                new FoundationSpillMixedLink(Water((ulong)x),Water((ulong)x+1UL),
                    FoundationMixedFreightLinkKind.Aquatic,2UL*seaRate,2UL*seaRate,cargoReference))).ToArray();
            var stops=stopRate is { } rate ? new[]{new SuefCoastalScaleQuote(access,
                new PhysicalTacticalEdgeId(new GoldbergParameters(3,0),new StrategicEdgeId(3UL)),
                new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                    beach.Value,access.Water.Ordinal),rate,0UL,null,cargoReference,100UL,0UL)}
                : Array.Empty<SuefCoastalScaleQuote>();
            return new FoundationDirectAutonomyRoutePreview(locations,links,new[]{start,finish}.ToHashSet(),
                true,seaRate,_=>cap,Quote,stops).FindRoute(origin,destination)!.Route;
        }
        // Independent closed-form expectations in half-money units:
        // continuous Q(8)=2.4m; split Q(4)+Q(4)=1.6m.
        // continuous Q(12)=4.8m; split Q(6)+Q(6)=3m.
        // funded continuous Q(12)=1.5m; split=1.05m.
        var shortContinuous=Search(4,primitive,null);
        var shortWithStop=Search(4,primitive,crossing);
        Assert.Equal(4_400_000UL,shortContinuous.CostHalfMicro);
        Assert.Equal(shortContinuous.CostHalfMicro,shortWithStop.CostHalfMicro);
        Assert.Empty(Assert.Single(shortWithStop.Steps).MaritimeLeg!.CoastalScales);
        var longContinuous=Search(6,primitive,null);
        var longWithStop=Search(6,primitive,crossing);
        Assert.Equal(6_800_000UL,longContinuous.CostHalfMicro);
        Assert.Equal(6_000_000UL,longWithStop.CostHalfMicro);
        var longLeg=Assert.Single(longWithStop.Steps).MaritimeLeg!;
        Assert.Equal(12UL,longLeg.DistanceHalfEdges);
        Assert.Equal(3,Assert.Single(longLeg.CoastalScales).AfterAquaticLinks);
        var fundedContinuous=Search(6,funded,null);
        var fundedWithStop=Search(6,funded,crossing);
        Assert.Equal(3_500_000UL,fundedContinuous.CostHalfMicro);
        Assert.Equal(fundedContinuous.CostHalfMicro,fundedWithStop.CostHalfMicro);
        Assert.Empty(Assert.Single(fundedWithStop.Steps).MaritimeLeg!.CoastalScales);

        // Hold actual throughput fixed at 2m. The 50% alternative maps
        // to 1m cargo equivalent; current 100% maps to 2m. Reuse the
        // shared congestion law, no new gameplay coefficient or function.
        ulong halfLoadRate=StopRate(1_000_000UL), fullLoadRate=StopRate(2_000_000UL);
        Assert.True(halfLoadRate>crossing);
        Assert.True(fullLoadRate>halfLoadRate);
        Assert.True(halfLoadRate<1_800_000UL);
        Assert.True(fullLoadRate>1_800_000UL);
        var halfPressure=Search(6,primitive,halfLoadRate);
        var fullPressure=Search(6,primitive,fullLoadRate);
        Assert.Single(Assert.Single(halfPressure.Steps).MaritimeLeg!.CoastalScales);
        Assert.Equal(longContinuous.CostHalfMicro,fullPressure.CostHalfMicro);
        Assert.Empty(Assert.Single(fullPressure.Steps).MaritimeLeg!.CoastalScales);
        Console.WriteLine($"LAB08Z short={shortContinuous.CostHalfMicro} long_continuous={longContinuous.CostHalfMicro} long_scale={longWithStop.CostHalfMicro} funded={fundedContinuous.CostHalfMicro} half_load_rate={halfLoadRate} full_load_rate={fullLoadRate}");
    }

    [Fact]
    public void CandidateAndReducedLawPreserveCapitalResponseAndNoHardRange()
    {
        const ulong scale = FoundationMaritimeAutonomyPreview.CapabilityScale;
        var full = FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
        var reduced = FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly;
        Assert.Equal(scale, FoundationMaritimeAutonomyPreview.Capability(0, 100));
        Assert.Equal(2UL * scale, FoundationMaritimeAutonomyPreview.Capability(300, 100));
        ulong Quote(ulong d, ulong f, FoundationMaritimeAutonomyLaw law) =>
            FoundationMaritimeAutonomyPreview.Quote(25_000, d, 20, f, law);
        Assert.Equal(0UL, Quote(0, scale, full));
        Assert.Equal(1_000_000UL, Quote(20, scale, full));
        Assert.Equal(Quote(20, scale, full), Quote(20, scale, reduced));
        Assert.Equal(375_000UL, Quote(20, 2 * scale, full));
        Assert.Equal(500_000UL, Quote(20, 2 * scale, reduced));
        Assert.True(Quote(200, scale, full) > 10 * Quote(20, scale, full));
        for (ulong d = 1; d <= 200; d++)
        {
            Assert.True(Quote(d, scale, full) > Quote(d - 1, scale, full));
            Assert.True(Quote(d, 2 * scale, full) < Quote(d, scale, full));
            Assert.True(Quote(d, 2 * scale, full) <= Quote(d, 2 * scale, reduced));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationMaritimeAutonomyPreview.Quote(1, 1, 0, scale, full));
        Assert.Throws<OverflowException>(() => FoundationMaritimeAutonomyPreview.Quote(ulong.MaxValue, ulong.MaxValue, 1, scale, full));
    }

    [Theory]
    [InlineData(1UL,3_000_000UL,3_250_000UL,10_750_000UL)]
    [InlineData(4UL,1_800_000UL,1_375_000UL,3_250_000UL)]
    public void MatchedAutonomyLawsExposeCapitalSubstitutionForNearbyPort(ulong autonomy,
        ulong nearExpected,ulong farFullExpected,ulong farReducedExpected)
    {
        // Detached controlled quotation, not a new port selector or gameplay
        // balance. Same cargo, base rate, investment reference and prior
        // conditions. Two sea distances in half-edges, plus one departure.
        const ulong reference=100UL,departure=500_000UL,sea=100_000UL;
        const ulong nearbyDistance=4UL,distantDistance=20UL;
        const ulong nearbyCapital=0UL,distantCapital=15UL*reference;
        var full=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
        var reduced=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly;
        ulong Quote(ulong distance,ulong capital,FoundationMaritimeAutonomyLaw law)
            =>checked(2UL*FoundationInfrastructureCapitalResponse.ProjectUnitCost(departure,capital,reference)+
                FoundationMaritimeAutonomyPreview.Quote(sea,distance,autonomy,
                    FoundationMaritimeAutonomyPreview.Capability(capital,reference),law));
        Assert.Equal(4UL*FoundationMaritimeAutonomyPreview.CapabilityScale,
            FoundationMaritimeAutonomyPreview.Capability(distantCapital,reference));
        Assert.Equal(nearExpected,Quote(nearbyDistance,nearbyCapital,full));
        Assert.Equal(nearExpected,Quote(nearbyDistance,nearbyCapital,reduced));
        Assert.Equal(farFullExpected,Quote(distantDistance,distantCapital,full));
        Assert.Equal(farReducedExpected,Quote(distantDistance,distantCapital,reduced));
        // Illustrative additional upstream cost to reach the nearer base.
        // Not an asserted tariff or a new accounting rule.
        const ulong nearUpstream=500_000UL;
        Assert.True(farFullExpected<nearExpected+nearUpstream);
        Assert.True(farReducedExpected>nearExpected+nearUpstream);
        // At equal capital both laws preserve the geographic advantage.
        Assert.True(Quote(nearbyDistance,distantCapital,full)<farFullExpected);
        Assert.True(Quote(nearbyDistance,distantCapital,reduced)<farReducedExpected);
    }

    [Fact]
    public void SignedCoastalLegUsesExactSeaWitnessAndOnlyOriginCapitalForService()
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var red = new CivilizationId(1UL);
        var blue = new CivilizationId(2UL);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var monetary = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, monetary);
        var snapshot = host.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(natural.Transport, world, incidence, fine, signature)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(new[]
            {
                (red, 1_000_000_000_000UL), (blue, 1_000_000_000_000UL)
            }));
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(snapshot);
        FoundationMaritimeLegIndex Index(WorldState s) => FoundationMaritimeLegIndex.FromSnapshot(s, world,
            incidence, fine, operating, monetary, red, 20, FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        var index = Index(snapshot);
        var sea = index.Graph.Links.Where(l => l.A.Kind == FoundationMixedLocationKind.SeaTile &&
            l.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray();
        // Independent oracle: repeated simultaneous edge relaxation.
        Dictionary<ulong, int> Oracle(ulong source)
        {
            var distances = new Dictionary<ulong, int> { [source] = 0 };
            while (true)
            {
                var next = new Dictionary<ulong, int>(distances);
                foreach (var l in sea)
                {
                    if (distances.TryGetValue(l.A.Ordinal, out int a) &&
                        a + 1 < next.GetValueOrDefault(l.B.Ordinal, int.MaxValue)) next[l.B.Ordinal] = a + 1;
                    if (distances.TryGetValue(l.B.Ordinal, out int b) &&
                        b + 1 < next.GetValueOrDefault(l.A.Ordinal, int.MaxValue)) next[l.A.Ordinal] = b + 1;
                }
                if (next.Count == distances.Count && next.All(p => distances.GetValueOrDefault(p.Key, int.MaxValue) == p.Value))
                    return next;
                distances = next;
            }
        }
        // Select a connected pair without assuming a particular port ID.
        var origin = index.Ports.First(p => sea.Any(l => l.A.Ordinal == p.Water.Ordinal || l.B.Ordinal == p.Water.Ordinal));
        var oracle = Oracle(origin.Water.Ordinal);
        var destinations = index.Ports.Where(p => p.Land != origin.Land &&
            oracle.GetValueOrDefault(p.Water.Ordinal) > 0).OrderByDescending(p => oracle[p.Water.Ordinal]).ToArray();
        Assert.NotEmpty(destinations);
        var destination = destinations[0];
        var quote = index.Quote(origin, destination)!;
        Assert.NotNull(quote);
        Assert.Equal(2UL * (ulong)oracle[destination.Water.Ordinal], quote.DistanceHalfEdges);
        var at = origin.Water.Ordinal;
        foreach (var link in quote.SeaWitness)
        {
            Assert.Contains(link, sea);
            Assert.True(link.A.Ordinal == at || link.B.Ordinal == at);
            at = link.A.Ordinal == at ? link.B.Ordinal : link.A.Ordinal;
        }
        Assert.Equal(destination.Water.Ordinal, at);
        Assert.Equal(1, index.SearchCount);
        Assert.Equal(oracle.Count, index.LastVisitedSeaTiles);
        var repeated = index.Quote(origin, destination)!;
        Assert.Equal(quote.TotalHalfMicro, repeated.TotalHalfMicro);
        Assert.Equal(quote.SeaWitness.ToArray(), repeated.SeaWitness.ToArray());
        foreach (var p in destinations.Take(3)) Assert.NotNull(index.Quote(origin, p));
        Assert.Equal(1, index.SearchCount);

        var port = index.Graph.Links.Single(l => l.PortAccess == origin);
        var id = port.InventoryEdge!.Value;
        var asset = snapshot.Transport.Edges.Single(e => e.Edge == id);
        var invested = snapshot.RecordMonetaryInfrastructureInvestment(blue, id,
            checked(3UL * asset.NaturalConstructionCostMoneyMicro!.Value));
        var funded = Index(invested);
        var forward = funded.Quote(origin, destination)!;
        var reverse = funded.Quote(destination, origin)!;
        Assert.Equal(2UL * FoundationMaritimeAutonomyPreview.CapabilityScale, forward.OriginCapabilityMicro);
        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale, reverse.OriginCapabilityMicro);
        Assert.Equal(quote.DistanceHalfEdges, forward.DistanceHalfEdges);
        Assert.Equal(quote.DistanceHalfEdges, reverse.DistanceHalfEdges);
        Assert.True(forward.SeaPhysicalHalfMicro < quote.SeaPhysicalHalfMicro);
        Assert.Equal(quote.SeaPhysicalHalfMicro, reverse.SeaPhysicalHalfMicro);
        Assert.Equal(quote.ArrivalPhysicalHalfMicro, forward.ArrivalPhysicalHalfMicro);
        Assert.Equal(forward.DeparturePhysicalHalfMicro, reverse.ArrivalPhysicalHalfMicro);
        Assert.Equal(forward.DepartureTariffHalfMicro, reverse.ArrivalTariffHalfMicro);
        // Independent explicit closure on a small real terminal roster.
        // Ground-only shortest paths may go through any real ground tile;
        // maritime arcs require both paid terminals. Floyd-Warshall is
        // deliberately distinct from lazy mixed Dijkstra.
        var roster = new[] { origin, destination }
            .Concat(destinations.Where(p => p.Land != destination.Land)
                .GroupBy(p => p.Land).Select(g => g.First()).Take(2)).ToArray();
        var restricted = new FoundationCoastalMultimodalRoutePreview(funded, roster);
        var n = roster.Length;
        var costs = new ulong?[n, n];
        for (int a = 0; a < n; a++)
        for (int b = 0; b < n; b++)
        {
            if (a == b) { costs[a,b] = 0UL; continue; }
            var land = funded.Graph.FindRoute(FoundationMixedLocation.Ground(roster[a].Land),
                FoundationMixedLocation.Ground(roster[b].Land), groundOnly: true);
            var maritime = funded.Quote(roster[a], roster[b]);
            Assert.Equal(maritime?.TotalHalfMicro, funded.PriceHalfMicro(roster[a], roster[b]));
            costs[a,b] = land is null ? maritime?.TotalHalfMicro :
                maritime is null ? land.CostHalfMicro : Math.Min(land.CostHalfMicro, maritime.TotalHalfMicro);
        }
        for (int k = 0; k < n; k++)
        for (int a = 0; a < n; a++)
        for (int b = 0; b < n; b++)
        {
            if (costs[a,k] is not { } left || costs[k,b] is not { } right) continue;
            ulong candidate = checked(left + right);
            if (costs[a,b] is not { } previous || candidate < previous) costs[a,b] = candidate;
        }

        void Verify(FoundationCoastalRouteResult result)
        {
            ulong land = origin.Land.Value;
            ulong total = 0;
            var visitedLand = new HashSet<ulong> { land };
            foreach (var step in result.Steps)
            {
                Assert.Equal(land, step.FromLand);
                Assert.True(visitedLand.Add(step.ToLand));
                if (step.GroundLink is { } ground)
                {
                    Assert.Null(step.MaritimeLeg);
                    Assert.Contains(ground, funded.Graph.Links);
                    Assert.Equal(FoundationMixedFreightLinkKind.Ground, ground.Kind);
                    Assert.True(ground.A.Ordinal == land || ground.B.Ordinal == land);
                    bool ab = ground.A.Ordinal == land;
                    Assert.Equal(ab ? ground.B.Ordinal : ground.A.Ordinal, step.ToLand);
                    Assert.Equal(checked((ab ? ground.AtoBHalfMicro : ground.BtoAHalfMicro) +
                        ground.SellerTariffHalfMicro), step.CostHalfMicro);
                }
                else
                {
                    var leg = Assert.IsType<FoundationMaritimeLegQuote>(step.MaritimeLeg);
                    Assert.Equal(land, leg.Origin.Land.Value);
                    Assert.Equal(step.ToLand, leg.Destination.Land.Value);
                    Assert.True(leg.DeparturePhysicalHalfMicro > 0);
                    Assert.True(leg.ArrivalPhysicalHalfMicro > 0);
                    Assert.Equal(leg.TotalHalfMicro, step.CostHalfMicro);
                    Assert.Equal((ulong)leg.SeaWitness.Count * 2UL, leg.DistanceHalfEdges);
                    ulong water = leg.Origin.Water.Ordinal;
                    foreach (var link in leg.SeaWitness)
                    {
                        Assert.Contains(link, sea);
                        Assert.True(link.A.Ordinal == water || link.B.Ordinal == water);
                        water = link.A.Ordinal == water ? link.B.Ordinal : link.A.Ordinal;
                    }
                    Assert.Equal(leg.Destination.Water.Ordinal, water);
                }
                total = checked(total + step.CostHalfMicro);
                land = step.ToLand;
            }
            Assert.Equal(destination.Land.Value, land);
            Assert.Equal(total, result.CostHalfMicro);
            Assert.True(result.SettledGroundNodes > 0);
        }
        var exact = Assert.IsType<FoundationCoastalRouteResult>(
            restricted.FindRoute(origin.Land, destination.Land));
        Assert.Equal(costs[0,1], (ulong?)exact.CostHalfMicro);
        Verify(exact);
        var repeat = Assert.IsType<FoundationCoastalRouteResult>(
            restricted.FindRoute(origin.Land, destination.Land));
        Assert.Equal(exact.CostHalfMicro, repeat.CostHalfMicro);
        Assert.Equal(exact.Steps.Select(x => (x.FromLand, x.ToLand, x.CostHalfMicro)),
            repeat.Steps.Select(x => (x.FromLand, x.ToLand, x.CostHalfMicro)));
        // All coastal terminals are enabled in the public entry; no
        // arbitrary shortlist or restriction on the research solver.
        var complete = Assert.IsType<FoundationCoastalRouteResult>(
            new FoundationCoastalMultimodalRoutePreview(funded).FindRoute(origin.Land, destination.Land));
        Verify(complete);
        Assert.True(complete.CostHalfMicro <= exact.CostHalfMicro);
        Assert.True(complete.CostHalfMicro <= forward.TotalHalfMicro);
        Assert.Equal(0UL, new FoundationCoastalMultimodalRoutePreview(funded)
            .FindRoute(origin.Land, origin.Land)!.CostHalfMicro);
        // Real operational river/sea graph, not the broader potential
        // topology. Use a bank-to-coast mouth if one actually exists;
        // otherwise verify the river ferry without inventing a mouth.
        var aquatic = FoundationMaritimeLegIndex.FromSnapshot(snapshot, world, incidence, fine,
            operating, monetary, red, 20, FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,
            includeRiverNavigation: true);
        Assert.True(aquatic.IncludesRiverNavigation);
        var banks = aquatic.Ports.Where(p => p.Water.Kind == FoundationAquaticLocationKind.RiverEdge).ToArray();
        Assert.NotEmpty(banks);
        var mouthPairs = (from l in aquatic.Graph.Links
            where l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                l.A.Kind != l.B.Kind
            let river = l.A.Kind == FoundationMixedLocationKind.RiverEdge ? l.A : l.B
            let water = l.A.Kind == FoundationMixedLocationKind.SeaTile ? l.A : l.B
            from bank in banks
            where bank.Water.Ordinal == river.Ordinal
            from coast in aquatic.Ports
            where coast.Water.Kind == FoundationAquaticLocationKind.SeaTile &&
                coast.Water.Ordinal == water.Ordinal && coast.Land != bank.Land
            select (Bank: bank, Coast: coast)).ToArray();
        var bankOrigin = mouthPairs.Length > 0 ? mouthPairs[0].Bank : banks[0];
        var bankDestination = mouthPairs.Length > 0 ? mouthPairs[0].Coast :
            banks.First(p => p.Water == bankOrigin.Water && p.Land != bankOrigin.Land);
        var mixed = Assert.IsType<FoundationMaritimeLegQuote>(aquatic.Quote(bankOrigin, bankDestination));
        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale, mixed.OriginCapabilityMicro);
        Assert.Equal(mixed.TotalHalfMicro, aquatic.PriceHalfMicro(bankOrigin, bankDestination)!.Value);

        // Independently reconstruct the two physical components from the
        // actual directed witness; a mouth contributes one sea half edge.
        FoundationMixedLocation Water(FoundationAquaticLocation p) => FoundationMixedLocation.Water(p);
        var waterAt = Water(bankOrigin.Water);
        ulong seaDistance = 0, riverCost = 0;
        var waterVisited = new HashSet<FoundationMixedLocation> { waterAt };
        ulong SeaPrice(ulong d) => FoundationMaritimeAutonomyPreview.Quote(25_000, d, 20,
            mixed.OriginCapabilityMicro, FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        foreach (var l in mixed.AquaticWitness)
        {
            Assert.Contains(l, aquatic.Graph.Links);
            Assert.Equal(FoundationMixedFreightLinkKind.Aquatic, l.Kind);
            Assert.True(l.A == waterAt || l.B == waterAt);
            bool ab = l.A == waterAt;
            var next = ab ? l.B : l.A;
            Assert.True(waterVisited.Add(next));
            ulong d = (waterAt.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL) +
                (next.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL);
            seaDistance = checked(seaDistance + d);
            riverCost = checked(riverCost + (ab ? l.AtoBHalfMicro : l.BtoAHalfMicro) - d * 25_000UL);
            waterAt = next;
        }
        Assert.Equal(Water(bankDestination.Water), waterAt);
        Assert.Equal(seaDistance, mixed.DistanceHalfEdges);
        Assert.Equal(riverCost, mixed.RiverPhysicalHalfMicro);
        Assert.Equal(SeaPrice(seaDistance), mixed.SeaPhysicalHalfMicro);
        if (mouthPairs.Length > 0)
        {
            Assert.True(seaDistance > 0);
            Assert.True(riverCost > 0);
        }
        else Assert.Equal(0UL, mixed.SeaPhysicalHalfMicro);

        // Independent exact state-expanded Dijkstra: retain distance as
        // part of the state, NO componentwise Pareto pruning. A known
        // feasible quote is a safe monetary upper bound, not a range cap.
        // Stops at first destination with the global minimum.
        ulong upper = checked(mixed.SeaPhysicalHalfMicro + mixed.RiverPhysicalHalfMicro);
        var aquaticLinks = aquatic.Graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic)
            .SelectMany(l => new[] { (From: l.A, To: l.B, Cost: l.AtoBHalfMicro),
                (From: l.B, To: l.A, Cost: l.BtoAHalfMicro) })
            .GroupBy(l => l.From).ToDictionary(g => g.Key, g => g.ToArray());
        var opening = (Node: Water(bankOrigin.Water), Distance: 0UL);
        var exactCosts = new Dictionary<(FoundationMixedLocation Node, ulong Distance), ulong> { [opening] = 0UL };
        var q = new PriorityQueue<(FoundationMixedLocation Node, ulong Distance), ulong>();
        q.Enqueue(opening, 0UL);
        ulong? optimum = null;
        while (q.TryDequeue(out var state, out ulong cost))
        {
            if (exactCosts[state] != cost) continue;
            if (state.Node == Water(bankDestination.Water)) { optimum = cost; break; }
            if (!aquaticLinks.TryGetValue(state.Node, out var neighbors)) continue;
            foreach (var l in neighbors)
            {
                ulong d = (l.From.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL) +
                    (l.To.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL);
                ulong nd = checked(state.Distance + d);
                ulong candidate = checked(cost + l.Cost - d * 25_000UL +
                    SeaPrice(nd) - SeaPrice(state.Distance));
                if (candidate > upper) continue;
                var key = (Node: l.To, Distance: nd);
                if (exactCosts.TryGetValue(key, out ulong old) && old <= candidate) continue;
                exactCosts[key] = candidate;
                q.Enqueue(key, candidate);
            }
        }
        Assert.Equal((ulong?)upper, optimum);
        var mixedRoute = Assert.IsType<FoundationCoastalRouteResult>(
            new FoundationCoastalMultimodalRoutePreview(aquatic, new[] { bankOrigin, bankDestination })
                .FindRoute(bankOrigin.Land, bankDestination.Land));
        Assert.True(mixedRoute.CostHalfMicro <= mixed.TotalHalfMicro);
        Assert.True(aquatic.LastAquaticLabelCount > 0);
        // The auditor independently reprices each continuous service
        // from frozen terminal capital and the ordered physical witness.
        const string unit = "r246c4-audit";
        const ulong cargo = 2_000_000UL;
        var commodity = new CommodityId(1U);
        System.Numerics.BigInteger Money(ulong rate) =>
            (System.Numerics.BigInteger)5000 * cargo * rate;
        FoundationCoastalRouteResult Single(FoundationMaritimeLegQuote leg) =>
            new(leg.TotalHalfMicro, new[] { new FoundationCoastalRouteStep(
                leg.Origin.Land.Value, leg.Destination.Land.Value, leg.TotalHalfMicro, null, leg) },
                0, 0, 0);
        FoundationAutonomyDeliveryEvidence Evidence(ulong id, StrategicCellId from, StrategicCellId to,
            FoundationCoastalRouteResult route) => new(id, commodity, cargo, unit,
                FoundationMixedLocation.Ground(from), FoundationMixedLocation.Ground(to), route);
        var forwardEvidence = Evidence(1, origin.Land, destination.Land, Single(forward));
        var audited = FoundationMixedRouteAuditor.AuditAutonomy(funded, unit, new[] { forwardEvidence });
        Assert.Equal(Money(forward.PhysicalHalfMicro), audited.PhysicalFreightScaled);
        Assert.Equal(Money(forward.TariffHalfMicro), audited.ExternalTollsScaled);
        Assert.Equal(cargo, audited.DeliveredCargoMicro);
        Assert.Equal(checked(cargo * ((ulong)forward.AquaticWitness.Count + 2UL)), audited.TraversalCargoMicro);
        var receipt = Assert.Single(audited.Deliveries);
        Assert.Equal(forward.PhysicalHalfMicro, receipt.Steps.Aggregate(0UL,
            (sum, step) => checked(sum + step.PhysicalHalfMicro)));
        Assert.Equal(forward.SeaPhysicalHalfMicro, receipt.Steps.Where(x =>
            x.Kind == FoundationMixedFreightLinkKind.Aquatic).Aggregate(0UL,
            (sum, step) => checked(sum + step.PhysicalHalfMicro)));
        Assert.Equal(audited.ExternalTollsScaled, audited.OwnerTolls.Aggregate(
            System.Numerics.BigInteger.Zero, (sum, row) => sum + row.IncomeScaled));
        if (forward.DepartureTariffHalfMicro != 0UL)
            Assert.Equal(blue, Assert.Single(audited.OwnerTolls).Owner);

        var auditedWinning = FoundationMixedRouteAuditor.AuditAutonomy(funded, unit,
            new[] { Evidence(2, origin.Land, destination.Land, complete) });
        Assert.Equal(Money(complete.CostHalfMicro),
            auditedWinning.PhysicalFreightScaled + auditedWinning.ExternalTollsScaled);
        var auditedMixed = FoundationMixedRouteAuditor.AuditAutonomy(aquatic, unit,
            new[] { Evidence(3, bankOrigin.Land, bankDestination.Land, Single(mixed)) });
        Assert.Equal(Money(mixed.PhysicalHalfMicro), auditedMixed.PhysicalFreightScaled);
        Assert.Equal(Money(mixed.TariffHalfMicro), auditedMixed.ExternalTollsScaled);

        // A paid landing and departure at the SAME middle terminal visits
        // its water position again. Both physical operations count; unlike
        // the legacy flat route, a legitimate repeated water position is
        // not rejected merely because two independent services touch it.
        var onwardPort = funded.Ports.First(p => p.Land != origin.Land &&
            p.Land != destination.Land && oracle.ContainsKey(p.Water.Ordinal));
        var onward = Assert.IsType<FoundationMaritimeLegQuote>(funded.Quote(destination, onwardPort));
        var transfer = new FoundationCoastalRouteResult(
            checked(forward.TotalHalfMicro + onward.TotalHalfMicro),
            Single(forward).Steps.Concat(Single(onward).Steps).ToArray(), 0, 0, 0);
        var transferAudit = FoundationMixedRouteAuditor.AuditAutonomy(funded, unit,
            new[] { Evidence(4, origin.Land, onwardPort.Land, transfer) });
        Assert.Equal(Money(checked(forward.PhysicalHalfMicro + onward.PhysicalHalfMicro)),
            transferAudit.PhysicalFreightScaled);
        Assert.Equal(Money(checked(forward.TariffHalfMicro + onward.TariffHalfMicro)),
            transferAudit.ExternalTollsScaled);
        var transferReceipt = Assert.Single(transferAudit.Deliveries);
        Assert.Equal(4, transferReceipt.Steps.Count(x => x.Kind == FoundationMixedFreightLinkKind.PortAccess));
        Assert.Equal(2, transferReceipt.Steps.Count(x => x.PortAccess == destination));
        Assert.Equal(checked(cargo * ((ulong)forward.AquaticWitness.Count + (ulong)onward.AquaticWitness.Count + 4UL)),
            transferAudit.TraversalCargoMicro);
        Assert.Equal(cargo, transferAudit.DeliveredCargoMicro);
        var shared = FoundationLogisticsResourceLoadPreview.ProjectAuditedGraph(funded.Graph, transferAudit.Loads);
        var middle = new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
            destination.Land.Value, destination.Water.Ordinal);
        Assert.Equal(2UL * cargo, shared.Single(x => x.Resource == middle).CargoMicro);

        // Tamper with the quoted distance, service capability, terminal
        // charge or overall amount without changing the frozen graph.
        foreach (var bad in new[]
        {
            forward with { DistanceHalfEdges = checked(forward.DistanceHalfEdges + 1UL) },
            forward with { OriginCapabilityMicro = FoundationMaritimeAutonomyPreview.CapabilityScale },
            forward with { SeaPhysicalHalfMicro = checked(forward.SeaPhysicalHalfMicro + 1UL) },
            forward with { DeparturePhysicalHalfMicro = checked(forward.DeparturePhysicalHalfMicro + 1UL) },
            forward with { SeaWitness = Array.Empty<FoundationSpillMixedLink>() }
        })
            Assert.Throws<InvalidOperationException>(() => FoundationMixedRouteAuditor.AuditAutonomy(
                funded, unit, new[] { Evidence(5, origin.Land, destination.Land, Single(bad)) }));
        Assert.Throws<InvalidOperationException>(() => FoundationMixedRouteAuditor.AuditAutonomy(
            funded, unit, new[] { forwardEvidence with { Route = forwardEvidence.Route with
                { CostHalfMicro = checked(forwardEvidence.Route.CostHalfMicro + 1UL) } } }));
        Assert.Throws<ArgumentException>(() => FoundationMixedRouteAuditor.AuditAutonomy(
            funded, unit, new[] { forwardEvidence, forwardEvidence }));
        // Funded asymmetric capability and real river/ferry fixture,
        // including restricted-roster reference equality.
        // The ordered public roster and dictionary-backed membership must
        // admit exactly the same terminals, including restricted rosters.
        foreach (var membershipIndex in new[] { funded, aquatic })
        {
            Assert.All(membershipIndex.Ports, terminal => Assert.True(membershipIndex.ContainsTerminal(terminal)));
            Assert.False(membershipIndex.ContainsTerminal(default));
            Assert.Throws<ArgumentException>(() =>
                new FoundationDirectAutonomyRoutePreview(membershipIndex, new[] { default(FoundationAquaticBankAccess) }));
        }
        var directFunded = Assert.IsType<FoundationDirectAutonomySearchResult>(
            new FoundationDirectAutonomyRoutePreview(funded).FindRoute(origin.Land, destination.Land));
        Assert.Equal(complete.CostHalfMicro, directFunded.Route.CostHalfMicro);
        // Shared frontier must preserve single-target prefix, exact cost and
        // physical witness, independent of requested target ordering.
        void VerifyBatch(FoundationDirectAutonomyRoutePreview solver, StrategicCellId source,
            StrategicCellId[] requestedTargets)
        {
            var distinct = requestedTargets.Distinct().ToArray();
            var batch = solver.FindRoutes(source, requestedTargets);
            var reversedBatch = solver.FindRoutes(source, requestedTargets.Reverse());
            var referenceBatch = solver.FindRoutesReference(source,requestedTargets);
            Assert.Equal(distinct.Length, batch.Count);
            foreach (var target in distinct)
            {
                var one = solver.FindRoute(source, target);
                void Same(FoundationDirectAutonomySearchResult? expected, FoundationDirectAutonomySearchResult? actual)
                {
                    if (expected is null) { Assert.Null(actual); return; }
                    Assert.NotNull(actual);
                    Assert.Equal(expected.Route.CostHalfMicro, actual!.Route.CostHalfMicro);
                    Assert.Equal(expected.ExaminedPhysicalArcs, actual.ExaminedPhysicalArcs);
                    Assert.Equal(expected.AcceptedLabels, actual.AcceptedLabels);
                    Assert.Equal(expected.Route.Steps.Select(x => (x.FromLand, x.ToLand, x.CostHalfMicro, x.GroundLink)),
                        actual.Route.Steps.Select(x => (x.FromLand, x.ToLand, x.CostHalfMicro, x.GroundLink)));
                    for (int i = 0; i < expected.Route.Steps.Count; i++)
                    {
                        var a = expected.Route.Steps[i].MaritimeLeg;
                        var b = actual.Route.Steps[i].MaritimeLeg;
                        if (a is null) { Assert.Null(b); continue; }
                        Assert.NotNull(b);
                        Assert.Equal(a with { SeaWitness = b!.SeaWitness }, b);
                        Assert.Equal(a.AquaticWitness.ToArray(), b.AquaticWitness.ToArray());
                    }
                }
                Same(one, batch[target]);
                Same(one, reversedBatch[target]);
                Same(referenceBatch[target],batch[target]);
                if(batch[target] is { } actual && referenceBatch[target] is { } reference)
                {
                    Assert.Equal(reference.Route.SettledGroundNodes,actual.Route.SettledGroundNodes);
                    Assert.Equal(reference.ExpandedWaterLabels,actual.ExpandedWaterLabels);
                    Assert.Equal(reference.CachedSeaQuotes,actual.CachedSeaQuotes);
                }
            }
            Assert.Empty(solver.FindRoutes(source, Array.Empty<StrategicCellId>()));
        }
        VerifyBatch(new FoundationDirectAutonomyRoutePreview(funded), origin.Land,
            roster.Select(p => p.Land).Append(origin.Land).Append(destination.Land).ToArray());
        var directFundedAudit = FoundationMixedRouteAuditor.AuditAutonomy(funded, unit,
            new[] { Evidence(6, origin.Land, destination.Land, directFunded.Route) });
        Assert.Equal(Money(complete.CostHalfMicro),
            directFundedAudit.PhysicalFreightScaled + directFundedAudit.ExternalTollsScaled);
        var directMixed = Assert.IsType<FoundationDirectAutonomySearchResult>(
            new FoundationDirectAutonomyRoutePreview(aquatic, new[] { bankOrigin, bankDestination })
                .FindRoute(bankOrigin.Land, bankDestination.Land));
        Assert.Equal(mixedRoute.CostHalfMicro, directMixed.Route.CostHalfMicro);
        VerifyBatch(new FoundationDirectAutonomyRoutePreview(aquatic, new[] { bankOrigin, bankDestination }),
            bankOrigin.Land, new[] { bankOrigin.Land, bankDestination.Land, bankOrigin.Land });
        var directMixedAudit = FoundationMixedRouteAuditor.AuditAutonomy(aquatic, unit,
            new[] { Evidence(7, bankOrigin.Land, bankDestination.Land, directMixed.Route) });
        Assert.Equal(Money(mixedRoute.CostHalfMicro),
            directMixedAudit.PhysicalFreightScaled + directMixedAudit.ExternalTollsScaled);
        // Controlled positive loads are a stress fixture, not observed trade.
        // Use the actual invested inventory and real resource identities.
        var investedHash = hasher.Compute(invested);
        var combined = FoundationMaritimeLegIndex.FromSnapshot(invested, world, incidence, fine,
            operating, monetary, red, 20, FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,
            includeRiverNavigation: true);
        var profiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
            combined.Graph, invested, new(50_000U, 1_000_000U, 500_000U), 1_000_000L, 500_000UL);
        var groundProfile = profiles.First(p => p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing &&
            combined.Graph.Links.Any(l => l.GroundEdge?.Value == p.Resource.Primary &&
                fine.SurfaceAtIndex(checked((int)l.A.Ordinal - 1)) == FoundationFineSurfaceKind.Land &&
                fine.SurfaceAtIndex(checked((int)l.B.Ordinal - 1)) == FoundationFineSurfaceKind.Land));
        var portProfile = profiles.Single(p => p.Resource == new FoundationLogisticsResourceKey(
            FoundationLogisticsResourceKind.MaritimeAccess, origin.Land.Value, origin.Water.Ordinal));
        var bankProfile = profiles.First(p => p.Resource.Kind == FoundationLogisticsResourceKind.RiverBankAccess);
        var riverProfile = profiles.First(p => p.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
        var stressed = new[] { groundProfile, portProfile, bankProfile, riverProfile };
        var stressLoads = stressed.Select(p => new FoundationLogisticsResourceLoad(p.Resource,
            checked(2UL * p.NaturalReferenceCargoMicro))).ToArray();
        var stressQuotes = FoundationLogisticsResourceCongestionPreview.Next(profiles, stressLoads, 4);
        var sparse = stressQuotes.Where(p => p.ForwardNextSurchargeHalfMicro != 0 || p.ReverseNextSurchargeHalfMicro != 0)
            .ToDictionary(p => p.Profile.Resource, p => (p.ForwardNextSurchargeHalfMicro, p.ReverseNextSurchargeHalfMicro));
        Assert.All(stressed, p => Assert.True(sparse[p.Resource].ForwardNextSurchargeHalfMicro > 0));
        ulong virgin = FoundationGroundUseConsolidationPreview.Quote(groundProfile.ForwardFreeHalfMicro,
            250_000U, 500_000U) - groundProfile.ForwardFreeHalfMicro;
        Assert.True(virgin > 0);
        var repriced = combined.Graph.WithOpeningCongestion(profiles, sparse, 1_000_000L, 500_000UL,
            new Dictionary<ulong, ulong> { [groundProfile.Resource.Primary] = virgin });
        var oldGround = combined.Graph.Links.Single(l => l.GroundEdge?.Value == groundProfile.Resource.Primary);
        var newGround = repriced.Links.Single(l => l.GroundEdge?.Value == groundProfile.Resource.Primary);
        Assert.Equal(checked(oldGround.AtoBHalfMicro + sparse[groundProfile.Resource].ForwardNextSurchargeHalfMicro + virgin),
            newGround.AtoBHalfMicro);
        Assert.Equal(oldGround.SellerTariffHalfMicro, newGround.SellerTariffHalfMicro);
        Assert.Equal(combined.Graph.Links.Where(l => l.A.Kind == FoundationMixedLocationKind.SeaTile &&
            l.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray(),
            repriced.Links.Where(l => l.A.Kind == FoundationMixedLocationKind.SeaTile &&
            l.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray());

        var pricedSea = new FoundationMaritimeLegIndex(repriced, invested, 25_000UL, 20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, false);
        var seaLeg = Assert.IsType<FoundationMaritimeLegQuote>(pricedSea.Quote(origin, destination));
        Assert.Equal(forward.OriginCapabilityMicro, seaLeg.OriginCapabilityMicro);
        Assert.Equal(forward.DistanceHalfEdges, seaLeg.DistanceHalfEdges);
        Assert.Equal(forward.SeaPhysicalHalfMicro, seaLeg.SeaPhysicalHalfMicro);
        Assert.Equal(checked(forward.DeparturePhysicalHalfMicro +
            sparse[portProfile.Resource].ForwardNextSurchargeHalfMicro), seaLeg.DeparturePhysicalHalfMicro);
        Assert.Equal(forward.DepartureTariffHalfMicro, seaLeg.DepartureTariffHalfMicro);
        var seaAudit = FoundationMixedRouteAuditor.AuditAutonomy(pricedSea, unit,
            new[] { Evidence(8, origin.Land, destination.Land, Single(seaLeg)) });
        Assert.Equal(Money(seaLeg.TotalHalfMicro), seaAudit.PhysicalFreightScaled + seaAudit.ExternalTollsScaled);
        var pricedMixed = new FoundationMaritimeLegIndex(repriced, invested, 25_000UL, 20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, true);
        var selected = new[] { bankOrigin, bankDestination };
        var reference = Assert.IsType<FoundationCoastalRouteResult>(
            new FoundationCoastalMultimodalRoutePreview(pricedMixed, selected).FindRoute(bankOrigin.Land, bankDestination.Land));
        var optimized = Assert.IsType<FoundationDirectAutonomySearchResult>(
            new FoundationDirectAutonomyRoutePreview(pricedMixed, selected).FindRoute(bankOrigin.Land, bankDestination.Land));
        Assert.Equal(reference.CostHalfMicro, optimized.Route.CostHalfMicro);
        var stressedAudit = FoundationMixedRouteAuditor.AuditAutonomy(pricedMixed, unit,
            new[] { Evidence(9, bankOrigin.Land, bankDestination.Land, optimized.Route) });
        Assert.Equal(Money(reference.CostHalfMicro), stressedAudit.PhysicalFreightScaled + stressedAudit.ExternalTollsScaled);
        Assert.Equal(investedHash, hasher.Compute(invested));
        Assert.Equal(before, hasher.Compute(snapshot));
    }
}
