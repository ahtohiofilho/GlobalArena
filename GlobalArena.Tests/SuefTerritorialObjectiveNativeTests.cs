using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialObjectiveNativeTests
{
    private readonly ITestOutputHelper _output;
    public SuefTerritorialObjectiveNativeTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void IsolatedTwoCloseAlternativesMatchNativeReceiptsFinanceAndNutrition()
    {
        // One owner, one productive tile, no external suppliers or buyers.
        // This is a diagnostic founder census, not a production start rule.
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var node=founder.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,node,founder.Occupation);
        var idle=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+2UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            founder.DemandMultiplierMicro,node,PhysicalWorkerOccupation.Unassigned);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second,idle},true,true),rules.Nutrition);
        var opening=genesis.Current;
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var objective=SuefTerritorialObjectivePreview.Compare(opening,primary,projection,
            rules.Settlement.Demand,owner,node,idle.Id,62);
        // Native references for the unchanged baseline, concentration and
        // every distinct winner of the four diagnostic objective functions.
        var concentration=objective.Options.Single(o=>o.Item==founder.Commodity);
        var cases=new[]{objective.Options[0],concentration,objective.Gross,objective.CurrentSurplus,
            objective.TwoCloseSurplus,objective.NutritionAware}.DistinctBy(o=>o.Item).ToArray();
        Assert.InRange(cases.Length,2,6);
        foreach(var option in cases)
        {
            var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
            var orders=option.Item is { } item?new[]{new SuefLocalOccupationOrder(owner,idle.Id,node,
                SuefLocalGrowthSurplus.Role(item),item)}:Array.Empty<SuefLocalOccupationOrder>();
            var commands=Array.Empty<SuefFounderStep>();
            var first=session.Advance(commands,occupationOrders:orders);
            var secondClose=session.Advance(commands);
            Verify(first,option.First);
            Verify(secondClose,option.Second);
            Assert.Equal(option.TwoCloseSurplus,session.Current.Treasury.Get(owner).CashScaled);
            _output.WriteLine($"TPD3B option={option.Item?.Value??0U} native_two_close_surplus={option.TwoCloseSurplus} first_h={option.First.Diets.Sum(d=>(long)d.EfficiencyMicro)} exact=true");
        }
        Assert.Same(opening,genesis.Current);
        Assert.Equal(0UL,opening.Revision);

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
                var demand=close.Witness.Demand.Single(d=>d.Owner==owner && d.Tile==node && d.Commodity==good.Item);
                var supply=close.Witness.Supply.Where(s=>s.Owner==owner && s.Tile==node && s.Commodity==good.Item)
                    .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
                var received=close.Witness.Lines.Where(l=>l.Buyer==owner && l.BuyerTile==node && l.Commodity==good.Item)
                    .Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
                var bucket=close.Maintenance!.Buckets.Single(b=>b.Owner==owner && b.Node==node && b.Item==good.Item);
                Assert.Equal(good.DemandMicro,demand.DemandMicro);
                Assert.Equal(good.ReceivedMicro,supply);
                Assert.Equal(good.ReceivedMicro,received);
                Assert.Equal(good.PriceMicro,bucket.PriceMicro);
                Assert.Equal(good.Maintenance.BurdenScaled,bucket.Market.BurdenScaled);
            }
            var native=close.Sustainability!.Finances.Single(f=>f.Owner==owner);
            Assert.Equal(predicted.GrossScaled,native.CreditScaled);
            Assert.Equal(predicted.MaintenanceScaled,native.BurdenScaled);
            Assert.Equal(predicted.OperatingSurplusScaled,native.OperatingResultScaled);
            var h=close.State.HumanEfficiency!;
            foreach(var diet in predicted.Diets)
            {
                var w=close.State.Workers.Workers.Single(w=>w.Id==diet.Worker);
                Assert.Equal(diet.EfficiencyMicro,h.ReadProductionEfficiency(w,close.State.Revision));
            }
        }
    }
}
