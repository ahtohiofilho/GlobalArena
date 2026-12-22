using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileFinalistReviewTests
{
    [Fact]
    public void DeterministicFinalistsShareNativeHorizonAndGrowthDoesNotDraw()
    {
        const ulong U=1_000_000UL;
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=first.Owner;var node=first.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+1UL),owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,node,first.Occupation);
        var topology=geography.Surface.Source.World.PhysicalTopology;
        WorldState.SuefGenesisExploration? genesis=null;SuefFounderStep step=default;
        foreach(var other in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(id=>geography.Surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id))
            .SelectMany(tile=>primary.Crops.Values.Select(item=>(Tile:tile,Item:item,
                Output:primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)))
            .Where(c=>c.Output>0UL).OrderByDescending(c=>c.Output)
            .ThenBy(c=>c.Tile.FineStrategicCellId.Value).ThenBy(c=>c.Item.Value))
        {
            var region=geography.Boards.Where(p=>p.Value.Contains(other.Tile.FineStrategicCellId))
                .OrderBy(p=>p.Key.Value).First().Key;
            var third=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+2UL),owner,region,other.Item,other.Output,
                PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,other.Tile,PhysicalWorkerOccupation.Agriculture);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
                new PhysicalWorkerRuntimeState(new[]{first,second,third},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(e=>
                (e.A==node&&e.B==other.Tile)||(e.B==node&&e.A==other.Tile)))continue;
            genesis=proposed;step=new(owner,third.Id,other.Tile,node);break;
        }
        Assert.NotNull(genesis);
        int effort=genesis!.QuoteTimedStep(step).Effort;
        var time=new SuefPhysicalCalendarPolicy(checked((uint)(effort*2)));
        var loss=rules.CapitalLossPolicy!;
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:rules.InventoryDemand!,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis,time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var none=Array.Empty<SuefFounderStep>();session.Advance(none);
        var opening=session.Current;var accepted=session.LatestAccepted;
        var paths=session.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var specialization=session.PreviewTileNutritionHorizon(paths,owner,node,first.Id,200,2000L);
        var selected=specialization.Options.Where(o=>o.First.Choice!.Orders.Count>0)
            .OrderByDescending(o=>o.Result(owner)).ThenBy(o=>o.First.Choice!.Item.Value).First();
        // The initial native economy must be able to afford the small
        // real funding; no cash injection or changed production contract.
        const ulong amount=1_000UL;
        Assert.True(opening.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(amount));
        var funding=new SuefProductiveFundingOrder(owner,
            new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture),amount);
        var permission=new SuefProvincialInvestmentPolicy(owner,
            new[]{new SuefProvincialInvestmentPermission(first.CellId,true,false,amount)},amount,0UL);
        var investment=session.AssessTileProductiveInvestment(permission,first.CellId,funding,second.Id,2*U);
        var migration=session.AssessTileMigration(step,2*U,0,200);
        var growth=session.AssessTileGrowth(owner,2*U,0,3);
        Assert.Throws<InvalidOperationException>(()=>session.CompareTileFinalists(owner,2,7,specialization,migration,investment,growth));
        var review=session.CompareTileFinalists(owner,2,8,specialization,migration,investment,growth);
        Assert.True(review.IsCurrent);Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(8,review.NativeCloseCount);
        Assert.Equal(3,review.Alternatives.Count);
        Assert.Equal(new SuefTileFinalistDeferral(SuefTileFinalistKind.DemographicGrowth,
            SuefTileFinalistDeferralReason.LotteryNeutralForecastRequired),Assert.Single(review.Deferred));
        var growthOnly=session.CompareTileFinalists(owner,2,1,growth:growth);
        Assert.Equal(0,growthOnly.NativeCloseCount);Assert.Empty(growthOnly.Baseline);Assert.Empty(growthOnly.Alternatives);
        Assert.Throws<InvalidOperationException>(()=>session.ForkForDiagnostics().CompareTileFinalists(owner,2,8,migration:migration));
        void Verify(IReadOnlyList<SuefTileFinalistTurn> rows,Func<SuefConsecutiveEconomicSession,SuefFirstEconomicPublication> firstClose)
        {
            var fork=session.ForkForDiagnostics();
            var closes=new[]{firstClose(fork),fork.Advance(none)};
            Assert.Equal(closes.Select(c=>c.Hash).ToArray(),rows.Select(r=>r.Hash).ToArray());
            for(int i=0;i<rows.Count;i++)
            {
                Assert.Empty(closes[i].Witness.GrowthReservations);
                var finance=closes[i].Sustainability!.Finances.Single(f=>f.Owner==owner);
                Assert.Equal(closes[i].State.Treasury.Get(owner).CashScaled,rows[i].CashScaled);
                Assert.Equal(finance.OperatingResultScaled,rows[i].OperatingResultScaled);
                Assert.Equal(finance.BurdenScaled,rows[i].MaintenanceScaled);
            }
        }
        Verify(review.Baseline,fork=>fork.Advance(none));
        foreach(var arm in review.Alternatives)
        {
            Assert.Equal(arm.Turns[^1].CashScaled-review.Baseline[^1].CashScaled,arm.IncrementalClosingCashScaled);
            switch(arm.Kind)
            {
                case SuefTileFinalistKind.Specialization:
                    Verify(arm.Turns,fork=>fork.Advance(none,occupationOrders:selected.First.Choice!.Orders));break;
                case SuefTileFinalistKind.Migration:
                    Verify(arm.Turns,fork=>fork.Advance(new[]{step}));break;
                case SuefTileFinalistKind.ProductiveCapital:
                    Verify(arm.Turns,fork=>fork.Advance(none,productiveFunding:new[]{funding},
                        productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)}));break;
                default:throw new InvalidOperationException("Unexpected finalist.");
            }
        }
        session.Advance(none);
        Assert.False(review.IsCurrent);Assert.Throws<InvalidOperationException>(()=>review.RequireMatches(session));
    }
}
