using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPassiveExplorationPreviewTests
{
    [Fact]
    public void ExactLocalClockAndOverlappingPresence()
    {
        const uint u=1_000_000U;
        Assert.Equal(1,SuefPassiveExplorationPreview.Radius(0UL));
        Assert.Equal(1,SuefPassiveExplorationPreview.Radius(4UL*u-1UL));
        Assert.Equal(2,SuefPassiveExplorationPreview.Radius(4UL*u));
        Assert.Equal(2,SuefPassiveExplorationPreview.Radius(8UL*u-1UL));
        Assert.Equal(3,SuefPassiveExplorationPreview.Radius(8UL*u));
        Assert.Equal(4,SuefPassiveExplorationPreview.Radius(16UL*u));
        Assert.Equal(5,SuefPassiveExplorationPreview.Radius(32UL*u));
        Assert.Equal((ulong)u,SuefPassiveExplorationPreview.OccupiedDuration(new[]{(0U,u),(0U,u),(100U,50U)}));
        Assert.Equal(800_000UL,SuefPassiveExplorationPreview.OccupiedDuration(new[]{(0U,400_000U),(200_000U,400_000U),(800_000U,200_000U)}));
        Assert.Equal(0UL,SuefPassiveExplorationPreview.OccupiedDuration(Array.Empty<(uint,uint)>()));
        Assert.Throws<ArgumentException>(()=>SuefPassiveExplorationPreview.OccupiedDuration(new[]{(900_000U,200_000U)}));
    }

    [Fact]
    public void ActualCivilianClosesAccumulateLocallyAndLeaveCanonicalKnowledgeUnchanged()
    {
        const ulong u=1_000_000UL,seed=104729UL;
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
        var provider=SuefBasicStructuralCalibration.CreateProvider(consumers,4,u/2);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var worker=genesis.Workers.Workers.OrderBy(w=>w.Id.Value).First();
        var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var choice=scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue)
            .Select(t=>(Tile:t,Duration:time.DurationPhysicalMicro(provider.GroundEffort(scout.KnownLandEdgeAt(origin,t)!.Value)),
                Crop:provider.Primary.Crops.Values.Max(c=>provider.Primary.Quote(t,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)))
            .Where(t=>t.Duration<u&&t.Crop>0UL).OrderBy(t=>t.Crop).ThenBy(t=>t.Tile.FineStrategicCellId.Value).First();
        var home=new SuefPassiveExplorationPreview.Site(worker.Owner,origin);
        var away=new SuefPassiveExplorationPreview.Site(worker.Owner,choice.Tile);
        var preview=SuefPassiveExplorationPreview.Begin(world,genesis);
        SuefProvinceStationaryPublication? current=null;
        // Independent reference graph-distance oracle. No game reveal.
        HashSet<PhysicalTacticalTileId> Ball(PhysicalTacticalTileId start,int radius)
        {
            var known=new HashSet<PhysicalTacticalTileId>{start};
            for(int r=0;r<radius;r++)
                known.UnionWith(known.ToArray().SelectMany(t=>world.Topology.Cells[checked((int)t.FineStrategicCellId.Value-1)]
                    .AdjacentCellIds.Select(c=>new PhysicalTacticalTileId(world.Topology.Parameters,c))));
            return known;
        }
        for(ulong turn=1;turn<=17;turn++)
        {
            var commands=turn==9UL?new[]{new SuefFounderStep(worker.Owner,worker.Id,origin,choice.Tile)}:Array.Empty<SuefFounderStep>();
            var physical=SuefPhysicalCalendar.EvaluateRecomposed(current is null?source:current.Fork(),commands,time,
                rules.Settlement.Demand,provider,current,laborCultivation:turn==1UL?ids:null);
            var next=current is null?SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
                hybridRegional:true,laborCultivation:ids):current.Advance(commands);
            var prior=preview;
            preview=prior.Advance(physical,next.State);
            Assert.Equal(Math.Min(turn,8UL)*u,preview.AgeMicro(home));
            ulong expectedAway=turn<9UL?0UL:(turn-8UL)*u-choice.Duration;
            Assert.Equal(expectedAway,preview.AgeMicro(away));
            var repeated=prior.Advance(physical,next.State);
            Assert.Equal(preview.AgeMicro(home),repeated.AgeMicro(home));
            Assert.Equal(preview.AgeMicro(away),repeated.AgeMicro(away));
            Assert.Equal(preview.Milestones.Select(m=>(m.Origin,m.Radius)).ToArray(),
                repeated.Milestones.Select(m=>(m.Origin,m.Radius)).ToArray());
            foreach(var milestone in preview.Milestones)
            {
                var ring=Ball(milestone.Origin.Tile,milestone.Radius);
                ring.ExceptWith(Ball(milestone.Origin.Tile,milestone.Radius-1));
                Assert.Equal(ring.OrderBy(t=>t.FineStrategicCellId.Value).ToArray(),milestone.Ring.ToArray());
                Assert.True(prior.AgeMicro(milestone.Origin)<(1UL<<milestone.Radius)*u);
                Assert.True(preview.AgeMicro(milestone.Origin)>=(1UL<<milestone.Radius)*u);
            }
            if(turn==4UL||turn==8UL)
            {
                int radius=turn==4UL?2:3;
                Assert.Equal(radius,Assert.Single(preview.Milestones,m=>m.Origin==home).Radius);
            }
            if(turn==13UL||turn==17UL)
            {
                int radius=turn==13UL?2:3;
                Assert.Equal(radius,Assert.Single(preview.Milestones,m=>m.Origin==away).Radius);
            }
            if(turn>8UL)Assert.DoesNotContain(preview.Milestones,m=>m.Origin==home);
            // Detached proposal must not grant economic knowledge or
            // visited anchors. The real scout still reveals only on arrival.
            var active=next.State.SuefExploration!.Observations.Single(o=>o.Worker==worker.Id);
            var expectedKnown=Ball(origin,1);
            if(turn>=9UL)expectedKnown.UnionWith(Ball(choice.Tile,1));
            Assert.Equal(expectedKnown.OrderBy(t=>t.FineStrategicCellId.Value).ToArray(),active.KnownTiles.ToArray());
            Assert.Equal(turn<9UL?1:2,active.VisitedTiles.Count);
            Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.State));
            if(preview.Milestones.Count>0||turn==9UL)
                Console.WriteLine($"GA_EXPLORATION_PASSIVE01 seed={seed} turn={turn} home_age={preview.AgeMicro(home)} away_age={preview.AgeMicro(away)} sites={preview.Sites} milestones={preview.Milestones.Count} proposed_ring_tiles={preview.Milestones.Sum(m=>m.Ring.Count)} active_known={active.KnownTiles.Count} unchanged=true");
            current=next;
        }
        Assert.Same(genesis,source.Current);
    }
}
