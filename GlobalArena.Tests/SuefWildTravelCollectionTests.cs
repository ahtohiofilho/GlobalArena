using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefWildTravelCollectionTests
{
    [Fact]
    public void AdjacentTravelUsesWildOriginCollectionAndCapitalizedOriginFullTravel()
    {
        const ulong seed=104729UL,u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(u,u/2),agriculturalLadder:SuefBasicStructuralCalibration.Ladder(4),
            passiveExploration:true,wildConstructionCollection:true,wildTravelCollection:true);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        ulong Food(PhysicalTacticalTileId tile)=>provider.Primary.Crops.Values.Max(c=>
            provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput);
        ulong Travel(PhysicalTacticalTileId from,PhysicalTacticalTileId to)
        {
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,from);
            return time.DurationPhysicalMicro(provider.GroundEffort(scout.KnownLandEdgeAt(from,to)!.Value));
        }
        var choices=genesis.Workers.Workers.SelectMany(w=>
        {
            var home=w.TacticalTileId!.Value;
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,home);
            return scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(home,t).HasValue&&Food(t)>0UL)
                .Select(t=>(Worker:w,Home:home,Away:t,Out:Travel(home,t),Back:Travel(t,home)));
        }).Where(c=>c.Out<u&&c.Back<u/2).OrderBy(c=>c.Worker.Id.Value)
            .ThenBy(c=>c.Away.FineStrategicCellId.Value).ToArray();
        Assert.NotEmpty(choices);
        var site=choices[0];var worker=site.Worker;var owner=worker.Owner;
        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:genesis.Workers.Workers.Select(w=>w.Id).ToArray());
        var opening=first.Advance();
        Assert.Contains(site.Home,SuefProductiveInfrastructureAdmission.CapitalizedTiles(opening.State));
        Assert.DoesNotContain(site.Away,SuefProductiveInfrastructureAdmission.CapitalizedTiles(opening.State));
        var outbound=new SuefFounderStep(owner,worker.Id,site.Home,site.Away);
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(opening.Fork(),new[]{outbound},time,
            rules.Settlement.Demand,provider,opening);
        var moving=Assert.Single(physical.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Traveling);
        Assert.Equal(0U,moving.StartMicro);Assert.Equal(site.Out,(ulong)moving.DurationMicro);
        var food=Assert.Single(physical.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.Equal(site.Away,food.Node);Assert.Equal(site.Out,(ulong)food.StartMicro);
        Assert.Equal(u-site.Out,(ulong)food.DurationMicro);
        var away=opening.Advance(new[]{outbound});
        Assert.Equal(away.Hash,opening.Advance(new[]{outbound}).Hash);
        Assert.Equal(site.Away,away.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);

        // Wild origin: collect before leaving, then use the real residual at
        // the capitalized destination. No extra time or origin duplication.
        var back=new SuefFounderStep(owner,worker.Id,site.Away,site.Home);
        var returning=SuefPhysicalCalendar.EvaluateRecomposed(away.Fork(),new[]{back},time,
            rules.Settlement.Demand,provider,away);
        var collect=Assert.Single(returning.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.Equal(site.Away,collect.Node);Assert.Equal(0U,collect.StartMicro);
        Assert.Equal(u/2,(ulong)collect.DurationMicro);
        Assert.Equal(SuefNaturalFoodCollection.Quantity(collect.NaturalWholeTurnOutputMicro,collect.DurationMicro,collect.EfficiencyMicro),collect.CollectedMicro);
        var transit=Assert.Single(returning.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Traveling);
        Assert.Equal(u/2,(ulong)transit.StartMicro);Assert.Equal(site.Back,(ulong)transit.DurationMicro);
        Assert.DoesNotContain(returning.NaturalCollection,r=>r.Worker==worker.Id&&r.Node==site.Home);
        Assert.Equal(u,returning.Timeline.Where(s=>s.Worker==worker.Id).Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro)));
        var returned=away.Advance(new[]{back});
        Assert.Equal(returned.Hash,away.Advance(new[]{back}).Hash);
        Assert.Equal(returned.Hash,new CanonicalWorldStateHasher().Compute(returned.State));
        Assert.Equal(site.Home,returned.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
        Assert.Equal(returned.Finance.GrossScaled,returned.Finance.FreightScaled+
            returned.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));

        // A second actual wild site, when present, witnesses two food
        // intervals from the same worker in one normal market.
        var scoutAway=SuefMovementExplorationCandidate.FromPreparedFault(world,site.Away);
        var wild=scoutAway.KnownTiles.Where(t=>!occupied.Contains(t)&&t!=site.Away&&
            scoutAway.KnownLandEdgeAt(site.Away,t).HasValue&&Food(t)>0UL)
            .Select(t=>(Tile:t,Duration:Travel(site.Away,t))).Where(t=>t.Duration<u/2)
            .OrderBy(t=>t.Tile.FineStrategicCellId.Value).ToArray();
        if(wild.Length>0)
        {
            var destination=wild[0];
            var move=new SuefFounderStep(owner,worker.Id,site.Away,destination.Tile);
            var calendar=SuefPhysicalCalendar.EvaluateRecomposed(away.Fork(),new[]{move},time,
                rules.Settlement.Demand,provider,away);
            var rows=calendar.NaturalCollection.Where(r=>r.Worker==worker.Id).ToArray();
            Assert.Equal(2,rows.Length);
            Assert.Equal(site.Away,rows[0].Node);Assert.Equal(destination.Tile,rows[1].Node);
            Assert.Equal(u/2,(ulong)rows[0].DurationMicro);
            Assert.Equal(u/2+destination.Duration,(ulong)rows[1].StartMicro);
            Assert.Equal(u/2-destination.Duration,(ulong)rows[1].DurationMicro);
            Assert.Equal(rows.Aggregate(0UL,(sum,r)=>checked(sum+r.CollectedMicro)),
                calendar.Calendar.Production.Where(r=>r.Worker==worker.Id).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
            var closed=away.Advance(new[]{move});
            Assert.Equal(closed.Hash,away.Advance(new[]{move}).Hash);
            Assert.Equal(closed.Hash,new CanonicalWorldStateHasher().Compute(closed.State));
            Console.WriteLine($"GA_ECON_GROWTH08_TWO_SITES seed={seed} owner={owner.Value} travel={destination.Duration} origin_food={rows[0].CollectedMicro} destination_food={rows[1].CollectedMicro}");
        }
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_GROWTH08 seed={seed} owner={owner.Value} outward={site.Out} return={site.Back} origin_collection={collect.CollectedMicro} wild_neighbors={wild.Length} replay=true");
    }
}
