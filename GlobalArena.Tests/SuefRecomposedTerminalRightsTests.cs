using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedTerminalRightsTests
{
    [Fact]
    public void NaturalWorkTitleTariffAndStopShareRecomposedPhysicalResources()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var provider=consumers.CreateLogisticsOpening();var ground=consumers.CreateGroundCoast();
        var policy=config.Rules.Cycle;
        var seller=config.Roster.Civilizations[0];var foreign=config.Roster.Civilizations[1];
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        var lake=new StrategicCellId(16011UL);
        var shores=world.Topology.Cells[checked((int)lake.Value-1)].AdjacentCellIds
            .Where(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land).Take(2).ToArray();
        Assert.Equal(2,shores.Length);
        var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(world,shores.Append(lake).Select(Tile));
        var coasts=ground.CaptureKnown(territory,seller).Coasts;
        var own=coasts.Single(c=>c.Quote.Access.Land==shores[0]);
        var other=coasts.Single(c=>c.Quote.Access.Land==shores[1]);
        var active=new Dictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)>();
        var banks=new Dictionary<FoundationAquaticBankAccess,(CivilizationId Owner,ulong Money)>();
        var rates=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>();
        var groundRates=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>();
        var natural=provider.CaptureKnownRights(territory,seller,1UL,null,null,active,banks,rates,groundRates);
        Assert.Empty(natural.Scope.AdmittedPorts);
        Assert.Equal(2,natural.Scope.RepriceScales(null,0U).Count);
        var work=new[]{new FoundationPriorNodeWork(Tile(shores[0]),seller,0U,1_000_000U),
            new FoundationPriorNodeWork(Tile(shores[1]),foreign,0U,1_000_000U)};
        var covered=provider.CaptureKnownRights(territory,seller,2UL,1UL,work,active,banks,rates,groundRates);
        Assert.Equal(own.Quote.Access,Assert.Single(covered.Scope.AdmittedPorts));
        var stale=provider.CaptureKnownRights(territory,seller,3UL,1UL,work,active,banks,rates,groundRates);
        Assert.Empty(stale.Scope.AdmittedPorts);
        active.Add(own.Edge,(seller,own.Quote.ReferenceConstructionMoneyMicro));
        active.Add(other.Edge,(foreign,other.Quote.ReferenceConstructionMoneyMicro));
        var excluded=provider.CaptureKnownRights(territory,seller,1UL,null,null,active,banks,rates,groundRates);
        Assert.Equal(own.Quote.Access,Assert.Single(excluded.Scope.AdmittedPorts));
        Assert.Equal(own.Quote.Access,Assert.Single(excluded.Scope.RepriceScales(null,0U)).Access);
        const ulong tariff=17UL;
        rates.Add((foreign,seller),tariff);
        var paid=provider.CaptureKnownRights(territory,seller,1UL,null,null,active,banks,rates,groundRates);
        Assert.Equal(2,paid.Scope.AdmittedPorts.Count);
        Assert.True(paid.Scope.OwnActivatedSupplyPort(own.Quote.Access));
        Assert.False(paid.Scope.OwnActivatedSupplyPort(other.Quote.Access));
        var scales=paid.Scope.RepriceScales(null,0U);
        Assert.Equal(2,scales.Count);
        Assert.All(scales,s=>{Assert.Equal(consumers.Binding,s.RecomposedBinding);Assert.Null(s.Geography);});
        var mixed=paid.Scope.Freeze(paid.Land,null,0U);
        foreach(var stop in scales)
        {
            var link=Assert.Single(mixed.Links,l=>l.PortAccess==stop.Access);
            Assert.Equal(link.AtoBHalfMicro,stop.PhysicalHalfMicro);
            Assert.Equal(link.SellerTariffHalfMicro,stop.TariffHalfMicro);
        }
        var a=FoundationMixedLocation.Ground(shores[0]);var b=FoundationMixedLocation.Ground(shores[1]);
        var route=mixed.FindRoutes(a,new[]{b})[b];Assert.NotNull(route);
        Assert.Equal(2,route.Links.Count);Assert.Equal(2UL*tariff,route.ExternalTariffHalfMicro);
        var history=paid.Scope.Next(mixed,new[]{(a,route,2_000_000UL)},null,0U,policy.CongestionRelaxation,policy.LearningRelaxation);
        Assert.Equal(2,history.Quotes.Count);
        Assert.All(history.Quotes,q=>Assert.Equal(2_000_000UL,q.ObservedCargoMicro));
        // Independent river-bank title and transverse crossing title.
        var bank=consumers.Aquatic.Banks.First();
        var edge=world.Topology.Edges[checked((int)bank.Edge.Value-1)];
        var access=new FoundationAquaticBankAccess(bank.Cell,FoundationAquaticLocation.River(bank.Edge));
        var revealed=edge.IncidentCellIds.Concat(edge.IncidentVertexIds.SelectMany(v=>
            world.Topology.Vertices[checked((int)v.Value-1)].IncidentCellIds)).Distinct().Select(Tile);
        var riverTerritory=SuefRevealedTerritorySnapshot.FromPreparedFault(world,revealed);
        banks.Add(access,(foreign,config.Rules.Logistics.Construction.CoastBaseCostMoneyMicro));
        var river=provider.CaptureKnownRights(riverTerritory,seller,1UL,null,null,active,banks,rates,groundRates);
        var riverGraph=river.Scope.Freeze(river.Land,null,0U);
        var port=Assert.Single(riverGraph.Links,l=>l.PortAccess==access);
        Assert.Null(port.InventoryEdge);Assert.Null(port.GroundEdge);
        Assert.Equal(foreign,port.InfrastructureOwner);Assert.Equal(2UL*tariff,port.SellerTariffHalfMicro);
        var crossing=Assert.Single(riverGraph.Links,l=>l.GroundEdge==bank.Edge);
        Assert.Null(crossing.InfrastructureOwner);Assert.Equal(0UL,crossing.SellerTariffHalfMicro);
        // Native bank inventory may not attest a recomposed graph.
        var nativeAdmission=new SuefKnownAquaticAdmission(donor.Surface,config.Rules.Logistics.SeaRate);
        var nativeBanks=new SuefRiverBankInventory(nativeAdmission,Array.Empty<SuefRiverBankStock>());
        Assert.Throws<ArgumentException>(()=>new SuefFrozenMixedFreight(river.Land,null,
            Array.Empty<FoundationSpillMixedLink>(),nativeBanks,recomposedBinding:consumers.Binding));
        Console.WriteLine($"GA_FAULT_TERMINAL natural_coverage=1 coast_ports={paid.Scope.AdmittedPorts.Count} scale_profiles={history.Quotes.Count} river_tariff={port.SellerTariffHalfMicro}");
    }
}
