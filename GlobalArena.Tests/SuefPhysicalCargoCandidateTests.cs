using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPhysicalCargoCandidateTests
{
    [Fact]
    public void ExplicitLoadsPreserveEveryMicroGoodAndShareOnePolicyInstance()
    {
        var neutral=SuefExperimentalStartup.MilitaryCandidate(123456789UL,48,2);
        var candidate=SuefExperimentalStartup.MilitaryCandidate(123456789UL,48,2,differentiatedCargo:true);
        var a=neutral.Rules;var b=candidate.Rules;
        Assert.Same(b.Settlement.Cargo,b.Cycle.Cargo);
        Assert.Equal(a.Settlement.TaxRates.ToArray(),b.Settlement.TaxRates.ToArray());
        Assert.Equal(a.Settlement.Demand.Commodities,b.Settlement.Demand.Commodities);
        Assert.Equal(a.Logistics.Operating.LandBaseMicro,b.Logistics.Operating.LandBaseMicro);
        Assert.Equal(a.Logistics.Construction.LandBaseCostMoneyMicro,b.Logistics.Construction.LandBaseCostMoneyMicro);
        Assert.Equal(a.Production.CropYieldMicro,b.Production.CropYieldMicro);
        Assert.NotEqual(a.Settlement.Cargo.CargoUnitCode,b.Settlement.Cargo.CargoUnitCode);
        foreach(var item in b.Settlement.Demand.Commodities)
        {
            ulong load=SuefPhysicalCargoCandidate.LoadMicro(item);
            Assert.Equal(0UL,load%1_000_000UL);
            Assert.Equal(load,b.Cycle.Cargo.CargoMicro(item,1_000_000UL));
            Assert.Equal(load/1_000_000UL,b.Cycle.Cargo.CargoMicro(item,1UL));
            Assert.Equal(17UL*load/1_000_000UL,b.Cycle.Cargo.CargoMicro(item,17UL));
            Assert.Equal(1_000_000UL,a.Cycle.Cargo.CargoMicro(item,1_000_000UL));
            foreach(var profile in Enum.GetValues<FoundationPhysicalDemandProfile>())
                Assert.Equal(a.Settlement.Demand.IntensityMicroPerWorker(profile,item),
                    b.Settlement.Demand.IntensityMicroPerWorker(profile,item));
        }
        var gold=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Gold);
        Assert.Equal(1_000_000UL,b.Cycle.Cargo.CargoMicro(gold,1_000_000UL));
        Assert.Equal(4_000_000UL,b.Cycle.Cargo.CargoMicro(new CommodityId(2U),1_000_000UL));
        Assert.Equal(4*SuefMilitarySeaFreight.Burden(1_000_000UL,100UL),
            SuefMilitarySeaFreight.Burden(4_000_000UL,100UL));
    }

    [Fact]
    public void NativeSparseWorldUsesNewCargoPolicyAndReplaysAcceptedClose()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(123456789UL,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var game=config.Start();
        game.Player.Advance();
        Assert.Equal(1UL,game.Player.Snapshot().Turn);
        var close=Assert.IsType<SuefFirstEconomicPublication>(game.Session.LatestAccepted);
        Assert.Equal(SuefPhysicalCargoCandidate.UnitCode,close.State.Treasury.LastSettledCargoUnitCode);
        VerifyReceipts(close,config.Rules.Cycle.Cargo);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,game.Session);
        archive.Position=0;
        var replay=config.RestoreAcceptedPrepared(archive,game.Geography);
        Assert.Equal(close.Hash,replay.Session.LatestAccepted!.Hash);
    }

    [Fact]
    public void ActualAdjacentStoneDeliveriesUseDifferentiatedCargoInNativeRouteAudit()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new(false,true,true,true),template.World,1);
        var game=config.Start();
        var rules=config.Rules;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var geography=game.Geography;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var node=founder.TacticalTileId!.Value;
        var topology=geography.Surface.Source.World.PhysicalTopology;
        var stone=new CommodityId(2U);
        WorldState.SuefGenesisExploration? genesis=null;
        foreach(var id in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds)
        {
            if(geography.Surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land)continue;
            var tile=new PhysicalTacticalTileId(topology.Parameters,id);
            var output=primary.Quote(tile,PhysicalWorkerOccupation.Mining,stone).WholeTurnOutput;
            if(output==0UL)continue;
            var region=geography.Boards.Where(p=>p.Value.Contains(id)).OrderBy(p=>p.Key.Value).First().Key;
            var miner=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
                region,stone,output,PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,tile,PhysicalWorkerOccupation.Mining,tile);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
                new PhysicalWorkerRuntimeState(new[]{founder,miner},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(c=>(c.A==node&&c.B==tile)||(c.B==node&&c.A==tile)))continue;
            genesis=proposed;break;
        }
        Assert.NotNull(genesis);
        // Cheap, identical real adjacent route for the matched control:
        // isolate cargo conversion from the naturally varying terrain cost.
        var logistics=rules.Logistics with {Operating=rules.Logistics.Operating with {LandBaseMicro=10_000UL,DrainageMicro=0UL}};
        var provider=new SuefBoundNaturalLogistics(geography,logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true);
        var cargo=SuefPhysicalCargoCandidate.Create(rules.Settlement.Demand.Commodities);
        var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(rules.Settlement.Demand,cargo,rules.Settlement.TaxRates);
        var control=new SuefConsecutiveEconomicSession(genesis!,rules.Time,provider,rules.Settlement,rules.Cycle);
        var trial=new SuefConsecutiveEconomicSession(genesis!,rules.Time,provider,settlement,rules.Cycle with {Cargo=cargo});
        var a=control.Advance(Array.Empty<SuefFounderStep>());
        var b=trial.Advance(Array.Empty<SuefFounderStep>());
        VerifyReceipts(a,rules.Cycle.Cargo);
        VerifyReceipts(b,cargo);
        var old=Assert.Single(a.Economic.Result.Market.Sales,s=>s.Commodity==stone&&s.Destination==node&&s.Source!=node);
        var changed=Assert.Single(b.Economic.Result.Market.Sales,s=>s.Commodity==stone&&s.Destination==node&&s.Source!=node);
        Assert.Equal(old.Source,changed.Source);
        Assert.True(old.FreightScaled.Sign>0&&changed.FreightScaled.Sign>0);
        // Same route at the same opening: fourfold freight per good,
        // even if the endogenous allocation chooses different quantities.
        Assert.Equal(4*old.FreightScaled*changed.GoodsMicro,changed.FreightScaled*old.GoodsMicro);
        Assert.Equal(a.Economic.Result.Market.SoldGoodsMicro,b.Economic.Result.Market.SoldGoodsMicro);
        Assert.False(control.PolicyDigest().SequenceEqual(trial.PolicyDigest()));
        // The active provincial planner uses the multi-owner forecast.
        // Compare its frozen next close with a real native close.
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var territorialProvider=new SuefBoundNaturalLogistics(geography,logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var territorial=new SuefConsecutiveEconomicSession(genesis!,rules.Time,territorialProvider,settlement,rules.Cycle with {Cargo=cargo});
        var opening=territorial.Advance(Array.Empty<SuefFounderStep>());
        var paths=territorial.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var estimate=SuefMultiOwnerTerritorialBaseline.Compare(territorial,paths,2,4L);
        Assert.Same(opening.State,territorial.Current);
        Assert.Same(opening,territorial.LatestAccepted);
        var actual=territorial.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(actual.Witness.Supply.ToArray(),estimate.Inputs.SupplyLots.ToArray());
        Assert.Equal(actual.Witness.Demand.ToArray(),estimate.Inputs.DemandByCivilization.ToArray());
        foreach(var good in estimate.Goods)
        {
            var lines=actual.Witness.Lines.Where(l=>l.Commodity==good.Item).ToArray();
            Assert.Equal(lines.Length,good.Shipments.Count);
            foreach(var shipment in good.Shipments)
            {
                var line=Assert.Single(lines,l=>l.Seller==shipment.Seller&&l.Buyer==shipment.Buyer&&
                    l.SourceTile==shipment.Source&&l.BuyerTile==shipment.Target);
                Assert.Equal(line.GoodsMicro,shipment.GoodsMicro);
                Assert.Equal(line.PhysicalFreightScaled,shipment.FreightScaled);
                Assert.Equal(line.ExternalTollsScaled,shipment.ExternalTollsScaled);
            }
        }
        Console.WriteLine($"GA_LOGISTICS_FORECAST native_lines={actual.Witness.Lines.Count} forecast_lines={estimate.Goods.Sum(g=>g.Shipments.Count)} buyer_checks={estimate.BuyerChecks}");
        Console.WriteLine($"GA_LOGISTICS_CARGO stone_remote_goods={old.GoodsMicro}/{changed.GoodsMicro} freight={old.FreightScaled}/{changed.FreightScaled} cargo={rules.Cycle.Cargo.CargoMicro(stone,old.GoodsMicro)}/{cargo.CargoMicro(stone,changed.GoodsMicro)}");
    }

    private static void VerifyReceipts(SuefFirstEconomicPublication close,FoundationCommodityCargoConversionPolicy cargo)
    {
        var market=close.Economic.Result.Market;
        Assert.NotEmpty(market.Sales);
        var receipts=market.RouteAudits.SelectMany(a=>a.Deliveries).ToDictionary(r=>r.DeliveryOrdinal);
        Assert.Equal(market.Sales.Count,receipts.Count);
        Assert.All(market.RouteAudits,a=>Assert.Equal(cargo.CargoUnitCode,a.CargoUnitCode));
        foreach(var sale in market.Sales)
        {
            var receipt=receipts[sale.Ordinal];
            Assert.Equal(cargo.CargoMicro(sale.Commodity,sale.GoodsMicro),receipt.CargoMicro);
            ulong rate=receipt.Steps.Aggregate(0UL,(sum,r)=>checked(sum+r.PhysicalHalfMicro))+
                receipt.CoastalScales.Aggregate(0UL,(sum,r)=>checked(sum+r.PhysicalHalfMicro));
            Assert.Equal((BigInteger)receipt.CargoMicro*rate*5_000U,sale.FreightScaled);
            Assert.Equal((BigInteger)sale.GoodsMicro*sale.PriceMicro*10_000U,sale.GrossScaled);
        }
    }
}
