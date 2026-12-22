using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedExplorationTests
{
    [Fact]
    public void ReuseScoutAndLandKnowledgeWithoutSubstitutingDonorTerrain()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var on=SuefPreparedFaultWorld.Prepare(donor,true);
        var off=SuefPreparedFaultWorld.Prepare(donor,false);
        var lake=new StrategicCellId(16011UL);
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        PhysicalTacticalTileId Id(StrategicCellId id)=>new(on.Topology.Parameters,id);
        bool Land(SuefPreparedFaultWorld world,StrategicCellId id)=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
        Assert.False(Land(on,lake));Assert.True(Land(off,lake));
        var start=on.Topology.Cells[I(lake)].AdjacentCellIds.First(id=>Land(on,id)&&Land(off,id));
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(on,Id(start));
        var control=SuefMovementExplorationCandidate.FromPreparedFault(off,Id(start));
        Assert.Equal(scout.KnownTiles.ToArray(),control.KnownTiles.ToArray());
        Assert.Equal(on.Soil[I(lake)].Terrain,scout.KnownTerrainAt(Id(lake)));
        Assert.Equal(off.Soil[I(lake)].Terrain,control.KnownTerrainAt(Id(lake)));
        Assert.Equal(SuefExplorationStepResult.WaterBlocked,scout.TryStep(Id(lake)));
        Assert.Equal(SuefExplorationStepResult.Moved,control.TryStep(Id(lake)));
        Assert.Throws<ArgumentException>(()=>SuefMovementExplorationCandidate.FromPreparedFault(on,Id(lake)));
        Assert.Equal(Id(start),scout.Position);
        var unknown=on.Topology.Cells.First(c=>!scout.KnownTiles.Contains(Id(c.Id))).Id;
        Assert.Null(scout.KnownTerrainAt(Id(unknown)));
        Assert.Empty(scout.PlanKnownRoute(Id(unknown)));
        Assert.Equal(SuefExplorationStepResult.Unknown,scout.TryStep(Id(unknown)));
        Assert.Throws<NotSupportedException>(()=>scout.RenderForReview(2,scout.RiverCutoffRaw));

        var topology=SuefPreparedLandTopology.FromPreparedFault(on);
        Assert.Equal(SuefRecomposedGeographyBinding.FromPrepared(on),topology.RecomposedBinding);
        Assert.Throws<InvalidOperationException>(()=>{_ = topology.Identity;});
        var shared=new SuefRevealedTerritoryCandidate(scout);
        var before=shared.Freeze();
        Assert.True(before.BelongsToFault(on));Assert.False(before.BelongsToFault(off));
        Assert.False(before.BelongsTo(donor.Surface));
        Assert.Throws<ArgumentException>(()=>shared.Observe(control));
        Assert.Throws<ArgumentException>(()=>topology.Capture(control));
        var nativeTopology=new SuefPreparedLandTopology(donor.Surface);
        Assert.Throws<ArgumentException>(()=>nativeTopology.CaptureTerritory(before));
        Assert.True(before.WithAdditionalKnownTiles(new[]{Id(unknown)}).BelongsToFault(on));
        Assert.DoesNotContain(Id(unknown),before.KnownTiles);
        var revealed=topology.Capture(scout);
        Assert.Equal(scout.KnownTiles.Where(t=>Land(on,t.FineStrategicCellId)).ToArray(),revealed.Land.ToArray());
        Assert.DoesNotContain(Id(lake),revealed.Land);
        var known=scout.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        var rivers=on.Rivers.Rivers.Where(r=>r.IsRiver&&r.Edge.HasValue).Select(r=>r.Edge!.Value).ToHashSet();
        var expected=on.Topology.Cells[I(start)].IncidentEdgeIds.Select(e=>on.Topology.Edges[checked((int)e.Value-1)]).ToArray();
        foreach(var edge in expected)
        {
            var other=edge.IncidentCellIds.Single(c=>c!=start);
            bool visible=edge.IncidentCellIds.All(known.Contains)&&edge.IncidentVertexIds.All(v=>
                on.Topology.Vertices[checked((int)v.Value-1)].IncidentCellIds.All(known.Contains));
            SuefTacticalCrossingKind? crossing=visible?(rivers.Contains(edge.Id)?SuefTacticalCrossingKind.River:SuefTacticalCrossingKind.Ordinary):null;
            Assert.Equal(crossing,scout.KnownCrossingAt(Id(start),Id(other)));
            Assert.Equal(visible&&Land(on,other),scout.KnownLandEdgeAt(Id(start),Id(other)).HasValue);
        }
        var next=on.Topology.Cells[I(start)].AdjacentCellIds.First(id=>Land(on,id)&&scout.KnownStepEffort(Id(start),Id(id)).HasValue);
        long effort=scout.KnownStepEffort(Id(start),Id(next))!.Value;
        Assert.Equal(SuefExplorationStepResult.Moved,scout.TryStep(Id(next)));
        Assert.Equal(effort,scout.EffortSpent);
        shared.Observe(scout);
        Assert.Equal(scout.KnownTiles.ToArray(),shared.Freeze().KnownTiles.ToArray());
        Assert.Equal(topology.Capture(scout).Crossings.ToArray(),topology.CaptureTerritory(shared.Freeze()).Crossings.ToArray());
        Assert.Equal(Id(start),scout.PlanKnownRoute(Id(start))[^1]);
    }
}
