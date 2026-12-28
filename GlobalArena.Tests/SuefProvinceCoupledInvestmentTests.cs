using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceCoupledInvestmentTests
{
    [Fact]
    public void OwnEarnedCashFundsProductiveAndLogisticCapitalWithActualMaintenance()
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
        var policy=rules.Cycle with {ExactCivilianMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096);
        Assert.True(provider.SettleMaintenance);
        Assert.Empty(first.State.SuefCapitalTracking!.Entries);
        var worker=first.State.Workers.Workers.OrderByDescending(w=>first.State.Treasury.Get(w.Owner).CashScaled).First();
        var node=worker.TacticalTileId!.Value;var owner=worker.Owner;
        var target=FoundationTerritorialProductionPolicy.Target(node,worker.Occupation!.Value,worker.Commodity);
        ulong rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        ulong affordable=checked((ulong)(first.State.Treasury.Get(owner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        ulong funded=Math.Min(rate/2UL,affordable);
        Assert.True(funded>0UL);
        var order=new SuefProductiveFundingOrder(owner,target,funded);
        var pending=first.Advance(productiveFunding:new[]{order});
        var player=new SuefProvincePlayerSession(first,owner);
        var openingView=player.Read();
        var foreign=first.State.Workers.Workers.First(w=>w.Owner!=owner);
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{order with {Investor=foreign.Owner}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,Array.Empty<SuefFounderStep>(),
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(foreign.Id,1UL)}));
        Assert.Throws<InvalidOperationException>(()=>player.Submit(first.Hash,Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{order with {MoneyMicro=affordable+1UL}}));
        Assert.Same(openingView,player.Read());
        Assert.Equal(pending.Hash,player.Submit(first.Hash,Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{order}).OpeningHash);
        var project=Assert.Single(pending.State.ProductiveInfrastructure.Projects);
        Assert.False(project.IsActivated);
        Assert.Equal(0UL,project.CompletedWorkMicro);
        Assert.Equal(funded,project.FundedMoneyMicro);
        Assert.Equal(FoundationConstructionWorkPolicy.RequiredWorkMicro(funded,rate),project.RequiredWorkMicro);
        VerifyFinance(first,pending,owner,funded);
        var assignment=new FoundationProductiveWorkerAssignment(worker.Id,project.Id);
        var built=pending.Advance(productiveConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(productiveConstruction:new[]{assignment}).Hash);
        var choice=Assert.Single(player.ConstructionChoices(worker.Id),c=>c.ProjectId==project.Id&&c.Target==target);
        var intent=new SuefRecomposedConstructionIntent(choice,0UL);
        player.ValidateConstruction(pending.Hash,intent);
        Assert.Equal(pending.Hash,player.Read().OpeningHash);
        Assert.Equal(built.Hash,player.SubmitConstruction(pending.Hash,intent).OpeningHash);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(pending.Hash,Array.Empty<SuefFounderStep>()));
        var activated=Assert.Single(built.State.ProductiveInfrastructure.Projects);
        Assert.True(activated.IsActivated);
        Assert.Equal(project.RequiredWorkMicro,activated.CompletedWorkMicro);
        var key=new SuefCapitalAssetKey(owner,target,null,null);
        Assert.Equal(funded,built.State.SuefCapitalTracking!.Read(key,funded).SurvivingMoneyMicro);
        Assert.DoesNotContain(Shares(built),s=>s.Asset.Target==target);
        VerifyFinance(pending,built,owner,0UL);
        var operated=built.Advance();
        Assert.Equal(operated.Hash,built.Advance().Hash);
        Assert.Contains(Shares(operated),s=>s.Asset.Owner==owner&&s.Asset.Target==target&&s.Asset.DemandMicro>0UL);
        var stock=operated.State.SuefCapitalTracking!.Read(key,funded);
        Assert.Equal(funded,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
        Assert.Equal(stock.SurvivingMoneyMicro,provider.Primary.TileProductivityInputs(operated.State,owner,node,
            worker.Occupation.Value,worker.Commodity).Surviving);
        VerifyFinance(built,operated,owner,0UL);
        Assert.Throws<InvalidOperationException>(()=>first.Advance(productiveFunding:new[]{order with {MoneyMicro=affordable+1UL}}));
        Assert.Throws<InvalidOperationException>(()=>built.Advance(productiveConstruction:new[]{assignment}));

        // Independent road branch from the same provincial opening, not
        // imported from the native control or from the productive branch.
        var fork=first.Fork();
        var builder=first.State.Workers.Workers.Where(w=>fork.KnownLand(w.Owner).Crossings.Any(c=>
            c.A==w.TacticalTileId||c.B==w.TacticalTileId)).OrderByDescending(w=>first.State.Treasury.Get(w.Owner).CashScaled).First();
        var roadOwner=builder.Owner;
        var crossing=fork.KnownLand(roadOwner).Crossings.First(c=>c.A==builder.TacticalTileId||c.B==builder.TacticalTileId);
        ulong roadMoney=checked((ulong)BigInteger.Min(rate/2UL,first.State.Treasury.Get(roadOwner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        Assert.True(roadMoney>0UL);
        var roadOrder=new SuefEdgeFundingOrder(roadOwner,crossing.Edge,roadMoney);
        var roadPending=first.Advance(edgeFunding:new[]{roadOrder});
        var road=Assert.Single(roadPending.State.Constructions.Projects);
        Assert.False(road.IsActivated);
        Assert.Equal(roadMoney,road.FundedMoneyMicro);
        VerifyFinance(first,roadPending,roadOwner,roadMoney);
        var roadAssignment=new FoundationConstructionWorkerAssignment(builder.Id,road.Id);
        var roadBuilt=roadPending.Advance(edgeConstruction:new[]{roadAssignment});
        Assert.Equal(roadBuilt.Hash,roadPending.Advance(edgeConstruction:new[]{roadAssignment}).Hash);
        var roadPlayer=new SuefProvincePlayerSession(roadPending,roadOwner);
        var roadChoice=Assert.Single(roadPlayer.ConstructionChoices(builder.Id),c=>c.ProjectId==road.Id&&c.Edge==crossing.Edge);
        var roadIntent=new SuefRecomposedConstructionIntent(roadChoice,0UL);
        roadPlayer.ValidateConstruction(roadPending.Hash,roadIntent);
        Assert.Equal(roadBuilt.Hash,roadPlayer.SubmitConstruction(roadPending.Hash,roadIntent).OpeningHash);
        Assert.True(Assert.Single(roadBuilt.State.Constructions.Projects).IsActivated);
        var roadKey=new SuefCapitalAssetKey(roadOwner,null,crossing.Edge,null);
        Assert.Equal(roadMoney,roadBuilt.State.SuefCapitalTracking!.Read(roadKey,roadMoney).SurvivingMoneyMicro);
        Assert.DoesNotContain(Shares(roadBuilt),s=>s.Asset.Edge==crossing.Edge);
        VerifyFinance(roadPending,roadBuilt,roadOwner,0UL);
        var roadOperated=roadBuilt.Advance();
        Assert.Equal(roadOperated.Hash,roadBuilt.Advance().Hash);
        Assert.Contains(Shares(roadOperated),s=>s.Asset.Owner==roadOwner&&s.Asset.Edge==crossing.Edge&&s.Asset.Node==crossing.A);
        Assert.Contains(Shares(roadOperated),s=>s.Asset.Owner==roadOwner&&s.Asset.Edge==crossing.Edge&&s.Asset.Node==crossing.B);
        var roadStock=roadOperated.State.SuefCapitalTracking!.Read(roadKey,roadMoney);
        Assert.Equal(roadMoney,roadStock.SurvivingMoneyMicro+roadStock.CumulativeLossMoneyMicro);
        VerifyFinance(roadBuilt,roadOperated,roadOwner,0UL);
        Assert.Throws<InvalidOperationException>(()=>roadBuilt.Advance(edgeConstruction:new[]{roadAssignment}));
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(first.State));
        Assert.False(first.State.ProductiveInfrastructure.IsInitialized);
        Assert.False(first.State.Constructions.IsInitialized);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_PROVINCE_ECON07F3_INVESTMENT productive_funded={funded} productive_surviving={stock.SurvivingMoneyMicro} productive_loss={stock.CumulativeLossMoneyMicro} road_funded={roadMoney} road_surviving={roadStock.SurvivingMoneyMicro} road_loss={roadStock.CumulativeLossMoneyMicro} own_cash=true replay=true");
    }

    private static IEnumerable<SuefRealizedMaintenance.Share> Shares(SuefProvinceStationaryPublication p)
        =>p.Consequences.Consumption.Maintenance!.Buckets.SelectMany(b=>b.Shares);

    private static void VerifyFinance(SuefProvinceStationaryPublication before,SuefProvinceStationaryPublication after,
        CivilizationId investor,ulong funding)
    {
        Assert.Equal(before.State.Revision+1UL,after.State.Revision);
        Assert.Equal(after.State.Revision,after.State.SuefCapitalTracking!.SourceCycle);
        Assert.Equal(after.State.Revision,after.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
        foreach(var finance in after.Consequences.Sustainability!.Finances)
        {
            var prior=before.State.Treasury.Get(finance.Owner);
            var account=after.State.Treasury.Get(finance.Owner);
            var debit=finance.Owner==investor?GlobalArenaMoneyScale.FromMoneyMicro(funding):BigInteger.Zero;
            Assert.Equal(finance.NetBalanceScaled,account.CashScaled);
            Assert.Equal(prior.CashScaled+after.Consequences.Credits[finance.Owner]-debit-finance.BurdenScaled,account.CashScaled);
            Assert.Equal(prior.TotalInfrastructureInvestmentScaled+debit,account.TotalInfrastructureInvestmentScaled);
            Assert.Equal(prior.TotalSuefMaintenanceDebitsScaled+finance.BurdenScaled,account.TotalSuefMaintenanceDebitsScaled);
        }
        Assert.Equal(after.Hash,new CanonicalWorldStateHasher().Compute(after.Fork().Current));
    }
}
