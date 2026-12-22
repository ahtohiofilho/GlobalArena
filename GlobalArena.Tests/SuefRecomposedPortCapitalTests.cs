using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedPortCapitalTests
{
    private sealed record Site(PhysicalTacticalEdgeId Edge,StrategicCellId Land,FoundationAquaticLocation Water);
    private sealed record Approach(PhysicalWorkerRuntimeRecord Worker,Site Site,IReadOnlyList<StrategicCellId> Path);

    [Fact]
    public void CoastAndRiverBankCommissioningFeedActualMarketAndMaintenance()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true);
        var initial=source.Current;
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        PhysicalTacticalEdgeId Edge(StrategicEdgeId id)=>new(world.Topology.Parameters,id);
        bool Land(StrategicCellId id)=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
        var coastal=consumers.Logistics.Quotes.Where(q=>!q.GroundEffort.HasValue)
            .Select(q=>
            {
                var ends=world.Topology.Edges[checked((int)q.Edge.Value-1)].IncidentCellIds;
                return new Site(Edge(q.Edge),ends.Single(Land),
                    FoundationAquaticLocation.Sea(ends.Single(c=>!Land(c))));
            }).ToArray();
        var river=consumers.Aquatic.Banks.Select(b=>new Site(Edge(b.Edge),b.Cell,
            FoundationAquaticLocation.River(b.Edge))).ToArray();
        Assert.NotEmpty(coastal);Assert.NotEmpty(river);

        // Test setup may inspect the world to nominate a site. Every
        // step and every construction is then admitted by the actual
        // session, never by injecting a revealed mask or a founder.
        Approach Find(Site[] sites)
        {
            var byLand=sites.ToLookup(s=>s.Land);
            var occupied=initial.Workers.Workers.Select(w=>w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
            var choices=new List<Approach>();
            foreach(var w in initial.Workers.Workers)
            {
                var origin=w.TacticalTileId!.Value.FineStrategicCellId;
                var parents=new Dictionary<StrategicCellId,StrategicCellId>{{origin,origin}};
                var queue=new Queue<StrategicCellId>();queue.Enqueue(origin);
                while(queue.Count>0)
                {
                    var at=queue.Dequeue();
                    if(byLand.Contains(at)&&provider.Primary.Quote(Tile(at),w.Occupation!.Value,w.Commodity).WholeTurnOutput>0UL)
                    {
                        var path=new List<StrategicCellId>{at};
                        while(path[^1]!=origin)path.Add(parents[path[^1]]);
                        path.Reverse();
                        choices.Add(new(w,byLand[at].OrderBy(s=>s.Edge.FineStrategicEdgeId.Value).First(),path.AsReadOnly()));
                        break;
                    }
                    foreach(var next in world.Topology.Cells[checked((int)at.Value-1)].AdjacentCellIds)
                        if(Land(next)&&!occupied.Contains(next)&&parents.TryAdd(next,at))queue.Enqueue(next);
                }
            }
            return choices.OrderBy(a=>a.Path.Count).ThenBy(a=>a.Worker.Id.Value).First();
        }

        void Verify(Approach approach,bool isRiver)
        {
            Session session=source.Fork();
            var worker=approach.Worker;var owner=worker.Owner;var site=approach.Site;
            var node=Tile(site.Land);
            for(int i=1;i<approach.Path.Count;i++)
                Assert.Equal(SuefExplorationStepResult.Moved,session.TryStep(new(owner,worker.Id,Tile(approach.Path[i-1]),Tile(approach.Path[i]))));
            var bank=isRiver?(StrategicCellId?)site.Land:null;
            Assert.True(session.IsKnownConstructionSite(owner,site.Edge,node,bank));
            var empty=Array.Empty<SuefFounderStep>();
            var first=SuefRecomposedFirstPublication.Publish(session,empty,rules.Time with {PhysicalGroundEffort=true},
                provider,rules.Settlement,rules.Cycle);
            var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
            ulong funded=checked((ulong)BigInteger.Min(rate/2UL,
                first.State.Treasury.Get(owner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
            Assert.True(funded>0UL);
            var access=new FoundationAquaticBankAccess(site.Land,site.Water);
            var resource=new FoundationLogisticsResourceKey(isRiver?FoundationLogisticsResourceKind.RiverBankAccess:
                FoundationLogisticsResourceKind.MaritimeAccess,site.Land.Value,site.Water.Ordinal);
            FoundationLogisticsResourceProfile Profile(SuefRecomposedFirstPublication p)
                =>Assert.Single(p.Close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource).Profile;
            var order=new SuefEdgeFundingOrder(owner,site.Edge,funded,bank);
            var pending=first.Advance(empty,edgeFunding:new[]{order});
            var project=Assert.Single(pending.State.Constructions.Projects);
            Assert.False(project.IsActivated);Assert.Equal(bank,project.SuefRiverBank);
            Assert.Equal(0UL,Profile(pending).ActivatedCapitalMoneyMicro);
            Assert.Empty(pending.Close.Physical.InstalledDemand!.Contributions);
            var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
            var built=pending.Advance(empty,edgeConstruction:new[]{assignment});
            var activated=Assert.Single(built.State.Constructions.Projects);
            Assert.True(activated.IsActivated);Assert.Equal(project.RequiredWorkMicro,activated.CompletedWorkMicro);
            var slice=Assert.Single(built.Close.Physical.Timeline,s=>s.ProjectId==project.Id);
            Assert.Equal(worker.Id,slice.Worker);Assert.Equal(node,slice.Node);
            Assert.Equal((uint)project.RequiredWorkMicro,slice.DurationMicro);
            Assert.Equal(funded,Profile(built).ActivatedCapitalMoneyMicro);
            Assert.Empty(built.Close.Physical.InstalledDemand!.Contributions);
            var key=new SuefCapitalAssetKey(owner,null,site.Edge,bank);
            Assert.Equal(funded,built.State.SuefCapitalTracking!.Read(key,funded).SurvivingMoneyMicro);
            var operated=built.Advance(empty);
            var opening=operated.Close.Physical.CaptureRecomposedSettlementLogistics(provider.Logistics,built);
            var frozen=opening.Shared.Freeze(opening.Land,rules.Cycle.ReferenceAutonomyHalfEdges,
                rules.Cycle.AutonomyLaw,opening.Shared.Restore(built.Close.Economic.History),rules.Cycle.PenaltyMicro);
            var graph=frozen.Sellers[owner].Autonomy.Graph;
            // Construction consumed prior work: the built terminal must
            // now operate under its own title, not a natural-work grant.
            var port=Assert.Single(graph.Links,l=>l.PortAccess==access);
            Assert.Equal(0UL,port.SellerTariffHalfMicro);
            Assert.Equal(funded,Profile(operated).ActivatedCapitalMoneyMicro);
            if(isRiver)
            {
                var cross=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,site.Edge.FineStrategicEdgeId.Value);
                Assert.Equal(0UL,Assert.Single(operated.Close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==cross)
                    .Profile.ActivatedCapitalMoneyMicro);
            }
            else
            {
                // A sea/lake stop and transfer share one physical profile.
                Assert.Single(operated.Close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource);
            }
            var installed=operated.Close.Physical.InstalledDemand!.Contributions;
            Assert.NotEmpty(installed);
            Assert.All(installed,r=>
            {
                Assert.Equal(site.Edge,r.Edge);Assert.Equal(bank,r.RiverBank);
                Assert.Equal(node,r.Node);Assert.Equal(funded,r.InstalledMoneyMicro);
            });
            Assert.Contains(installed,r=>r.DemandMicro>0UL);
            var stock=operated.State.SuefCapitalTracking!.Read(key,funded);
            Assert.Equal(funded,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
            var next=operated.Advance(empty);
            Assert.True(stock.SurvivingMoneyMicro>0UL);
            Assert.Equal(stock.SurvivingMoneyMicro,Profile(next).ActivatedCapitalMoneyMicro);
            Assert.All(next.Close.Physical.InstalledDemand!.Contributions,r=>Assert.Equal(stock.SurvivingMoneyMicro,r.InstalledMoneyMicro));
            foreach(var turn in new[]{pending,built,operated,next})
                Assert.Equal(turn.Sustainability!.Finances.Single(f=>f.Owner==owner).NetBalanceScaled,
                    turn.State.Treasury.Get(owner).CashScaled);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(funded),next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.Same(initial,source.Current);
            Console.WriteLine($"GA_FAULT_PORT_CAPITAL river={isRiver} approach={approach.Path.Count-1} edge={site.Edge.FineStrategicEdgeId.Value} funded={funded} surviving={stock.SurvivingMoneyMicro} lost={stock.CumulativeLossMoneyMicro} revision={next.State.Revision}");
        }
        Verify(Find(coastal),false);
        Verify(Find(river),true);
    }
}
