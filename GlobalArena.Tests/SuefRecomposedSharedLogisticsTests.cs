using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedSharedLogisticsTests
{
    [Fact]
    public void MixedResourcesAndDetachedHistoryRetainActualGeography()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var state=SuefNewGame.ComposeFaultGenesis(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateLogisticsOpening();var policy=config.Rules.Cycle;
        var eligible=config.Roster.Civilizations.ToDictionary(o=>o,o=>(IReadOnlySet<FoundationAquaticBankAccess>)new HashSet<FoundationAquaticBankAccess>());
        var capture=provider.CaptureOpening(state,eligible);
        capture.Shared.RequireCyclePolicy(policy);
        var first=capture.Shared.Freeze(capture.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        foreach(var owner in eligible.Keys)
        {
            var graph=first.Sellers[owner].Autonomy.Graph;
            Assert.Equal(consumers.Binding,graph.RecomposedBinding);
            Assert.DoesNotContain(graph.Links,l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess);
            Assert.Equal(capture.Land[owner].MixedGroundLinks.Count,graph.Links.Count(l=>l.Kind==FoundationMixedFreightLinkKind.Ground));
        }
        var ownerWithRoute=capture.Land.First(p=>p.Value.MixedGroundLinks.Count>0);
        var ground=ownerWithRoute.Value.MixedGroundLinks[0];
        var origin=new StrategicCellId(ground.A.Ordinal);var target=new StrategicCellId(ground.B.Ordinal);
        var route=first.Sellers[ownerWithRoute.Key].FindRoute(origin,target);
        Assert.NotNull(route);
        const string unit="GA_TEST_CARGO";
        const ulong cargo=2_000_000UL;
        var evidence=new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),cargo,unit,ground.A,ground.B,route.Route);
        var deliveries=eligible.Keys.ToDictionary(o=>o,o=>(IReadOnlyList<FoundationAutonomyDeliveryEvidence>)(o==ownerWithRoute.Key?
            new[]{evidence}:Array.Empty<FoundationAutonomyDeliveryEvidence>()));
        var history=capture.Shared.Next(first,unit,deliveries,policy.CongestionRelaxation,policy.LearningRelaxation);
        Assert.Contains(history.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&q.ObservedCargoMicro==cargo);
        var checkpoint=history.CaptureCheckpoint();Assert.Equal(consumers.Binding,checkpoint.RecomposedBinding);
        Assert.Throws<InvalidOperationException>(()=>{_ = checkpoint.Identity;});
        var repeat=provider.CaptureOpening(state,eligible);
        var restored=repeat.Shared.Restore(checkpoint);
        Assert.Equal(checkpoint.ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            restored.CaptureCheckpoint().ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Equal(checkpoint.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            restored.CaptureCheckpoint().ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        var repriced=repeat.Shared.Freeze(repeat.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,restored,policy.PenaltyMicro);
        Assert.Equal(consumers.Binding,repriced.Sellers[ownerWithRoute.Key].Autonomy.Graph.RecomposedBinding);
        // Explicit detached local two-beach lake voyage: the same native
        // graph and audit, with separate terminal profiles at each shore.
        var lake=new StrategicCellId(16011UL);
        var shores=world.Topology.Cells[checked((int)lake.Value-1)].AdjacentCellIds
            .Where(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land).Take(2).ToArray();
        Assert.Equal(2,shores.Length);
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(world,shores.Append(lake).Select(Tile));
        var local=consumers.CreateGroundCoast().CaptureKnown(territory,ownerWithRoute.Key);
        var admission=consumers.CreateAquaticAdmission();
        var services=admission.CaptureTerritory(territory,local.Coasts.Select(c=>c.Quote));
        Assert.Equal(2,services.Ports.Count);
        var aquatic=new SuefAquaticResourceScope(admission.WaterFreight,services.Ports,services.Links,policy.Sensitivity,
            policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,seller:ownerWithRoute.Key);
        var graphLocal=aquatic.Freeze(local.Land,null,0U);
        var a=FoundationMixedLocation.Ground(shores[0]);var b=FoundationMixedLocation.Ground(shores[1]);
        var voyage=graphLocal.FindRoutes(a,new[]{b})[b];Assert.NotNull(voyage);Assert.Equal(2,voyage.Links.Count);
        Assert.All(voyage.Links,l=>Assert.Equal(FoundationMixedFreightLinkKind.PortAccess,l.Kind));
        var lakeHistory=aquatic.Next(graphLocal,new[]{(a,voyage,cargo)},null,0U,policy.CongestionRelaxation,policy.LearningRelaxation);
        Assert.Equal(2,lakeHistory.Quotes.Count);
        Assert.All(lakeHistory.Quotes,q=>Assert.Equal(cargo,q.ObservedCargoMicro));
        var native=new SuefPreparedAquaticFreight(donor.Surface,config.Rules.Logistics.SeaRate);
        Assert.Throws<ArgumentException>(()=>new SuefFrozenMixedFreight(local.Land,native,
            Array.Empty<FoundationAquaticPortQuote>(),Array.Empty<SuefAdmittedWaterLink>()));
        // Foreign raw geography and incomplete owner eligibility fail closed.
        Assert.Throws<ArgumentException>(()=>provider.CaptureOpening(state,new Dictionary<CivilizationId,IReadOnlySet<FoundationAquaticBankAccess>>()));
        Console.WriteLine($"GA_FAULT_SHARED sellers={eligible.Count} resources={capture.Shared.ReadProfiles().Count} loaded={history.Quotes.Count(q=>q.ObservedCargoMicro>0)} lake_ports={lakeHistory.Quotes.Count}");
    }
}
