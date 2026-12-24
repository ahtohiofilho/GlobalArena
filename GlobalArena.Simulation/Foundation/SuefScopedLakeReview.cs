using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Trusted diagnostic projection boundary. The caller supplies the already
// disclosed map; a full review is never a grant of player knowledge.
internal sealed record SuefScopedLakeReview(
    IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face> Faces,
    IReadOnlySet<StrategicCellId> ModeledLakeTiles,IReadOnlyList<SuefLakeRiverReview.Reach> Rivers)
{
    internal static SuefPlayerMap Read(SuefPlayerMap candidate,SuefPlayerMap disclosed)
    {
        var world=candidate.FaultReview??throw new ArgumentException("Require locked candidate world.");
        var review=candidate.LakeMeshReview??throw new ArgumentException("Require candidate lake geometry.");
        if(!candidate.GeographyReview||disclosed.GeographyReview||disclosed.FaultReview is not null||
            disclosed.LakeMeshReview is not null||disclosed.ScopedLakeReview is not null||
            disclosed.Physical!=candidate.Physical||disclosed.Regional!=candidate.Regional||
            disclosed.Tiles.Any(t=>!t.State.KnownByScouts&&!t.State.UnitVisible&&!t.State.CommercialVisible))
            throw new ArgumentException("Require matching disclosed scope.");
        var ids=disclosed.Tiles.ToDictionary(t=>t.State.Tile.FineStrategicCellId);
        long sea=world.Geography.SeaLevelRaw;
        var rows=candidate.Tiles.Where(t=>ids.ContainsKey(t.State.Tile.FineStrategicCellId)).Select(row=>{
            var id=row.State.Tile.FineStrategicCellId;
            var scope=ids[id].State;
            var banks=world.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value)
                .Select(eid=>{
                    var edge=world.Topology.Edges[checked((int)eid.Value-1)];
                    var p=world.Relief.Bank(eid,id);
                    return new SuefMapReliefBank(new(world.Topology.Parameters,eid),edge.IncidentVertexIds[0],
                        edge.IncidentVertexIds[1],new(p.At(0)-sea,p.At(1)-sea,p.At(2)-sea,p.At(3)-sea,p.At(4)-sea));
                }).ToArray();
            return row with {State=row.State with {KnownByScouts=scope.KnownByScouts,UnitVisible=scope.UnitVisible,
                CommercialVisible=scope.CommercialVisible},RelativeElevationRaw=world.Relief.Center(id)-sea,
                ReliefBanks=Array.AsReadOnly(banks)};
        }).ToArray();
        if(rows.Length!=ids.Count)throw new ArgumentException("Foreign disclosed cell.");
        var vertexIds=rows.SelectMany(t=>t.Boundary).ToHashSet();
        var regionIds=rows.SelectMany(t=>t.Regions).ToHashSet();
        var regions=candidate.Regions.Where(r=>regionIds.Contains(r.Id)).Select(r=>r with {
            DisclosedTiles=Array.AsReadOnly(r.DisclosedTiles.Where(t=>ids.ContainsKey(t.FineStrategicCellId)).ToArray())
        }).ToArray();
        var regionalVertices=regions.SelectMany(r=>r.Boundary).ToHashSet();
        var faces=review.Geometry.Faces.Where(p=>ids.ContainsKey(p.Key.Cell)).ToDictionary(p=>p.Key,p=>p.Value);
        var rivers=review.RiverReview.Reaches.Where(r=>world.Topology.Edges[checked((int)r.Edge.Value-1)]
            .IncidentCellIds.All(ids.ContainsKey)).Select(r=>r with {
                WetSpans=Array.Empty<SuefLakeRiverReview.WetSpan>(),
                Continuation=r.Continuation is { } m&&ids.ContainsKey(m.Receiver)?
                    m with {LevelSumRaw=checked(m.LevelSumRaw-2L*sea)}:null
            }).ToArray();
        // Construct a fresh geographic diagnostic, without full-world
        // references, assets, accepted state, or cross-cell cut inventory.
        return new(disclosed.Turn,candidate.Physical,candidate.Regional,Array.AsReadOnly(rows),
            Array.AsReadOnly(candidate.PhysicalVertices.Where(v=>vertexIds.Contains(v.Id)).ToArray()),
            Array.AsReadOnly(regions),
            Array.AsReadOnly(candidate.RegionalVertices.Where(v=>regionalVertices.Contains(v.Id)).ToArray()),
            Array.Empty<SuefMapRiver>())
        {
            CalibratedRelief=candidate.CalibratedRelief,UsesConnectedOcean=candidate.UsesConnectedOcean,
            ScopedLakeReview=new(new System.Collections.ObjectModel.ReadOnlyDictionary<
                SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>(faces),
                review.ModeledLakeTiles.Where(ids.ContainsKey).ToHashSet(),Array.AsReadOnly(rivers))
        };
    }
}
