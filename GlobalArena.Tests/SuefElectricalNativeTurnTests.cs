using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefElectricalNativeTurnTests
{
    [Fact]
    public void NativeTurnFundsFromCashUsesIdleWorkAndReplaysElectricalClose()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();
        var rules=config.Rules;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;var node=founder.TacticalTileId!.Value;
        // One productive worker and one explicitly idle worker at an
        // actual known founder site. No cash grant or quoted demand rows.
        var idle=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            founder.DemandMultiplierMicro,node,PhysicalWorkerOccupation.Unassigned,node);
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,idle},true,true),rules.Nutrition);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var policy=new SuefElectricalPolicy(owner,node,FoundationGeneratorFamily.Solar,1UL,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,1_000_000UL)),
            1000UL,4,16L);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:game.Session.CurrentProvider.PrimaryProduction,purchasedGrowth:rules.Growth,
            inventoryDemand:rules.InventoryDemand,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:policy);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var commands=Array.Empty<SuefFounderStep>();
        var first=session.Advance(commands);
        var initial=first.Witness.Electrical!;
        Assert.Empty(initial.Installation.Fleet.Projects);
        Assert.Empty(initial.Close.Sales);
        Assert.Equal(1000UL,Assert.Single(initial.Close.Receipts).Maintenance.UnmetMicro);
        Assert.True(first.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(1UL));
        var second=session.Advance(commands);
        var funded=second.Witness.Electrical!;
        Assert.Equal(1UL,funded.FundedMoneyMicro);
        Assert.Equal(1UL,funded.UsedIdleWorkMicro);
        Assert.True(Assert.Single(funded.Installation.Fleet.Projects).IsActivated);
        Assert.Empty(funded.Close.Sales);
        var project=Assert.Single(second.State.Treasury.SuefElectricalProjects);
        Assert.Equal(owner,project.Owner);
        Assert.Equal(node,project.Node!.Value);
        Assert.Equal(1UL,project.FundedMoneyMicro);
        Assert.True(project.Activated);
        Assert.Equal(project.RequiredWorkMicro,project.CompletedWorkMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            second.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled-first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var third=session.Advance(commands);
        var active=third.Witness.Electrical!;
        Assert.Equal(0UL,active.FundedMoneyMicro);
        Assert.Equal(project,Assert.Single(third.State.Treasury.SuefElectricalProjects));
        Assert.Equal(second.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,
            third.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(1000UL,Assert.Single(active.Close.Sales).Dispatch.Transfer.DeliveredMicro);
        Assert.Equal(0UL,Assert.Single(active.Close.Receipts).Maintenance.UnmetMicro);
        var native=third.Witness.Accounts.Single();
        var electric=Assert.Single(active.Close.Finances);
        var finance=Assert.Single(third.Sustainability!.Finances);
        Assert.Equal(native.SellerNetScaled+native.RevenueTaxScaled+native.TollIncomeScaled+electric.CreditScaled,finance.CreditScaled);
        Assert.Equal(finance.NetBalanceScaled,third.State.Treasury.Get(owner).CashScaled);
        var report=SuefPlayerEconomicReport.Read(owner,session.Accepted);
        Assert.Equal(new BigInteger(1000),report.Commodities.Single(c=>c.Item==FoundationElectricityCommodity.Item).ProducedMicro);
        Assert.Equal(finance.OperatingResultScaled,report.History[^1].OperatingResultScaled);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(third.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(active.Digest(),restored.LatestAccepted.Witness.Electrical!.Digest());
        Assert.Equal(project,Assert.Single(restored.LatestAccepted.State.Treasury.SuefElectricalProjects));
        var next=session.Advance(commands);
        Assert.Equal(next.Hash,restored.Advance(commands).Hash);
    }
}
