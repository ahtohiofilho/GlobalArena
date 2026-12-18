using Godot;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Batch existing screen-space polygons, not a second geography or LOD.
    // Keep one cached mesh per canvas; camera or source changes replace it.
    // Tile hit tests and authoritative projections remain untouched.
    private sealed class CartographicBatch
    {
        internal LocalView View {get;}
        internal Vector2 Size {get;}
        internal bool Outlines {get;}
        internal ViewTile[] VisibleTiles {get;}
        internal ArrayMesh? Fill {get;}
        internal Vector2[] Edges {get;}
        internal int TriangleCount {get;}

        internal CartographicBatch(LocalView view,Vector2 size,bool outlines,Func<SuefPlayerTile,Color> tint)
        {
            View=view;Size=size;Outlines=outlines;
            VisibleTiles=view.Tiles.Where(t=>OnCanvas(t,size)).ToArray();
            var points=new List<Vector2>();
            var colors=new List<Color>();
            var indices=new List<int>();
            var edges=new List<Vector2>();
            foreach(var tile in VisibleTiles)
            {
                var polygon=tile.Polygon;
                if(polygon.Length<3)continue;
                var color=tint(tile.Tile.State);
                int start=points.Count;
                foreach(var p in polygon){points.Add(p);colors.Add(color);}
                // Canonical projected convex polygons; a fan exactly
                // covers their footprint. Match Godot clockwise winding.
                for(int i=1;i+1<polygon.Length;i++)
                {
                    int a=start,b=start+i,c=start+i+1;
                    if((points[b]-points[a]).Cross(points[c]-points[a])<0f)(b,c)=(c,b);
                    indices.Add(a);indices.Add(b);indices.Add(c);
                }
                if(outlines)
                    for(int i=0;i<polygon.Length;i++)
                    {edges.Add(polygon[i]);edges.Add(polygon[(i+1)%polygon.Length]);}
            }
            TriangleCount=indices.Count/3;
            Edges=edges.ToArray();
            if(indices.Count==0)return;
            var arrays=new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex]=points.ToArray();
            arrays[(int)Mesh.ArrayType.Color]=colors.ToArray();
            arrays[(int)Mesh.ArrayType.Index]=indices.ToArray();
            Fill=new ArrayMesh();
            Fill.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        }

        private static bool OnCanvas(ViewTile tile,Vector2 size)
        {
            // Conservative AABB with margin for antialiased outlines.
            // The main projection still retains offscreen neighbors for picking.
            const float margin=4f;
            var p=tile.Polygon;
            return p.Length>0&&p.Max(v=>v.X)>=-margin&&p.Min(v=>v.X)<=size.X+margin&&
                p.Max(v=>v.Y)>=-margin&&p.Min(v=>v.Y)<=size.Y+margin;
        }

        internal void DrawFill(CanvasItem canvas)
        {
            if(Fill is not null)canvas.DrawMesh(Fill,null);
        }
        internal void DrawEdges(CanvasItem canvas)
        {
            if(Edges.Length>0)canvas.DrawMultiline(Edges,new Color("#243743"),1.5f,true);
        }
    }

    private CartographicBatch? _mainBatch,_insetBatch;
    private CartographicBatch Batch(LocalView view,Vector2 size,bool outlines,bool inset)
    {
        var old=inset?_insetBatch:_mainBatch;
        if(old is not null&&ReferenceEquals(old.View,view)&&old.Size==size&&old.Outlines==outlines)return old;
        using var perf=_perf.Measure(PerfPhase.BatchBuild);
        var batch=new CartographicBatch(view,size,outlines,DisplayTileColor);
        if(inset)_insetBatch=batch;else _mainBatch=batch;
        return batch;
    }

    private static Vector2[] RiverLines(IEnumerable<SuefMapRiver> rivers,LocalView view)
    {
        var points=new List<Vector2>();
        foreach(var river in rivers)
            if(view.Vertices.TryGetValue(river.From,out var a)&&view.Vertices.TryGetValue(river.To,out var b))
            {points.Add(a);points.Add(b);}
        return points.ToArray();
    }

    private static void VerifyBatch(CartographicBatch batch)
    {
        int triangles=batch.VisibleTiles.Sum(t=>Math.Max(0,t.Polygon.Length-2));
        if(triangles<=0||batch.TriangleCount!=triangles||batch.Fill is null||batch.Fill.GetSurfaceCount()!=1||
            batch.Fill.SurfaceGetArrayIndexLen(0)!=triangles*3)
            throw new InvalidOperationException("Cartographic batch did not retain polygon triangles.");
        int vertices=batch.VisibleTiles.Sum(t=>t.Polygon.Length);
        if(batch.Fill.SurfaceGetArrayLen(0)!=vertices||
            batch.Edges.Length!=(batch.Outlines?vertices*2:0))
            throw new InvalidOperationException("Cartographic batch lost vertex or edge incidence.");
    }
}
