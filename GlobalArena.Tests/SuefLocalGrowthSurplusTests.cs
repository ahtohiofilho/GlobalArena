using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefLocalGrowthSurplusTests
{
    private readonly ITestOutputHelper _output;
    public SuefLocalGrowthSurplusTests(ITestOutputHelper output)=>_output=output;
    private static readonly PhysicalWorkerId Parent=new(1UL),Child=new(2UL);
    private static CommodityId Item(uint id)=>new(id);
    private static SuefLocalGrowthCommodity[] Rows(ulong crop=0UL,ulong wood=0UL,ulong installedWood=0UL)
        =>Enumerable.Range(1,20).Select(i=>new SuefLocalGrowthCommodity(Item((uint)i),
            i<=2?1_000_000UL:i<=8?1_250_000UL:50_000UL,
            i==1?installedWood:0UL,i<=2?1_000_000UL:i<=8?1_250_000UL:50_000UL,
            i==4?crop:i==1?wood:0UL)).ToArray();
    private static SuefLocalGrowthChoice[] Choices(ulong crop=0UL,ulong alternative=0UL,ulong wood=0UL,ulong stone=0UL)
        =>Enumerable.Range(1,20).Select(i=>new SuefLocalGrowthChoice(
            i==1?PhysicalWorkerOccupation.Forestry:i is >=3 and <=8?PhysicalWorkerOccupation.Agriculture:PhysicalWorkerOccupation.Mining,
            Item((uint)i),i==4?crop:i==3?alternative:i==1?wood:i==2?stone:0UL)).ToArray();
    private static SuefLocalGrowthEstimate Read(SuefLocalGrowthCommodity[] rows,SuefLocalGrowthChoice[] choices,ulong h=1_000_000UL)
        =>SuefLocalGrowthSurplus.Evaluate(rows,choices,new[]{Parent},Child,h,1_000_000UL,11UL,25UL);

    [Fact]
    public void ActualD5OutputsShowGrossChoiceCanDestroyIncrementalSurplus()
    {
        // D5/D7 accepted prior observations, one frozen incumbent and one
        // hypothetical full-turn newborn with the observed parent H.
        var result=Read(Rows(crop:1_693_350UL),Choices(crop:1_303_990UL,alternative:1_112_362UL),1_298_592UL);
        Assert.Equal(Item(3U),result.Choice!.Item);
        Assert.Equal(1_444_504UL,result.AddedSupplyMicro);
        Assert.Equal(new BigInteger(3_809_152_362_500_000L),result.Baseline.OperatingSurplusScaled);
        Assert.Equal(new BigInteger(39_578_453_153_360_000L),result.WithBirth.GrossScaled);
        Assert.Equal(result.WithBirth.GrossScaled,result.WithBirth.MaintenanceScaled);
        Assert.Equal(BigInteger.Zero,result.WithBirth.OperatingSurplusScaled);
        Assert.Equal(-result.Baseline.OperatingSurplusScaled,result.IncrementalOperatingSurplusScaled);
        Assert.All(result.WithBirth.Diets,d=>Assert.Equal(new BigInteger(1_407_309),d.EfficiencyMicro));
        Assert.True(result.WithBirth.Diets[0].EfficiencyMicro>result.Baseline.Diets[0].EfficiencyMicro);
        var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
            1UL,1_000_000UL,1_000_000UL*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,
            BigInteger.Zero,result.IncrementalOperatingSurplusScaled);
        Assert.Null(FoundationEconomicOpportunityComparison.Choose(new[]{quote},8_000_000UL,quote.UpfrontMoneyScaled));
    }

    [Fact]
    public void ConcentratedProductionMayJustifyPurchaseButInstalledMaintenanceCanReduceGain()
    {
        var result=Read(Rows(crop:1_500_000UL),Choices(crop:1_500_000UL));
        Assert.Equal(Item(4U),result.Choice!.Item);
        Assert.Equal(new BigInteger(2_282_175_000_000_000L),result.Baseline.OperatingSurplusScaled);
        Assert.Equal(new BigInteger(4_564_350_000_000_000L),result.WithBirth.OperatingSurplusScaled);
        Assert.Equal(result.Baseline.OperatingSurplusScaled,result.IncrementalOperatingSurplusScaled);
        var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
            1UL,1_000_000UL,1_000_000UL*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,
            BigInteger.Zero,result.IncrementalOperatingSurplusScaled);
        Assert.NotNull(FoundationEconomicOpportunityComparison.Choose(new[]{quote},8_000_000UL,quote.UpfrontMoneyScaled));
        var without=Read(Rows(wood:1_500_000UL),Choices(wood:1_500_000UL));
        var with=Read(Rows(wood:1_500_000UL,installedWood:1_000_000UL),Choices(wood:1_500_000UL));
        var before=Assert.Single(with.Baseline.Goods,g=>g.Item==Item(1U));
        var after=Assert.Single(with.WithBirth.Goods,g=>g.Item==Item(1U));
        Assert.Equal(2_000_000UL,before.DemandMicro);
        Assert.Equal(3_000_000UL,after.DemandMicro);
        Assert.Equal(BigInteger.Zero,with.IncrementalOperatingSurplusScaled);
        Assert.True(without.IncrementalOperatingSurplusScaled>with.IncrementalOperatingSurplusScaled);
    }

    [Fact]
    public void ZeroEfficiencyStillAddsDemandAndNoImaginaryProduction()
    {
        var result=Read(Rows(wood:1_500_000UL),Choices(wood:1_500_000UL),0UL);
        Assert.Null(result.Choice);
        Assert.Equal(0UL,result.AddedSupplyMicro);
        Assert.Equal(new BigInteger(4_082_480_000_000_000L),result.Baseline.OperatingSurplusScaled);
        Assert.Equal(-result.Baseline.OperatingSurplusScaled,result.IncrementalOperatingSurplusScaled);
        Assert.All(result.WithBirth.Diets,d=>Assert.Equal(BigInteger.Zero,d.EfficiencyMicro));
        var empty=Assert.Single(result.WithBirth.Goods,g=>g.Item==Item(4U));
        Assert.Null(empty.PriceMicro);
        Assert.Equal(2_500_000UL,empty.Maintenance.UnmetMicro);
    }

    [Fact]
    public void StableTieOrderAndExactPerWorkerFoodRemainder()
    {
        var choices=Choices(crop:1_000_001UL,alternative:1_000_001UL).Reverse().ToArray();
        var result=Read(Rows(),choices);
        Assert.Equal(Item(3U),result.Choice!.Item);
        Assert.Equal(1_000_001UL,result.AddedSupplyMicro);
        var first=FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
            Enumerable.Range(3,6).Select(i=>new FoundationRootNutritionInput(Item((uint)i),i==3?500_001UL:0UL,1_000_000UL)),11UL,25UL);
        var second=FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
            Enumerable.Range(3,6).Select(i=>new FoundationRootNutritionInput(Item((uint)i),i==3?500_000UL:0UL,1_000_000UL)),11UL,25UL);
        Assert.Equal(first.EfficiencyMicro,result.WithBirth.Diets[0].EfficiencyMicro);
        Assert.Equal(second.EfficiencyMicro,result.WithBirth.Diets[1].EfficiencyMicro);
    }

    [Fact]
    public void ParentWeightedMeanFloorsOnceAndRejectsInvalidInputs()
    {
        Assert.Equal(new BigInteger(-2),SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(new[]{
            (2,new BigInteger(-7)),(3,new BigInteger(2))}));
        Assert.Equal(new BigInteger(2),SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(new[]{
            (1,new BigInteger(5)),(3,new BigInteger(1))}));
        Assert.Throws<ArgumentException>(()=>SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(Array.Empty<(int,BigInteger)>()));
        Assert.Throws<ArgumentException>(()=>SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(new[]{(0,BigInteger.One)}));
        Assert.Throws<ArgumentException>(()=>Read(Rows()[..^1],Choices()));
        Assert.Throws<ArgumentException>(()=>Read(Rows(),Choices()[..^1]));
        var rows=Rows();
        rows[3]=rows[3] with {InstalledDemandMicro=1UL};
        Assert.Throws<ArgumentException>(()=>Read(rows,Choices()));
    }

    [Fact]
    public void ReassessmentIncludesIncumbentAndBothNativeLocalOrders()
    {
        var result=SuefLocalGrowthSurplus.EvaluateSingleFounderReassessment(
            Rows(crop:800_000UL),Choices(crop:800_000UL,alternative:1_500_000UL),
            Parent,Child,Item(4U),1_000_000UL,1_000_000UL,11UL,25UL);
        Assert.Equal(Item(3U),result.BaselineReassessed.FounderItem);
        Assert.Equal(Item(3U),result.FounderFirst.FounderItem);
        Assert.Equal(Item(4U),result.FounderFirst.NewbornItem);
        Assert.Equal(Item(4U),result.NewbornFirst.FounderItem);
        Assert.Equal(Item(3U),result.NewbornFirst.NewbornItem);
        Assert.Equal(result.FounderFirst.Scenario.OperatingSurplusScaled,result.NewbornFirst.Scenario.OperatingSurplusScaled);
        Assert.True(result.MinimumIncrementalScaled<result.MaximumIncrementalScaled);
        Assert.Throws<ArgumentException>(()=>SuefLocalGrowthSurplus.EvaluateSingleFounderReassessment(
            Rows(crop:800_001UL),Choices(crop:800_000UL,alternative:1_500_000UL),
            Parent,Child,Item(4U),1_000_000UL,1_000_000UL,11UL,25UL));
    }

    [Fact]
    public void ShadowReadsActualCandidateWithoutChangingAcceptedOpeningOrAi()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7);
        var game=config.Start();
        var session=game.Session;
        Assert.Equal(SuefLocalGrowthShadowEvidence.NoAcceptedClose,
            SuefLocalGrowthShadow.Read(session,config.Rules.Settlement.Demand,config.Human).Evidence);
        game.Player.Advance();
        var opening=session.Current;
        var accepted=Assert.Single(session.Accepted);
        foreach(var owner in config.Roster.Civilizations)
        {
            var reading=SuefLocalGrowthShadow.Read(session,config.Rules.Settlement.Demand,owner);
            Assert.Equal(SuefLocalGrowthShadowEvidence.CompleteConditional,reading.Evidence);
            var estimate=Assert.IsType<SuefLocalGrowthReassessment>(reading.Estimate);
            Assert.Single(estimate.Frozen.Baseline.Diets);
            Assert.Equal(2,estimate.FounderFirst.Scenario.Diets.Count);
            Assert.Equal(2,estimate.NewbornFirst.Scenario.Diets.Count);
            Assert.True(estimate.MinimumIncrementalScaled<=estimate.MaximumIncrementalScaled);
            Assert.Equal(20,estimate.FounderFirst.Scenario.Goods.Count);
        }
        Assert.Same(opening,session.Current);
        Assert.Same(accepted,Assert.Single(session.Accepted));
        Assert.All(opening.PurchasedDemography.Accounts,a=>Assert.Equal(0UL,a.PurchasedWorkers));
    }

    [Fact]
    public void ForwardForecastUsesPurchaseCloseDietAndCanSupportPositiveInvestment()
    {
        var estimate=SuefLocalGrowthSurplus.ForecastSingleFounder(
            Rows(crop:1_500_000UL),Choices(crop:1_500_000UL),Parent,Child,Item(4U),
            1_000_000UL,1_000_000UL,11UL,25UL);
        Assert.True(estimate.MinimumIncrementalScaled>new BigInteger(2_282_175_000_000_000L));
        Assert.Equal(estimate.MinimumIncrementalScaled,estimate.MaximumIncrementalScaled);
        var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
            1UL,1_000_000UL,GlobalArenaMoneyScale.FromMoneyMicro(1_000_000UL),BigInteger.Zero,
            estimate.MinimumIncrementalScaled);
        Assert.NotNull(FoundationEconomicOpportunityComparison.Choose(new[]{quote},8_000_000UL,quote.UpfrontMoneyScaled));
    }

    [Fact]
    public void NativeCandidateUsesConditionalDecisionAndRestoresFixedPlanning()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7);
        var game=config.Start();
        int evaluated=0,purchases=0,refusals=0;
        void Observe(SuefAiGrowthTurnReceipt receipt)
        {
            foreach(var row in receipt.Decisions)
            {
                var assessment=row.Result.Assessment;
                if(assessment?.Evidence!=SuefAiGrowthEvidence.CompleteConditional) continue;
                evaluated++;
                var forecast=Assert.IsType<SuefLocalGrowthForward>(assessment.LocalForecast);
                var quote=Assert.IsType<FoundationEconomicOpportunityQuote>(assessment.GrowthQuote);
                Assert.Equal(forecast.MinimumIncrementalScaled,quote.IncrementalNetIncomePerTurnScaled);
                var score=FoundationEconomicOpportunityComparison.Evaluate(quote,8_000_000UL);
                var reservations=receipt.Publication.Witness.GrowthReservations.Where(r=>r.Owner==row.Owner).ToArray();
                if(score.IncrementalMoneyNumerator.Sign>0)
                {
                    Assert.NotNull(assessment.PurchaseDraft);
                    Assert.Single(reservations);
                    Assert.Single(reservations[0].Parents);
                    purchases++;
                }
                else
                {
                    Assert.Null(assessment.PurchaseDraft);
                    Assert.Empty(reservations);
                    refusals++;
                }
            }
        }
        for(int i=0;i<4;i++) Observe(game.Player.AdvanceWithReceipt());
        Assert.True(evaluated>0);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,game.Session);
        archive.Position=0;
        var restored=config.RestoreAcceptedPrepared(archive,game.Geography);
        var resumed=SuefPlayerSession.RestoreContinuation(restored.Session,config.Human,config.Ai,
            game.Player.CaptureContinuation());
        var original=game.Player.AdvanceWithReceipt();
        var replayed=resumed.AdvanceWithReceipt();
        Observe(original);
        Assert.Equal(original.Publication.Hash,replayed.Publication.Hash);
        Assert.Equal(original.Decisions.Select(d=>(d.Owner,d.Result.Assessment?.Evidence,
            d.Result.Assessment?.GrowthQuote)).ToArray(),
            replayed.Decisions.Select(d=>(d.Owner,d.Result.Assessment?.Evidence,
            d.Result.Assessment?.GrowthQuote)).ToArray());
        Assert.Equal(evaluated,purchases+refusals);
        Assert.All(game.Session.Current.PurchasedDemography.Accounts,a=>Assert.InRange(a.PurchasedWorkers,0UL,1UL));
        _output.WriteLine($"J6C2C2 RESULT seed=20261013 turns=5 evaluated={evaluated} purchases={purchases} refusals={refusals} resumed_hash=true");
    }
}
