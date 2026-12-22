using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedGroundCoastTests
{
    [Fact]
    public void NaturalStockAndRevealedRoutesUseFinalSurfaceAndActualResistance()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var provider=consumers.CreateGroundCoast();
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var opening=SuefNewGame.ComposeFaultGenesis(consumers,founders,config.Roster,config.Rules.Nutrition);
        Assert.Equal(opening.WorldBinding,provider.Binding);
        Assert.Equal(consumers.Logistics.Quotes.Count,provider.Stock.Count);
        var stock=provider.Stock.ToDictionary(r=>r.Edge);
        var quotes=consumers.Logistics.Quotes.ToDictionary(r=>r.Edge);
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        PhysicalTacticalEdgeId Edge(StrategicEdgeId id)=>new(world.Topology.Parameters,id);
        StrategicCell Cell(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)];
        bool Land(StrategicCellId id)=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
        bool Water(StrategicCellId id)=>world.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater;
        int ground=0,coast=0,wallGround=0;
        foreach(var e in world.Topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            bool g=Land(a)&&Land(b),c=(Land(a)&&Water(b))||(Land(b)&&Water(a));
            Assert.Equal(g||c,stock.ContainsKey(Edge(e.Id)));
            if(!g&&!c)continue;
            var q=quotes[e.Id];var r=provider.NaturalStock(Edge(e.Id));
            Assert.Equal(q.Rate,r.FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(q.Capital,r.NaturalConstructionCostMoneyMicro);
            Assert.Equal(q.Cargo,r.CargoMicroAtReferenceLoad);
            Assert.Equal(PhysicalTransportOwnershipKind.NoInfrastructure,r.OwnershipKind);
            Assert.Null(r.InfrastructureOwner);Assert.Null(r.CommittedInvestmentMoneyMicro);
            if(g)
            {
                ground++;Assert.Equal(q.GroundEffort!.Value,provider.GroundEffort(Edge(e.Id)));
                if(q.WallRaw>0)wallGround++;
                var geo=provider.GroundGeometry(Edge(e.Id),Tile(a));
                Assert.Equal(geo,q.GroundGeometry!.Value);
                var reverse=provider.GroundGeometry(Edge(e.Id),Tile(b));
                Assert.Equal(geo.Reverse(),reverse);
                Assert.Equal(geo.AscentRaw,reverse.DescentRaw);
                Assert.Equal(geo.PathLengthMicro,reverse.PathLengthMicro);
                Assert.Equal(geo.ResistanceRaw(100_000),q.ResistanceRaw);
                Assert.Equal(geo.ResistanceRaw(100_000),reverse.ResistanceRaw(100_000));
                Assert.True(geo.First.RunMicro>0&&geo.Second.RunMicro>0);
            }
            else coast++;
        }
        Assert.True(ground>0&&coast>0);
        foreach(var owner in config.Roster.Civilizations)
        {
            var capture=provider.CaptureOpening(opening,owner);
            var known=opening.SuefExploration!.KnownByOwner(owner).ToHashSet();
            Assert.Equal(consumers.Binding,capture.Land.RecomposedBinding);
            Assert.Equal(known.Where(t=>Land(t.FineStrategicCellId)).OrderBy(t=>t.FineStrategicCellId.Value).ToArray(),
                capture.Land.KnownLand.ToArray());
            Assert.All(capture.Coasts,c=>{
                Assert.Contains(Tile(c.Quote.Access.Land),known);
                Assert.Contains(Tile(new StrategicCellId(c.Quote.Access.Water.Ordinal)),known);
            });
            Assert.Equal(owner,capture.Land.Seller);
        }
        var seller=config.Roster.Civilizations.First();
        var lake=new StrategicCellId(16011UL);
        Assert.False(Land(lake));Assert.True(Water(lake));
        var shore=Cell(lake).AdjacentCellIds.First(id=>Land(id)&&Cell(id).AdjacentCellIds.Any(Land));
        var localIds=Cell(shore).AdjacentCellIds.Append(shore).SelectMany(c=>
            Cell(c).AdjacentCellIds.Append(c)).Distinct().Select(Tile).ToArray();
        var local=SuefRevealedTerritorySnapshot.FromPreparedFault(world,localIds);
        var localCapture=provider.CaptureKnown(local,seller);
        Assert.DoesNotContain(Tile(lake),localCapture.Land.KnownLand);
        var terminal=Assert.Single(localCapture.Coasts,c=>c.Quote.Access.Land==shore&&c.Quote.Access.Water.Ordinal==lake.Value);
        Assert.Throws<KeyNotFoundException>(()=>provider.GroundEffort(terminal.Edge));
        foreach(var c in localCapture.Coasts)
        {
            var r=stock[c.Edge];
            Assert.Equal(r.FreePhysicalCostMicroPerWholeCargoUnit,c.Quote.NaturalUnitCostMicro);
            Assert.Equal(r.NaturalConstructionCostMoneyMicro!.Value,c.Quote.ReferenceConstructionMoneyMicro);
            Assert.Equal(r.CargoMicroAtReferenceLoad,c.Quote.ReferenceCargoMicro);
        }
        var crossing=localCapture.Land.MixedGroundLinks.First(l=>l.A.Ordinal==shore.Value||l.B.Ordinal==shore.Value);
        var target=Tile(new StrategicCellId(crossing.A.Ordinal==shore.Value?crossing.B.Ordinal:crossing.A.Ordinal));
        var routes=localCapture.Land.FindRoutes(Tile(shore),new[]{target,Tile(lake)});
        Assert.Null(routes[Tile(lake)]);Assert.NotNull(routes[target]);
        Assert.True(routes[target]!.CostHalfMicro<=crossing.AtoBHalfMicro);
        Assert.Equal(Tile(shore),routes[target]!.Tiles[0]);
        Assert.Equal(target,routes[target]!.Tiles[^1]);
        var empty=provider.CaptureKnown(SuefRevealedTerritorySnapshot.FromPreparedFault(world,Array.Empty<PhysicalTacticalTileId>()),seller);
        Assert.Empty(empty.Coasts);Assert.Equal(0,empty.Land.KnownLandCount);
        var donorScout=new SuefMovementExplorationCandidate(donor.Surface,Tile(shore),donor.Surface.GameplayRiverCutoffRaw!.Value);
        Assert.Throws<ArgumentException>(()=>provider.CaptureKnown(SuefRevealedTerritorySnapshot.FromScout(donorScout),seller));
        Assert.Throws<InvalidOperationException>(()=>{_ = localCapture.Land.Identity;});
        Assert.Throws<ArgumentException>(()=>new SuefPreparedLandFreight(SuefPreparedLandTopology.FromPreparedFault(world),
            PhysicalTransportInfrastructureRuntimeState.CreateInitial(provider.Stock)));
        var native=WorldState.CreateSuefBound(donor,config.Roster,
            SuefNewGame.PlaceFounders(donor,new SuefPrimaryProduction(donor,config.Rules.Production,
                GlobalArena.Foundation.Agriculture.CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U)),
                new CommodityId(1U),new CommodityId(2U)),config.Roster,true,config.Rules.FounderMinimumCropOutputMicro),config.Rules.Nutrition);
        Assert.Throws<ArgumentException>(()=>provider.CaptureOpening(native,seller));
        Console.WriteLine($"GA_FAULT_GROUND_COAST ground={ground} coast={coast} wall_ground={wallGround}");
    }
}
