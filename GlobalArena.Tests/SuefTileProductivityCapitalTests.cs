using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefTileProductivityCapitalTests
{
    private const ulong U=1_000_000UL;
    private readonly ITestOutputHelper _output;
    public SuefTileProductivityCapitalTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void NativeFundingCommissionMaintenanceAndSurvivingStockUseOneProductivityLaw()
    {
        // Reuse the established prosperous one-owner native capital fixture.
        // No artificial credit, capital injection or changed production rules.
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();
        var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=founder.Owner;var node=founder.TacticalTileId!.Value;
        Assert.Equal(PhysicalWorkerOccupation.Agriculture,founder.Occupation!.Value);
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),
            owner,founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,
            PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,node,founder.Occupation);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var loss=rules.CapitalLossPolicy!;var inventory=rules.InventoryDemand!;
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:inventory,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        // The native ledger is deployed during the first close, not genesis.
        ulong Stock(WorldState state)=>state.ProductiveInfrastructure.IsInitialized?
            SuefCapitalRead.Productive(state,state.ProductiveInfrastructure.Read(target)):0UL;
        ulong Reference(WorldState state)=>state.ProductiveInfrastructure.IsInitialized?
            state.ProductiveInfrastructure.Read(target).ReferenceMoneyMicro:
            FoundationTechnicalProductionCatalog.For(founder.Commodity).ReferenceCapitalMoneyMicro;
        ulong G=primary.Quote(node,founder.Occupation.Value,founder.Commodity).WholeTurnOutput;
        Assert.True(G>0UL);

        void Verify(WorldState opening,SuefFirstEconomicPublication closing)
        {
            var producers=closing.Witness.Timeline.Where(s=>s.Node==node&&s.Activity==PhysicalWorkerActivity.Producing).ToArray();
            BigInteger n=producers.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.DurationMicro);
            var people=opening.Workers.Workers.ToDictionary(w=>w.Id);
            BigInteger work=producers.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.DurationMicro*
                (opening.HumanEfficiency is {AppliesToProduction:true} ledger?
                    ledger.ReadProductionEfficiency(people[s.Worker],opening.Treasury.LastSettledEconomicCycleOrdinal):U));
            // Independent exact squared inequality: no rounded average,
            // no legacy capital multiplier, no second application of H.
            BigInteger r=Reference(opening);
            BigInteger a=r+Stock(opening),u=U;
            BigInteger numerator=(BigInteger)G*G*2*n*u*a*work*work;
            BigInteger denominator=(a*u*u+r*n*n)*u*u*u*u;
            BigInteger q=closing.Witness.Supply.Where(l=>l.Tile==node&&l.Owner==owner&&l.Commodity==founder.Commodity)
                .Aggregate(BigInteger.Zero,(sum,l)=>sum+l.CapacityMicroPerTurn);
            Assert.True(q*q*denominator<=numerator&&(q+1)*(q+1)*denominator>numerator);
            var finance=Assert.Single(closing.Sustainability!.Finances);
            Assert.Equal(finance.NetBalanceScaled,closing.State.Treasury.Get(owner).CashScaled);
            BigInteger priorDebit=opening.Treasury.IsInitialized?
                opening.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled:BigInteger.Zero;
            Assert.Equal(finance.BurdenScaled,closing.State.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled-priorDebit);
            _output.WriteLine($"GA_TILE_CAPITAL cycle={closing.State.Revision} opening_stock={Stock(opening)} closing_stock={Stock(closing.State)} effort={n} work={work} supply={q} maintenance={finance.BurdenScaled}");
        }

        var opening=session.Current;
        var first=session.Advance(commands);
        Verify(opening,first);
        const ulong funded=500_000UL;
        Assert.True(session.Current.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(funded));
        opening=session.Current;
        var funding=new SuefProductiveFundingOrder(owner,target,funded);
        var permission=new SuefProvincialInvestmentPolicy(owner,
            new[]{new SuefProvincialInvestmentPermission(founder.CellId,true,false,funded)},funded,0UL);
        var estimate=session.AssessTileProductiveInvestment(permission,founder.CellId,funding,second.Id,8*U);
        Assert.True(estimate.IsCurrent);
        Assert.Same(opening,session.Current);
        Assert.Equal(U/2,estimate.RequiredWorkMicro);
        Assert.Equal(0UL,estimate.SurvivingCapitalMicro);
        Assert.Equal(Reference(opening),estimate.ReferenceCapitalMicro);
        Assert.True(estimate.CommissionedOutputMicro>=estimate.BaselineOutputMicro);
        Assert.NotEmpty(estimate.AdditionalMaintenance);
        var buckets=first.Maintenance!.Buckets.ToDictionary(b=>(b.Owner,b.Node,b.Item),b=>b.Market);
        foreach(var row in estimate.AdditionalMaintenance)
        {
            var observed=buckets.GetValueOrDefault((owner,node,row.Item));
            Assert.Equal(observed,row.Delta.Observation);
            BigInteger? expectedCost=observed is null?null:
                (BigInteger)row.AdditionalDemandMicro*observed.BurdenScaled/observed.DemandMicro;
            Assert.Equal(expectedCost,row.CostScaled);
        }
        Assert.Equal(estimate.AdditionalMaintenance.All(r=>r.CostScaled.HasValue),estimate.MaintenanceCostScaled.HasValue);
        if(estimate.Score is { } score)
        {
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(funded),score.Quote.UpfrontMoneyScaled);
            Assert.Equal(U,score.Quote.DelayMicro);
            Assert.Equal(estimate.CommissionedReceiptScaled-estimate.BaselineReceiptScaled-estimate.MaintenanceCostScaled!.Value,
                score.Quote.IncrementalNetIncomePerTurnScaled);
        }
        var control=session.ForkForDiagnostics();
        var baselineClose=control.Advance(commands);
        Assert.Equal(estimate.BaselineOutputMicro,baselineClose.Witness.Supply.Where(s=>s.Tile==node&&s.Commodity==founder.Commodity)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn)));
        var build=session.ForkForDiagnostics();
        var buildClose=build.Advance(commands,productiveFunding:new[]{funding},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)});
        Assert.Equal(estimate.ConstructionOutputMicro,buildClose.Witness.Supply.Where(s=>s.Tile==node&&s.Commodity==founder.Commodity)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn)));
        Assert.Equal(funded,Stock(buildClose.State));
        // Assess both sizes on the same opening and verify exactly the
        // submitted funding/work against the ordinary native command path.
        var request=new SuefTileInvestmentAutomationRequest(permission,new[]{funded,funded/2},8*U,BigInteger.Zero,2);
        var automatic=session.ForkForDiagnostics();
        var automaticClose=automatic.AdvanceWithTileInvestmentAutomation(request,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,automaticClose.Status);
        Assert.Equal(node,automaticClose.AssessedTile!.Value);
        Assert.Equal(2,automaticClose.EvaluatedCandidates);
        var direct=session.ForkForDiagnostics();
        if(automaticClose.Submitted is { } selected)
        {
            var evidence=session.AssessTileProductiveInvestment(permission,founder.CellId,selected,
                automaticClose.Builder!.Value,request.HorizonMicro);
            Assert.True(evidence.Improving);
            Assert.Equal(direct.Advance(commands,productiveFunding:new[]{selected},
                productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(automaticClose.Builder.Value,1UL)}).Hash,
                automaticClose.Publication.Hash);
        }
        else Assert.Equal(baselineClose.Hash,automaticClose.Publication.Hash);
        var reversed=session.ForkForDiagnostics().AdvanceWithTileInvestmentAutomation(
            request with {Sizes=request.Sizes.Reverse().ToArray()},commands);
        Assert.Equal(automaticClose.Publication.Hash,reversed.Publication.Hash);
        var deferred=session.ForkForDiagnostics();
        var deferredClose=deferred.AdvanceWithTileInvestmentAutomation(request with {MaxCandidateChecks=1},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,deferredClose.Status);
        Assert.Equal(0,deferredClose.EvaluatedCandidates);
        Assert.Equal(1,deferredClose.RemainingTiles);
        Assert.Equal(baselineClose.Hash,deferredClose.Publication.Hash);
        var retried=deferred.AdvanceWithTileInvestmentAutomation(request,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,retried.Status);
        Assert.Equal(2,retried.EvaluatedCandidates);
        var disabled=session.ForkForDiagnostics().AdvanceWithTileInvestmentAutomation(
            request with {Policy=permission with {Provinces=Array.Empty<SuefProvincialInvestmentPermission>()}},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,disabled.Status);
        Assert.Equal(baselineClose.Hash,disabled.Publication.Hash);
        var manual=session.ForkForDiagnostics().AdvanceWithTileInvestmentAutomation(request,commands,
            productiveFunding:new[]{funding},productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manual.Status);
        Assert.Null(manual.Submitted);
        Assert.Equal(buildClose.Hash,manual.Publication.Hash);
        Assert.Same(opening,session.Current);
        var pending=session.Advance(commands,productiveFunding:new[]{funding});
        Assert.False(estimate.IsCurrent);
        Verify(opening,pending);
        Assert.False(Assert.Single(pending.State.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(0UL,Stock(pending.State));
        Assert.DoesNotContain(pending.OpeningInstalledDemand!.Contributions,c=>c.Target==target);

        opening=session.Current;
        var commissioned=session.Advance(commands,
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)});
        Verify(opening,commissioned);
        Assert.True(Assert.Single(commissioned.State.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(funded,Stock(commissioned.State));
        Assert.DoesNotContain(commissioned.OpeningInstalledDemand!.Contributions,c=>c.Target==target);
        Assert.Equal(U/2,commissioned.Witness.Timeline.Where(s=>s.Worker==second.Id&&s.ProductiveProjectId.HasValue)
            .Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));

        var fundedOpening=session.Current;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var degraded=session.Advance(commands);
        _output.WriteLine($"GA_TILE_CAPITAL funded_close_ms={clock.ElapsedMilliseconds}");
        Verify(fundedOpening,degraded);
        Assert.Contains(degraded.OpeningInstalledDemand!.Contributions,c=>c.Target==target&&c.InstalledMoneyMicro==funded);
        ulong surviving=Stock(degraded.State);
        Assert.InRange(surviving,1UL,funded-1UL);
        Assert.Equal(funded,degraded.State.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(funded,Stock(fundedOpening));

        opening=session.Current;
        clock.Restart();
        var next=session.Advance(commands);
        _output.WriteLine($"GA_TILE_CAPITAL degraded_close_ms={clock.ElapsedMilliseconds}");
        Verify(opening,next);
        Assert.Contains(next.OpeningInstalledDemand!.Contributions,c=>c.Target==target&&c.InstalledMoneyMicro==surviving);
        // Compare on identical N and H, rather than conflating the effect
        // of capital loss with changing nutrition and market conditions.
        var reference=opening.ProductiveInfrastructure.Read(target).ReferenceMoneyMicro;
        var primitive=FoundationTileProductivityLaw.TotalOutputMicro(G,2*U,0,reference);
        var survivingOutput=FoundationTileProductivityLaw.TotalOutputMicro(G,2*U,surviving,reference);
        var fullOutput=FoundationTileProductivityLaw.TotalOutputMicro(G,2*U,funded,reference);
        Assert.True(primitive<survivingOutput&&survivingOutput<fullOutput);
        Assert.Equal(0UL,genesis.Current.Revision);
    }
}
