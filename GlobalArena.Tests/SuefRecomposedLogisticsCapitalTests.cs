using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedLogisticsCapitalTests
{
    [Fact]
    public void VerifiedEdgeConstructionFeedsMarketAndActualSurvivingCapital()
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
        var empty=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        var fork=first.Fork();
        var worker=first.State.Workers.Workers.Where(w=>fork.KnownLand(w.Owner).Crossings.Any(c=>
            c.A==w.TacticalTileId||c.B==w.TacticalTileId)).OrderByDescending(w=>first.State.Treasury.Get(w.Owner).CashScaled).First();
        var owner=worker.Owner;
        var crossing=fork.KnownLand(owner).Crossings.First(c=>c.A==worker.TacticalTileId||c.B==worker.TacticalTileId);
        var edge=crossing.Edge;var key=new SuefCapitalAssetKey(owner,null,edge,null);
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        ulong funded=checked((ulong)BigInteger.Min(rate/2UL,first.State.Treasury.Get(owner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        Assert.True(funded>0UL);
        var order=new SuefEdgeFundingOrder(owner,edge,funded);
        var pending=first.Advance(empty,edgeFunding:new[]{order});
        var project=Assert.Single(pending.State.Constructions.Projects);
        Assert.False(project.IsActivated);Assert.Empty(pending.Close.Physical.InstalledDemand!.Contributions);
        Assert.Equal(funded,project.FundedMoneyMicro);
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,edge.FineStrategicEdgeId.Value);
        // The checkpoint intentionally drops unused resources with no
        // nonzero memory. Inspect the actual market's full closing quotes,
        // not the sparse continuation checkpoint.
        FoundationLogisticsResourceProfile Profile(SuefRecomposedFirstPublication p)
            =>Assert.Single(p.Close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource).Profile;
        Assert.Equal(0UL,Profile(pending).ActivatedCapitalMoneyMicro);
        var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
        var built=pending.Advance(empty,edgeConstruction:new[]{assignment});
        var replay=pending.Advance(empty,edgeConstruction:new[]{assignment});
        Assert.Equal(built.Hash,replay.Hash);
        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        var slice=Assert.Single(built.Close.Physical.Timeline,s=>s.ProjectId==project.Id);
        Assert.Equal(worker.Id,slice.Worker);
        Assert.Equal(PhysicalWorkerActivity.Other,slice.Activity);
        Assert.Equal((uint)project.RequiredWorkMicro,slice.DurationMicro);
        Assert.Equal(funded,Profile(built).ActivatedCapitalMoneyMicro);
        Assert.Equal(funded,built.State.SuefCapitalTracking!.Read(key,funded).SurvivingMoneyMicro);
        Assert.Empty(built.Close.Physical.InstalledDemand!.Contributions);
        var operated=built.Advance(empty);
        var installed=operated.Close.Physical.InstalledDemand!;
        Assert.Contains(installed.Contributions,r=>r.Edge==edge&&r.Node==crossing.A&&r.DemandMicro>0UL);
        Assert.Contains(installed.Contributions,r=>r.Edge==edge&&r.Node==crossing.B&&r.DemandMicro>0UL);
        var stock=operated.State.SuefCapitalTracking!.Read(key,funded);
        Assert.Equal(funded,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
        var next=operated.Advance(empty);
        Assert.Equal(stock.SurvivingMoneyMicro,Profile(next).ActivatedCapitalMoneyMicro);
        Assert.All(next.Close.Physical.InstalledDemand!.Contributions,r=>Assert.Equal(stock.SurvivingMoneyMicro,r.InstalledMoneyMicro));
        foreach(var p in new[]{pending,built,operated,next})
        {
            Assert.Equal(p.State.Revision,p.State.SuefCapitalTracking!.SourceCycle);
            Assert.Equal(p.State.Revision,p.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
            Assert.Equal(p.Sustainability!.Finances.Single(r=>r.Owner==owner).NetBalanceScaled,p.State.Treasury.Get(owner).CashScaled);
        }
        Assert.Equal(first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled+GlobalArenaMoneyScale.FromMoneyMicro(funded),
            next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Throws<InvalidOperationException>(()=>built.Advance(empty,edgeConstruction:new[]{assignment}));
        Assert.False(first.State.Constructions.IsInitialized);Assert.False(project.IsActivated);
        Assert.Same(source.Genesis,source.Current);
        // Validate the other construction domains against the actual
        // physical inventory, not merely edge or cell identity.
        var bank=consumers.Aquatic.Banks.First();
        var bankEdge=new PhysicalTacticalEdgeId(world.Topology.Parameters,bank.Edge);
        Assert.True(provider.Logistics.HasNavigableRiverBank(bankEdge,bank.Cell));
        Assert.False(provider.Logistics.HasNavigableRiverBank(bankEdge,new StrategicCellId(ulong.MaxValue)));
        var coastal=consumers.Logistics.Quotes.First(q=>!q.GroundEffort.HasValue);
        var coastalEdge=new PhysicalTacticalEdgeId(world.Topology.Parameters,coastal.Edge);
        Assert.True(provider.Logistics.HasFinanceableEdge(coastalEdge));
        Assert.False(provider.Logistics.HasNavigableRiverBank(coastalEdge,bank.Cell));
        Console.WriteLine($"GA_FAULT_LOGISTICS_CAPITAL funded={funded} surviving={stock.SurvivingMoneyMicro} lost={stock.CumulativeLossMoneyMicro} revision={next.State.Revision}");
    }
}
