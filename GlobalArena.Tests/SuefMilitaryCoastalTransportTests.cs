using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryCoastalTransportTests
{
    [Fact]
    public void PortQualityDeterminesBoundedCompletedTransferDuration()
    {
        var p=new SuefMilitaryCoastalTransportPolicy(1000UL,250_000U);
        Assert.Throws<InvalidOperationException>(()=>p.DurationMicro(0UL));
        Assert.Throws<InvalidOperationException>(()=>p.DurationMicro(999UL));
        Assert.Equal(1_000_000UL,p.DurationMicro(1000UL));
        Assert.Equal(500_000UL,p.DurationMicro(2000UL));
        Assert.Equal(333_334UL,p.DurationMicro(3000UL));
        Assert.Equal(250_000UL,p.DurationMicro(ulong.MaxValue));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryCoastalTransportPolicy(0UL,250_000U));
    }

    [Fact]
    public void LoadedCoastalClockReusesQuarticLawAndLaggedFloorWithoutClamping()
    {
        var p=new SuefMilitaryCoastalTransportPolicy(1000UL,250_000U);
        var access=new FoundationLogisticsResourceProfile(new(FoundationLogisticsResourceKind.MaritimeAccess,1UL,2UL),
            100UL,100UL,1_000_000UL,1_000_000U);
        Assert.Equal(500_000UL,p.LoadedDurationMicro(4000UL,access,1_000_000UL,0UL));
        Assert.Equal(500_000UL,p.LoadedDurationMicro(4000UL,access,1_000_000UL,50UL));
        Assert.Equal(750_000UL,p.LoadedDurationMicro(4000UL,access,1_000_000UL,200UL));
        Assert.Equal(4_250_000UL,p.LoadedDurationMicro(4000UL,access,2_000_000UL,0UL));
    }

    [Fact]
    public void EmbarkedIntegrityTransitionPreservesFrozenLaunchIdentity()
    {
        var owner=new CivilizationId(1UL);
        var province=new StrategicCellId(1UL);
        var port=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        var water=new PhysicalTacticalTileId(port.FineGoldbergParameters,new StrategicCellId(2UL));
        var unit=new MilitaryUnitRuntimeState(new MilitaryUnitId(1UL),owner,province)
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=port,AcquisitionMoneyMicro=1UL};
        var embarked=unit.WithVerifiedPosition(water,province,new SuefMilitaryEmbarkation(port,1000UL));
        var damaged=embarked.WithVerifiedIntegrity(500_000UL,System.Numerics.BigInteger.Zero);
        Assert.Equal(embarked.Embarkation,damaged.Embarkation);
        Assert.True(MilitaryUnitRuntimeState.MatchesVerifiedLoss(embarked,damaged));
        Assert.False(MilitaryUnitRuntimeState.MatchesVerifiedLoss(unit,embarked));
        Assert.Equal(port,damaged.SupplyTile);
        var landed=damaged.WithVerifiedPosition(port,province);
        Assert.False(landed.IsEmbarked);
        Assert.Equal(500_000UL,landed.IntegrityMicro);
    }

    [Theory]
    [InlineData(false,false,false,false,false)]
    [InlineData(true,false,false,false,false)]
    [InlineData(true,true,false,false,false)]
    [InlineData(true,true,true,false,false)]
    [InlineData(true,true,true,true,false)]
    [InlineData(true,true,true,true,true)]
    public void KnownCoastalTransferRequiresOpeningPortAndReplaysWithoutVesselPurchase(bool navalEnabled,bool explorationEnabled,bool unbounded,bool sharedCoast,bool heavyCoast)
    {
        var template=sharedCoast?SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true):
            SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Logistics=sharedCoast?template.Rules.Logistics:config.Rules.Logistics,
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var surface=game.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(topology.Parameters,id);
        var crops=Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i)).ToArray();
        CommodityId? Crop(StrategicCellId id)=>crops.Where(c=>primary.Quote(Tile(id),PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput>2_000_000UL)
            .Select(c=>(CommodityId?)c).FirstOrDefault();
        bool Frontier(StrategicCellId n,StrategicCellId a,StrategicCellId b)
            =>n!=a && n!=b && !topology.Cells[checked((int)a.Value-1)].AdjacentCellIds.Contains(n) &&
                !topology.Cells[checked((int)b.Value-1)].AdjacentCellIds.Contains(n) &&
                surface.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(n);
        var coast=(from seaCell in topology.Cells
            let waterId=seaCell.Id
            where surface.SurfaceAt(waterId)==FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(waterId)
            from a in seaCell.AdjacentCellIds
            where surface.SurfaceAt(a)==FoundationFineSurfaceKind.Land
            from b in seaCell.AdjacentCellIds
            where a!=b && surface.SurfaceAt(b)==FoundationFineSurfaceKind.Land &&
                !topology.Cells[checked((int)a.Value-1)].AdjacentCellIds.Contains(b)
            from neighborWaterId in seaCell.AdjacentCellIds
            where surface.SurfaceAt(neighborWaterId)==FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(neighborWaterId) &&
                (topology.Cells[checked((int)a.Value-1)].AdjacentCellIds.Contains(neighborWaterId) ||
                 topology.Cells[checked((int)b.Value-1)].AdjacentCellIds.Contains(neighborWaterId))
            where !explorationEnabled || topology.Cells[checked((int)neighborWaterId.Value-1)].AdjacentCellIds.Any(n=>Frontier(n,a,b))
            let ac=Crop(a)
            let bc=Crop(b)
            where ac.HasValue && bc.HasValue
            select (Water:waterId,NextWater:neighborWaterId,Origin:a,Target:b,OriginCrop:ac!.Value,TargetCrop:bc!.Value)).First();
        var origin=Tile(coast.Origin);var target=Tile(coast.Target);
        StrategicCellId Province(PhysicalTacticalTileId tile)=>game.Geography.Boards.OrderBy(b=>b.Key.Value)
            .First(b=>b.Value.Contains(tile.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id,PhysicalTacticalTileId tile,CommodityId item)
            =>new(new PhysicalWorkerId(id),owner,Province(tile),item,primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput,
                PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,tile,PhysicalWorkerOccupation.Agriculture,tile);
        var workers=new[]{Worker(1,origin,coast.OriginCrop),Worker(2,origin,coast.OriginCrop),
            Worker(3,target,coast.TargetCrop)};
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition);
        var frontier=explorationEnabled?Tile(topology.Cells[checked((int)coast.NextWater.Value-1)].AdjacentCellIds
            .First(n=>Frontier(n,coast.Origin,coast.Target))):default;
        if(explorationEnabled)Assert.DoesNotContain(frontier,genesis.Current.SuefExploration!.KnownByOwner(owner));
        var edgeId=topology.Cells[checked((int)coast.Origin.Value-1)].IncidentEdgeIds
            .Single(id=>topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Contains(coast.Water));
        var edge=new PhysicalTacticalEdgeId(topology.Parameters,edgeId);
        Assert.True(genesis.IsKnownConstructionSite(owner,edge,origin));
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,topology.Parameters);
        var energy=new SuefElectricalPolicy(topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        var military=new SuefMilitaryUnitPolicy(new[]{new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
            new[]{new SuefMilitaryUnitNeed(coast.OriginCrop,500_000UL)},
            new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,10U),heavyCoast?1_500_000UL:1_000_000UL),
            new SuefMilitaryUnitDefinition(2U,SuefIndustrialFamily.Naval,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(coast.OriginCrop,500_000UL)},
                new SuefMilitaryTacticalProfile(SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.SurfaceNaval,20U,10U,1U,2U)),
            new SuefMilitaryUnitDefinition(3U,SuefIndustrialFamily.Naval,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(coast.OriginCrop,500_000UL)},
                new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Submarine,SuefMilitaryDomain.SurfaceNaval|SuefMilitaryDomain.Submarine,20U,10U,1U,2U)),
            new SuefMilitaryUnitDefinition(4U,SuefIndustrialFamily.Aeronautics,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(coast.OriginCrop,500_000UL)},
                new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Air,SuefMilitaryDomain.Air|SuefMilitaryDomain.Land,20U,10U,1U,3U))},
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),groundEffortUnitsPerTurn:1U,
            simultaneousGroundMovement:true,coastalTransport:new SuefMilitaryCoastalTransportPolicy(1UL,250_000U),persistentEmbarkation:true,
            combat:navalEnabled?new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true):null,
            simultaneousCombat:navalEnabled,groundRangeEnabled:navalEnabled,surfaceNavalEnabled:navalEnabled,submarineEnabled:navalEnabled,airEnabled:navalEnabled,
            detection:navalEnabled?new SuefMilitaryDetectionPolicy(new[]{3U}):null,militaryExploration:explorationEnabled,
            supply:explorationEnabled?new SuefMilitarySupplyPolicy(100_000U,200_000U,12U,12U):null,retainTemporaryTransport:explorationEnabled,
            environment:explorationEnabled?new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1000UL,0U,continuousGroundCapital:true,physicalGroundEffort:sharedCoast):null,
            multiStepGround:explorationEnabled,temporalGroundContacts:explorationEnabled,temporalFixedDomains:explorationEnabled,unifiedTemporalMovement:explorationEnabled,groundCapacity:unbounded?WarfareRuntimeState.UnboundedFriendlyCapacity:1);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,
            settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:energy,industrialWorkMoneyMicro:2UL,
            industrialMaintenance:maintenance,industrialEffects:effects,militaryUnits:military);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var moves=Array.Empty<SuefFounderStep>();
        session.Advance(moves);
        session.Advance(moves,industrialFunding:new[]{new SuefIndustrialFundingOrder(owner,origin,SuefIndustrialFamily.Infantry,2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL)});
        var acquired=session.Advance(moves,militaryPurchases:new[]{new SuefMilitaryPurchaseOrder(owner,origin,Province(origin),1U)});
        var unit=Assert.Single(acquired.State.Warfare.Units);
        var transfer=new SuefMilitaryMoveOrder(owner,unit.Id,origin,target);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryMoves:new[]{transfer}));
        Assert.Same(acquired.State,session.Current);
        var port=session.Advance(moves,funding:new[]{new SuefEdgeFundingOrder(owner,edge,heavyCoast?10UL:1000UL)},
            construction:new[]{new FoundationConstructionWorkerAssignment(workers[1].Id,1UL)});
        Assert.True(Assert.Single(port.State.Constructions.Projects).IsActivated);
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var replay=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        // Independent branch exercises actual water occupancy, stationary
        // supply, sailing, natural landing and replay of embarked hashes.
        archive.Position=0;
        var seaSession=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var water=Tile(coast.Water);var nextWater=Tile(coast.NextWater);
        var launchOrder=transfer with {Target=water};
        var launch=seaSession.Advance(moves,militaryMoves:new[]{launchOrder});
        if(sharedCoast)
        {
            Assert.True(provider.Policy.RiverLoadCongestion);
            var launchAccess=new FoundationAquaticBankAccess(origin.FineStrategicCellId,FoundationAquaticLocation.Sea(water.FineStrategicCellId));
            var landingAccess=new FoundationAquaticBankAccess(target.FineStrategicCellId,FoundationAquaticLocation.Sea(water.FineStrategicCellId));
            ulong VerifyAccess(SuefFirstEconomicPublication prior,SuefFirstEconomicPublication close,
                FoundationAquaticBankAccess access,bool embarking,ulong expectedCapital)
            {
                var traversal=Assert.Single(close.Witness.MilitaryCoastalTraversals);
                Assert.Equal(unit.Id,traversal.Unit);Assert.Equal(owner,traversal.Owner);
                Assert.Equal(access,traversal.Access);Assert.Equal(embarking,traversal.Embarking);
                Assert.Equal(military.TransportLoadFor(unit),traversal.CargoMicro);
                Assert.Empty(close.Witness.MilitaryGroundTraversals);
                var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                    access.Land.Value,access.Water.Ordinal);
                ulong commercial=close.Economic.Result.Market.RouteAudits.SelectMany(a=>a.Deliveries)
                    .Aggregate(0UL,(sum,d)=>checked(sum+d.CargoMicro*(ulong)(
                        d.Steps.Count(s=>s.PortAccess==access)+d.CoastalScales.Count(s=>s.Access==access))));
                var quote=Assert.Single(close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource);
                Assert.Equal(commercial+traversal.CargoMicro,quote.ObservedCargoMicro);
                if(expectedCapital==0UL)Assert.Equal(0UL,quote.Profile.ActivatedCapitalMoneyMicro);
                else Assert.True(quote.Profile.ActivatedCapitalMoneyMicro>0UL);
                var old=prior.Economic.Result.NextAquaticHistory.Quotes.SingleOrDefault(q=>q.Profile.Resource==resource);
                var expected=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(new[]{quote.Profile},
                    new[]{new FoundationLogisticsResourceLoad(resource,quote.ObservedCargoMicro)},rules.Cycle.CongestionRelaxation,
                    new[]{FoundationLogisticsResourceCongestionPreview.RebaseOpening(quote.Profile,old)}));
                Assert.Equal(expected,quote);
                var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
                uint residual=FoundationGroundUseConsolidationPreview.NextResidualShare(
                    prior.Economic.History.ReadResiduals().GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale),
                    quote.ObservedCargoMicro,quote.Profile.NaturalReferenceCargoMicro,rules.Cycle.LearningRelaxation);
                Assert.Equal(residual,close.Economic.History.ReadResiduals().GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale));
                return quote.ObservedCargoMicro;
            }
            var repeatLaunch=replay.Advance(moves,militaryMoves:new[]{launchOrder});
            Assert.Equal(launch.Hash,repeatLaunch.Hash);
            if(heavyCoast)
            {
                var cap=SuefMilitaryEnvironmentPolicy.OwnGroundCapital(port.State)
                    .GroupBy(p=>p.Key.Edge!.Value).ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,p)=>checked(sum+p.Value)));
                var profile=provider.MilitaryCoastalProfile(launchAccess,cap);
                ulong lagged=port.Economic.History.ReadSurcharges().GetValueOrDefault(profile.Resource).Forward;
                ulong duration=military.CoastalTransport!.LoadedDurationMicro(cap[edge],profile,military.TransportLoadFor(unit),lagged);
                Assert.True(duration>1_000_000UL);
                var journey=Assert.IsType<SuefMilitaryPendingGroundTravel>(Assert.Single(launch.State.Warfare.Units).PendingGroundTravel);
                Assert.Equal(duration,journey.OriginalDurationMicro);
                Assert.Equal(duration-1_000_000UL,journey.RemainingMicro);
                Assert.Equal(origin,Assert.Single(launch.State.Warfare.Units).TacticalTile!.Value);
                Console.WriteLine($"GA_COASTAL_FEEDBACK initial_duration={duration} remaining={journey.RemainingMicro} lagged={lagged}");
            }
            SuefFirstEconomicPublication Finish(SuefFirstEconomicPublication close,ref SuefFirstEconomicPublication prior)
            {
                int carried=0;
                while(Assert.Single(close.State.Warfare.Units).PendingGroundTravel is { } travel)
                {
                    Assert.True(++carried<20);
                    Assert.Empty(close.Witness.MilitaryCoastalTraversals);
                    Assert.True(travel.OriginalDurationMicro>travel.RemainingMicro);
                    Assert.Equal(travel.Target,Assert.Single(replay.Current.Warfare.Units).PendingGroundTravel!.Target);
                    prior=close;
                    close=seaSession.Advance(moves);
                    Assert.Equal(close.Hash,replay.Advance(moves).Hash);
                    var remaining=Assert.Single(close.State.Warfare.Units).PendingGroundTravel;
                    if(travel.RemainingMicro>1_000_000UL)
                    {
                        Assert.NotNull(remaining);
                        Assert.Equal(travel.OriginalDurationMicro,remaining!.OriginalDurationMicro);
                        Assert.Equal(travel.RemainingMicro-1_000_000UL,remaining.RemainingMicro);
                    }
                    else Assert.Null(remaining);
                }
                return close;
            }
            var launchPrior=port;
            launch=Finish(launch,ref launchPrior);
            var launchCargo=VerifyAccess(launchPrior,launch,launchAccess,true,1UL);
            var launchedPassenger=Assert.Single(launch.State.Warfare.Units);
            Assert.True(launchedPassenger.IsEmbarked);
            Assert.Equal(SuefMilitaryPosition.AtTile(water),launchedPassenger.Position!.Value);
            // Publication must fail closed until all river consumers have
            // migrated, rather than silently publishing a surrogate bank.
            var riverPosition=SuefMilitaryPosition.AtRiver(new PhysicalTacticalEdgeId(
                water.FineGoldbergParameters,new StrategicEdgeId(1UL)));
            var detachedRiver=launchedPassenger.WithVerifiedPhysicalPosition(riverPosition,
                launchedPassenger.StrategicCellId,launchedPassenger.Embarkation);
            Assert.Null(detachedRiver.TacticalTile);
            var blockedPublication=Assert.Throws<InvalidOperationException>(()=>launch.State.WithWarfare(
                new WarfareRuntimeState(new[]{detachedRiver})));
            Assert.Contains("River military positions require",blockedPublication.Message);
            var detachedJourney=launchedPassenger.WithVerifiedPendingPositionTravel(
                new SuefPendingPositionTravel(riverPosition,2_000_000UL,1_000_000UL));
            Assert.Throws<InvalidOperationException>(()=>launch.State.WithWarfare(
                new WarfareRuntimeState(new[]{detachedJourney})));
            // The new tagged nautical quote also reproduces the existing
            // clock on an actual native embarked unit in open water.
            var nauticalScout=new SuefMovementExplorationCandidate(surface,origin,surface.ResolveRiverCutoff(1L));
            var nauticalKnowledge=SuefRevealedTerritorySnapshot.EmptyFromScout(nauticalScout)
                .WithAdditionalKnownTiles(new[]{water,nextWater});
            var nauticalTiming=Assert.IsType<SuefNauticalLeg>(provider.QuoteMilitaryNauticalLeg(nauticalKnowledge,
                launchedPassenger,FoundationAquaticLocation.Sea(water.FineStrategicCellId),
                FoundationAquaticLocation.Sea(nextWater.FineStrategicCellId),launch.Economic.History.ReadSurcharges()));
            Assert.Equal(military.CoastalTransport!.DurationMicro(launchedPassenger.Embarkation!.LaunchCapitalMicro),
                nauticalTiming.DurationMicro);
            Assert.Equal(2UL*provider.Policy.SeaRate,nauticalTiming.FreeHalfMicro);
            Assert.Equal(nauticalTiming.FreeHalfMicro,nauticalTiming.EffectiveHalfMicro);
            Assert.Empty(nauticalTiming.RiverHalves);
            var quietCoast=seaSession.Advance(moves);
            Assert.Empty(quietCoast.Witness.MilitaryCoastalTraversals);
            Assert.Equal(quietCoast.Hash,replay.Advance(moves).Hash);
            var sailOrder=transfer with {Origin=water,Target=nextWater};
            var openSea=seaSession.Advance(moves,militaryMoves:new[]{sailOrder});
            Assert.Empty(openSea.Witness.MilitaryCoastalTraversals);
            Assert.Equal(openSea.Hash,replay.Advance(moves,militaryMoves:new[]{sailOrder}).Hash);
            var backOrder=sailOrder with {Origin=nextWater,Target=water};
            var beforeLanding=seaSession.Advance(moves,militaryMoves:new[]{backOrder});
            Assert.Empty(beforeLanding.Witness.MilitaryCoastalTraversals);
            Assert.Equal(beforeLanding.Hash,replay.Advance(moves,militaryMoves:new[]{backOrder}).Hash);
            var landingOrder=transfer with {Origin=water};
            var landing=seaSession.Advance(moves,militaryMoves:new[]{landingOrder});
            Assert.Equal(landing.Hash,replay.Advance(moves,militaryMoves:new[]{landingOrder}).Hash);
            if(heavyCoast)
            {
                var inFlight=Assert.Single(landing.State.Warfare.Units);
                Assert.True(inFlight.IsEmbarked);
                Assert.Equal(water,inFlight.TacticalTile!.Value);
                Assert.NotNull(inFlight.PendingGroundTravel);
            }
            var landingPrior=beforeLanding;
            landing=Finish(landing,ref landingPrior);
            Assert.Equal(target,Assert.Single(landing.State.Warfare.Units).TacticalTile!.Value);
            var landingCargo=VerifyAccess(landingPrior,landing,landingAccess,false,0UL);
            var reembarkOrder=landingOrder with {Origin=target,Target=water};
            var reembark=seaSession.Advance(moves,militaryMoves:new[]{reembarkOrder});
            Assert.Equal(reembark.Hash,replay.Advance(moves,militaryMoves:new[]{reembarkOrder}).Hash);
            var reembarkPrior=landing;
            reembark=Finish(reembark,ref reembarkPrior);
            VerifyAccess(reembarkPrior,reembark,landingAccess,true,0UL);
            Assert.True(Assert.Single(reembark.State.Warfare.Units).IsEmbarked);
            Console.WriteLine($"GA_SHARED_COASTAL_MOVEMENT launch={launchCargo} natural_landing={landingCargo} reembarked=1");
            return;
        }
        var passenger=Assert.Single(launch.State.Warfare.Units);
        Assert.True(passenger.IsEmbarked);
        Assert.Equal(water,passenger.TacticalTile!.Value);
        Assert.Equal(origin,passenger.SupplyTile);
        Assert.Equal(Province(origin),passenger.StrategicCellId);
        Assert.Equal(explorationEnabled?69U:66U,launch.Hash.FormatVersion);
        Assert.Empty(SuefMilitaryTerritorialControl.Read(launch.State));
        Assert.Equal(origin,Assert.Single(launch.Witness.MilitaryDemand).Node);
        Assert.Equal(500_000UL,Assert.Single(launch.Witness.MilitaryDemand).DemandMicro);
        var waiting=seaSession.Advance(moves);
        if(explorationEnabled)
        {
            var delivery=military.Supply!.Project(launch.State,game.Geography,military)[passenger.Id];
            Assert.Equal(origin,delivery.Anchor);
            Assert.Equal(909_090U,delivery.FractionMicro);
            var raw=Assert.Single(SuefSustainabilityPressure.ReadMaterials(waiting.Maintenance!.Buckets.SelectMany(b=>b.Shares)),
                m=>m.Asset.MilitaryUnit==passenger.Id);
            var delivered=Assert.Single(waiting.Sustainability!.Materials,m=>m.Asset.MilitaryUnit==passenger.Id);
            Assert.Equal(raw.DemandMicro,delivered.DemandMicro);
            Assert.Equal(raw.FulfilledNumerator*delivery.FractionMicro*delivered.Denominator,
                delivered.FulfilledNumerator*raw.Denominator*SuefMilitarySupplyPolicy.Scale);
        }
        Assert.Equal(passenger.Embarkation,Assert.Single(waiting.State.Warfare.Units).Embarkation);
        Assert.Equal(origin,Assert.Single(waiting.Witness.MilitaryDemand).Node);
        using var seaArchive=new MemoryStream();SuefEconomicReplayArchive.Write(seaArchive,seaSession);seaArchive.Position=0;
        var seaReplay=SuefEconomicReplayArchive.Read(seaArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(waiting.Hash,seaReplay.LatestAccepted!.Hash);
        var sail=transfer with {Origin=water,Target=nextWater};
        var sailed=seaSession.Advance(moves,militaryMoves:new[]{sail});
        Assert.Equal(sailed.Hash,seaReplay.Advance(moves,militaryMoves:new[]{sail}).Hash);
        Assert.Equal(nextWater,Assert.Single(sailed.State.Warfare.Units).TacticalTile!.Value);
        if(explorationEnabled)Assert.Equal(833_333U,military.Supply!.Project(sailed.State,game.Geography,military)[passenger.Id].FractionMicro);
        Assert.Equal(passenger.Embarkation,Assert.Single(sailed.State.Warfare.Units).Embarkation);
        Assert.Equal(origin,Assert.Single(sailed.Witness.MilitaryDemand).Node);
        if(explorationEnabled)
        {
            Assert.Contains(frontier,sailed.State.SuefExploration!.KnownByOwner(owner));
            Assert.DoesNotContain(frontier,sailed.State.SuefExploration.KnownByWorkers(owner));
            Assert.Contains(frontier,seaSession.VisibilityFor(owner).KnownByScouts);
            var explore=sail with {Origin=nextWater,Target=frontier};
            var advanced=seaSession.Advance(moves,militaryMoves:new[]{explore});
            Assert.Equal(advanced.Hash,seaReplay.Advance(moves,militaryMoves:new[]{explore}).Hash);
            Assert.Equal(frontier,Assert.Single(advanced.State.Warfare.Units).TacticalTile!.Value);
            var returnStep=explore with {Origin=frontier,Target=nextWater};
            Assert.Equal(seaSession.Advance(moves,militaryMoves:new[]{returnStep}).Hash,
                seaReplay.Advance(moves,militaryMoves:new[]{returnStep}).Hash);
        }
        var back=sail with {Origin=nextWater,Target=water};
        Assert.Equal(seaSession.Advance(moves,militaryMoves:new[]{back}).Hash,
            seaReplay.Advance(moves,militaryMoves:new[]{back}).Hash);
        var land=transfer with {Origin=water};
        var landed=seaSession.Advance(moves,militaryMoves:new[]{land});
        Assert.Equal(landed.Hash,seaReplay.Advance(moves,militaryMoves:new[]{land}).Hash);
        var disembarked=Assert.Single(landed.State.Warfare.Units);
        Assert.False(disembarked.IsEmbarked);
        Assert.Equal(target,disembarked.TacticalTile!.Value);
        Assert.Equal(target,disembarked.SupplyTile);
        if(explorationEnabled)
        {
            var waitingTransport=Assert.IsType<SuefWaitingTransport>(disembarked.WaitingTransport);
            Assert.Equal(water,waitingTransport.Water);
            Assert.Equal(passenger.Embarkation,waitingTransport.Launch);
            Assert.Equal(70U,landed.Hash.FormatVersion);
            using var waitingArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(waitingArchive,seaSession);waitingArchive.Position=0;
            var returning=SuefEconomicReplayArchive.Read(waitingArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(landed.Hash,returning.LatestAccepted!.Hash);
            var reused=returning.Advance(moves,militaryMoves:new[]{land with {Origin=target,Target=water}});
            var reembarked=Assert.Single(reused.State.Warfare.Units);
            Assert.True(reembarked.IsEmbarked);Assert.Null(reembarked.WaitingTransport);
            Assert.Equal(waitingTransport.Launch,reembarked.Embarkation);
            Assert.Equal(origin,reembarked.SupplyTile);
            Assert.Equal(landed.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled,
                reused.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
        }
        else Assert.Null(disembarked.WaitingTransport);
        if(explorationEnabled)
        {
            Assert.Contains(frontier,landed.State.SuefExploration!.KnownByOwner(owner));
            Assert.Contains(frontier,seaSession.VisibilityFor(owner).KnownByScouts);
            Assert.DoesNotContain(frontier,seaSession.VisibilityFor(owner).UnitVisible);
            Assert.Equal(genesis.Current.SuefExploration!.KnownByWorkers(owner).ToArray(),landed.State.SuefExploration.KnownByWorkers(owner).ToArray());
        }
        Assert.Equal(500_000UL,landed.Witness.MilitaryDemand.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        Assert.Equal(target,Assert.Single(SuefMilitaryTerritorialControl.Read(landed.State)).Tile);
        Assert.Equal(port.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled,
            landed.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);

        if(navalEnabled)
        {
            Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryMoves:new[]{transfer}));
            Assert.Same(port.State,session.Current);
            var yard=seaSession.Advance(moves,
                industrialFunding:new[]{new SuefIndustrialFundingOrder(owner,origin,SuefIndustrialFamily.Naval,2UL)},
                industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,2UL)});
            Assert.True(Assert.Single(yard.State.Treasury.SuefIndustrialProjects,p=>p.Family==SuefIndustrialFamily.Naval).Activated);
            var bought=seaSession.Advance(moves,militaryPurchases:new[]{new SuefMilitaryPurchaseOrder(owner,origin,Province(origin),2U)});
            var ship=Assert.Single(bought.State.Warfare.Units,u=>u.Family==SuefIndustrialFamily.Naval);
            Assert.True(ship.IsSurfaceWarship);Assert.False(ship.IsEmbarked);
            Assert.Equal(water,ship.TacticalTile!.Value);Assert.Equal(origin,ship.SupplyTile);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
                bought.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled-yard.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
            Assert.Throws<InvalidOperationException>(()=>seaSession.Advance(moves,militaryMoves:new[]{
                new SuefMilitaryMoveOrder(owner,ship.Id,water,target)}));
            var subPurchase=new SuefMilitaryPurchaseOrder(owner,origin,Province(origin),3U);
            var flotilla=seaSession.Advance(moves,militaryPurchases:new[]{subPurchase});
            var submarine=Assert.Single(flotilla.State.Warfare.Units,u=>u.IsSubmerged);
            Assert.Equal(water,submarine.TacticalTile!.Value);
            Assert.Equal(water,flotilla.State.Warfare.Units.Single(u=>u.Id==ship.Id).TacticalTile!.Value);
            Assert.Equal(origin,submarine.SupplyTile);
            Assert.True(submarine.IsPermanentNaval);Assert.False(submarine.IsSurfaceWarship);
            Assert.Equal(explorationEnabled?70U:67U,flotilla.Hash.FormatVersion);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
                flotilla.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled-bought.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
            if(!unbounded)Assert.Throws<InvalidOperationException>(()=>seaSession.Advance(moves,militaryPurchases:new[]{subPurchase}));
            Assert.Same(flotilla.State,seaSession.Current);
            using var fleetArchive=new MemoryStream();SuefEconomicReplayArchive.Write(fleetArchive,seaSession);fleetArchive.Position=0;
            var fleetReplay=SuefEconomicReplayArchive.Read(fleetArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var cruise=new SuefMilitaryMoveOrder(owner,ship.Id,water,nextWater);
            var dive=new SuefMilitaryMoveOrder(owner,submarine.Id,water,nextWater);
            var cruising=seaSession.Advance(moves,militaryMoves:new[]{cruise,dive});
            Assert.Equal(cruising.Hash,fleetReplay.Advance(moves,militaryMoves:new[]{dive,cruise}).Hash);
            var submerged=cruising.State.Warfare.Units.Single(u=>u.Id==submarine.Id);
            Assert.True(submerged.IsSubmerged);Assert.Equal(nextWater,submerged.TacticalTile!.Value);
            Assert.Equal(origin,Assert.Single(cruising.Witness.MilitaryDemand,d=>d.Unit==submarine.Id).Node);
            Assert.Equal(nextWater,cruising.State.Warfare.Units.Single(u=>u.Id==ship.Id).TacticalTile!.Value);
            Assert.Equal(origin,Assert.Single(cruising.Witness.MilitaryDemand,d=>d.Unit==ship.Id).Node);
            Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(cruising.State),c=>c.Tile==nextWater);
            var airOrder=new SuefMilitaryPurchaseOrder(owner,origin,Province(origin),4U);
            Assert.Throws<InvalidOperationException>(()=>seaSession.Advance(moves,militaryPurchases:new[]{airOrder}));
            Assert.Same(cruising.State,seaSession.Current);
            var airFactory=seaSession.Advance(moves,
                industrialFunding:new[]{new SuefIndustrialFundingOrder(owner,origin,SuefIndustrialFamily.Aeronautics,2UL)},
                industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,3UL)});
            Assert.True(Assert.Single(airFactory.State.Treasury.SuefIndustrialProjects,p=>p.Family==SuefIndustrialFamily.Aeronautics).Activated);
            var airBought=seaSession.Advance(moves,militaryPurchases:new[]{airOrder});
            var aircraft=Assert.Single(airBought.State.Warfare.Units,u=>u.IsAir);
            Assert.Equal(origin,aircraft.TacticalTile!.Value);Assert.Equal(origin,aircraft.AirBase!.Value);
            Assert.Equal(explorationEnabled?70U:68U,airBought.Hash.FormatVersion);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
                airBought.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled-airFactory.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
            if(!unbounded)Assert.Throws<InvalidOperationException>(()=>seaSession.Advance(moves,militaryPurchases:new[]{airOrder}));
            Assert.Same(airBought.State,seaSession.Current);
            using var airArchive=new MemoryStream();SuefEconomicReplayArchive.Write(airArchive,seaSession);airArchive.Position=0;
            var airReplay=SuefEconomicReplayArchive.Read(airArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var flight=new SuefMilitaryMoveOrder(owner,aircraft.Id,origin,water);
            var overWater=seaSession.Advance(moves,militaryMoves:new[]{flight});
            Assert.Equal(overWater.Hash,airReplay.Advance(moves,militaryMoves:new[]{flight}).Hash);
            var overFleet=flight with {Origin=water,Target=nextWater};
            var allBands=seaSession.Advance(moves,militaryMoves:new[]{overFleet});
            Assert.Equal(allBands.Hash,airReplay.Advance(moves,militaryMoves:new[]{overFleet}).Hash);
            Assert.Equal(3,allBands.State.Warfare.Units.Count(u=>u.IsActiveSuefUnit && u.TacticalTile==nextWater));
            if(explorationEnabled)
            {
                var deliveries=military.Supply!.Project(allBands.State,game.Geography,military);
                Assert.Equal(833_333U,deliveries[ship.Id].FractionMicro);
                Assert.Equal(deliveries[ship.Id],deliveries[submarine.Id]);
                var air=deliveries[aircraft.Id];
                Assert.Equal(origin,air.Anchor);
                Assert.InRange(air.FractionMicro,714_285U,833_333U);
            }
            var view=seaSession.VisibilityFor(owner);
            Assert.Contains(nextWater,view.UnitVisible);
            foreach(var n in topology.Cells[checked((int)coast.NextWater.Value-1)].AdjacentCellIds)
                Assert.Contains(Tile(n),view.UnitVisible);
            Assert.Empty(view.DetectedMilitary);
            Assert.Equal(airReplay.VisibilityFor(owner).UnitVisible.ToArray(),view.UnitVisible.ToArray());
            Assert.Equal(airReplay.VisibilityFor(owner).KnownByScouts.ToArray(),view.KnownByScouts.ToArray());
            Assert.Equal(origin,Assert.Single(allBands.Witness.MilitaryDemand,d=>d.Unit==aircraft.Id).Node);
            Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(allBands.State),c=>c.Tile==nextWater);
            if(explorationEnabled)
            {
                var shipOut=cruise with {Origin=nextWater,Target=water};
                var subOut=dive with {Origin=nextWater,Target=water};
                var planeOut=overFleet with {Origin=nextWater,Target=water};
                var route=new[]{shipOut,subOut,planeOut,cruise,dive,overFleet};
                Assert.Throws<InvalidOperationException>(()=>seaSession.Advance(moves,militaryMoves:new[]{
                    shipOut,cruise with {Target=target}}));
                Assert.Same(allBands.State,seaSession.Current);
                var circuit=seaSession.Advance(moves,militaryMoves:route);
                Assert.Equal(circuit.Hash,airReplay.Advance(moves,militaryMoves:new[]{planeOut,overFleet,subOut,dive,shipOut,cruise}).Hash);
                Assert.Empty(circuit.Witness.MilitaryContacts);
                foreach(var mover in new[]{ship,submarine,aircraft})
                {
                    var arrived=circuit.State.Warfare.Units.Single(u=>u.Id==mover.Id);
                    Assert.Equal(nextWater,arrived.TacticalTile!.Value);
                    Assert.Equal(mover.Embarkation,arrived.Embarkation);
                    Assert.Equal(mover.AirBase,arrived.AirBase);
                    var demand=Assert.Single(circuit.Witness.MilitaryDemand,d=>d.Unit==mover.Id);
                    Assert.Equal(origin,demand.Node);Assert.Equal(500_000UL,demand.DemandMicro);
                }
                Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(circuit.State),c=>c.Tile==nextWater);

                // The passenger's quarter-turn crossing and the warship's
                // half-turn crossing cannot swap an occupied surface slot.
                // A single-hop batch must obey the very same arrival clock
                // as a batch containing an unrelated aircraft itinerary.
                var embark=land with {Origin=target,Target=water};
                var embarkedAgain=seaSession.Advance(moves,militaryMoves:new[]{embark});
                Assert.Equal(embarkedAgain.Hash,airReplay.Advance(moves,militaryMoves:new[]{embark}).Hash);
                var shipSwap=cruise with {Origin=nextWater,Target=water};
                var passengerSwap=sail;
                using var swapArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(swapArchive,seaSession);swapArchive.Position=0;
                var withFlight=SuefEconomicReplayArchive.Read(swapArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var blocked=seaSession.Advance(moves,militaryMoves:new[]{passengerSwap,shipSwap});
                Assert.Equal(blocked.Hash,airReplay.Advance(moves,militaryMoves:new[]{shipSwap,passengerSwap}).Hash);
                var sameConflict=withFlight.Advance(moves,militaryMoves:new[]{shipSwap,planeOut,passengerSwap,overFleet});
                foreach(var p in new[]{blocked,sameConflict})
                {
                    Assert.Equal(unbounded?nextWater:water,p.State.Warfare.Units.Single(u=>u.Id==passenger.Id).TacticalTile!.Value);
                    Assert.Equal(unbounded?water:nextWater,p.State.Warfare.Units.Single(u=>u.Id==ship.Id).TacticalTile!.Value);
                    Assert.Empty(p.Witness.MilitaryContacts);
                    Assert.Equal(origin,Assert.Single(p.Witness.MilitaryDemand,d=>d.Unit==passenger.Id).Node);
                }
                if(unbounded)
                {
                    var extraShip=new SuefMilitaryPurchaseOrder(owner,origin,Province(origin),2U);
                    var purchases=new[]{extraShip,extraShip,subPurchase,subPurchase,airOrder,airOrder};
                    var expanded=seaSession.Advance(moves,militaryPurchases:purchases);
                    Assert.Equal(expanded.Hash,airReplay.Advance(moves,militaryPurchases:purchases).Hash);
                    Assert.Equal(3,expanded.State.Warfare.Units.Count(u=>u.IsSurfaceWarship && u.TacticalTile==water));
                    var newSubs=expanded.State.Warfare.Units.Where(u=>u.IsSubmerged && u.TacticalTile==water).ToArray();
                    var newPlanes=expanded.State.Warfare.Units.Where(u=>u.IsAir && u.TacticalTile==origin).ToArray();
                    Assert.Equal(2,newSubs.Length);Assert.Equal(2,newPlanes.Length);
                    var concentrate=newSubs.Select(u=>new SuefMilitaryMoveOrder(owner,u.Id,water,nextWater))
                        .Concat(newPlanes.SelectMany(u=>new[]{new SuefMilitaryMoveOrder(owner,u.Id,origin,water),
                            new SuefMilitaryMoveOrder(owner,u.Id,water,nextWater)})).ToArray();
                    var concentrated=seaSession.Advance(moves,militaryMoves:concentrate);
                    Assert.Equal(concentrated.Hash,airReplay.Advance(moves,militaryMoves:concentrate).Hash);
                    Assert.Equal(3,concentrated.State.Warfare.Units.Count(u=>u.IsSubmerged && u.TacticalTile==nextWater));
                    Assert.Equal(3,concentrated.State.Warfare.Units.Count(u=>u.IsAir && u.TacticalTile==nextWater));
                    Assert.All(concentrated.State.Warfare.Units,u=>
                    {
                        var claim=Assert.Single(concentrated.Witness.MilitaryDemand,d=>d.Unit==u.Id);
                        Assert.Equal(origin,claim.Node);Assert.Equal(500_000UL,claim.DemandMicro);
                    });
                }
            }
            return;
        }
        var result=session.Advance(moves,militaryMoves:new[]{transfer});
        Assert.Equal(result.Hash,replay.Advance(moves,militaryMoves:new[]{transfer}).Hash);
        Assert.Equal(target,Assert.Single(result.State.Warfare.Units).TacticalTile!.Value);
        Assert.Equal(500_000UL,result.Witness.MilitaryDemand.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        Assert.Equal(port.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled,
            result.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
        Assert.Equal(target,Assert.Single(military.Project(result.State)).Node);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryMoves:new[]{transfer with {Origin=target,Target=origin}}));
        Assert.Same(result.State,session.Current);
    }
}
