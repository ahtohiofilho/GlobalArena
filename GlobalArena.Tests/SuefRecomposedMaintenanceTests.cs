using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedMaintenanceTests
{
    [Fact]
    public void ActualReceiptsMaintainOpeningCapitalAndCarryLossIntoNextProduction()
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
        Assert.True(provider.SettleMaintenance);Assert.True(provider.LossPolicy!.ApplyExperimentalLoss);
        var empty=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        Assert.Empty(first.State.SuefCapitalTracking!.Entries);
        Assert.Empty(first.Close.Physical.InstalledDemand!.Contributions);
        var worker=first.State.Workers.Workers.OrderByDescending(w=>first.State.Treasury.Get(w.Owner).CashScaled).First();
        var owner=worker.Owner;var node=worker.TacticalTileId!.Value;
        var target=FoundationTerritorialProductionPolicy.Target(node,worker.Occupation!.Value,worker.Commodity);
        var key=new SuefCapitalAssetKey(owner,target,null,null);
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        var cash=first.State.Treasury.Get(owner).CashScaled;
        Assert.True(cash>=GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        ulong funded=checked((ulong)BigInteger.Min(rate/2UL,cash/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        var order=new SuefProductiveFundingOrder(owner,target,funded);
        var built=first.Advance(empty,new[]{order},new[]{new FoundationProductiveWorkerAssignment(worker.Id,1UL)});
        Assert.True(Assert.Single(built.State.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Empty(built.Close.Physical.InstalledDemand!.Contributions);
        Assert.Equal(funded,built.State.SuefCapitalTracking!.Read(key,funded).SurvivingMoneyMicro);
        var operated=built.Advance(empty);var replay=built.Advance(empty);
        Assert.Equal(operated.Hash,replay.Hash);
        var installed=operated.Close.Physical.InstalledDemand!;
        Assert.Contains(installed.Contributions,r=>r.Target==target&&r.DemandMicro>0UL&&r.InstalledMoneyMicro==funded);
        var loss=provider.LossPolicy!;
        var evidence=SuefCapitalLossAudit.ReadEvidence(installed,operated.State.Revision,
            operated.Sustainability!.Materials,loss.Weights,loss.Inertia);
        var expected=SuefVerifiedCapitalLossTransition.AdvanceEvidence(built.State,operated.Close.Physical.Ending,
            built.State.SuefCapitalTracking,evidence,loss.Inertia,operated.State.Revision);
        Assert.Equal(expected.Entries.ToArray(),operated.State.SuefCapitalTracking!.Entries.ToArray());
        var shared=SuefRecomposedMaintenance.ReadFinanceAndAdvance(operated.Close.Physical,operated.State.Revision,
            provider,operated.Close.Credits,operated.Close.Electrical,operated.Maintenance);
        Assert.Equal(expected.Entries.ToArray(),shared.Tracking!.Entries.ToArray());
        Assert.Equal(expected.SourceCycle,shared.Tracking.SourceCycle);
        Assert.Equal(expected.ResidualDenominator,shared.Tracking.ResidualDenominator);
        Assert.Equal(operated.Sustainability.Materials.ToArray(),shared.Sustainability!.Materials.ToArray());
        Assert.Equal(operated.Sustainability.Finances.ToArray(),shared.Sustainability.Finances.ToArray());
        var stock=operated.State.SuefCapitalTracking.Read(key,funded);
        Assert.True(stock.CumulativeLossMoneyMicro>0UL||stock.ResidualNumerator>0);
        Assert.Equal(funded,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
        Assert.Equal(funded,Assert.Single(operated.State.ProductiveInfrastructure.Projects).FundedMoneyMicro);
        foreach(var close in new[]{first,built,operated})
        {
            Assert.Equal(close.State.Revision,close.State.SuefCapitalTracking!.SourceCycle);
            Assert.Equal(close.State.Revision,close.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
            foreach(var finance in close.Sustainability!.Finances)
            {
                Assert.Equal(finance.NetBalanceScaled,close.State.Treasury.Get(finance.Owner).CashScaled);
                var before=close.Close.Physical.Beginning.Treasury;
                var prior=before.IsInitialized?before.Get(finance.Owner).TotalSuefMaintenanceDebitsScaled:BigInteger.Zero;
                Assert.Equal(finance.BurdenScaled,close.State.Treasury.Get(finance.Owner).TotalSuefMaintenanceDebitsScaled-prior);
            }
        }
        var next=operated.Advance(empty);
        var inputs=provider.Primary.TileProductivityInputs(operated.State,owner,node,worker.Occupation.Value,worker.Commodity);
        Assert.Equal(stock.SurvivingMoneyMicro,inputs.Surviving);
        Assert.All(next.Close.Physical.InstalledDemand!.Contributions,r=>Assert.Equal(stock.SurvivingMoneyMicro,r.InstalledMoneyMicro));
        Assert.Equal(SuefTileProductivityProjection.Project(operated.State,provider.Primary,
            next.Close.Physical.ProductionWorkers.ToDictionary(w=>w.Id),next.Close.Physical.Timeline),
            next.Close.Physical.Calendar.Production.ToArray());
        Assert.Equal(next.Hash,new GlobalArena.Simulation.CanonicalWorldStateHasher().Compute(next.Fork().Current));
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_MAINTENANCE funded={funded} surviving={stock.SurvivingMoneyMicro} lost={stock.CumulativeLossMoneyMicro} residual={stock.ResidualNumerator} revision={next.State.Revision}");
    }
}
