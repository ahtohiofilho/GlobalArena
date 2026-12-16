using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefElectricalOrdersTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitPlayerOrdersUseActualWorkerTimeAndReplayGeneratorAndLine(bool natural)
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;var node=founder.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,node,founder.Occupation,node);
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var edge=genesis.KnownLand(owner).Crossings.Where(c=>(c.A==node||c.B==node) &&
            genesis.IsKnownConstructionSite(owner,c.Edge,node)).OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First().Edge;
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var policy=new SuefElectricalPolicy(node.FineGoldbergParameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L,natural);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:game.Session.CurrentProvider.PrimaryProduction,purchasedGrowth:rules.Growth,
            inventoryDemand:rules.InventoryDemand,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:policy);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var commands=Array.Empty<SuefFounderStep>();
        var player=new SuefPlayerSession(session,owner,Array.Empty<SuefAiGrowthRequest>());
        var first=player.AdvanceWithReceipt().Publication;
        Assert.Empty(first.State.Treasury.SuefElectricalProjects);
        Assert.Empty(first.Witness.Electrical!.Close.Sales);
        Assert.True(first.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(2UL));
        var funding=new SuefElectricalFundingOrder[]{
            new(owner,node,null,FoundationGeneratorFamily.Solar,1UL),new(owner,null,edge,null,1UL)};
        var work=new[]{new SuefElectricalWorkOrder(second.Id,1UL,null)};
        Assert.Throws<ArgumentException>(()=>player.AdvanceWithElectricalOrders(
            new[]{funding[0] with {Owner=new CivilizationId(999UL)}},work));
        Assert.Throws<ArgumentException>(()=>player.AdvanceWithElectricalOrders(funding,work.Concat(work)));
        Assert.Same(first.State,session.Current);
        var built=player.AdvanceWithElectricalOrders(funding,work).Publication;
        var projects=built.State.Treasury.SuefElectricalProjects;
        Assert.Equal(2,projects.Count);
        Assert.True(projects.Single(p=>p.GeneratorId==1UL).Activated);
        Assert.False(projects.Single(p=>p.Edge==edge).Activated);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2UL),
            built.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled-first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var slices=built.Witness.Timeline.Where(s=>s.Worker==second.Id).ToArray();
        Assert.Equal(2,slices.Length);
        Assert.Equal(500_000U,slices[0].DurationMicro);
        Assert.Equal(1UL,slices[0].ElectricalGeneratorId);
        Assert.Equal(PhysicalWorkerActivity.Other,slices[0].Activity);
        Assert.Equal(500_000U,slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing,slices[1].Activity);
        Assert.Equal(1500UL,Assert.Single(built.Witness.Electrical!.Close.Receipts).Demand.Demand.RequestedMicro);
        Assert.Empty(built.Witness.Electrical.Close.Sales);
        Assert.Equal(2,player.Snapshot().OwnElectricalProjects.Count);
        // Exercise the real UI-neutral queued draft and its separate save
        // envelope on the same accepted world, not another generated map.
        var lineChoice=player.ElectricalChoices(second.Id).Single(c=>c.Edge==edge && !c.NewFunding);
        player.QueueElectricalConstruction(second.Id,lineChoice,0UL);
        Assert.Same(built.State,session.Current);
        Assert.Single(player.Snapshot().PendingElectricalWork);
        Assert.Empty(player.ProductionChoices(second.Id));
        player.CancelElectricalConstruction();
        Assert.Empty(player.Snapshot().PendingElectricalWork);
        player.QueueElectricalConstruction(second.Id,lineChoice,0UL);
        var intent=player.CaptureContinuation();
        using var draftArchive=new MemoryStream();
        SuefElectricalContinuationEnvelope.Write(draftArchive,node.FineGoldbergParameters,intent);
        draftArchive.Position=0;
        var decoded=SuefElectricalContinuationEnvelope.Read(draftArchive,node.FineGoldbergParameters,session);
        player=SuefPlayerSession.RestoreContinuation(session,owner,Array.Empty<SuefAiGrowthRequest>(),decoded);
        Assert.Equal(intent.ElectricalWork.ToArray(),player.Snapshot().PendingElectricalWork.ToArray());
        var finished=player.AdvanceWithReceipt().Publication;
        Assert.Empty(player.Snapshot().PendingElectricalWork);
        Assert.True(finished.State.Treasury.SuefElectricalProjects.Single(p=>p.Edge==edge).Activated);
        Assert.Equal(built.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,
            finished.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        ulong available=natural?(ulong)game.Geography.NaturalEnergy.At(node).SolarMicro*1000UL/1_000_000UL:1000UL;
        Assert.True(available>0UL);
        Assert.Equal(available,Assert.Single(finished.Witness.Electrical!.Close.Balance.Supply).Supply.AvailableMicro);
        Assert.Equal(available,Assert.Single(finished.Witness.Electrical.Close.Sales).Dispatch.Transfer.DeliveredMicro);
        Assert.Empty(finished.Witness.Electrical.Close.Balance.Lines);
        var next=player.AdvanceWithReceipt().Publication;
        Assert.Single(next.Witness.Electrical!.Close.Balance.Lines);
        Assert.Equal(2000UL,Assert.Single(next.Witness.Electrical.Close.Receipts).Demand.Demand.RequestedMicro);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(next.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(next.State.Treasury.SuefElectricalProjects.ToArray(),restored.Current.Treasury.SuefElectricalProjects.ToArray());
        Assert.Equal(funding,built.Witness.ElectricalFunding.ToArray());
        Assert.Equal(work,restored.Accepted[1].Witness.ElectricalWork.ToArray());
        Assert.Equal(player.AdvanceWithReceipt().Publication.Hash,restored.Advance(commands).Hash);
    }
}
