using Godot;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // A bounded, presentation-only neighborhood of the canonical mesh.
    // No terrain lookup, hidden elevations, state rows or new pick targets.
    private const int UnknownMeshCellBudget=4096;
    private static readonly Color UnknownMeshInk=new("#536060");
    private LocalView? _unknownMeshView;
    private SuefNeutralAtlasGeometry? _unknownMeshGeometry;
    private StrategicCellId? _unknownMeshSeed;
    private bool _unknownMeshRelief;
    private Vector2[] _unknownMeshLines=Array.Empty<Vector2>();
    private int _unknownMeshCells,_unknownMeshBuilds;

    private Vector2[] UnknownMeshLines(LocalView view)
    {
        var mesh=_map.NeutralGeometry;
        bool relief=ReliefActive;
        if(ReferenceEquals(_unknownMeshView,view)&&ReferenceEquals(_unknownMeshGeometry,mesh)&&
            relief==_unknownMeshRelief)return _unknownMeshLines;
        if(!ReferenceEquals(_unknownMeshGeometry,mesh))_unknownMeshSeed=null;
        _unknownMeshView=view;_unknownMeshGeometry=mesh;_unknownMeshRelief=relief;
        _unknownMeshCells=0;_unknownMeshLines=Array.Empty<Vector2>();
        _unknownMeshBuilds++;
        if(mesh is null||view.Tiles.Count==0)return _unknownMeshLines;

        float tilePixels=view.Scale*1.1f/_map.Physical.M;
        // When tiles would be tiny, keep the neutral texture instead of
        // submitting an unreadable planetary mesh.
        if(tilePixels<16f)return _unknownMeshLines;
        var normal=_navigation.Center(NorthAxis);
        var north=ViewNorth(_navigation);
        var right=north.Cross(normal).Normalized();
        Vector2 Screen(SphericalPoint3 point)
        {
            if(relief)return _playerRelief!.ProjectNeutralGround(point);
            var v=V(point);
            return view.Origin+new Vector2(v.Dot(right),-v.Dot(north))*view.Scale;
        }
        var topology=mesh.Topology;
        var geometry=mesh.Geometry;
        StrategicCell Cell(StrategicCellId id)=>topology.Cells[checked((int)id.Value-1)];
        float Alignment(StrategicCellId id)=>V(geometry.GetCell(id).Center).Dot(normal);

        // Walk on pure adjacency to the cell nearest the current focus.
        // A cached seed makes ordinary panning inexpensive. Even a long
        // jump is bounded; if the walk fails, render the neutral paper.
        var seed=_unknownMeshSeed??view.Tiles[0].Tile.State.Tile.FineStrategicCellId;
        bool arrived=false;
        for(int step=0;step<512;step++)
        {
            var best=seed;float alignment=Alignment(seed);
            foreach(var neighbor in Cell(seed).AdjacentCellIds)
            {
                float candidate=Alignment(neighbor);
                if(candidate>alignment){best=neighbor;alignment=candidate;}
            }
            if(best==seed){arrived=true;break;}
            seed=best;
        }
        if(!arrived)return _unknownMeshLines;
        _unknownMeshSeed=seed;
        float margin=Math.Max(32f,tilePixels*3f);
        var bounds=new Rect2(new Vector2(-margin,-margin),_canvas.Size+new Vector2(margin*2,margin*2));
        var seen=new HashSet<StrategicCellId>{seed};
        var pending=new Queue<StrategicCellId>();pending.Enqueue(seed);
        var edges=new HashSet<StrategicEdgeId>();
        var lines=new List<Vector2>();
        var vertices=new Dictionary<StrategicVertexId,Vector2>();
        Vector2 Vertex(StrategicVertexId id)
        {
            if(!vertices.TryGetValue(id,out var point))
            {
                point=Screen(geometry.GetVertex(id).Position);
                vertices.Add(id,point);
            }
            return point;
        }
        int cells=0;
        while(pending.Count>0)
        {
            var id=pending.Dequeue();
            var center=geometry.GetCell(id).Center;
            if(V(center).Dot(normal)<=0f||!bounds.HasPoint(Screen(center)))continue;
            if(++cells>UnknownMeshCellBudget)return _unknownMeshLines;
            var cell=Cell(id);
            foreach(var edgeId in cell.IncidentEdgeIds)
            {
                if(!edges.Add(edgeId))continue;
                var edge=topology.Edges[checked((int)edgeId.Value-1)];
                var a=Vertex(edge.IncidentVertexIds[0]);
                var b=Vertex(edge.IncidentVertexIds[1]);
                if(a.IsFinite()&&b.IsFinite()){lines.Add(a);lines.Add(b);}
            }
            foreach(var neighbor in cell.AdjacentCellIds)
                if(seen.Add(neighbor))pending.Enqueue(neighbor);
        }
        _unknownMeshCells=cells;
        _unknownMeshLines=lines.ToArray();
        return _unknownMeshLines;
    }

    private void DrawUnknownMesh(LocalView view)
    {
        if(!AtlasUnknownCanvasActive)return;
        var lines=UnknownMeshLines(view);
        if(lines.Length>0)_canvas.DrawMultiline(lines,UnknownMeshInk,1f,true);
    }
}
