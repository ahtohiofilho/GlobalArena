using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceAquaticGatewayTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RealAdmittedWaterVoyageUsesNativeExactLawWithoutGroundSubstitution(bool sea)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var policy=config.Rules.Cycle;var owner=config.Roster.Civilizations.First();
        var admission=consumers.CreateAquaticAdmission();
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        IEnumerable<StrategicCellId> Adjacent(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds;
        IEnumerable<StrategicCellId> Shores(StrategicCellId id)=>Adjacent(id).Where(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.Land);
        StrategicCellId left,right,waterLeft,waterRight;
        StrategicCellId[] known;
        if(sea)
        {
            var water=world.WaterGeometry;var book=admission.WaterFreight.Interior!;
            var contacts=water.Borders.Values.Where(b=>b.DirectPassage)
                .SelectMany(b=>new[]{(At:b.First,Other:b.Second),(At:b.Second,Other:b.First)})
                .ToLookup(p=>p.At,p=>p.Other);
            var candidate=(from middle in water.Tiles.Values.Where(t=>t.Open).OrderBy(t=>t.Cell.Value)
                from waterA in contacts[middle.Cell] from waterB in contacts[middle.Cell]
                where waterA.Value<waterB.Value&&!contacts[waterA].Contains(waterB)
                from l in Shores(waterA) from rr in Shores(waterB)
                where l!=rr&&!Adjacent(l).Contains(rr)&&book.CanPass(waterA,middle.Cell,waterB)&&
                    book.Quote(waterA,middle.Cell,waterB)!.Geometry.WidthQuanta>=book.WidthScale/10
                select (A:waterA,Middle:middle.Cell,B:waterB,Left:l,Right:rr)).First();
            left=candidate.Left;right=candidate.Right;waterLeft=candidate.A;waterRight=candidate.B;
            known=new[]{left,right,waterLeft,waterRight,candidate.Middle};
        }
        else
        {
            var lake=new StrategicCellId(16011UL);
            var shores=Shores(lake).Take(2).ToArray();Assert.Equal(2,shores.Length);
            left=shores[0];right=shores[1];waterLeft=waterRight=lake;
            known=new[]{left,right,lake};
        }
        var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(world,known.Select(Tile));
        var ground=consumers.CreateGroundCoast().CaptureKnown(territory,owner);
        var start=new FoundationAquaticBankAccess(left,FoundationAquaticLocation.Sea(waterLeft));
        var finish=new FoundationAquaticBankAccess(right,FoundationAquaticLocation.Sea(waterRight));
        var services=admission.CaptureTerritory(territory,ground.Coasts.Select(c=>c.Quote)
            .Where(q=>q.Access==start||q.Access==finish));
        Assert.Equal(2,services.Ports.Count);
        SuefAquaticResourceScope Scope(bool admitted)=>new(admission.WaterFreight,
            admitted?services.Ports:Array.Empty<FoundationAquaticPortQuote>(),services.Links,policy.Sensitivity,
            policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,seller:owner);
        var opening=Scope(true).FreezeExactOpening(ground.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        var item=new CommodityId(1U);
        var demand=new[]{new FoundationPhysicalCommodityDemandLine(Tile(right),owner,item,1,100UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demand,
            new[]{new FoundationPhysicalCommodityMarketDemand(Tile(right),item,1,100UL)},
            new[]{new FoundationPhysicalSupplyLot(Tile(left),owner,PhysicalWorkerOccupation.Agriculture,item,1,50UL)},
            new[]{item},2,100UL,50UL);
        // Deliberate distinct experimental provinces for a real water
        // connection; no modifications to the production partition.
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t==Tile(left)?1UL:2UL);
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,new[]{SuefProvinceGroundAdmission.From(ground.Land)});
        var gateways=SuefProvinceAquaticGateways.Prepare(local,
            new Dictionary<CivilizationId,SuefExactAutonomyOpening>{{owner,opening}});
        Assert.Equal(2,gateways.AdmittedPorts);Assert.Equal(2,gateways.Gateways.Count);
        var a=gateways.Gateways.Single(g=>gateways.TileOf(g.Key)==Tile(left)).Key;
        var b=gateways.Gateways.Single(g=>gateways.TileOf(g.Key)==Tile(right)).Key;
        Assert.NotEqual(a.Domain.Province,b.Domain.Province);
        Assert.Equal(0,gateways.Qualify(a,Array.Empty<SuefProvinceAquaticGatewayKey>()).Searches);
        Assert.Throws<ArgumentException>(()=>gateways.Qualify(a,new[]{a}));
        var batch=gateways.Qualify(a,new[]{b,b});
        Assert.Equal(1,batch.Searches);Assert.Equal(1,batch.RequestedTargets);
        var quote=Assert.Single(batch.Quotes);Assert.Equal(a,quote.From);Assert.Equal(b,quote.To);
        var witness=batch.Witness(b);
        Assert.Equal(witness.Cost.Exact,quote.PhysicalHalfMicro+quote.TariffHalfMicro);
        Assert.True(quote.PhysicalHalfMicro>0);Assert.Equal(BigInteger.Zero,quote.TariffHalfMicro);
        Assert.DoesNotContain(witness.Steps,s=>s.Link?.Kind==FoundationMixedFreightLinkKind.Ground);
        Assert.Equal(FoundationMixedLocation.Ground(left),witness.Steps[0].From);
        Assert.Equal(FoundationMixedLocation.Ground(right),witness.Steps[^1].To);
        Assert.Equal(2,witness.Steps.Count(s=>s.Link?.Kind==FoundationMixedFreightLinkKind.PortAccess));
        if(sea)
        {
            Assert.True(witness.Steps.Sum(s=>(decimal)s.SeaDistance)>0);
            Assert.Equal(2,witness.Steps.Count(s=>s.Link?.Kind==FoundationMixedFreightLinkKind.Aquatic));
            // No ground path exists in this deliberately small admission.
            var direct=opening.FindKnownRoutes(opening.CreateSearch(),left,new[]{right})[right];
            Assert.NotNull(direct);Assert.Equal(direct.Cost.Exact,witness.Cost.Exact);
        }
        var reverse=gateways.Qualify(b,new[]{a});
        Assert.Single(reverse.Quotes);
        var groundGraph=SuefProvinceGroundCorridors.Prepare(local,
            new[]{SuefProvinceGroundCostAdmission.From(ground.Land)},aquatic:gateways);
        Assert.Equal(2,groundGraph.GatewayAccess.Count);
        foreach(var access in groundGraph.GatewayAccess)
        {
            Assert.Equal(groundGraph.AnchorOf(access.Gateway.Domain),gateways.TileOf(access.Gateway));
            Assert.Equal(BigInteger.Zero,access.Departure.PhysicalHalfMicro);
            Assert.Equal(BigInteger.Zero,access.Arrival.PhysicalHalfMicro);
        }
        var network=SuefProvinceMixedNetwork.Compile(groundGraph.AnchorDomains,groundGraph.PassageQuotes,
            groundGraph.TransitQuotes,groundGraph.GatewayAccess,batch.Quotes.Concat(reverse.Quotes));
        var best=network.FindRoutes(a.Domain,new[]{b.Domain})[b.Domain];
        Assert.NotNull(best);
        Assert.True(best.PhysicalHalfMicro+best.TariffHalfMicro<=quote.PhysicalHalfMicro+quote.TariffHalfMicro);
        // The lake's shores may also have a direct ground connection.
        // Isolate the qualified water alternative when checking its exact cost.
        var waterNetwork=SuefProvinceMixedNetwork.Compile(groundGraph.AnchorDomains,
            Array.Empty<SuefProvinceGroundPassageQuote>(),Array.Empty<SuefProvinceGroundTransitQuote>(),
            groundGraph.GatewayAccess,batch.Quotes.Concat(reverse.Quotes));
        var mixed=waterNetwork.FindRoutes(a.Domain,new[]{b.Domain})[b.Domain];
        Assert.NotNull(mixed);
        Assert.Equal(quote.PhysicalHalfMicro,mixed.PhysicalHalfMicro);
        Assert.Equal(quote.TariffHalfMicro,mixed.TariffHalfMicro);
        if(sea)Assert.Equal(mixed.Legs.ToArray(),best.Legs.ToArray());
        Assert.Equal(new[]{SuefProvinceMixedLegKind.ToGateway,SuefProvinceMixedLegKind.Water,SuefProvinceMixedLegKind.FromGateway},
            mixed.Legs.Select(l=>l.Kind).ToArray());
        // Actual physical water route -> coarse clearing -> local endpoint
        // attribution -> exact replay and shared resource loads, no re-search.
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var physicalGraph=SuefProvinceGroundCorridors.Prepare(local,
            new[]{SuefProvinceGroundCostAdmission.From(ground.Land)},aquatic:gateways,sharedDemand:shared);
        var clearingNetwork=SuefProvinceMixedNetwork.Compile(physicalGraph.AnchorDomains,
            Array.Empty<SuefProvinceGroundPassageQuote>(),Array.Empty<SuefProvinceGroundTransitQuote>(),
            physicalGraph.GatewayAccess,batch.Quotes.Concat(reverse.Quotes));
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_WATER_FLOW_TEST",
            new[]{new FoundationCommodityCargoConversion(item,1_000_000UL)});
        var plan=SuefProvinceSharedMarket.Clear(1UL,physicalGraph.AccessQuotes,shared.Pools,physicalGraph.PoolAccess,
            clearingNetwork,cargo,new Dictionary<CivilizationId,uint>{{owner,0U}});
        var sale=Assert.Single(plan.Market.Receipts);
        Assert.Equal(50UL,sale.GoodsMicro);Assert.Equal(50UL,sale.CargoMicro);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan.Market,cargo);
        Assert.Throws<ArgumentException>(()=>physicalGraph.AuditGroundFlows(plan,endpoints));
        Assert.Throws<ArgumentException>(()=>physicalGraph.AuditMixedFlows(plan,endpoints,gateways,
            Array.Empty<SuefProvinceAquaticBatch>(),cargo.CargoUnitCode));
        var flow=physicalGraph.AuditMixedFlows(plan,endpoints,gateways,new[]{batch,reverse},cargo.CargoUnitCode);
        SuefProvinceAuditEquivalence.Equal(flow,physicalGraph.AuditMixedFlows(plan,endpoints,gateways,new[]{batch,reverse},cargo.CargoUnitCode,freshScratchReference:true));
        var native=Assert.Single(flow.AquaticAudits);
        var footprint=Assert.Single(flow.SellerFootprints);
        Assert.Equal(owner,footprint.Key);
        Assert.Equal(native.Deliveries.SelectMany(d=>d.Steps).SelectMany(s=>new[]{s.From,s.To})
            .Distinct().OrderBy(t=>t.Kind).ThenBy(t=>t.Ordinal).ToArray(),footprint.Value.ToArray());
        Assert.Empty(flow.Edges);
        var seller=Assert.Single(flow.SellerTradeLoads);
        Assert.Equal(owner,seller.Key);
        var expectedLoads=native.Deliveries.SelectMany(d=>d.Steps.Select(s=>
            SuefTradeTraversal.Canonical(s.From,s.To,s.Kind)))
            .GroupBy(k=>k).ToDictionary(g=>g.Key,g=>checked((ulong)g.Count()*50UL));
        Assert.NotEmpty(expectedLoads);
        Assert.Equal(expectedLoads.Count,seller.Value.Count);
        Assert.All(seller.Value,row=>Assert.Equal(expectedLoads[row.Traversal],row.CargoMicro));
        Assert.Equal(50UL,native.DeliveredCargoMicro);
        Assert.Equal(new SuefProvinceGroundFlowSite(Tile(left),50UL,0UL,0UL,50UL),
            flow.Sites.Single(s=>s.Tile==Tile(left)));
        Assert.Equal(new SuefProvinceGroundFlowSite(Tile(right),0UL,50UL,50UL,0UL),
            flow.Sites.Single(s=>s.Tile==Tile(right)));
        Assert.Equal(sale.FreightScaled,Assert.Single(flow.Receipts).FreightScaled);
        Assert.Equal(sale.TollScaled,Assert.Single(flow.Receipts).TollScaled);
        Assert.Equal(sale.NetScaled,Assert.Single(flow.Receipts).NetScaled);
        var close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,
            new Dictionary<CivilizationId,uint>{{owner,0U}});
        Assert.Equal(sale.NetScaled,Assert.Single(close.Producers).NetScaled);
        Assert.Equal(sale.GrossScaled,close.Consumption.ValueAt(owner,Tile(right)));
        Assert.Equal(sale.GrossScaled-sale.FreightScaled,Assert.Single(close.Treasuries).TotalScaled);
        Console.WriteLine($"GA_PROVINCE_ECON07D4_WATER_PASS sea={sea} gross={close.GrossScaled} freight={close.FreightScaled} reconciled=true");
        Assert.Contains(flow.Resources,x=>x.Resource.Kind==FoundationLogisticsResourceKind.MaritimeAccess&&
            x.Resource.Primary==left.Value&&x.Resource.Secondary==waterLeft.Value&&x.CargoMicro==50UL);
        Assert.Contains(flow.Resources,x=>x.Resource.Kind==FoundationLogisticsResourceKind.MaritimeAccess&&
            x.Resource.Primary==right.Value&&x.Resource.Secondary==waterRight.Value&&x.CargoMicro==50UL);
        Assert.All(flow.Resources,x=>Assert.True(x.CargoMicro>0UL));
        var back=Assert.Single(reverse.Quotes);
        var both=gateways.AuditUses(new[]{batch,reverse},new[]{
            new SuefProvinceWaterUse(1UL,a,b,item,50UL,quote.PhysicalHalfMicro,quote.TariffHalfMicro),
            new SuefProvinceWaterUse(2UL,b,a,item,30UL,back.PhysicalHalfMicro,back.TariffHalfMicro)},cargo.CargoUnitCode);
        Assert.Equal(2,both.Voyages.Count);
        Assert.Equal(80UL,both.Resources.Single(x=>x.Resource.Kind==FoundationLogisticsResourceKind.MaritimeAccess&&
            x.Resource.Primary==left.Value&&x.Resource.Secondary==waterLeft.Value).CargoMicro);
        Assert.Equal(80UL,both.Resources.Single(x=>x.Resource.Kind==FoundationLogisticsResourceKind.MaritimeAccess&&
            x.Resource.Primary==right.Value&&x.Resource.Secondary==waterRight.Value).CargoMicro);
        Console.WriteLine($"GA_PROVINCE_ECON07D3_WATER_PASS sea={sea} receipts={flow.Receipts.Count} resources={flow.Resources.Count} cargo=50 native_replay=true opposing_loads=80 no_new_search=true");
        Console.WriteLine($"GA_PROVINCE_ECON07B8_WATER_PASS sea={sea} nodes={network.Nodes} arcs={network.Legs.Count} exact_water_cost=true");
        var noPorts=Scope(false).FreezeExactOpening(ground.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        var unavailable=SuefProvinceAquaticGateways.Prepare(local,
            new Dictionary<CivilizationId,SuefExactAutonomyOpening>{{owner,noPorts}});
        Assert.Empty(unavailable.Gateways);Assert.Equal(0,unavailable.AdmittedPorts);
        Console.WriteLine($"GA_PROVINCE_ECON07B7_WATER_PASS sea={sea} gateways={gateways.Gateways.Count} searches={batch.Searches} steps={witness.Steps.Count} physical={quote.PhysicalHalfMicro} native_admission=true water_only=true");
    }

    [Fact]
    public void CoarseMixedFrontierPreservesGroundBypassAndIncludesBothPortAccessLegs()
    {
        var owner=new CivilizationId(1UL);
        SuefProvinceLocalDomainKey Domain(ulong i)=>new(new StrategicCellId(i),owner,1);
        var a=Domain(1);var b=Domain(2);var c=Domain(3);var d=Domain(4);var isolated=Domain(5);
        var ab=new SuefProvinceGroundCorridorKey(a,b);var bc=new SuefProvinceGroundCorridorKey(b,c);
        var gc=new SuefProvinceAquaticGatewayKey(c,1);var gd=new SuefProvinceAquaticGatewayKey(d,1);
        SuefProvinceGroundLegQuote Rate(int physical,int tariff=0)=>new(physical,tariff,100UL);
        var passages=new[]{
            new SuefProvinceGroundPassageQuote(ab,Rate(2),Rate(5),Rate(10)),
            new SuefProvinceGroundPassageQuote(bc,Rate(10),Rate(4),Rate(1))};
        var transit=new[]{new SuefProvinceGroundTransitQuote(new(ab,bc),Rate(2),2)};
        var access=new[]{new SuefProvinceGatewayAccessQuote(gc,Rate(3),Rate(9)),
            new SuefProvinceGatewayAccessQuote(gd,Rate(8),Rate(4))};
        var water=new[]{new SuefProvinceAquaticQuote(gc,gd,6,2)};
        var network=SuefProvinceMixedNetwork.Compile(new[]{a,b,c,d,isolated},passages,transit,access,water);
        var result=network.FindRoutes(a,new[]{a,c,d,isolated,d});
        Assert.Equal(4,result.Count);
        Assert.Empty(result[a]!.Legs);
        Assert.Null(result[isolated]);
        Assert.Equal(new BigInteger(14),result[c]!.PhysicalHalfMicro);
        var route=result[d]!;
        Assert.Equal(new BigInteger(27),route.PhysicalHalfMicro);
        Assert.Equal(new BigInteger(2),route.TariffHalfMicro);
        Assert.Equal(new[]{SuefProvinceMixedLegKind.GroundDeparture,SuefProvinceMixedLegKind.GroundTransit,
            SuefProvinceMixedLegKind.GroundArrival,SuefProvinceMixedLegKind.ToGateway,
            SuefProvinceMixedLegKind.Water,SuefProvinceMixedLegKind.FromGateway},route.Legs.Select(l=>l.Kind).ToArray());
        Assert.Null(network.FindRoutes(d,new[]{a})[a]);
        Assert.Throws<ArgumentException>(()=>network.FindRoutes(a,new[]{d with {Owner=new CivilizationId(2UL)}}));
        Assert.Throws<ArgumentException>(()=>SuefProvinceMixedNetwork.Compile(new[]{a,b,c,d,isolated},passages,transit,
            access.Take(1),water));
        var repeat=SuefProvinceMixedNetwork.Compile(new[]{isolated,d,c,b,a},passages.Reverse(),transit,access.Reverse(),water);
        Assert.Equal(route.Legs.ToArray(),repeat.FindRoutes(a,new[]{d})[d]!.Legs.ToArray());
        Console.WriteLine($"GA_PROVINCE_ECON07B8_MIXED_PASS nodes={network.Nodes} arcs={network.Legs.Count} ground_bypass=true water=true port_access=true");
    }
}
