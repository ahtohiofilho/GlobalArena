using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Presentation payload only. No prepared world, global basin graph,
// cross-cell cuts, or provenance for undisclosed water sources.
internal sealed record SuefScopedLakeReview(
    IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face> Faces,
    IReadOnlySet<StrategicCellId> ModeledLakeTiles,IReadOnlyList<SuefLakeRiverReview.Reach> Rivers)
{
    internal IReadOnlySet<SuefRetainedLakeFringe.LakeFace> CoastalFaces {get;init;}=
        new HashSet<SuefRetainedLakeFringe.LakeFace>();
    // Trusted cartography index, built once per physical world. Projection
    // visits only the disclosed cells and their incident edges.
    internal sealed class Index
    {
        private readonly StrategicTopology _topology;
        private readonly long _sea;
        private readonly ILookup<StrategicCellId,KeyValuePair<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>> _faces;
        private readonly ILookup<StrategicCellId,KeyValuePair<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>> _coastal;
        private readonly IReadOnlySet<StrategicCellId> _modeled;
        private readonly Dictionary<StrategicEdgeId,SuefLakeRiverReview.Reach> _rivers;

        internal Index(SuefPreparedFaultWorld world)
        {
            var lakes=world.ConservedLakes??throw new ArgumentException("Require conserved lake preparation.");
            _topology=world.Topology;_sea=world.Geography.SeaLevelRaw;
            _faces=lakes.WetGeometry.Faces.ToLookup(p=>p.Key.Cell);
            _coastal=lakes.CoastalFaces.ToLookup(p=>p.Key.Cell);
            var basins=lakes.Balance.Connectivity.Select(b=>b.Basin).ToHashSet();
            _modeled=world.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)&&basins.Contains(r.Basin))
                .Select(r=>r.Cell).ToHashSet();
            _rivers=lakes.RiverReview.Reaches.Where(r=>r.Exposed.Count>0).ToDictionary(r=>r.Edge);
        }
        internal bool HasExposed(StrategicEdgeId edge)=>_rivers.ContainsKey(edge);
        private bool BothKnown(StrategicEdgeId edge,IReadOnlySet<StrategicCellId> ids)=>
            _topology.Edges[checked((int)edge.Value-1)].IncidentCellIds.All(ids.Contains);
        internal SuefMapMouth? Mouth(StrategicEdgeId edge,IReadOnlySet<StrategicCellId> ids)
            =>BothKnown(edge,ids)&&_rivers.TryGetValue(edge,out var r)&&r.Continuation is { } m&&ids.Contains(m.Receiver)?
                new(m.Receiver,m.Approach.ShoreFraction!.Value):null;
        internal SuefScopedLakeReview Project(IReadOnlySet<StrategicCellId> ids,long cutoff)
        {
            var faces=ids.OrderBy(c=>c.Value).SelectMany(c=>_faces[c]).ToDictionary(p=>p.Key,p=>p.Value);
            var coastal=new HashSet<SuefRetainedLakeFringe.LakeFace>();
            foreach(var p in ids.OrderBy(c=>c.Value).SelectMany(c=>_coastal[c]))
            {
                // Nested wet polygons of the same fan: draw only the
                // higher plane, never two coincident surfaces.
                if(faces.TryGetValue(p.Key,out var inland)&&inland.RelativeLevelSumRaw>0L)continue;
                faces[p.Key]=p.Value;coastal.Add(p.Key);
            }
            var rivers=ids.SelectMany(c=>_topology.Cells[checked((int)c.Value-1)].IncidentEdgeIds)
                .Distinct().OrderBy(e=>e.Value).Where(e=>BothKnown(e,ids)&&_rivers.TryGetValue(e,out var r)&&r.FlowRaw>=cutoff)
                .Select(e=>{
                    var r=_rivers[e];
                    return r with {Continuation=r.Continuation is { } m&&ids.Contains(m.Receiver)?
                        m with {LevelSumRaw=checked(m.LevelSumRaw-2L*_sea)}:null};
                }).ToArray();
            return new(new System.Collections.ObjectModel.ReadOnlyDictionary<
                SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>(faces),
                ids.Where(_modeled.Contains).ToHashSet(),Array.AsReadOnly(rivers)){CoastalFaces=coastal};
        }
    }
}
