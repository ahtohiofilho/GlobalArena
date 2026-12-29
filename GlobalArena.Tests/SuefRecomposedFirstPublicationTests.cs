using System.Numerics;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedFirstPublicationTests
{
    [Fact]
    public void FirstClosePublishesActualCashAndNutritionOnVerifiedFork()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35,Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();
        var genesis=source.Current;
        var worker=genesis.Workers.Workers.First();var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var target=scout.KnownTiles.First(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue);
        var step=new SuefFounderStep(worker.Owner,worker.Id,origin,target);
        var time=rules.Time with {PhysicalGroundEffort=true};
        SuefRecomposedFirstPublication Publish(SuefPhysicalCalendarPolicy clock)=>
            SuefRecomposedFirstPublication.Publish(source,new[]{step},clock,provider,rules.Settlement,rules.Cycle);
        var first=Publish(time);var replay=Publish(time);
        Assert.Equal(first.Hash,replay.Hash);
        Assert.Equal(first.State.SuefEconomicCloseDigest,replay.State.SuefEconomicCloseDigest);
        Assert.Equal(64,first.State.SuefEconomicCloseDigest!.Length);
        Assert.Equal(1UL,first.State.Revision);
        Assert.Equal(1UL,first.State.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(genesis.WorldBinding,first.State.WorldBinding);
        foreach(var owner in config.Roster.Civilizations)
            Assert.Equal(first.Close.Credits[owner],first.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(first.Close.Economic.Result.Market.TreasuryCreditScaled,
            first.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.CashScaled));
        Assert.True(first.Close.Economic.Result.Market.TreasuryCreditScaled>0);
        Assert.NotNull(first.Nutrition);Assert.NotNull(first.State.HumanEfficiency);
        Assert.Equal(1UL,first.State.HumanEfficiency.SourceCycle);
        Assert.Equal(first.Nutrition.Records.ToArray(),first.State.HumanEfficiency.Records.ToArray());
        Assert.Equal(genesis.Workers.Workers.Count,first.Nutrition.Records.Count);
        Assert.All(first.Close.Physical.Calendar.Production,p=>Assert.Contains(p.Worker,genesis.Workers.Workers.Select(w=>w.Id)));
        Assert.Equal(0UL,genesis.HumanEfficiency!.SourceCycle);
        var accepted=first.Fork();
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(accepted.Current));
        Assert.Equal(first.Close.Physical.Ending.Workers.Workers.ToArray(),accepted.Current.Workers.Workers.ToArray());
        Assert.True(accepted.Knowledge(worker.Owner).BelongsToFault(world));
        Assert.Throws<InvalidOperationException>(()=>accepted.Current.AdvanceRevision());
        Assert.Throws<InvalidOperationException>(()=>accepted.TryStep(step));
        Assert.Throws<ArgumentException>(()=>SuefRecomposedFirstPublication.Publish(accepted,Array.Empty<SuefFounderStep>(),time,
            provider,rules.Settlement,rules.Cycle));
        Assert.Throws<InvalidOperationException>(()=>first.State.PublishVerifiedSuefFirstClose(rules.Cycle.Cargo.CargoUnitCode,
            first.Close.Credits,first.State.SuefEconomicCloseDigest!));
        var carry=Publish(time with {EffortUnitsPerTurn=1U});
        var pending=Assert.Single(carry.State.EdgeTravels.Pending);
        Assert.Equal(origin,pending.Source);
        Assert.Equal(origin,carry.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.Equal(carry.Hash,new CanonicalWorldStateHasher().Compute(carry.Fork().Current));
        // Naming follows actual founders and completed arrivals, not the
        // known ring or the destination of a pending crossing.
        var carriedHistory=carry.ProvincePresence!;
        Assert.NotNull(carriedHistory);
        var founderProvinces=genesis.Workers.Workers.GroupBy(w=>carriedHistory.ProvinceOf(w.TacticalTileId!.Value))
            .ToDictionary(g=>g.Key,g=>g.OrderBy(w=>w.Id.Value).First().Owner);
        Assert.Equal(founderProvinces.Count,carriedHistory.Assignment.Names.Count);
        foreach(var founder in founderProvinces)
            Assert.Equal(founder.Value,carriedHistory.Assignment.Names[founder.Key].FirstOwner);
        var history=first.ProvincePresence!;
        Assert.NotNull(history);
        var actual=founderProvinces.Keys.Concat(first.Close.Physical.MotionEvents
            .Where(e=>e.Kind==SuefCalendarMotionKind.Arrive).Select(e=>history.ProvinceOf(e.Step.Target)))
            .Concat(first.State.Workers.Workers.Select(w=>history.ProvinceOf(w.TacticalTileId!.Value))).ToHashSet();
        Assert.True(actual.SetEquals(history.Assignment.Names.Keys));
        // Verify owner-scoped presentation against real accepted history and
        // visibility, not a synthetic unrestricted naming table.
        foreach(var owner in first.State.Civilizations.Civilizations)
        {
            var projection=first.ReadPlayer(owner).Snapshot;
            var visibility=SuefVisibilitySnapshot.BuildRecomposed(first,world).For(owner);
            var learnedAtGenesis=genesis.SuefExploration!.Observations.Where(o=>o.Owner==owner)
                .SelectMany(o=>o.KnownTiles).Select(history.ProvinceOf).Where(founderProvinces.ContainsKey);
            var visible=visibility.Visible.Select(history.ProvinceOf).Where(history.Assignment.Names.ContainsKey);
            var learned=learnedAtGenesis.Concat(visible).ToHashSet();
            Assert.Equal(learned.OrderBy(p=>p.Value).ToArray(),first.LearnedProvinceNames.For(owner).ToArray());
            Assert.Equal(first.LearnedProvinceNames.For(owner).ToArray(),replay.LearnedProvinceNames.For(owner).ToArray());
            foreach(var tile in projection.Tiles)
            {
                var province=history.ProvinceOf(tile.Tile);
                var expected=learned.Contains(province)&&history.Assignment.Names.TryGetValue(province,out var named)?
                    named.DisplayName:null;
                Assert.Equal(expected,tile.ProvinceName);
            }
            var own=first.State.SuefExploration!.Observations.Where(o=>o.Owner==owner).ToDictionary(o=>o.Worker);
            Assert.Equal(own.Keys.OrderBy(k=>k.Value).ToArray(),projection.Workers.Select(w=>w.Worker).ToArray());
            foreach(var row in projection.Workers)
            {
                Assert.Equal(SuefPersonalNameAssignment.Worker(donor.PhysicalIdentity.Seed,own[row.Worker]).DisplayName,
                    row.DisplayName);
                Assert.False(string.IsNullOrWhiteSpace(projection.Tiles.Single(t=>t.Tile==row.Tile).ProvinceName));
            }
            var map=first.CreatePlayerCartography().ProjectRecomposed(first,owner,1_000_000L);
            Assert.Equal(projection.Tiles.Select(t=>t.ProvinceName).ToArray(),map.Tiles.Select(t=>t.State.ProvinceName).ToArray());
        }
        Assert.Equal(history.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray(),
            replay.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray());
        var continued=first.Advance(Array.Empty<SuefFounderStep>());
        foreach(var row in history.Assignment.Names)
            Assert.Equal(row.Value,continued.ProvincePresence!.Assignment.Names[row.Key]);
        var continuedHistory=continued.ProvincePresence!;
        var continuedExpected=actual.Concat(continued.Close.Physical.MotionEvents
            .Where(e=>e.Kind==SuefCalendarMotionKind.Arrive).Select(e=>continuedHistory.ProvinceOf(e.Step.Target)))
            .Concat(continued.State.Workers.Workers.Select(w=>continuedHistory.ProvinceOf(w.TacticalTileId!.Value))).ToHashSet();
        Assert.True(continuedExpected.SetEquals(continuedHistory.Assignment.Names.Keys));
        foreach(var owner in continued.State.Civilizations.Civilizations)
        {
            var expected=first.LearnedProvinceNames.For(owner).Concat(
                SuefVisibilitySnapshot.BuildRecomposed(continued,world).For(owner).Visible
                    .Select(continuedHistory.ProvinceOf).Where(continuedHistory.Assignment.Names.ContainsKey))
                .Distinct().OrderBy(p=>p.Value).ToArray();
            Assert.Equal(expected,continued.LearnedProvinceNames.For(owner).ToArray());
        }
        Assert.NotEqual(first.Hash,carry.Hash);
        // Provincial pilot uses the same actual physical commands, not
        // a native market result. Compare only first calendar motion
        // (same genesis), then continue from its own accepted states.
        var provincialPolicy=rules.Cycle with {ExactCivilianMarket=true};
        SuefProvinceStationaryPublication Provincial(SuefPhysicalCalendarPolicy clock)=>
            SuefProvinceStationaryPublication.Publish(source,clock,provider,rules.Settlement,provincialPolicy,4096,new[]{step});
        var provincial=Provincial(time);
        Assert.Equal(first.State.Workers.Workers.ToArray(),provincial.State.Workers.Workers.ToArray());
        Assert.Equal(first.State.EdgeTravels.Pending.ToArray(),provincial.State.EdgeTravels.Pending.ToArray());
        Assert.Equal(provincial.Hash,Provincial(time).Hash);
        Assert.Equal(first.Fork().Knowledge(worker.Owner).KnownTiles.ToArray(),
            provincial.Fork().Knowledge(worker.Owner).KnownTiles.ToArray());
        var provincialCarry=Provincial(time with {EffortUnitsPerTurn=1U});
        Assert.Equal(carry.State.EdgeTravels.Pending.ToArray(),provincialCarry.State.EdgeTravels.Pending.ToArray());
        Assert.Equal(origin,provincialCarry.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.Equal(genesis.SuefExploration!.KnownByWorkers(worker.Owner).ToArray(),
            provincialCarry.State.SuefExploration!.KnownByWorkers(worker.Owner).ToArray());
        var carriedNext=provincialCarry.Advance();
        Assert.Equal(carriedNext.Hash,provincialCarry.Advance().Hash);
        Assert.Equal(2UL,carriedNext.State.Revision);
        Assert.Equal(2UL,carriedNext.State.HumanEfficiency!.SourceCycle);
        Assert.Equal(1UL,provincialCarry.State.Revision);
        // A carried crossing is scheduled before any new commands.
        // If it finishes this turn, a return FROM target is legitimate;
        // repeating the original departure FROM origin is not. If it
        // remains pending, no new departure can be scheduled at all.
        var nativeCarriedNext=carry.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(nativeCarriedNext.State.EdgeTravels.Pending.ToArray(),carriedNext.State.EdgeTravels.Pending.ToArray());
        Assert.Equal(nativeCarriedNext.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId,
            carriedNext.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        var carriedBeforeHash=provincialCarry.Hash;
        Assert.Throws<ArgumentException>(()=>provincialCarry.Advance(new[]{step}));
        Assert.Equal(carriedBeforeHash,new CanonicalWorldStateHasher().Compute(provincialCarry.State));
        Assert.Equal(carriedNext.Hash,provincialCarry.Advance().Hash);
        var provincialContinued=provincial.Advance();
        Assert.Equal(provincialContinued.Hash,provincial.Advance().Hash);
        Assert.Equal(2UL,provincialContinued.State.Revision);
        Assert.Equal(2UL,provincialContinued.State.HumanEfficiency!.SourceCycle);
        Assert.Equal(provincialContinued.Hash,new CanonicalWorldStateHasher().Compute(provincialContinued.Fork().Current));
        Assert.Equal(1UL,provincial.State.Revision);
        // First owner-scoped UI read contract, using the hybrid close
        // itself, not native sale projections or injected market data.
        var hybrid=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,provincialPolicy,4096,
            new[]{step},hybridRegional:true);
        var nextHybrid=hybrid.Advance();
        Assert.Equal(nextHybrid.Hash,hybrid.Advance().Hash);
        foreach(var publication in new[]{hybrid,nextHybrid})
        {
            var presence=publication.ProvincePresence!;
            var chart=publication.CreatePlayerCartography();
            BigInteger gross=0,freight=0;
            int segments=0;
            foreach(var owner in config.Roster.Civilizations)
            {
                var read=publication.ReadPlayer(owner);
                var snapshot=read.Snapshot;
                Assert.Equal(publication.Hash,read.OpeningHash);
                Assert.Equal(owner,snapshot.Owner);
                Assert.Equal(publication.State.Revision,snapshot.Turn);
                Assert.Equal(publication.State.Treasury.Get(owner).CashScaled,snapshot.CashScaled);
                Assert.Equal(publication.State.Workers.Workers.Where(w=>w.Owner==owner).Select(w=>w.Id).OrderBy(w=>w.Value).ToArray(),
                    snapshot.Workers.Select(w=>w.Worker).ToArray());
                var known=publication.State.SuefExploration!.KnownByWorkers(owner).ToHashSet();
                Assert.True(known.SetEquals(snapshot.Tiles.Where(t=>t.KnownByScouts).Select(t=>t.Tile)));
                var trade=snapshot.Tiles.Where(t=>t.CommercialVisible).Select(t=>presence.ProvinceOf(t.Tile)).ToHashSet();
                Assert.All(snapshot.Tiles,t=>Assert.True(t.KnownByScouts||t.UnitVisible||t.CommercialVisible));
                var ownGross=publication.Finance.Producers.Where(p=>p.Dispatch.Lot.Owner==owner)
                    .Aggregate(BigInteger.Zero,(sum,p)=>sum+p.Dispatch.GrossScaled);
                Assert.Equal(ownGross,snapshot.ProvincialSales.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.GrossScaled));
                foreach(var sale in snapshot.ProvincialSales)
                {
                    Assert.Contains(sale.Origin,trade);Assert.Contains(sale.Destination,trade);
                    Assert.Equal(sale.GrossScaled,sale.NetScaled+sale.TaxScaled+sale.TollScaled+sale.FreightScaled);
                    gross+=sale.GrossScaled;freight+=sale.FreightScaled;
                }
                var map=chart.ProjectProvincial(publication,owner,1L);
                Assert.Equal(snapshot.Tiles.Select(t=>t.Tile).ToArray(),map.Tiles.Select(t=>t.State.Tile).ToArray());
                var scoped=publication.ReadPlayerTradeLoads(owner).ToDictionary(r=>r.Traversal,r=>r.CargoMicro);
                var disclosed=snapshot.Tiles.Select(t=>t.Tile.FineStrategicCellId).ToHashSet();
                bool Visible(FoundationMixedLocation location)=>location.Kind==FoundationMixedLocationKind.RiverEdge?
                    world.Topology.Edges[checked((int)location.Ordinal-1)].IncidentCellIds.All(disclosed.Contains):
                    disclosed.Contains(new StrategicCellId(location.Ordinal));
                var expected=scoped.Where(p=>Visible(p.Key.A)&&Visible(p.Key.B)).ToArray();
                Assert.Equal(expected.Length,map.TradeSegments.Count);
                foreach(var segment in map.TradeSegments)
                {
                    var key=SuefTradeTraversal.Canonical(segment.A.Location,segment.B.Location,segment.Kind);
                    Assert.Equal(new BigInteger(scoped[key]),segment.CargoMicro);
                    Assert.True(Visible(key.A)&&Visible(key.B));
                    Assert.True(segment.CargoMicro>0);
                }
                Assert.Equal(map.TradeSegments.ToArray(),chart.ProjectProvincial(publication,owner,1L).TradeSegments.ToArray());
                segments+=map.TradeSegments.Count;
                Assert.Equal(read.OpeningHash,new CanonicalWorldStateHasher().Compute(publication.State));
            }
            Assert.Equal(publication.Finance.GrossScaled,gross);
            Assert.Equal(publication.Finance.FreightScaled,freight);
            Console.WriteLine($"GA_PROVINCE_PLAYER04_TRADE turn={publication.State.Revision} segments={segments} actual=true scoped=true replay=true");
        }
        Assert.Throws<ArgumentException>(()=>hybrid.ReadPlayer(new CivilizationId(999UL)));
        ISuefCivilianPlayerSession player=new SuefProvincePlayerSession(hybrid,worker.Owner);
        Assert.Equal(new SuefCivilianSessionCapabilities(false,false,false),player.Capabilities);
        var beforeView=player.Read();var beforeMap=player.Map(1L);
        Assert.Same(beforeView,player.Read());Assert.Same(beforeMap,player.Map(1L));
        var foreign=hybrid.State.Workers.Workers.First(w=>w.Owner!=worker.Owner);
        Assert.Empty(player.MoveChoices(foreign.Id));
        Assert.Empty(player.ConstructionChoices(foreign.Id));
        Assert.Empty(player.ElectricalChoices(foreign.Id));
        Assert.Null(player.ElectricalSite(foreign.Id));
        var foreignMove=new SuefFounderStep(foreign.Owner,foreign.Id,foreign.TacticalTileId!.Value,origin);
        Assert.Throws<ArgumentException>(()=>player.Submit(hybrid.Hash,new[]{foreignMove}));
        Assert.Throws<ArgumentException>(()=>player.Submit(hybrid.Hash,new[]{new SuefFounderStep(worker.Owner,foreign.Id,origin,target)}));
        Assert.Throws<NotSupportedException>(()=>player.ReviewGeography(1L));
        Assert.Throws<NotSupportedException>(()=>player.ConversionChoices(worker.Id));
        Assert.Throws<NotSupportedException>(()=>player.Submit(hybrid.Hash,Array.Empty<SuefFounderStep>(),
            conversion:new SuefTileConversionNomination(origin,worker.Occupation.GetValueOrDefault(),worker.Commodity)));
        Assert.Same(beforeView,player.Read());Assert.Same(beforeMap,player.Map(1L));
        var afterView=player.Submit(hybrid.Hash,Array.Empty<SuefFounderStep>());
        Assert.Equal(nextHybrid.Hash,afterView.OpeningHash);
        Assert.Equal(nextHybrid.State.Revision,afterView.Snapshot.Turn);
        Assert.Same(afterView,player.Read());
        var afterMap=player.Map(1L);
        Assert.NotSame(beforeMap,afterMap);Assert.Equal(afterView.Snapshot.Turn,afterMap.Turn);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(hybrid.Hash,Array.Empty<SuefFounderStep>()));
        Assert.Same(afterView,player.Read());Assert.Same(afterMap,player.Map(1L));
        Assert.Equal(hybrid.Hash,new CanonicalWorldStateHasher().Compute(hybrid.State));
        SuefRecomposedRuntimeExplorationTests.AssertLocalChoices(hybrid.Fork());
        SuefRecomposedRuntimeExplorationTests.AssertLocalChoices(nextHybrid.Fork());
        SuefRecomposedRuntimeExplorationTests.AssertLocalChoices(provincialCarry.Fork());
        Assert.Empty(new SuefProvincePlayerSession(provincialCarry,worker.Owner).MoveChoices(worker.Id));
        Console.WriteLine("GA_PROVINCE_PLAYER02_SESSION stale_rejected=true foreign_rejected=true map_cache=true replay=true");
        Console.WriteLine("GA_PROVINCE_PLAYER01 scoped=true actual_sales=true map=true replay=true");
        Console.WriteLine($"GA_PROVINCE_ECON07F2_MOVE completed_or_pending={provincial.State.EdgeTravels.Pending.Count} carried={provincialCarry.State.EdgeTravels.Pending.Count} next_pending={carriedNext.State.EdgeTravels.Pending.Count} replay=true own_state=true");
        Assert.Same(genesis,source.Current);
        Assert.False(source.Current.Treasury.IsInitialized);Assert.Empty(source.AcceptedSteps);
        Console.WriteLine($"GA_FAULT_PUBLICATION revision={first.State.Revision} credits={first.Close.Economic.Result.Market.TreasuryCreditScaled} diets={first.Nutrition.Records.Count} carried={carry.State.EdgeTravels.Pending.Count}");
    }

    [Fact]
    public void CalibratedExactCivilianPublicationCreditsActualWorkerMarketAndContinuesDeterministically()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        long prepBytes=GC.GetAllocatedBytesForCurrentThread();
        long prepStart=System.Diagnostics.Stopwatch.GetTimestamp();
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();
        Console.WriteLine($"GA_ADAPTIVE_STARTUP seed=104729 physical=48 calibrated=true prepare_us={(long)System.Diagnostics.Stopwatch.GetElapsedTime(prepStart).TotalMicroseconds} thread_alloc_bytes={GC.GetAllocatedBytesForCurrentThread()-prepBytes} sample=1");
        var genesis=source.Current;
        var policy=rules.Cycle with {ExactCivilianMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var commands=Array.Empty<SuefFounderStep>();
        var conventional=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,rules.Cycle);
        var first=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,policy);
        Assert.True(first.Close.Economic.Policy.ExactCivilianMarket);
        Assert.False(conventional.Close.Economic.Policy.ExactCivilianMarket);
        Assert.Equal(conventional.Close.Economic.Result.Accounting.Lines.ToArray(),first.Close.Economic.Result.Accounting.Lines.ToArray());
        Assert.Equal(conventional.Close.Economic.Result.Accounting.Accounts.ToArray(),first.Close.Economic.Result.Accounting.Accounts.ToArray());
        Assert.NotEqual(conventional.State.SuefEconomicCloseDigest,first.State.SuefEconomicCloseDigest);
        Assert.NotEqual(conventional.Hash,first.Hash);
        var second=first.Advance(commands);
        var replay=first.Advance(commands);
        var legacySecond=conventional.Advance(commands);
        void SamePublication(SuefRecomposedFirstPublication expected,SuefRecomposedFirstPublication actual)
        {
            Assert.Equal(expected.Hash,actual.Hash);
            Assert.Equal(expected.Close.Economic.Result.Accounting.Lines.ToArray(),actual.Close.Economic.Result.Accounting.Lines.ToArray());
        }
        IEnumerable<FoundationLogisticsResourceQuote> Quotes(SuefRecomposedFirstPublication publication)
            =>publication.Close.Economic.Result.NextAquaticHistory.Quotes;
        SuefAdaptivePerformanceAudit.Run("workers_legacy_first",
            ()=>SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,rules.Cycle),
            x=>SamePublication(conventional,x),Quotes);
        SuefAdaptivePerformanceAudit.Run("workers_exact_first",
            ()=>SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,policy),
            x=>SamePublication(first,x),Quotes);
        SuefAdaptivePerformanceAudit.Run("workers_legacy_second",()=>conventional.Advance(commands),
            x=>SamePublication(legacySecond,x),Quotes);
        SuefAdaptivePerformanceAudit.Run("workers_exact_second",()=>first.Advance(commands),
            x=>SamePublication(second,x),Quotes);
        Assert.Equal(legacySecond.Close.Economic.Result.Accounting.Lines.ToArray(),second.Close.Economic.Result.Accounting.Lines.ToArray());
        Assert.Equal(second.Hash,replay.Hash);
        Assert.Equal(second.State.SuefEconomicCloseDigest,replay.State.SuefEconomicCloseDigest);
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(first.Fork().Current));
        Assert.Same(genesis,source.Current);
        Assert.False(genesis.Treasury.IsInitialized);
        foreach(var close in new[]{first,second,replay})
        {
            var result=close.Close.Economic.Result;
            Assert.True(close.Close.Economic.Policy.ExactCivilianMarket);
            Assert.Equal(close.State.Revision,close.Close.Economic.Ordinal);
            Assert.Equal(close.State.Revision,close.State.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(close.Close.Physical.Calendar.TotalProductionMicro,result.Market.SoldGoodsMicro);
            Assert.True(result.Market.SoldGoodsMicro>0);
            Assert.All(result.Market.Sales,s=>Assert.NotNull(s.ExactAutonomyRoute));
            Assert.All(result.Market.Sales,s=>Assert.Null(s.AutonomyRoute));
            Assert.Equal(result.Market.GrossScaled,result.Market.FreightScaled+result.Market.TreasuryCreditScaled);
            Assert.Equal(consumers.Binding,close.Close.Economic.History.RecomposedBinding);
            Assert.NotNull(close.Nutrition);
        }
        Assert.Equal(2UL,second.State.Revision);
        foreach(var owner in config.Roster.Civilizations)
        {
            Assert.Equal(first.Close.Credits[owner],first.State.Treasury.Get(owner).CashScaled);
            Assert.Equal(first.Close.Credits[owner]+second.Close.Credits[owner],second.State.Treasury.Get(owner).CashScaled);
        }
        Assert.Equal(second.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            replay.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Throws<ArgumentException>(()=>SuefRecomposedEconomicClose.Evaluate(first.Fork(),commands,time,
            provider,rules.Settlement,rules.Cycle,first));
        // Persist an actual nonempty accepted batch after the two
        // stationary turns; reconstruct from trusted genesis, not a cash
        // snapshot or imported congestion history.
        var mover=second.State.Workers.Workers.First(w=>second.ReadPlayerMoveChoices(w.Owner,w.Id).Count!=0);
        var move=new SuefFounderStep(mover.Owner,mover.Id,mover.TacticalTileId!.Value,
            second.ReadPlayerMoveChoices(mover.Owner,mover.Id)[0]);
        var third=second.Advance(new[]{move});
        Assert.NotNull(third.ReplayTail);
        Assert.Single(third.ReplayTail!.Orders.Moves);
        Assert.Equal(second.Hash,third.ReplayTail.Before);
        string file=Path.Combine(Path.GetTempPath(),"ga-exact-civilian-"+Guid.NewGuid().ToString("N")+".replay");
        try
        {
            SuefExactCivilianReplayArchive.Save(file,third);
            var independent=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
            var loaded=SuefExactCivilianReplayArchive.Load(file,independent,time,provider,rules.Settlement,policy);
            Assert.Equal(third.Hash,loaded.Hash);
            Assert.Equal(third.State.SuefEconomicCloseDigest,loaded.State.SuefEconomicCloseDigest);
            Assert.Equal(third.State.Treasury.Accounts.ToArray(),loaded.State.Treasury.Accounts.ToArray());
            Assert.Equal(third.Close.Economic.Result.Accounting.Lines.ToArray(),loaded.Close.Economic.Result.Accounting.Lines.ToArray());
            Assert.Equal(third.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                loaded.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            Assert.Equal(third.Close.Economic.History.Profiles.ToArray(),loaded.Close.Economic.History.Profiles.ToArray());
            Assert.Equal(third.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                loaded.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            Assert.Equal(0UL,independent.Current.Revision);
            Assert.False(independent.Current.Treasury.IsInitialized);
            using var roundtrip=new MemoryStream();
            SuefExactCivilianReplayArchive.Write(roundtrip,loaded);
            var bytes=File.ReadAllBytes(file);
            Assert.Equal(bytes,roundtrip.ToArray());
            var fourth=third.Advance(commands);var continued=loaded.Advance(commands);
            Assert.Equal(fourth.Hash,continued.Hash);
            Assert.Equal(4UL,continued.State.Revision);
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Write(new MemoryStream(),conventional));
            Assert.Throws<ArgumentException>(()=>SuefExactCivilianReplayArchive.Read(new MemoryStream(bytes),independent,time,provider,rules.Settlement,rules.Cycle));
            var corrupt=bytes.ToArray();corrupt[24]^=0x80; // genesis digest
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(new MemoryStream(corrupt),independent,time,provider,rules.Settlement,policy));
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(new MemoryStream(bytes[..12]),independent,time,provider,rules.Settlement,policy));
            // Final accepted hash is checked after actual re-execution.
            corrupt=bytes.ToArray();corrupt[^1]^=1;
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(new MemoryStream(corrupt),independent,time,provider,rules.Settlement,policy));
            Console.WriteLine($"GA_EXACT_CIVILIAN_REPLAY turns={loaded.State.Revision} bytes={bytes.Length} continued={continued.State.Revision} moved=true canonical=true tamper_rejected=true");
        }
        finally{if(File.Exists(file))File.Delete(file);}

        Console.WriteLine($"GA_EXACT_CIVILIAN_PUBLICATION revision={second.State.Revision} first_goods={first.Close.Economic.Result.Market.SoldGoodsMicro} second_goods={second.Close.Economic.Result.Market.SoldGoodsMicro} remote={first.Close.Economic.Result.Market.RemoteGoodsMicro+second.Close.Economic.Result.Market.RemoteGoodsMicro} first_credit={first.Close.Economic.Result.Market.TreasuryCreditScaled} second_credit={second.Close.Economic.Result.Market.TreasuryCreditScaled} replay=true parity=true");
    }


    [Theory]
    [InlineData(104729UL,35,SuefPlanetMorphologyLab.Model.CurrentParent,3,5,false,false)]
    [InlineData(65537UL,35,SuefPlanetMorphologyLab.Model.IslandChains,3,5,false,false)]
    [InlineData(20261223UL,40,SuefPlanetMorphologyLab.Model.EllipticalMultiscale,12,20,false,false)]
    [InlineData(104729UL,35,SuefPlanetMorphologyLab.Model.CurrentParent,3,5,true,false)]
    [InlineData(104729UL,35,SuefPlanetMorphologyLab.Model.CurrentParent,3,5,true,true)]
    [InlineData(20261223UL,40,SuefPlanetMorphologyLab.Model.EllipticalMultiscale,12,20,true,true)]
    public void ActualWorkerShoreMarketsExerciseExactAquaticPublicationAndReplay(
        ulong seed,int landTarget,SuefPlanetMorphologyLab.Model model,int leftWorkers,int rightWorkers,bool exposedFixture,bool crossWater)
    {
        // Detached larger census: real land and natural crop quotes,
        // existing demand, nutrition, taxes, and prior-work port rules.
        // Do not import routes, capital, money, knowledge or market lots.
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=landTarget},model);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var provider=consumers.CreateCalendarProvider();
        var primary=provider.Primary;
        var approachAudit=new SuefAquaticApproachAudit(consumers,seed,model);
        var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        Assert.Equal(2,owners.Length);
        var owner=owners[0];
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        IReadOnlyList<StrategicCellId> Adjacent(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds;
        bool Land(StrategicCellId id)=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
        var crops=world.Topology.Cells.Where(c=>Land(c.Id)).ToDictionary(c=>c.Id,c=>
            primary.Crops.Values.Select(item=>(Item:item,Output:primary.Quote(Tile(c.Id),PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput))
                .Where(q=>q.Output>0).OrderByDescending(q=>q.Output).ThenBy(q=>q.Item.Value).ToArray());
        bool LandConnected(StrategicCellId a,StrategicCellId b,StrategicCellId? additionalBank=null)
        {
            var known=Adjacent(a).Append(a).Concat(Adjacent(b)).Append(b)
                .Concat(additionalBank is { } extra?Adjacent(extra).Append(extra):Enumerable.Empty<StrategicCellId>())
                .Where(Land).ToHashSet();
            var seen=new HashSet<StrategicCellId>{a};var queue=new Queue<StrategicCellId>();queue.Enqueue(a);
            while(queue.TryDequeue(out var at))
                foreach(var next in Adjacent(at))
                    if(known.Contains(next)&&seen.Add(next))queue.Enqueue(next);
            return seen.Contains(b);
        }
        // The original mixed-voyage regression was selected by the
        // pre-water-limit ranking. Keep its geographical fixture stable
        // across the new economic law; all worker quantities, prices,
        // allocations and assertions below still use the LIVE provider.
        // Do not pick a new route by observing the market outcome.
        bool historicalVoyage=!exposedFixture&&seed==104729UL;
        ulong HistoricalRank(StrategicCellId at,CommodityId item)
        {
            int i=checked((int)at.Value-1);
            var t=world.Geography.Tiles[i];var soil=world.Soil[i];
            var id=primary.Crops.Single(p=>p.Value==item).Key;
            var score=AgriculturalSuitability.Evaluate(id,new AgriculturalNode(
                checked((int)t.TemperatureRaw),checked((int)soil.EffectiveMoistureRaw),0,true));
            ulong natural=(ulong)((UInt128)primary.References.CropYieldMicro*(uint)score/AgriculturalSuitability.Scale);
            ulong thermal=FoundationLandClimateResponse.LimitAgriculturalOutput(natural,t.TemperatureRaw);
            return (ulong)((UInt128)thermal*(uint)(SuefGeometricProductiveArea.Scale-world.SlopeLossMicro[i])/SuefGeometricProductiveArea.Scale);
        }
        // Choose productive opposite shores of one actual open water tile.
        // Disconnected revealed land prevents a cheaper ground-only
        // shortcut. Selection depends only on physical geography/yields,
        // never on the subsequent exact market result.
        var candidates=(from water in world.WaterGeometry.Tiles.Values.Where(t=>t.Open)
            from a in Adjacent(water.Cell).Where(Land)
            from b in Adjacent(water.Cell).Where(Land)
            where a.Value<b.Value&&crops[a].Length>0&&crops[b].Length>0
                && !LandConnected(a,b)
            let left=crops[a][0]
            from right in crops[b].Where(q=>q.Item!=left.Item).Take(1)
            select (Water:water.Cell,Left:a,Right:b,LeftCrop:left,RightCrop:right))
            .OrderByDescending(p=>historicalVoyage?
                Math.Min(HistoricalRank(p.Left,p.LeftCrop.Item),HistoricalRank(p.Right,p.RightCrop.Item)):
                Math.Min(p.LeftCrop.Output,p.RightCrop.Output))
            .ThenBy(p=>p.Water.Value).ThenBy(p=>p.Left.Value).ThenBy(p=>p.Right.Value).ToArray();
        Assert.NotEmpty(candidates);
        var pair=candidates[0];
        StrategicEdgeId? targetRiver=null;
        StrategicCellId? supportBank=null;
        StrategicCellId? targetExit=null;
        if(exposedFixture)
        {
            // Select only from real, resolved exposed mouths with a
            // naturally connected coast, distinct crops and knowledge
            // supplied by ordinary founder observation. Do not select
            // by route price, subsequent sales or fabricated access.
            var natural=consumers.CreateAquaticAdmission().WaterFreight;
            var mouths=natural.ShorelineResources();
            bool KnownReach(StrategicEdgeId river,StrategicCellId bank,StrategicCellId shore,StrategicCellId? support)
            {
                var known=Adjacent(bank).Append(bank).Concat(Adjacent(shore)).Append(shore)
                    .Concat(support is { } other?Adjacent(other).Append(other):Enumerable.Empty<StrategicCellId>()).ToHashSet();
                var edge=world.Topology.Edges[checked((int)river.Value-1)];
                return edge.IncidentCellIds.All(known.Contains)&&edge.IncidentVertexIds.All(v=>
                    world.Topology.Vertices[checked((int)v.Value-1)].IncidentCellIds.All(known.Contains));
            }
            var exposed=(from row in mouths.OrderBy(p=>p.Key.River)
                let river=new StrategicEdgeId(row.Key.River)
                let water=new StrategicCellId(row.Key.Water)
                from bank in consumers.Aquatic.Banks.Where(b=>b.Edge==river)
                let a=bank.Cell
                let otherBank=world.Topology.Edges[checked((int)river.Value-1)].IncidentCellIds.Single(id=>id!=a)
                let support=crossWater?(StrategicCellId?)otherBank:null
                where support is null||crops[support.Value].Length>0
                from exit in (crossWater?Adjacent(water):new[]{water})
                where world.SurfaceAt(exit)==FoundationFineSurfaceKind.OpenWater
                from b in Adjacent(exit).Where(Land)
                where a!=b&&b!=support&&crops[a].Length>0&&crops[b].Length>0&&KnownReach(river,a,b,support)
                let port=natural.ReadNaturalPortContact(new(b,FoundationAquaticLocation.Sea(exit)))
                where port is not null
                let passage=crossWater?natural.Interior!.QuoteShoreline(water,exit,row.Value.NaturalContacts,row.Value.LimitingWidthPico):
                    natural.Interior!.QuoteBetweenShorelines(water,row.Value.NaturalContacts,
                        row.Value.LimitingWidthPico,port.Faces,port.WidthPico)
                where passage is not null&&passage.Channels.Any(ch=>ch.Faces.Count>1)
                let left=crops[a][0]
                from right in crops[b].Where(q=>q.Item!=left.Item).Take(1)
                select (River:river,Pair:(Water:water,Left:a,Right:b,LeftCrop:left,RightCrop:right),
                    Support:support,Exit:exit,Width:passage.WidthPico,GroundConnected:LandConnected(a,b,support)))
                .OrderBy(p=>p.GroundConnected)
                .ThenByDescending(p=>Math.Min(p.Pair.LeftCrop.Output,p.Pair.RightCrop.Output))
                .ThenBy(p=>p.River.Value).ThenBy(p=>p.Pair.Left.Value).ThenBy(p=>p.Pair.Right.Value).ToArray();
            Assert.NotEmpty(exposed);
            // Freeze the previously observed geography for the coupled
            // A/B holdout. It was selected by terrain and production,
            // not by forced routes or injected trade. The new gate must
            // still certify it; do not hide a regression by picking a
            // different settlement after changing the mouth model.
            var selected=crossWater&&seed==20261223UL?
                exposed.Single(p=>p.River.Value==20907UL&&p.Pair.Left.Value==6809UL&&
                    p.Pair.Right.Value==6812UL&&p.Exit.Value==7037UL):exposed[0];
            pair=selected.Pair;targetRiver=selected.River;
            supportBank=selected.Support;targetExit=selected.Exit;
            Console.WriteLine($"GA_EXPOSED_WORKER_GEOGRAPHY seed={seed} river={targetRiver.Value.Value} water={pair.Water.Value} bank={pair.Left.Value} shore={pair.Right.Value} width={selected.Width} left_output={pair.LeftCrop.Output} right_output={pair.RightCrop.Output} ground_connected={exposed[0].GroundConnected} candidates={exposed.Length} cross_water={crossWater} exit={targetExit.Value.Value} support={supportBank?.Value}");
        }
        StrategicCellId Region(StrategicCellId at)=>donor.Boards.OrderBy(p=>p.Key.Value).First(p=>p.Value.Contains(at)).Key;
        var workers=new List<PhysicalWorkerRuntimeRecord>();
        void Add(CivilizationId civilization,StrategicCellId at,CommodityId item,ulong output,int count)
        {
            for(int i=0;i<count;i++)
                workers.Add(new(new PhysicalWorkerId((ulong)workers.Count+1),civilization,Region(at),item,output,
                    PhysicalWorkerActivity.Producing,1_000_000U,Tile(at),PhysicalWorkerOccupation.Agriculture));
        }
        Add(owner,pair.Left,pair.LeftCrop.Item,pair.LeftCrop.Output,leftWorkers);
        Add(owner,pair.Right,pair.RightCrop.Item,pair.RightCrop.Output,rightWorkers);
        if(supportBank is { } supporting)
        {
            var crop=crops[supporting][0];
            Add(owner,supporting,crop.Item,crop.Output,1);
        }
        // The existing candidate factory requires at least two civilizations.
        // Place the second's real agricultural worker outside both shore
        // observation rings, with a disjoint ring of its own.
        var shoreKnowledge=Adjacent(pair.Left).Append(pair.Left)
            .Concat(Adjacent(pair.Right)).Append(pair.Right)
            .Concat(supportBank is { } extraBank?Adjacent(extraBank).Append(extraBank):Enumerable.Empty<StrategicCellId>())
            .ToHashSet();
        var isolated=crops.Where(p=>p.Value.Length>0&&!shoreKnowledge.Contains(p.Key)&&
                !Adjacent(p.Key).Any(shoreKnowledge.Contains))
            .OrderByDescending(p=>p.Value[0].Output).ThenBy(p=>p.Key.Value).First();
        Add(owners[1],isolated.Key,isolated.Value[0].Item,isolated.Value[0].Output,1);
        var placement=new SuefRecomposedFounderPlacement(consumers,new PhysicalWorkerRuntimeState(workers,true,true));
        var source=SuefNewGame.ComposeFaultExploration(consumers,placement,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var commands=Array.Empty<SuefFounderStep>();
        var exactPolicy=rules.Cycle with {ExactCivilianMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var legacy=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,rules.Cycle);
        var exact=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,exactPolicy);
        void Compare(SuefRecomposedFirstPublication a,SuefRecomposedFirstPublication b)
        {
            var x=a.Close.Economic.Result;var y=b.Close.Economic.Result;
            Assert.Equal(x.Accounting.Lines.ToArray(),y.Accounting.Lines.ToArray());
            Assert.Equal(x.Accounting.Accounts.ToArray(),y.Accounting.Accounts.ToArray());
            Assert.Equal(x.Market.SoldGoodsMicro,y.Market.SoldGoodsMicro);
            Assert.Equal(x.Market.RemoteGoodsMicro,y.Market.RemoteGoodsMicro);
            Assert.Equal(a.State.Treasury.Accounts.ToArray(),b.State.Treasury.Accounts.ToArray());
            Assert.Equal(y.Market.GrossScaled,y.Market.FreightScaled+y.Market.TreasuryCreditScaled);
            Assert.Equal(x.Market.MarketTotals.ToArray(),y.Market.MarketTotals.ToArray());
            Assert.Equal(x.NextAquaticHistory.Quotes.ToArray(),y.NextAquaticHistory.Quotes.ToArray());
            Assert.Equal(a.Nutrition!.Records.ToArray(),b.Nutrition!.Records.ToArray());
            Assert.Equal(y.Market.SoldGoodsMicro,b.Close.Physical.Calendar.TotalProductionMicro);
            Assert.All(y.Market.Sales,s=>Assert.NotNull(s.ExactAutonomyRoute));
        }
        Compare(legacy,exact);
        if(!exposedFixture||(!supportBank.HasValue&&!LandConnected(pair.Left,pair.Right)))
            Assert.Equal(0UL,exact.Close.Economic.Result.Market.RemoteGoodsMicro);
        // Read the actual subsequent opening without altering knowledge,
        // activity or lagged history. Separate admission failures from
        // economic allocation if the positive-trade gate fails.
        var capture=provider.Logistics.CaptureCalendarEnding(exact.Fork(),exact);
        var restored=capture.Shared.Restore(exact.Close.Economic.History);
        var opening=capture.Shared.FreezeExact(capture.Land,exactPolicy.ReferenceAutonomyHalfEdges,
            exactPolicy.AutonomyLaw,restored,exactPolicy.PenaltyMicro);
        var seller=opening.Sellers[owner];
        var route=seller.FindKnownRoutes(seller.CreateSearch(),pair.Left,new[]{pair.Right})[pair.Right];
        Console.WriteLine($"GA_WORKER_AQUATIC_OPENING seed={seed} model={model} owner={owner.Value} isolated={isolated.Key.Value} ports={seller.Graph.Links.Count(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess)} route={route is not null} cost_half_micro={route?.Cost.Exact}");
        Assert.NotNull(route);
        var legacyNext=legacy.Advance(commands);
        var next=exact.Advance(commands);
        Compare(legacyNext,next);
        ulong ReadTrade(SuefRecomposedFirstPublication publication)
        {
            var result=publication.Close.Economic.Result;
            var market=result.Market;
            var aquatic=market.Sales.Where(s=>s.Source!=s.Destination&&
                s.Route.Links.Any(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess)).ToArray();
            ulong aquaticGoods=aquatic.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
            if(!exposedFixture)Assert.Equal(market.RemoteGoodsMicro,aquaticGoods);
            else Assert.True(aquaticGoods<=market.RemoteGoodsMicro);
            var quotes=result.NextAquaticHistory.Quotes;
            var loaded=quotes.Where(q=>q.ObservedCargoMicro>0).ToArray();
            Console.WriteLine($"GA_WORKER_AQUATIC_HOLDOUT seed={seed} model={model} land={landTarget} turn={publication.State.Revision} workers={workers.Count} left={pair.Left.Value} right={pair.Right.Value} water={pair.Water.Value} remote={market.RemoteGoodsMicro} aquatic_goods={aquaticGoods} sales={market.Sales.Count} sold={market.SoldGoodsMicro} gross={market.GrossScaled} freight={market.FreightScaled} treasury={market.TreasuryCreditScaled} loaded_resources={loaded.Length} surcharged={quotes.Count(q=>q.HasSurcharge)} wide={quotes.Count(q=>q.RequiresWideRate)}");
            foreach(var group in loaded.GroupBy(q=>q.Profile.Resource.Kind))
            {
                var peak=group.OrderByDescending(q=>q.ObservedCargoMicro).First();
                Console.WriteLine($"GA_WORKER_AQUATIC_LOAD seed={seed} model={model} turn={publication.State.Revision} kind={group.Key} resources={group.Count()} peak_load={peak.ObservedCargoMicro} peak_reference_ceil={peak.Profile.NaturalReferenceCargoMicro} exact_capacity={peak.Profile.FractionalReference?.Numerator}/{peak.Profile.FractionalReference?.Denominator} forward_surcharge={peak.ForwardExact.Exact} reverse_surcharge={peak.ReverseExact.Exact}");
            }
            int usedMouths=approachAudit.Trace(publication);
            if(!exposedFixture&&seed==104729UL&&publication.State.Revision==3)
                Assert.True(usedMouths>0,"Preserve the observed worker-derived mixed river/open-water voyage.");
            return aquaticGoods;
        }
        ulong secondGoods=ReadTrade(next);
        // Preserve the original positive-trade regression. In a new
        // holdout an economically rejected voyage is a valid observation,
        // not a reason to alter the physical or monetary law.
        if(!exposedFixture&&seed==104729UL)Assert.True(secondGoods>0);
        Assert.Equal(next.Hash,exact.Advance(commands).Hash);
        var legacyThird=legacyNext.Advance(commands);
        var third=next.Advance(commands);
        Compare(legacyThird,third);
        _=ReadTrade(third);
        Assert.Equal(third.Hash,next.Advance(commands).Hash);

        // Fully coupled private branch from genuine genesis: the native
        // calendars above are comparison only, never fed into this arm.
        if(!exposedFixture&&seed==104729UL||crossWater&&seed==20261223UL)
        {
            var provincialPolicy=exactPolicy with {ExperimentalShorelineMarket=true};
            // Untimed A/B diagnosis of the first-turn block. Same
            // physical inputs, prices law, rights and route search.
            var firstPhysical=exact.Close.Physical;
            var firstCapture=firstPhysical.CaptureRecomposedSettlementLogistics(provider.Logistics);
            var firstOpening=firstCapture.Shared.ForShorelineShadow().FreezeExact(firstCapture.Land,
                provincialPolicy.ReferenceAutonomyHalfEdges,provincialPolicy.AutonomyLaw,null,provincialPolicy.PenaltyMicro);
            var firstIndex=donor.Boards.OrderBy(p=>p.Key.Value).SelectMany(p=>p.Value.Select(t=>(Tile:t,Province:p.Key)))
                .GroupBy(p=>p.Tile).ToDictionary(g=>g.Key,g=>g.First().Province);
            var firstPrepared=SuefProvinceMixedPreparation.Prepare(1UL,firstPhysical.Market,
                t=>firstIndex[t.FineStrategicCellId],firstOpening,4096);
            var firstTaxes=rules.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
            IReadOnlyList<SuefProvinceMarketQuote>? originalQuotes=null;
            var original= SuefProvinceSharedMarket.Clear(1UL,firstPrepared.Ground.AccessQuotes,firstPrepared.Shared.Pools,
                firstPrepared.Ground.PoolAccess,firstPrepared.Network,provincialPolicy.Cargo,firstTaxes,
                q=>originalQuotes=q,boundedCapacity:true);
            var nettedQuotes=firstPrepared.Ground.CompileNettedLocalQuotes(firstPrepared.Local,firstPrepared.Shared);
            var candidate=SuefProvinceSharedMarket.Clear(1UL,firstPrepared.Ground.AccessQuotes,firstPrepared.Shared.Pools,
                firstPrepared.Ground.PoolAccess,firstPrepared.Network,provincialPolicy.Cargo,firstTaxes,
                boundedCapacity:true,nettedLocalQuotes:nettedQuotes);
            var guarded=SuefProvinceSharedMarket.Clear(1UL,firstPrepared.Ground.AccessQuotes,firstPrepared.Shared.Pools,
                firstPrepared.Ground.PoolAccess,firstPrepared.Network,provincialPolicy.Cargo,firstTaxes,
                boundedCapacity:true,nettedLocalQuotes:nettedQuotes,protectZeroCostCapacity:true);
            var originalIndex=originalQuotes!.ToDictionary(q=>(q.Source,q.Target));
            var nettedIndex=nettedQuotes.ToDictionary(q=>(q.Source,q.Target));
            var demandIndex=firstPrepared.Shared.Pools.ToDictionary(q=>q.Key,q=>q.DemandMicro);
            foreach(var blocked in original.Market.Supply.Where(b=>b.UnsoldMicro>0UL))
            {
                var revised=candidate.Market.Supply.Single(b=>b.Source==blocked.Source);
                var mass=provincialPolicy.Cargo.CargoMicro(blocked.Source.Commodity,1_000_000UL);
                ulong Cap(SuefProvinceMarketQuote q)=>FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    demandIndex[q.Target],new BigInteger(mass)*(q.PhysicalHalfMicro+q.TariffHalfMicro),firstTaxes[q.Source.Domain.Owner],2U);
                foreach(var q in originalQuotes!.Where(q=>q.Source==blocked.Source))
                {
                    var net=nettedIndex.GetValueOrDefault((q.Source,q.Target),q);
                    var accepted=original.Market.Receipts.Where(r=>r.Target==q.Target).ToArray();
                    ulong locked=accepted.Select(r=>Cap(originalIndex[(r.Source,r.Target)])).DefaultIfEmpty(ulong.MaxValue).Min();
                    Console.WriteLine($"GA_PROVINCE_ECON07F1_LOCK seed={seed} pool={q.Target.Province.Value}/{q.Target.Ordinal} item={q.Target.Commodity.Value} effective_cap={locked} contributors={accepted.Length} zero_quote={q.PhysicalHalfMicro.IsZero&&q.TariffHalfMicro.IsZero}");
                    foreach(var r in accepted.Where(r=>Cap(originalIndex[(r.Source,r.Target)])==locked))
                        Console.WriteLine($"GA_PROVINCE_ECON07F1_LOCK_SOURCE seed={seed} pool={q.Target.Province.Value}/{q.Target.Ordinal} owner={r.Source.Domain.Owner.Value} province={r.Source.Domain.Province.Value} domain={r.Source.Domain.Ordinal} goods={r.GoodsMicro} cap={locked}");
                    Console.WriteLine($"GA_PROVINCE_ECON07F1_BLOCK_QUOTE seed={seed} owner={blocked.Source.Domain.Owner.Value} province={blocked.Source.Domain.Province.Value} domain={blocked.Source.Domain.Ordinal} item={blocked.Source.Commodity.Value} target={q.Target.Province.Value}/{q.Target.Ordinal} original_rate={q.PhysicalHalfMicro+q.TariffHalfMicro} netted_rate={net.PhysicalHalfMicro+net.TariffHalfMicro} original_cap={Cap(q)} netted_cap={Cap(net)} original_delivered={original.Market.Prices.Single(p=>p.Pool==q.Target).ReceivedMicro} candidate_delivered={candidate.Market.Prices.Single(p=>p.Pool==q.Target).ReceivedMicro}");
                }
                Console.WriteLine($"GA_PROVINCE_ECON07F1_BLOCK_GROUP seed={seed} owner={blocked.Source.Domain.Owner.Value} province={blocked.Source.Domain.Province.Value} domain={blocked.Source.Domain.Ordinal} item={blocked.Source.Commodity.Value} produced={blocked.ProducedMicro} original_unsold={blocked.UnsoldMicro} netted_unsold={revised.UnsoldMicro} native_self={exact.Close.Economic.Result.Market.Sales.Where(s=>s.Source==s.Destination&&new SuefProvinceSupplyKey(firstPrepared.Local.DomainOf(s.Seller,s.Source),s.Commodity)==blocked.Source).Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro))}");
            }
            Console.WriteLine($"GA_PROVINCE_ECON07F1_NETTING seed={seed} original_unsold={original.Market.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro))} netted_unsold={candidate.Market.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro))} local_quotes={nettedQuotes.Count} same_searches={original.CoarseSearches==candidate.CoarseSearches}");
            Assert.Equal(original.CoarseSearches,candidate.CoarseSearches);
            Assert.Equal(original.CoarseSearches,guarded.CoarseSearches);
            Console.WriteLine($"GA_PROVINCE_ECON07F1_GUARDED seed={seed} unsold={guarded.Market.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro))} same_searches=true");
            var coupledProvince=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,provincialPolicy,4096);
            Assert.Equal(coupledProvince.Hash,SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,provincialPolicy,4096).Hash);
            for(ulong turn=1;turn<=6;turn++)
            {
                Assert.Equal(turn,coupledProvince.State.Revision);
                Assert.Equal(turn,coupledProvince.Finance.Cycle);
                Assert.Equal(turn,coupledProvince.State.HumanEfficiency!.SourceCycle);
                Assert.Equal(coupledProvince.Consequences.Consumption.Nutrition!.Records.ToArray(),
                    coupledProvince.State.HumanEfficiency.Records.ToArray());
                Assert.Equal(coupledProvince.Finance.GrossScaled-coupledProvince.Finance.FreightScaled,
                    coupledProvince.Consequences.Credits.Values.Aggregate(BigInteger.Zero,(sum,v)=>sum+v));
                Assert.Equal(genesis.Workers.Workers.Count,coupledProvince.State.Workers.Workers.Count);
                Console.WriteLine($"GA_PROVINCE_ECON07F1_COUPLED seed={seed} cycle={turn} water_goods={coupledProvince.WaterGoods} gross={coupledProvince.Finance.GrossScaled} freight={coupledProvince.Finance.FreightScaled} hash={coupledProvince.Hash} own_state=true");
                if(turn==6)break;
                var advanced=coupledProvince.Advance();
                Assert.Equal(advanced.Hash,coupledProvince.Advance().Hash);
                Assert.Equal(turn,coupledProvince.State.Revision);
                coupledProvince=advanced;
            }
            Assert.Same(genesis,source.Current);
        }

        // Fixed-input A/B: use the very same verified worker calendar,
        // revealed territory, actual prior work and economic policy.
        // The shadow is deliberately NOT published; its history alone
        // advances, so nutrition/production remain matched to control.
        var taxes=rules.Settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        SuefAquaticResourceScope.Shared.Checkpoint? shadowCheckpoint=null;
        int observedFractionalCandidates=0;
        // Extend only the proven realized fractional-market fixture.
        // The other five scenarios retain their original three turns.
        bool laggedFixture=crossWater&&seed==20261223UL;
        var closes=new List<(SuefRecomposedFirstPublication Current,SuefRecomposedFirstPublication? Prior)>
            {(exact,null),(next,exact),(third,next)};
        var lastControl=third;
        if(laggedFixture)
            for(int turn=4;turn<=6;turn++)
            {
                var continued=lastControl.Advance(commands);
                Assert.Equal(continued.Hash,lastControl.Advance(commands).Hash);
                closes.Add((continued,lastControl));
                lastControl=continued;
            }
        var realizedPassages=new List<(CivilizationId Seller,SuefShorelineTransit.Receipt Receipt)>();
        ProvincialMemory? provincialMemory=null;
        foreach(var (publication,previous) in closes)
        {
            var physical=publication.Close.Physical;
            var actual=physical.CaptureRecomposedSettlementLogistics(provider.Logistics,previous);
            var shadow=actual.Shared.ForShorelineShadow();
            Assert.Throws<ArgumentException>(()=>shadow.RequireCyclePolicy(exactPolicy));
            var priorShadow=shadowCheckpoint is null?null:shadow.Restore(shadowCheckpoint);
            var openingShadow=shadow.FreezeExact(actual.Land,exactPolicy.ReferenceAutonomyHalfEdges,
                exactPolicy.AutonomyLaw,priorShadow,exactPolicy.PenaltyMicro);
            var unpricedControl=actual.Shared.FreezeExact(actual.Land,exactPolicy.ReferenceAutonomyHalfEdges,exactPolicy.AutonomyLaw);
            foreach(var sellerId in owners)
            {
                var controlGraph=unpricedControl.Sellers[sellerId].Graph;
                var shadowGraph=openingShadow.Sellers[sellerId].Graph;
                Assert.Equal(controlGraph.Locations.ToArray(),shadowGraph.Locations.ToArray());
                Assert.Equal(controlGraph.Links.Select(l=>(l.A,l.B,l.Kind,l.PortAccess,l.InventoryEdge,l.InfrastructureOwner,l.SellerTariffHalfMicro)).ToArray(),
                    shadowGraph.Links.Select(l=>(l.A,l.B,l.Kind,l.PortAccess,l.InventoryEdge,l.InfrastructureOwner,l.SellerTariffHalfMicro)).ToArray());
                Assert.Equal(controlGraph.Seller,shadowGraph.Seller);
            }
            if(!exposedFixture&&seed==104729UL&&publication.State.Revision==3UL)
            {
                // Prior shadow rejected this actual control-market
                // voyage merely because it was already wet at the
                // junction, rather than an exposed river continuation.
                var directRiver=new StrategicEdgeId(67920);
                var receivingWater=new StrategicCellId(22609);
                var exitingWater=new StrategicCellId(22637);
                var freight=consumers.CreateAquaticAdmission().WaterFreight;
                var contact=freight.ReadDirectWetRiverContact(directRiver,receivingWater);
                Assert.NotNull(contact);
                Assert.Equal(2,contact.NaturalContacts.Count);
                Assert.All(contact.NaturalContacts.Values,w=>Assert.Equal(contact.LimitingWidthPico,w));
                var directPassage=freight.Interior!.QuoteShoreline(receivingWater,exitingWater,
                    contact.NaturalContacts,contact.LimitingWidthPico);
                Assert.NotNull(directPassage);
                var riverLocation=FoundationMixedLocation.Water(FoundationAquaticLocation.River(directRiver));
                var receivingLocation=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(receivingWater));
                var exitingLocation=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(exitingWater));
                var directService=openingShadow.Sellers[owner];
                var directLink=Assert.Single(directService.Graph.Links,l=>
                    (l.A==riverLocation&&l.B==receivingLocation)||(l.B==riverLocation&&l.A==receivingLocation));
                Assert.Equal(FoundationMaritimeAutonomyPreview.DistanceScale,directService.MeasureSea(directLink).Distance);
                Assert.Equal(directService.SeaReference,directService.MeasureSea(directLink).FreeHalfMicro);
                Assert.True(directService.Shoreline!.Allows(riverLocation,receivingLocation,exitingLocation));
                Assert.True(directService.Shoreline.Allows(exitingLocation,receivingLocation,riverLocation));
                Console.WriteLine($"GA_DIRECT_WET_WORKER_PASSAGE seed={seed} river={directRiver.Value} water={receivingWater.Value} exit={exitingWater.Value} source_width={contact.LimitingWidthPico} corridor_width={directPassage.WidthPico} channels={directPassage.Channels.Count}");
            }
            // Reprice the actual turn-three passage in subsequent openings
            // even if the market chooses to avoid it. Recompute the native
            // width-weighted quote independently from the restored rows.
            if(laggedFixture&&publication.State.Revision>=4UL)
            {
                Assert.NotEmpty(realizedPassages);
                Assert.NotNull(shadowCheckpoint);
                var restoredSurcharges=shadowCheckpoint.ReadExactSurcharges();
                var naturalFreight=consumers.CreateAquaticAdmission().WaterFreight;
                var resolvedMouths=naturalFreight.ShorelineResources();
                var oceanBook=naturalFreight.Interior!;
                foreach(var witness in realizedPassages)
                {
                    var passage=witness.Receipt;
                    SuefPreparedAquaticFreight.NaturalRiverContact Contact(StrategicEdgeId river)
                    {
                        if(resolvedMouths.TryGetValue((river.Value,passage.Through.Value),out var resource))
                            return new(resource.LimitingWidthPico,resource.NaturalContacts);
                        return naturalFreight.ReadDirectWetRiverContact(river,passage.Through)
                            ??throw new InvalidOperationException("Missing realized natural contact.");
                    }
                    var sourceContact=Contact(passage.River);
                    SuefMouthReceivingWater.Certificate? certificate;
                    FoundationMixedLocation otherNode;
                    if(passage.OtherRiver is { } otherRiver)
                    {
                        var destinationContact=Contact(otherRiver);
                        certificate=oceanBook.QuoteBetweenShorelines(passage.Through,
                            sourceContact.NaturalContacts,sourceContact.LimitingWidthPico,
                            destinationContact.NaturalContacts,destinationContact.LimitingWidthPico);
                        otherNode=FoundationMixedLocation.Water(FoundationAquaticLocation.River(otherRiver));
                    }
                    else if(passage.OtherLand is { } otherLand)
                    {
                        var destinationContact=naturalFreight.ReadNaturalPortContact(new(otherLand,
                            FoundationAquaticLocation.Sea(passage.Through)))!;
                        certificate=oceanBook.QuoteBetweenShorelines(passage.Through,
                            sourceContact.NaturalContacts,sourceContact.LimitingWidthPico,
                            destinationContact.Faces,destinationContact.WidthPico);
                        otherNode=FoundationMixedLocation.Ground(otherLand);
                    }
                    else
                    {
                        certificate=oceanBook.QuoteShoreline(passage.Through,passage.Other,
                            sourceContact.NaturalContacts,sourceContact.LimitingWidthPico);
                        otherNode=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(passage.Other));
                    }
                    Assert.NotNull(certificate);
                    Assert.Equal(passage.Allocation.WidthPico,certificate.WidthPico);
                    System.Numerics.BigInteger weightedWork=0;
                    int activeSeams=0;
                    var seenSeams=new HashSet<FoundationLogisticsResourceKey>();
                    foreach(var channel in certificate.Channels)
                    {
                        System.Numerics.BigInteger channelWork=0;
                        for(int faceIndex=1;faceIndex<channel.Faces.Count;faceIndex++)
                        {
                            var key=SuefInteriorWaterTransit.Resource(SuefInteriorWaterTransit.SeamKey.Of(
                                passage.Through,channel.Faces[faceIndex-1],channel.Faces[faceIndex]));
                            var row=restoredSurcharges.GetValueOrDefault(key);
                            Assert.Equal(row.Forward,row.Reverse);
                            channelWork+=row.Forward.Exact;
                            if(row.Forward.Exact.Sign>0&&seenSeams.Add(key))activeSeams++;
                        }
                        weightedWork+=channelWork*channel.WidthQuanta;
                    }
                    var expected=FoundationWideMoney.From((weightedWork+certificate.WidthPico/2)/certificate.WidthPico);
                    var fromNode=FoundationMixedLocation.Water(FoundationAquaticLocation.River(passage.River));
                    var throughNode=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(passage.Through));
                    var service=openingShadow.Sellers[witness.Seller];
                    Assert.True(service.Shoreline!.Allows(fromNode,throughNode,otherNode));
                    Assert.True(service.Shoreline.Allows(otherNode,throughNode,fromNode));
                    Assert.Equal(expected,service.Shoreline.Price(fromNode,throughNode,otherNode));
                    Assert.Equal(expected,service.Shoreline.Price(otherNode,throughNode,fromNode));
                    Console.WriteLine($"GA_REALIZED_SHORELINE_LAG seed={seed} turn={publication.State.Revision} original_sale={passage.DeliveryOrdinal} river={passage.River.Value} water={passage.Through.Value} original_cargo={passage.Allocation.CargoMicro} active_seams={activeSeams} restored_ocean_surcharge={expected.Exact}");
                }
            }
            SuefEconomicCloseResult EvaluateShadow(SuefAquaticResourceScope.Shared.ExactOpening opened)=>
                SuefEconomicClose.EvaluateExact(opened,physical.Market,exactPolicy.Cargo,taxes,owners,
                    physical.Calendar.TotalProductionMicro,exactPolicy.CongestionRelaxation,exactPolicy.LearningRelaxation);
            var shadowClose=EvaluateShadow(openingShadow);
            var shadowMarket=shadowClose.Market;
            Assert.Equal(physical.Calendar.TotalProductionMicro,shadowMarket.SoldGoodsMicro);
            Assert.Equal(shadowMarket.GrossScaled,shadowMarket.FreightScaled+shadowMarket.TreasuryCreditScaled);
            Assert.All(shadowMarket.Sales,s=>Assert.NotNull(s.ExactAutonomyRoute));
            var replayPrior=shadowCheckpoint is null?null:shadow.Restore(shadowCheckpoint);
            var replayOpening=shadow.FreezeExact(actual.Land,exactPolicy.ReferenceAutonomyHalfEdges,
                exactPolicy.AutonomyLaw,replayPrior,exactPolicy.PenaltyMicro);
            var repeat=EvaluateShadow(replayOpening);
            Assert.Equal(shadowClose.Accounting.Lines.ToArray(),repeat.Accounting.Lines.ToArray());
            Assert.Equal(shadowClose.Accounting.Accounts.ToArray(),repeat.Accounting.Accounts.ToArray());
            Assert.Equal(shadowClose.NextAquaticHistory.Quotes.ToArray(),repeat.NextAquaticHistory.Quotes.ToArray());
            var nextMemory=shadowClose.NextAquaticHistory.CaptureCheckpoint();
            Assert.Equal(nextMemory.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                repeat.NextAquaticHistory.CaptureCheckpoint().ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            Assert.Throws<ArgumentException>(()=>actual.Shared.Restore(nextMemory));
            // Count actual allocated fractional mouth sales, not merely
            // the existence of candidate links in the opening.
            var fractionalSales=shadowMarket.Sales.Where(s=>s.ExactAutonomyRoute!.Steps.Any(step=>
                step.Link is { } l&&FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B)&&
                step.SeaDistance>0&&step.SeaDistance<step.SeaDistanceScale)).ToArray();
            ulong fractionalCargo=fractionalSales.Aggregate(0UL,(sum,s)=>checked(sum+exactPolicy.Cargo.CargoMicro(s.Commodity,s.GoodsMicro)));
            int candidateLinks=openingShadow.Sellers.Values.Sum(s=>s.Graph.Links.Count(l=>
                l.Kind==FoundationMixedFreightLinkKind.Aquatic&&s.MeasureSea(l).Distance>0&&
                s.MeasureSea(l).Distance<s.SeaDistanceScale));
            var wholeSeaMouthSales=shadowMarket.Sales.Where(s=>s.ExactAutonomyRoute!.Steps.Any(step=>
                step.Link is { } l&&FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B)&&
                step.SeaDistance==step.SeaDistanceScale)).ToArray();
            ulong wholeSeaMouthCargo=wholeSeaMouthSales.Aggregate(0UL,(sum,s)=>checked(sum+exactPolicy.Cargo.CargoMicro(s.Commodity,s.GoodsMicro)));
            Console.WriteLine($"GA_DIRECT_WET_WORKER_MARKET seed={seed} turn={publication.State.Revision} whole_sea_mouth_sales={wholeSeaMouthSales.Length} whole_sea_mouth_cargo={wholeSeaMouthCargo}");
            observedFractionalCandidates=checked(observedFractionalCandidates+candidateLinks);
            if(exposedFixture)
            {
                var exposedService=openingShadow.Sellers[owner];
                var riverNode=FoundationMixedLocation.Water(FoundationAquaticLocation.River(targetRiver!.Value));
                var waterNode=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(pair.Water));
                var targetLink=Assert.Single(exposedService.Graph.Links,l=>
                    (l.A==riverNode&&l.B==waterNode)||(l.B==riverNode&&l.A==waterNode));
                var measure=exposedService.MeasureSea(targetLink);
                Assert.InRange(measure.Distance,1UL,exposedService.SeaDistanceScale-1);
                if(crossWater)
                {
                    var exitNode=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(targetExit!.Value));
                    Assert.True(exposedService.Shoreline!.Allows(riverNode,waterNode,exitNode));
                    Assert.True(exposedService.Shoreline.Allows(exitNode,waterNode,riverNode));
                }
                var forward=exposedService.FindKnownRoutes(exposedService.CreateSearch(),pair.Left,new[]{pair.Right})[pair.Right];
                var reverse=exposedService.FindKnownRoutes(exposedService.CreateSearch(),pair.Right,new[]{pair.Left})[pair.Left];
                bool Fractional(FoundationExactAutonomySearchResult? route)=>route is not null&&route.Steps.Any(s=>
                    s.SeaDistance>0&&s.SeaDistance<s.SeaDistanceScale&&s.Link is { } l&&
                    FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B));
                foreach(var sale in fractionalSales)
                {
                    var routeWitness=sale.ExactAutonomyRoute!;
                    var evidence=new FoundationExactAutonomyDeliveryEvidence(sale.Ordinal,sale.Commodity,
                        exactPolicy.Cargo.CargoMicro(sale.Commodity,sale.GoodsMicro),exactPolicy.Cargo.CargoUnitCode,
                        FoundationMixedLocation.Ground(sale.Source.FineStrategicCellId),
                        FoundationMixedLocation.Ground(sale.Destination.FineStrategicCellId),routeWitness);
                    var receipt=FoundationMixedRouteAuditor.AuditSuefExact(openingShadow.Sellers[sale.Seller],
                        exactPolicy.Cargo.CargoUnitCode,new[]{evidence});
                    foreach(var transit in receipt.ShorelineTransits)
                    {
                        if(laggedFixture&&publication.State.Revision==3UL)
                            realizedPassages.Add((sale.Seller,transit));
                        Console.WriteLine($"GA_EXPOSED_WORKER_SEAMS seed={seed} cross_water={crossWater} turn={publication.State.Revision} sale={sale.Ordinal} river={transit.River.Value} water={transit.Through.Value} cargo={transit.Allocation.CargoMicro} width={transit.Allocation.WidthPico} seams={transit.Allocation.OceanLoads.Count}");
                    }
                }
                Console.WriteLine($"GA_EXPOSED_WORKER_OPENING seed={seed} cross_water={crossWater} turn={publication.State.Revision} river={targetRiver.Value.Value} sea_fraction={measure.Distance}/{exposedService.SeaDistanceScale} forward_cost={forward?.Cost.Exact} reverse_cost={reverse?.Cost.Exact} forward_fractional={Fractional(forward)} reverse_fractional={Fractional(reverse)} fractional_sales={fractionalSales.Length} fractional_cargo={fractionalCargo}");
            }
            var controlMarket=publication.Close.Economic.Result.Market;
            // Real worker holdouts, with the calibrated native graph
            // and the same lagged shadow rates. No synthetic commodity,
            // port admission, route, or lower freight coefficient.
            if((!exposedFixture&&seed==104729UL&&publication.State.Revision==3UL)||
                (laggedFixture&&publication.State.Revision is 3UL or 6UL))
            {
                var provinceIndex=donor.Boards.OrderBy(p=>p.Key.Value)
                    .SelectMany(p=>p.Value.Select(t=>(Tile:t,Province:p.Key)))
                    .GroupBy(p=>p.Tile).ToDictionary(g=>g.Key,g=>g.First().Province);
                var result=VerifyMixedProvincialOpening(publication,previous,provider,rules.Settlement,openingShadow,
                    t=>provinceIndex[t.FineStrategicCellId],shadowMarket,seed,exactPolicy);
                Assert.NotNull(result);
                if(laggedFixture&&publication.State.Revision==3UL)provincialMemory=result;
            }
            if(laggedFixture&&publication.State.Revision>=4UL)
            {
                Assert.NotNull(provincialMemory);
                var index=donor.Boards.OrderBy(p=>p.Key.Value)
                    .SelectMany(p=>p.Value.Select(t=>(Tile:t,Province:p.Key)))
                    .GroupBy(p=>p.Tile).ToDictionary(g=>g.Key,g=>g.First().Province);
                var ownPrior=shadow.Restore(provincialMemory.Logistics);
                var ownOpening=shadow.FreezeExact(actual.Land,exactPolicy.ReferenceAutonomyHalfEdges,
                    exactPolicy.AutonomyLaw,ownPrior,exactPolicy.PenaltyMicro);
                provincialMemory=VerifyMixedProvincialOpening(publication,previous,provider,rules.Settlement,ownOpening,
                    t=>index[t.FineStrategicCellId],shadowMarket,seed,exactPolicy,provincialMemory.Consumption);
                Assert.NotNull(provincialMemory);
            }
            Console.WriteLine($"GA_SHORELINE_WORKER_SHADOW seed={seed} turn={publication.State.Revision} candidates={candidateLinks} fractional_sales={fractionalSales.Length} fractional_cargo={fractionalCargo} control_remote={controlMarket.RemoteGoodsMicro} shadow_remote={shadowMarket.RemoteGoodsMicro} control_freight={controlMarket.FreightScaled} shadow_freight={shadowMarket.FreightScaled} control_treasury={controlMarket.TreasuryCreditScaled} shadow_treasury={shadowMarket.TreasuryCreditScaled} loaded_seams={shadowClose.NextAquaticHistory.Quotes.Count(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam&&q.ObservedCargoMicro>0)} replay=true");
            if(publication.State.Revision==1)
            {
                Assert.Equal(controlMarket.RemoteGoodsMicro,shadowMarket.RemoteGoodsMicro);
                Assert.Equal(publication.Close.Economic.Result.Accounting.Lines.ToArray(),shadowClose.Accounting.Lines.ToArray());
            }
            if(laggedFixture)
            {
                // Log actual finite resource reference scales and observed
                // directional surcharge, not hypothetical max-flow cargo.
                foreach(var quote in shadowClose.NextAquaticHistory.Quotes.Where(q=>
                    q.Profile.Resource.Kind is FoundationLogisticsResourceKind.InteriorWaterSeam or FoundationLogisticsResourceKind.RiverHalfReach
                    &&(q.ObservedCargoMicro>0||q.HasSurcharge)))
                    Console.WriteLine($"GA_REALIZED_SHORELINE_CALIBRATION seed={seed} turn={publication.State.Revision} kind={quote.Profile.Resource.Kind} primary={quote.Profile.Resource.Primary} secondary={quote.Profile.Resource.Secondary} cargo={quote.ObservedCargoMicro} capacity={quote.Profile.FractionalReference?.Numerator}/{quote.Profile.FractionalReference?.Denominator} free_forward={quote.Profile.ForwardFreeHalfMicro} free_reverse={quote.Profile.ReverseFreeHalfMicro} surcharge_forward={quote.ForwardExact.Exact} surcharge_reverse={quote.ReverseExact.Exact} wide={quote.RequiresWideRate}");
                if(publication.State.Revision==3UL)
                {
                    // Old exact cargo and seam counts belonged to the
                    // superseded incision model. Keep a real market
                    // witness and exact lagged replay, not its old balance.
                    Assert.NotEmpty(fractionalSales);
                    Assert.True(fractionalCargo>0);
                    Assert.Contains(shadowClose.NextAquaticHistory.Quotes,q=>
                        q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam&&q.ObservedCargoMicro>0);
                    Assert.NotEmpty(realizedPassages);
                }
            }
            shadowCheckpoint=nextMemory;
        }
        if(exposedFixture)Assert.True(observedFractionalCandidates>0,"The selected real exposed mouth must occur in the verified graph.");

        if(laggedFixture)
        {
            // Separate private, genuinely coupled branch: production,
            // nutrition, treasury and prior work all advance from its own
            // accepted closing state, not from fixed control inputs.
            var coupledPolicy=exactPolicy with {ExperimentalShorelineMarket=true};
            Assert.Throws<ArgumentException>(()=>(rules.Cycle with
                {ExactCivilianMarket=false,ExperimentalShorelineMarket=true}).RequireValid());
            var coupled=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,coupledPolicy);
            SuefRecomposedFirstPublication? previousCoupled=null;
            int realizedSales=0;
            for(int turn=1;turn<=6;turn++)
            {
                var baseline=closes[turn-1].Current;
                var result=coupled.Close.Economic.Result;
                Assert.Equal((ulong)turn,coupled.State.Revision);
                Assert.Equal(coupledPolicy,coupled.Close.Economic.Policy);
                Assert.True(coupled.Close.Economic.History.ShorelineResources);
                Assert.Same(previousCoupled?.State??genesis,coupled.Close.Physical.Beginning);
                Assert.Equal(coupled.Close.Physical.Calendar.TotalProductionMicro,result.Market.SoldGoodsMicro);
                Assert.Equal(result.Market.GrossScaled,result.Market.FreightScaled+result.Market.TreasuryCreditScaled);
                Assert.Equal(result.Market.TreasuryCreditScaled,coupled.Close.Credits.Values.Aggregate(BigInteger.Zero,(sum,m)=>sum+m));
                Assert.NotNull(coupled.Nutrition);
                Assert.Equal((ulong)turn,coupled.State.HumanEfficiency!.SourceCycle);
                Assert.Equal(coupled.Nutrition.Records.ToArray(),coupled.State.HumanEfficiency.Records.ToArray());
                var actualFractional=result.Market.Sales.Where(s=>s.ExactAutonomyRoute!.Steps.Any(step=>
                    step.Link is { } link&&FoundationUniversalUseConsolidationPreview.Mouth(link.A,link.B)&&
                    step.SeaDistance>0&&step.SeaDistance<step.SeaDistanceScale)).ToArray();
                realizedSales+=actualFractional.Length;
                ulong actualCargo=actualFractional.Aggregate(0UL,(sum,s)=>checked(sum+
                    coupledPolicy.Cargo.CargoMicro(s.Commodity,s.GoodsMicro)));
                if(turn<=2)
                {
                    Assert.Equal(baseline.Close.Economic.Result.Accounting.Lines.ToArray(),result.Accounting.Lines.ToArray());
                    Assert.Equal(baseline.Nutrition!.Records.ToArray(),coupled.Nutrition.Records.ToArray());
                }
                if(turn==1)Assert.NotEqual(baseline.Hash,coupled.Hash); // distinct evidence domain, even before first trade
                if(turn==4)
                {
                    // Same natural geometry and commands, each branch's
                    // own actual preceding state. Compare warmed costs;
                    // results may differ, deterministic replay may not.
                    var coupledThird=previousCoupled!;
                    var coupledHash=coupled.Hash;
                    SuefAdaptivePerformanceAudit.Run("shoreline_coupled_fourth",()=>coupledThird.Advance(commands),
                        x=>Assert.Equal(coupledHash,x.Hash),x=>x.Close.Economic.Result.NextAquaticHistory.Quotes);
                    var ordinaryThird=closes[2].Current;
                    SuefAdaptivePerformanceAudit.Run("shoreline_control_fourth",()=>ordinaryThird.Advance(commands),
                        x=>Assert.Equal(baseline.Hash,x.Hash),x=>x.Close.Economic.Result.NextAquaticHistory.Quotes);
                }
                Console.WriteLine($"GA_COUPLED_SHORELINE seed={seed} turn={turn} fractional_sales={actualFractional.Length} fractional_cargo={actualCargo} production={result.Market.SoldGoodsMicro} control_production={baseline.Close.Economic.Result.Market.SoldGoodsMicro} remote={result.Market.RemoteGoodsMicro} freight={result.Market.FreightScaled} treasury={result.Market.TreasuryCreditScaled} cash={coupled.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.CashScaled)} nutrition_equal={baseline.Nutrition!.Records.SequenceEqual(coupled.Nutrition.Records)} loaded_seams={result.NextAquaticHistory.Quotes.Count(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam&&q.ObservedCargoMicro>0)}");
                if(turn<6)
                {
                    previousCoupled=coupled;
                    coupled=coupled.Advance(commands);
                    Assert.Equal(coupled.Hash,previousCoupled.Advance(commands).Hash);
                }
            }
            Assert.True(realizedSales>0,"Exercise actual fractional sales in the coupled branch.");
            using var coupledArchive=new MemoryStream();
            SuefExactCivilianReplayArchive.Write(coupledArchive,coupled);
            coupledArchive.Position=0;
            var independentCoupled=SuefNewGame.ComposeFaultExploration(consumers,placement,config.Roster,rules.Nutrition);
            var restoredCoupled=SuefExactCivilianReplayArchive.Read(coupledArchive,independentCoupled,time,provider,rules.Settlement,coupledPolicy);
            Assert.Equal(coupled.Hash,restoredCoupled.Hash);
            Assert.Equal(coupled.State.Treasury.Accounts.ToArray(),restoredCoupled.State.Treasury.Accounts.ToArray());
            Assert.Equal(coupled.Nutrition!.Records.ToArray(),restoredCoupled.Nutrition!.Records.ToArray());
            Assert.Equal(coupled.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                restoredCoupled.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            Assert.Equal(coupled.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                restoredCoupled.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            coupledArchive.Position=0;
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(coupledArchive,independentCoupled,time,provider,rules.Settlement,exactPolicy));
            Assert.Same(genesis,source.Current);
        }
        if(leftWorkers==12&&!exposedFixture)
        {
            // Measure the same actual congested worker-derived opening,
            // not the previous synthetic sale lots or empty remote graph.
            SuefAdaptivePerformanceAudit.Run("worker_holdout_large_legacy_third",()=>legacyNext.Advance(commands),
                x=>Assert.Equal(legacyThird.Hash,x.Hash),x=>x.Close.Economic.Result.NextAquaticHistory.Quotes);
            SuefAdaptivePerformanceAudit.Run("worker_holdout_large_exact_third",()=>next.Advance(commands),
                x=>Assert.Equal(third.Hash,x.Hash),x=>x.Close.Economic.Result.NextAquaticHistory.Quotes);
        }
        using var archive=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(archive,lastControl);
        archive.Position=0;
        var independent=SuefNewGame.ComposeFaultExploration(consumers,placement,config.Roster,rules.Nutrition);
        var replay=SuefExactCivilianReplayArchive.Read(archive,independent,time,provider,rules.Settlement,exactPolicy);
        Assert.Equal(lastControl.Hash,replay.Hash);
        Assert.Equal(lastControl.State.Treasury.Accounts.ToArray(),replay.State.Treasury.Accounts.ToArray());
        Assert.Equal(lastControl.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            replay.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Equal(lastControl.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            replay.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Same(genesis,source.Current);
        Assert.False(genesis.Treasury.IsInitialized);
    }

    private sealed record ProvincialMemory(SuefAquaticResourceScope.Shared.Checkpoint Logistics,SuefProvinceConsumptionHistory Consumption);

    private static ProvincialMemory? VerifyMixedProvincialOpening(SuefRecomposedFirstPublication publication,
        SuefRecomposedFirstPublication? previous,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,
        SuefAquaticResourceScope.Shared.ExactOpening opening,
        Func<PhysicalTacticalTileId,StrategicCellId> provinceOf,FoundationRiverShadowArm fine,ulong seed,
        SuefEconomicCyclePolicy policy,SuefProvinceConsumptionHistory? ownConsumption=null)
    {
        var physical=publication.Close.Physical;
        ulong cycle=publication.State.Revision;
        var history=ownConsumption??(previous is null?null:SuefProvinceConsumptionHistory.Capture(previous));
        var start=System.Diagnostics.Stopwatch.StartNew();
        // Explicit small-fixture budget, not a runtime route cap.
        var prepared=SuefProvinceMixedPreparation.Prepare(cycle,physical.Market,provinceOf,opening,4096,history);
        var preparationUs=start.Elapsed.TotalMicroseconds;
        var taxes=settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
        SuefProvinceSharedMarketPlan Clear()=>SuefProvinceSharedMarket.Clear(cycle,prepared.Ground.AccessQuotes,
            prepared.Shared.Pools,prepared.Ground.PoolAccess,prepared.Network,settlement.Cargo,taxes,boundedCapacity:true);
        var plan=Clear();
        var repeated=Clear();
        Assert.Equal(plan.Market.Receipts.ToArray(),repeated.Market.Receipts.ToArray());
        Assert.Equal(plan.Market.Prices.ToArray(),repeated.Market.Prices.ToArray());
        Assert.Equal(prepared.RequestedWaterTargets,prepared.Batches.Sum(b=>(long)b.RequestedTargets));
        Assert.True(prepared.WaterSearches<=prepared.Aquatic.Gateways.Count);
        Assert.NotEmpty(prepared.Batches.SelectMany(b=>b.Quotes));
        var endpoints=SuefProvinceLocalEndpoints.Prepare(prepared.Local,prepared.Shared,physical.Market,
            plan.Market,settlement.Cargo,balanceReceipts:true);
        SuefProvinceGroundFlowAudit Audit()=>prepared.Ground.AuditMixedFlows(plan,endpoints,prepared.Aquatic,
            prepared.Batches,settlement.Cargo.CargoUnitCode);
        var flow=Audit();
        var replay=Audit();
        Assert.Equal(flow.Receipts.ToArray(),replay.Receipts.ToArray());
        Assert.Equal(flow.Resources.ToArray(),replay.Resources.ToArray());
        Assert.Equal(flow.Edges.ToArray(),replay.Edges.ToArray());
        Assert.Equal(flow.Sites.ToArray(),replay.Sites.ToArray());
        Assert.All(flow.Sites,row=>Assert.Equal((BigInteger)row.OriginCargo+row.IncomingCargo,
            (BigInteger)row.DestinationCargo+row.OutgoingCargo));
        ulong waterGoods=0,waterLegCargo=0;
        for(int j=0;j<plan.Market.Receipts.Count;j++)
        {
            int legs=plan.ReceiptRoutes[j].Route.Legs.Count(l=>l.Kind==SuefProvinceMixedLegKind.Water);
            if(legs==0)continue;
            waterGoods=checked(waterGoods+plan.Market.Receipts[j].GoodsMicro);
            waterLegCargo=checked(waterLegCargo+(ulong)legs*plan.Market.Receipts[j].CargoMicro);
        }
        Assert.Equal(waterLegCargo,flow.AquaticAudits.Aggregate(0UL,(sum,a)=>checked(sum+a.DeliveredCargoMicro)));
        ulong fineWater=fine.Sales.Where(s=>s.Route.Links.Any(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess))
            .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
        ulong unsold=plan.Market.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro));
        string status;
        ProvincialMemory? memory=null;
        try
        {
            var close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);
            Assert.Equal(0UL,unsold);
            var consequence=SuefProvinceConsequences.Read(physical,plan.Market,endpoints,close,provider,settlement.Demand);
            Assert.Equal(close.GrossScaled-close.FreightScaled,consequence.Credits.Values.Aggregate(BigInteger.Zero,(sum,v)=>sum+v));
            Assert.Equal(publication.State.Workers.Workers.Count,consequence.Consumption.Nutrition!.Records.Count);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var next=opening.Owner.NextProvincial(opening,flow,close,policy.CongestionRelaxation,policy.LearningRelaxation);
            var elapsed=clock.Elapsed.TotalMicroseconds;
            var repeat=opening.Owner.NextProvincial(opening,replay,close,policy.CongestionRelaxation,policy.LearningRelaxation);
            Assert.Equal(next.Quotes.ToArray(),repeat.Quotes.ToArray());
            Assert.Equal(next.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                repeat.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            var actualLoads=flow.Resources.ToDictionary(r=>r.Resource,r=>r.CargoMicro);
            var observedLoads=next.Quotes.Where(q=>q.ObservedCargoMicro>0).ToDictionary(q=>q.Profile.Resource,q=>q.ObservedCargoMicro);
            Assert.Equal(actualLoads.Count,observedLoads.Count);
            Assert.All(actualLoads,p=>Assert.Equal(p.Value,observedLoads[p.Key]));
            var checkpoint=next.CaptureCheckpoint();
            var restored=opening.Owner.Restore(checkpoint).CaptureCheckpoint();
            Assert.Equal(checkpoint.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                restored.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            Assert.Equal(checkpoint.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
                restored.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
            if(flow.Resources.Count>0)
                Assert.Throws<InvalidOperationException>(()=>opening.Owner.NextProvincial(opening,
                    flow with {Resources=Array.Empty<FoundationLogisticsResourceLoad>()},close,
                    policy.CongestionRelaxation,policy.LearningRelaxation));
            memory=new(checkpoint,close.Consumption);
            Console.WriteLine($"GA_PROVINCE_ECON07E10_MEMORY seed={seed} cycle={cycle} own_prior={ownConsumption is not null} loaded={observedLoads.Count} ground={flow.Edges.Count} water={flow.AquaticAudits.Count} surcharged={next.Quotes.Count(q=>q.HasSurcharge)} learning={next.Memory.Count} idle_prior={next.Quotes.Count(q=>q.ObservedCargoMicro==0UL&&q.HasSurcharge)} memory_us={elapsed:F0} exact_loads=true replay=true");
            status=waterGoods>0UL?"qualified_mixed":"qualified_ground_only";
        }
        catch(InvalidOperationException e) when(e.Message.StartsWith("Provincial close blocked:",StringComparison.Ordinal))
        {
            status=e.Message.Replace(' ','_');
        }
        Assert.Equal(publication.Hash,new CanonicalWorldStateHasher().Compute(publication.State));
        if(previous is not null)Assert.Equal(previous.Hash,new CanonicalWorldStateHasher().Compute(physical.Beginning));
        Console.WriteLine($"GA_PROVINCE_ECON07E9_MIXED seed={seed} cycle={cycle} gateways={prepared.Aquatic.Gateways.Count} ports={prepared.Aquatic.AdmittedPorts} water_targets={prepared.RequestedWaterTargets} water_searches={prepared.WaterSearches} water_quotes={prepared.Batches.Sum(b=>b.Quotes.Count)} local_searches={prepared.Ground.LocalSearches} coarse_searches={plan.CoarseSearches} fine_water_goods={fineWater} provincial_water_goods={waterGoods} water_leg_cargo={waterLegCargo} water_resources={flow.Resources.Count(r=>r.Resource.Kind!=FoundationLogisticsResourceKind.GroundCrossing)} seams={flow.Resources.Count(r=>r.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam)} unsold={unsold} negative={flow.Receipts.Count(r=>r.NetScaled.Sign<0)} prepare_us={preparationUs:F0} status={status}");
        return memory;
    }
}
