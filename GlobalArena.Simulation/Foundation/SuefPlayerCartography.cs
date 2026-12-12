using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Geometry identities are scoped by the map's explicit resolutions.
// A regional board references the SAME physical tile rows, never copies
// terrain or grants ownership. No renderer or camera dependency.
internal sealed record SuefMapVertex(StrategicVertexId Id,SphericalPoint3 Position);
internal sealed record SuefMapTile(SuefPlayerTile State,SphericalPoint3 Center,
    IReadOnlyList<StrategicVertexId> Boundary,IReadOnlyList<StrategicCellId> Regions);
internal sealed record SuefMapRegion(StrategicCellId Id,SphericalPoint3 Center,
    IReadOnlyList<StrategicVertexId> Boundary,IReadOnlyList<PhysicalTacticalTileId> DisclosedTiles);
internal sealed record SuefMapRiver(PhysicalTacticalEdgeId Edge,StrategicVertexId From,
    StrategicVertexId To,long FlowRaw,SuefRetentionEdgeRole Role);
internal sealed record SuefPlayerMap(ulong Turn,GoldbergParameters Physical,
    GoldbergParameters Regional,IReadOnlyList<SuefMapTile> Tiles,
    IReadOnlyList<SuefMapVertex> PhysicalVertices,IReadOnlyList<SuefMapRegion> Regions,
    IReadOnlyList<SuefMapVertex> RegionalVertices,IReadOnlyList<SuefMapRiver> Rivers);

/// <summary>Trusted projection helper, called only with the bound player's
/// accepted snapshot. Never a state writer or an arbitrary terrain query.
/// Region outlines are pure geometry, not observations of hidden terrain.</summary>
internal sealed class SuefPlayerCartography
{
    private readonly SuefPreparedWorldGeography _geography;
    private readonly Dictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> _membership;
    private readonly Dictionary<StrategicEdgeId,SuefIntegratedRiverReading> _rivers;

    internal SuefPlayerCartography(SuefPreparedWorldGeography geography)
    {
        _geography=geography??throw new ArgumentNullException(nameof(geography));
        _membership=geography.Boards.SelectMany(b=>b.Value.Select(tile=>(Tile:tile,Region:b.Key)))
            .GroupBy(x=>x.Tile).ToDictionary(g=>g.Key,g=>
                (IReadOnlyList<StrategicCellId>)Array.AsReadOnly(g.Select(x=>x.Region)
                    .OrderBy(r=>r.Value).ToArray()));
        _rivers=geography.Surface.Edges.Where(e=>e.IsRiver && e.Residual.FlowRaw>0L)
            .ToDictionary(e=>e.Residual.Edge);
    }

    internal SuefPlayerMap Project(SuefPlayerSnapshot snapshot,long riverCutoffRaw)
    {
        if(riverCutoffRaw<=0L) throw new ArgumentOutOfRangeException(nameof(riverCutoffRaw));
        var topology=_geography.Surface.Source.World.PhysicalTopology;
        var fine=_geography.PhysicalGeometry;
        var coarse=_geography.RegionalGeometry;
        var disclosed=snapshot.Tiles.Select(t=>t.Tile.FineStrategicCellId).ToHashSet();
        var tiles=snapshot.Tiles.Select(t=>{
            var id=t.Tile.FineStrategicCellId;
            var cell=fine.GetCell(id);
            return new SuefMapTile(t,cell.Center,cell.BoundaryVertexIds,_membership[id]);
        }).ToArray();
        var regions=tiles.SelectMany(t=>t.Regions.Select(r=>(Region:r,Tile:t.State.Tile)))
            .GroupBy(x=>x.Region).OrderBy(g=>g.Key.Value).Select(g=>{
                var cell=coarse.GetCell(g.Key);
                return new SuefMapRegion(g.Key,cell.Center,cell.BoundaryVertexIds,
                    Array.AsReadOnly(g.Select(x=>x.Tile).OrderBy(t=>t.FineStrategicCellId.Value).ToArray()));
            }).ToArray();
        // A conservative first-view rule: both incident tiles must be
        // disclosed. Do not leak an unseen bank, river flow or terrain.
        // Iterate only disclosed incident edges rather than the globe.
        var rivers=disclosed.SelectMany(id=>topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds)
            .Distinct().OrderBy(id=>id.Value)
            .Where(id=>_rivers.TryGetValue(id,out var row) && row.Residual.FlowRaw>=riverCutoffRaw &&
                topology.Edges[checked((int)id.Value-1)].IncidentCellIds.All(disclosed.Contains))
            .Select(id=>{
                var row=_rivers[id];
                return new SuefMapRiver(new PhysicalTacticalEdgeId(topology.Parameters,id),
                    row.Residual.From,row.Residual.To,row.Residual.FlowRaw,row.Role);
            }).ToArray();
        static IReadOnlyList<SuefMapVertex> Vertices(StrategicSphericalGeometry geometry,
            IEnumerable<StrategicVertexId> ids)=>Array.AsReadOnly(ids.Distinct().OrderBy(id=>id.Value)
                .Select(id=>new SuefMapVertex(id,geometry.GetVertex(id).Position)).ToArray());
        return new(snapshot.Turn,topology.Parameters,_geography.RegionalTopology.Parameters,
            Array.AsReadOnly(tiles),Vertices(fine,tiles.SelectMany(t=>t.Boundary)),
            Array.AsReadOnly(regions),Vertices(coarse,regions.SelectMany(r=>r.Boundary)),
            Array.AsReadOnly(rivers));
    }
}
