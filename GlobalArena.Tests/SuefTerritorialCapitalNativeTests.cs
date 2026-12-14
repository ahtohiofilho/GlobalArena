using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialCapitalNativeTests
{
    private readonly ITestOutputHelper _output;
    public SuefTerritorialCapitalNativeTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void CommissionedSharedCapitalAndDegradedOpeningMatchNativeSupply()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        // Explicit prosperous crop fixture to finance real construction
        // without injecting cash. Not a candidate recipe calibration.
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var node=founder.TacticalTileId!.Value;
        Assert.Equal(PhysicalWorkerOccupation.Agriculture,founder.Occupation!.Value);
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,node,founder.Occupation);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var loss=rules.CapitalLossPolicy!;
        var inventory=rules.InventoryDemand!;
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:inventory,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:projection);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var commands=Array.Empty<SuefFounderStep>();
        session.Advance(commands);
        const ulong funded=500_000UL;
        Assert.True(session.Current.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(funded));
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var construction=session.Advance(commands,productiveFunding:new[]{new SuefProductiveFundingOrder(owner,target,funded)},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)});
        Assert.True(Assert.Single(construction.State.ProductiveInfrastructure.Projects).IsActivated);
        ulong Stock(WorldState state)=>SuefCapitalRead.Productive(state,state.ProductiveInfrastructure.Read(target));
        Assert.Equal(funded,Stock(session.Current));

        SuefTerritorialObjectiveOption Predict(WorldState opening)
        {
            var installed=SuefInstalledDemand.Project(opening,provider,inventory).Demand;
            Assert.NotEmpty(installed);
            var objectives=SuefTerritorialObjectivePreview.Compare(opening,primary,projection,
                rules.Settlement.Demand,owner,node,founder.Id,40,installed);
            Assert.Equal(founder.Commodity,objectives.Options[0].Item);
            return objectives.Options[0];
        }
        var fundedOpening=session.Current;
        var frozen=Predict(fundedOpening);
        var first=session.Advance(commands);
        Verify(first,frozen.First);
        ulong surviving=Stock(first.State);
        Assert.InRange(surviving,1UL,funded-1UL);
        Assert.Equal(funded,first.State.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        var refreshed=Predict(first.State);
        var next=session.Advance(commands);
        Verify(next,refreshed.First);
        var fixedCapitalSupply=frozen.Second.Goods.Single(g=>g.Item==founder.Commodity).ReceivedMicro;
        var actualSupply=refreshed.First.Goods.Single(g=>g.Item==founder.Commodity).ReceivedMicro;
        Assert.True(actualSupply<fixedCapitalSupply);
        Assert.Equal(funded,Stock(fundedOpening));
        _output.WriteLine($"TPD3C funded={funded} surviving={surviving} next_stock={Stock(next.State)} frozen_supply={fixedCapitalSupply} actual_supply={actualSupply} frozen_surplus={frozen.Second.OperatingSurplusScaled} actual_surplus={refreshed.First.OperatingSurplusScaled}");
        Assert.Equal(0UL,genesis.Current.Revision);

        void Verify(SuefFirstEconomicPublication close,SuefLocalGrowthScenario predicted)
        {
            Assert.All(close.Witness.Lines,l=>{
                Assert.Equal(owner,l.Seller);Assert.Equal(owner,l.Buyer);
                Assert.Equal(node,l.SourceTile);Assert.Equal(node,l.BuyerTile);
                Assert.Equal(BigInteger.Zero,l.PhysicalFreightScaled);
                Assert.Equal(BigInteger.Zero,l.ExternalTollsScaled);
            });
            foreach(var good in predicted.Goods)
            {
                var bucket=close.Maintenance!.Buckets.Single(b=>b.Owner==owner && b.Node==node && b.Item==good.Item);
                ulong supply=close.Witness.Supply.Where(s=>s.Owner==owner && s.Tile==node && s.Commodity==good.Item)
                    .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
                Assert.Equal(good.ReceivedMicro,supply);
                Assert.Equal(good.ReceivedMicro,bucket.Market.ReceivedMicro);
                Assert.Equal(good.DemandMicro,bucket.Market.DemandMicro);
                Assert.Equal(good.PriceMicro,bucket.PriceMicro);
                Assert.Equal(good.Maintenance.BurdenScaled,bucket.Market.BurdenScaled);
            }
            var finance=close.Sustainability!.Finances.Single(f=>f.Owner==owner);
            Assert.Equal(predicted.GrossScaled,finance.CreditScaled);
            Assert.Equal(predicted.OperatingSurplusScaled,finance.OperatingResultScaled);
            foreach(var diet in predicted.Diets)
            {
                var person=close.State.Workers.Workers.Single(w=>w.Id==diet.Worker);
                Assert.Equal(diet.EfficiencyMicro,close.State.HumanEfficiency!.ReadProductionEfficiency(person,close.State.Revision));
            }
        }
    }
}
