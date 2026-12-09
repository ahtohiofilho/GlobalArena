using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

/// <summary>Operator-selected endpoints, not a route selected for success.
/// Reproduce the signed G18 geography, NOT the live turn-42 economy.</summary>
public sealed class FoundationOperatorRiverCorridorTests
{
    private readonly ITestOutputHelper _output;
    public FoundationOperatorRiverCorridorTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void R247WOperator969834CorridorSeparatesNaturalAndLaggedCosts()
    {
        const ulong seed = 20261012UL;
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,
                new GoldbergParameters(3,0)),workersPerCivilization:1);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world,incidence);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL,1_000_000UL),new(500_000UL,500_000UL),
            new(25_000UL,100_000UL),10_000UL,true);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL,4_000_000UL,6_000_000UL,1_000_000UL,true);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world,incidence,fine);
        var snapshot = host.Snapshot.PromoteFineFirstBeforeTransport(world,incidence,fine,identity)
            .DeployInitialFineFirstPhysicalTransport(
                FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world,incidence,fine,operating,money).Transport,
                world,incidence,fine,identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                host.Snapshot.Civilizations.Civilizations.Select(c => (c,0UL))));
        var hash = new CanonicalWorldStateHasher();
        var before = hash.Compute(snapshot);
        var free = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,operating,money,
            snapshot.Civilizations.Civilizations.First(),proceduralRiverNavigation:true,progressiveNaturalCosts:true);
        var profiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
            free,snapshot,new(50_000U,1_000_000U,500_000U),1_000_000L,500_000UL);
        var refs = FoundationUniversalUseConsolidationPreview.References(free,profiles,500_000UL);
        var emptyMemory = new Dictionary<FoundationUseConsolidationKey,uint>();
        var emptyCongestion = new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>();
        FoundationSpillMixedFreightPreview Reprice(IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory,
            IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> congestion) =>
            free.WithUniversalConsolidationResearch(profiles,memory,congestion,250_000U,1_000_000L,500_000UL);
        FoundationMaritimeLegIndex Index(FoundationSpillMixedFreightPreview graph) =>
            new(graph,snapshot,25_000UL,20UL,FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,
                true,allowSeaConsolidation:true);
        var rivers = free.Directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value);
        var flows = free.Thermal.Readings.ToDictionary(r=>r.Hydraulic.Edge.Flow.Edge,r=>r.Hydraulic.Edge.Flow.FlowRaw);
        var ids = new[] {new StrategicCellId(969UL),new StrategicCellId(834UL)};
        foreach (var id in ids)
        {
            Assert.Contains(FoundationMixedLocation.Ground(id),free.Locations);
            var banks = free.Links.Where(l => l.PortAccess is { } p && p.Land == id &&
                p.Water.Kind == FoundationAquaticLocationKind.RiverEdge).ToArray();
            _output.WriteLine($"R247W endpoint={id.Value} banks={banks.Length} surface={fine.SurfaceAtIndex(checked((int)id.Value-1))}");
            foreach (var bank in banks)
            {
                var reach = rivers[bank.PortAccess!.Value.Water.Ordinal];
                _output.WriteLine($"R247W endpoint={id.Value} reach={bank.PortAccess.Value.Water.Ordinal} flow={reach.River.Hydraulic.Edge.Flow.FlowRaw} kind={reach.River.Kind} availability={reach.River.AvailabilityMicro} bank_half={bank.AtoBHalfMicro} excess_half={FoundationRiverDirectionalFreightPreview.ProceduralExcess(reach.River,25_000UL)} down_half={reach.Rate.DownstreamUnitCostMicro} up_half={reach.Rate.UpstreamUnitCostMicro}");
            }
        }
        foreach (var (from,to) in new[] {(ids[0],ids[1]),(ids[1],ids[0])})
        {
            var start = FoundationMixedLocation.Ground(from);
            var end = FoundationMixedLocation.Ground(to);
            FoundationMixedRouteAuditResult Report(string scenario, FoundationSpillMixedFreightPreview graph)
            {
                var index = Index(graph);
                var result = Assert.IsType<FoundationDirectAutonomySearchResult>(
                    new FoundationDirectAutonomyRoutePreview(index).FindRoute(from,to));
                var evidence = FoundationMixedRouteAuditor.AuditAutonomy(index,"r247w-diagnostic",
                    new[] {new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                        "r247w-diagnostic",start,end,result.Route)});
                var receipt = Assert.Single(evidence.Deliveries);
                var ground = graph.FindRoute(start,end,groundOnly:true);
                var river = RiverOnly(graph,start,end);
                if (ground is not null) Assert.True(result.Route.CostHalfMicro <= ground.CostHalfMicro);
                if (river is not null) Assert.True(result.Route.CostHalfMicro <= river.CostHalfMicro);
                _output.WriteLine($"R247W from={from.Value} to={to.Value} scenario={scenario} best_half={result.Route.CostHalfMicro} ground_half={ground?.CostHalfMicro.ToString() ?? "unreachable"} direct_river_half={river?.CostHalfMicro.ToString() ?? "unavailable"} best_ground_steps={receipt.Steps.Count(s => s.Kind == FoundationMixedFreightLinkKind.Ground)} best_river_steps={receipt.Steps.Count(s => s.From.Kind == FoundationMixedLocationKind.RiverEdge && s.To.Kind == FoundationMixedLocationKind.RiverEdge)}");
                void Detail(string alternative, IReadOnlyList<FoundationMixedDirectedStep> steps)
                {
                    ulong Sum(Func<FoundationMixedDirectedStep,bool> predicate) =>
                        steps.Where(predicate).Aggregate(0UL,(total,s) => checked(total+s.PhysicalHalfMicro));
                    _output.WriteLine($"R247W from={from.Value} to={to.Value} scenario={scenario} alternative={alternative} ground_half={Sum(s=>s.Kind==FoundationMixedFreightLinkKind.Ground)} bank_half={Sum(s=>s.Kind==FoundationMixedFreightLinkKind.PortAccess)} river_half={Sum(s=>s.From.Kind==FoundationMixedLocationKind.RiverEdge && s.To.Kind==FoundationMixedLocationKind.RiverEdge)} other_water_half={Sum(s=>s.Kind==FoundationMixedFreightLinkKind.Aquatic && !(s.From.Kind==FoundationMixedLocationKind.RiverEdge && s.To.Kind==FoundationMixedLocationKind.RiverEdge))} tariff_half={steps.Aggregate(0UL,(total,s)=>checked(total+s.TariffHalfMicro))}");
                    if (scenario != "free") return;
                    foreach (var s in steps)
                    {
                        long flow = s.GroundEdge is { } edge
                            ? flows.GetValueOrDefault(edge) : 0L;
                        _output.WriteLine($"R247W step alternative={alternative} from={s.From.Kind}:{s.From.Ordinal} to={s.To.Kind}:{s.To.Ordinal} cost_half={s.PhysicalHalfMicro} transverse_flow={flow}");
                    }
                }
                Detail("best",receipt.Steps);
                foreach (var (name,route) in new[] {("ground",ground),("river",river)})
                {
                    if (route is null) continue;
                    var audit = FoundationMixedRouteAuditor.Audit(graph,"r247w-diagnostic",
                        new[] {new FoundationMixedDeliveryEvidence(1UL,new CommodityId(1U),250_000UL,
                            "r247w-diagnostic",start,end,route)});
                    Detail(name,Assert.Single(audit.Deliveries).Steps);
                }
                return evidence;
            }
            Report("free",free);
            var virgin = Report("virgin",Reprice(emptyMemory,emptyCongestion));
            // Synthetic lagged history from the actual virgin winner; not a
            // recreation of the user's private turn-42 traffic or capital.
            foreach (ulong cargo in new[] {250_000UL,1_000_000UL})
            {
                var directed = virgin.Loads.Select(l=>l with {CargoMicro=checked(l.CargoMicro*(cargo/250_000UL))}).ToArray();
                var finite = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(free,directed);
                var memoryLoads = FoundationUniversalUseConsolidationPreview.Project(free,directed);
                var memory = FoundationUniversalUseConsolidationPreview.Next(refs,memoryLoads,emptyMemory,2U);
                Report($"learning_{cargo}",Reprice(memory,emptyCongestion));
                try
                {
                    var quotes = FoundationLogisticsResourceCongestionPreview.Next(profiles,finite,4U);
                    var sparse = quotes.Where(q=>q.ForwardNextSurchargeHalfMicro!=0 || q.ReverseNextSurchargeHalfMicro!=0)
                        .ToDictionary(q=>q.Profile.Resource,q=>(q.ForwardNextSurchargeHalfMicro,q.ReverseNextSurchargeHalfMicro));
                    Report($"congestion_{cargo}",Reprice(emptyMemory,sparse));
                    Report($"combined_{cargo}",Reprice(memory,sparse));
                }
                catch (OverflowException)
                {
                    _output.WriteLine($"R247W from={from.Value} to={to.Value} synthetic_cargo={cargo} congestion=unrepresentable");
                }
            }
        }
        Assert.Equal(before,hash.Compute(snapshot));
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261014UL)]
    public void R247XTransferSensitivityUsesFixedTopologyControls(ulong seed)
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,
                new GoldbergParameters(3,0)),workersPerCivilization:1);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world,incidence);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL,1_000_000UL),new(500_000UL,500_000UL),
            new(25_000UL,100_000UL),10_000UL,true);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL,4_000_000UL,6_000_000UL,1_000_000UL,true);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world,incidence,fine);
        var snapshot = host.Snapshot.PromoteFineFirstBeforeTransport(world,incidence,fine,identity)
            .DeployInitialFineFirstPhysicalTransport(
                FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world,incidence,fine,operating,money).Transport,
                world,incidence,fine,identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                host.Snapshot.Civilizations.Civilizations.Select(c => (c,0UL))));
        var hasher = new CanonicalWorldStateHasher();
        var hash = hasher.Compute(snapshot);
        Assert.All(snapshot.Transport.Edges,e=>Assert.Equal(0UL,e.CommittedInvestmentMoneyMicro ?? 0UL));
        var baseline = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,fine,operating,money,
            snapshot.Civilizations.Civilizations.First(),proceduralRiverNavigation:true,progressiveNaturalCosts:true);
        var ports = baseline.Links.Where(l=>l.PortAccess.HasValue).Select(l=>l.PortAccess!.Value).ToArray();
        var riverFlows = baseline.Directional.Readings.ToDictionary(r=>r.River.Hydraulic.Edge.Flow.Edge.Value,
            r=>r.River.Hydraulic.Edge.Flow.FlowRaw);
        var allFlows = baseline.Thermal.Readings.ToDictionary(r=>r.Hydraulic.Edge.Flow.Edge,
            r=>r.Hydraulic.Edge.Flow.FlowRaw);
        var cases = new List<(string Name,StrategicCellId From,StrategicCellId To)>();
        if(seed==20261012UL)
        {
            cases.Add(("operator_down",new(969UL),new(834UL)));
            cases.Add(("operator_up",new(834UL),new(969UL)));
        }
        // Control selection depends only on topology, signed flow and
        // surface. No prices, existing route, or winning mode.
        var ferryGroups = ports.Where(p=>p.Water.Kind==FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(p=>p.Water.Ordinal)
            .Where(g=>g.Select(p=>p.Land).Distinct().Count()==2)
            .OrderBy(g=>riverFlows[g.Key]).ThenBy(g=>g.Key).ToArray();
        Assert.NotEmpty(ferryGroups);
        foreach(var (name,group) in new[]{("ferry_low",ferryGroups[0]),
            ("ferry_middle",ferryGroups[ferryGroups.Length/2]),("ferry_high",ferryGroups[^1])})
        {
            var terminals=group.OrderBy(p=>p.Land.Value).ToArray();
            cases.Add((name,terminals[0].Land,terminals[1].Land));
            _output.WriteLine($"R247X seed={seed} case={name} reach={group.Key} flow={riverFlows[group.Key]}");
        }
        var bankLand = ports.Select(p=>p.Land.Value).ToHashSet();
        var inland = baseline.Links.First(l=>l.GroundEdge is { } e && !l.TouchesFirmSeaIce &&
            allFlows.GetValueOrDefault(e)==0 && !bankLand.Contains(l.A.Ordinal) && !bankLand.Contains(l.B.Ordinal));
        cases.Add(("dry_inland_adjacent",new(inland.A.Ordinal),new(inland.B.Ordinal)));
        var coast = ports.Where(p=>p.Water.Kind==FoundationAquaticLocationKind.SeaTile)
            .OrderBy(p=>p.Land.Value).ThenBy(p=>p.Water.Ordinal).ToArray();
        Assert.NotEmpty(coast);
        var shortCoast = coast.GroupBy(p=>p.Water.Ordinal).Where(g=>g.Select(p=>p.Land).Distinct().Count()>1)
            .OrderBy(g=>g.Key).FirstOrDefault();
        var maritimePairs = new Dictionary<string,(FoundationAquaticBankAccess From,FoundationAquaticBankAccess To)>();
        if(shortCoast is not null)
        {
            var pair=shortCoast.GroupBy(p=>p.Land).Select(g=>g.First()).OrderBy(p=>p.Land.Value).Take(2).ToArray();
            cases.Add(("coast_short",pair[0].Land,pair[1].Land));
            maritimePairs.Add("coast_short",(pair[0],pair[1]));
        }
        else _output.WriteLine($"R247X seed={seed} case=coast_short unavailable=true");
        // Find a long coastal pair by open-water graph distance, not cost.
        var seaAdj=baseline.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind==FoundationMixedLocationKind.SeaTile && l.B.Kind==FoundationMixedLocationKind.SeaTile)
            .SelectMany(l=>new[]{(From:l.A.Ordinal,To:l.B.Ordinal),(From:l.B.Ordinal,To:l.A.Ordinal)})
            .GroupBy(x=>x.From).ToDictionary(g=>g.Key,g=>g.Select(x=>x.To).OrderBy(x=>x).ToArray());
        var embark=coast.First(p=>seaAdj.ContainsKey(p.Water.Ordinal));
        var distance=new Dictionary<ulong,int>{{embark.Water.Ordinal,0}};
        var queue=new Queue<ulong>();queue.Enqueue(embark.Water.Ordinal);
        while(queue.TryDequeue(out ulong at))
            if(seaAdj.TryGetValue(at,out var neighbors))
                foreach(ulong to in neighbors)
                    if(distance.TryAdd(to,distance[at]+1))queue.Enqueue(to);
        var disembark=coast.Where(p=>p.Land!=embark.Land && distance.ContainsKey(p.Water.Ordinal))
            .OrderByDescending(p=>distance[p.Water.Ordinal]).ThenBy(p=>p.Land.Value).ThenBy(p=>p.Water.Ordinal).First();
        cases.Add(("coast_long",embark.Land,disembark.Land));
        maritimePairs.Add("coast_long",(embark,disembark));
        _output.WriteLine($"R247X seed={seed} case=coast_long sea_edges={distance[disembark.Water.Ordinal]}");
        var zeroMemory=new Dictionary<FoundationUseConsolidationKey,uint>();
        var zeroCongestion=new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>();
        var prior=new Dictionary<string,IReadOnlyList<FoundationMixedDirectedCargoLoad>>();
        var previousBest=new Dictionary<(string Case,string Scenario),ulong>();
        var groundReference=new Dictionary<string,ulong?>();
        foreach(ulong transfer in new[]{400_000UL,300_000UL,200_000UL,100_000UL,0UL})
        {
            var free=baseline.WithPrimitiveTransferReductionResearch(400_000UL-transfer);
            Assert.Equal(baseline.Locations.ToArray(),free.Locations.ToArray());
            Assert.Equal(baseline.Directional.Readings.ToArray(),free.Directional.Readings.ToArray());
            foreach(var (a,b) in baseline.Links.Zip(free.Links))
            {
                ulong delta=a.Kind==FoundationMixedFreightLinkKind.PortAccess?2UL*(400_000UL-transfer):0UL;
                Assert.Equal(a with {AtoBHalfMicro=a.AtoBHalfMicro-delta,BtoAHalfMicro=a.BtoAHalfMicro-delta},b);
                Assert.True(b.AtoBHalfMicro>0UL);
            }
            var profiles=FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
                free,snapshot,new(50_000U,1_000_000U,500_000U),1_000_000L,500_000UL);
            var refs=FoundationUniversalUseConsolidationPreview.References(free,profiles,500_000UL);
            FoundationSpillMixedFreightPreview Reprice(IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory,
                IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> congestion) =>
                free.WithUniversalConsolidationResearch(profiles,memory,congestion,250_000U,1_000_000L,500_000UL);
            var virgin=Reprice(zeroMemory,zeroCongestion);
            FoundationMaritimeLegIndex Index(FoundationSpillMixedFreightPreview graph) =>
                new(graph,snapshot,25_000UL,20UL,FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,
                    true,allowSeaConsolidation:true);
            var freeIndex=Index(free);var virginIndex=Index(virgin);
            var freeSolver=new FoundationDirectAutonomyRoutePreview(freeIndex);
            var virginSolver=new FoundationDirectAutonomyRoutePreview(virginIndex);
            foreach(var (name,from,to) in cases)
            {
                var start=FoundationMixedLocation.Ground(from);var end=FoundationMixedLocation.Ground(to);
                FoundationMixedRouteAuditResult Report(string scenario,FoundationSpillMixedFreightPreview graph,
                    FoundationMaritimeLegIndex index,FoundationDirectAutonomyRoutePreview solver)
                {
                    var best=Assert.IsType<FoundationDirectAutonomySearchResult>(solver.FindRoute(from,to));
                    var audit=FoundationMixedRouteAuditor.AuditAutonomy(index,"r247x-diagnostic",
                        new[]{new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),1_000_000UL,
                            "r247x-diagnostic",start,end,best.Route)});
                    var steps=Assert.Single(audit.Deliveries).Steps;
                    var ground=graph.FindRoute(start,end,groundOnly:true);
                    var river=RiverOnly(graph,start,end);
                    if(ground is not null)Assert.True(best.Route.CostHalfMicro<=ground.CostHalfMicro);
                    if(river is not null)
                    {
                        Assert.True(best.Route.CostHalfMicro<=river.CostHalfMicro);
                        _=FoundationMixedRouteAuditor.Audit(graph,"r247x-diagnostic",
                            new[]{new FoundationMixedDeliveryEvidence(1UL,new CommodityId(1U),1_000_000UL,
                                "r247x-diagnostic",start,end,river)});
                    }
                    if(scenario=="free")
                    {
                        if(transfer==400_000UL)groundReference.Add(name,ground?.CostHalfMicro);
                        else Assert.Equal(groundReference[name],ground?.CostHalfMicro);
                    }
                    if(scenario!="fixed_history")
                    {
                        var key=(name,scenario);
                        if(previousBest.TryGetValue(key,out ulong last))Assert.True(best.Route.CostHalfMicro<=last);
                        previousBest[key]=best.Route.CostHalfMicro;
                    }
                    var bankSteps=steps.Where(s=>s.Kind==FoundationMixedFreightLinkKind.PortAccess).ToArray();
                    int riverSteps=steps.Count(s=>s.From.Kind==FoundationMixedLocationKind.RiverEdge &&
                        s.To.Kind==FoundationMixedLocationKind.RiverEdge);
                    int seaSteps=steps.Count(s=>s.Kind==FoundationMixedFreightLinkKind.Aquatic &&
                        (s.From.Kind==FoundationMixedLocationKind.SeaTile || s.To.Kind==FoundationMixedLocationKind.SeaTile));
                    int ferries=0;
                    for(int i=1;i<steps.Count;i++)
                        if(steps[i-1].From.Kind==FoundationMixedLocationKind.GroundTile &&
                            steps[i-1].To.Kind==FoundationMixedLocationKind.RiverEdge &&
                            steps[i].From==steps[i-1].To && steps[i].To.Kind==FoundationMixedLocationKind.GroundTile)ferries++;
                    _output.WriteLine($"R247X seed={seed} case={name} from={from.Value} to={to.Value} transfer={transfer} scenario={scenario} best_half={best.Route.CostHalfMicro} ground_half={ground?.CostHalfMicro.ToString()??"unreachable"} river_half={river?.CostHalfMicro.ToString()??"unavailable"} ground_steps={steps.Count(s=>s.Kind==FoundationMixedFreightLinkKind.Ground)} bank_steps={bankSteps.Length} river_steps={riverSteps} sea_steps={seaSteps} ferries={ferries} bank_half={bankSteps.Aggregate(0UL,(sum,s)=>checked(sum+s.PhysicalHalfMicro))}");
                    if(maritimePairs.TryGetValue(name,out var pair))
                    {
                        var service=index.Quote(pair.From,pair.To);
                        if(service is not null)Assert.True(best.Route.CostHalfMicro<=service.TotalHalfMicro);
                        _output.WriteLine($"R247X seed={seed} case={name} transfer={transfer} scenario={scenario} direct_coastal_service_half={service?.TotalHalfMicro.ToString()??"unavailable"} sea_half_edges={service?.DistanceHalfEdges.ToString()??"unavailable"}");
                    }
                    return audit;
                }
                Report("free",free,freeIndex,freeSolver);
                var evidence=Report("virgin",virgin,virginIndex,virginSolver);
                if(!name.StartsWith("operator_",StringComparison.Ordinal))continue;
                // Identical synthetic history from the original 0.4 winner
                // in all arms; no artificially forced cargo or new memory law.
                if(transfer==400_000UL)prior.Add(name,evidence.Loads);
                var loads=prior[name];
                var finite=FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(free,loads);
                var memory=FoundationUniversalUseConsolidationPreview.Next(refs,
                    FoundationUniversalUseConsolidationPreview.Project(free,loads),zeroMemory,2U);
                try
                {
                    var quotes=FoundationLogisticsResourceCongestionPreview.Next(profiles,finite,4U);
                    var sparse=quotes.Where(q=>q.ForwardNextSurchargeHalfMicro!=0 || q.ReverseNextSurchargeHalfMicro!=0)
                        .ToDictionary(q=>q.Profile.Resource,q=>(q.ForwardNextSurchargeHalfMicro,q.ReverseNextSurchargeHalfMicro));
                    var history=Reprice(memory,sparse);
                    var index=Index(history);
                    Report("fixed_history",history,index,new FoundationDirectAutonomyRoutePreview(index));
                }
                catch(OverflowException)
                {
                    _output.WriteLine($"R247X seed={seed} case={name} transfer={transfer} scenario=fixed_history unrepresentable=true");
                }
            }
        }
        Assert.Equal(hash,hasher.Compute(snapshot));
    }

    // Exact river-only service between the two selected land terminals:
    // no sea, no intermediate ground, no extra modality transitions.
    // Same additive prices as the market for a purely fluvial service.
    private static FoundationSpillMixedRoute? RiverOnly(FoundationSpillMixedFreightPreview graph,
        FoundationMixedLocation start, FoundationMixedLocation end)
    {
        var adjacency = new Dictionary<FoundationMixedLocation,List<(FoundationMixedLocation To,FoundationSpillMixedLink Link,ulong Cost)>>();
        bool Allowed(FoundationMixedLocation n) =>
            n == start || n == end || n.Kind == FoundationMixedLocationKind.RiverEdge;
        void Add(FoundationMixedLocation a,FoundationMixedLocation b,FoundationSpillMixedLink l,ulong cost)
        {
            if (!adjacency.TryGetValue(a,out var arcs)) adjacency.Add(a,arcs=new());
            arcs.Add((b,l,checked(cost+l.SellerTariffHalfMicro)));
        }
        foreach (var l in graph.Links.Where(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground && Allowed(l.A) && Allowed(l.B)))
        {
            Add(l.A,l.B,l,l.AtoBHalfMicro);
            Add(l.B,l.A,l,l.BtoAHalfMicro);
        }
        var queue = new PriorityQueue<FoundationMixedLocation,(ulong Cost,byte Kind,ulong Ordinal)>();
        var distance = new Dictionary<FoundationMixedLocation,ulong> {[start]=0UL};
        var previous = new Dictionary<FoundationMixedLocation,(FoundationMixedLocation From,FoundationSpillMixedLink Link)>();
        queue.Enqueue(start,(0UL,(byte)start.Kind,start.Ordinal));
        while(queue.TryDequeue(out var at,out var priority))
        {
            if(distance[at]!=priority.Cost) continue;
            if(at==end) break;
            if(!adjacency.TryGetValue(at,out var arcs)) continue;
            foreach(var arc in arcs)
            {
                ulong next=checked(priority.Cost+arc.Cost);
                if(distance.TryGetValue(arc.To,out ulong old) && old<=next) continue;
                distance[arc.To]=next;
                previous[arc.To]=(at,arc.Link);
                queue.Enqueue(arc.To,(next,(byte)arc.To.Kind,arc.To.Ordinal));
            }
        }
        if(!distance.TryGetValue(end,out ulong total)) return null;
        var path=new List<FoundationSpillMixedLink>();
        for(var at=end;at!=start;at=previous[at].From) path.Add(previous[at].Link);
        path.Reverse();
        return new(total,path.AsReadOnly());
    }
}
