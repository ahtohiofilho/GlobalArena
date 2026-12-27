using Godot;
using GlobalArena.Simulation.Foundation;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Presentation-only index over one immutable display projection. Build
    // once, query nearby cube buckets, and retain original tile order.
    private sealed class ReviewProjectionIndex
    {
        internal SuefPlayerMap Source {get;}
        internal Dictionary<StrategicVertexId,SuefMapVertex> Vertices {get;}
        private readonly Dictionary<(int,int,int),List<int>> _buckets=new();
        private readonly int _bins;
        private readonly bool _strategicCamera;
        private readonly Dictionary<StrategicVertexId,SuefMapRiver[]> _riversByFrom;
        internal float MaxCornerChord {get;}

        internal ReviewProjectionIndex(SuefPlayerMap source,bool strategicCamera)
        {
            Source=source;_strategicCamera=strategicCamera;
            _bins=Math.Clamp((int)source.Physical.M/2,8,64);
            Vertices=source.PhysicalVertices.ToDictionary(v=>v.Id);
            _riversByFrom=source.Rivers.GroupBy(r=>r.From).ToDictionary(g=>g.Key,g=>g.ToArray());
            float max=0f;
            for(int i=0;i<source.Tiles.Count;i++)
            {
                var tile=source.Tiles[i];
                var p=V(tile.Center);
                var key=(Bin(p.X),Bin(p.Y),Bin(p.Z));
                if(!_buckets.TryGetValue(key,out var rows))_buckets[key]=rows=new();
                rows.Add(i);
                foreach(var id in tile.Boundary)
                    max=Math.Max(max,p.DistanceTo(V(Vertices[id].Position)));
            }
            MaxCornerChord=max;
        }

        internal IEnumerable<SuefMapRiver> RiversFor(IReadOnlyDictionary<StrategicVertexId,Vector2> vertices)
        {
            foreach(var from in vertices.Keys)
                if(_riversByFrom.TryGetValue(from,out var rows))
                    foreach(var row in rows)
                        if(vertices.ContainsKey(row.To))yield return row;
        }

        private int Bin(float x)=>Math.Clamp((int)MathF.Floor((x+1f)*0.5f*_bins),0,_bins-1);

        // Same window as PlayerRelief, expanded by two maximum corner
        // chords so every incident front-side bank/neighbor is retained.
        internal float WindowRadius(Vector2 size,float scale)
        {
            float tilePixels=Math.Max(2f,scale*1.1f/Source.Physical.M);
            var span=ReliefWindowSpan(size,tilePixels,_strategicCamera,ReliefHeightPixels(Source,scale,_strategicCamera));
            return span.Length()/scale+2*MaxCornerChord+0.0001f;
        }

        internal IReadOnlyList<SuefMapTile> Candidates(Vector3 normal,Vector2 size,float scale)
        {
            float radius=WindowRadius(size,scale);
            if(radius>=1f)return Source.Tiles;
            // Orthographic front hemisphere: projected radius r gives
            // chord sqrt(2*(1-sqrt(1-r*r))). Query its enclosing cube.
            float chord=MathF.Sqrt(2f*(1f-MathF.Sqrt(1f-radius*radius)))+0.0001f;
            var ids=new List<int>();
            for(int x=Bin(normal.X-chord);x<=Bin(normal.X+chord);x++)
                for(int y=Bin(normal.Y-chord);y<=Bin(normal.Y+chord);y++)
                    for(int z=Bin(normal.Z-chord);z<=Bin(normal.Z+chord);z++)
                        if(_buckets.TryGetValue((x,y,z),out var rows))ids.AddRange(rows);
            ids.Sort();
            return ids.Select(i=>Source.Tiles[i]).ToArray();
        }
    }

    private ReviewProjectionIndex? _reviewProjectionIndex;
    private ReviewProjectionIndex ReviewIndex(SuefPlayerMap source)
    {
        if(_reviewProjectionIndex is null||!ReferenceEquals(_reviewProjectionIndex.Source,source))
            _reviewProjectionIndex=new(source,RecomposedCivilianPreview);
        return _reviewProjectionIndex;
    }

    // Compare the optimized projection against the former hemisphere path.
    // Include all local faces and every row sharing any of their vertices.
    private void VerifyBoundedReviewProjection()
    {
        var source=DisplayMap;
        var index=ReviewIndex(source);
        var size=_canvas.Size;
        foreach(var center in new[]{_navigation.Center(NorthAxis),new Vector3(0.01f,0.02f,1f).Normalized(),new Vector3(-0.02f,0.01f,-1f).Normalized()})
        {
            var nav=new CanonicalNorthUpNavigation();
            nav.SetCenter(center,NorthAxis);
            foreach(float zoom in new[]{0.4f,1f,2.5f})
            {
                float scale=Math.Max(20f,Math.Min(size.X,size.Y))*source.Physical.M*0.15f*zoom;
                var full=ProjectAt(size*0.5f,scale,false,nav,source:source);
                var bounded=ProjectAt(size*0.5f,scale,false,nav,source:source,tacticalSize:size);
                float tilePixels=Math.Max(2f,scale*1.1f/source.Physical.M);
                var span=ReliefWindowSpan(size,tilePixels,RecomposedCivilianPreview,
                    ReliefHeightPixels(source,scale,RecomposedCivilianPreview));
                var local=full.Tiles.Where(t=>Mathf.Abs(t.Center.X-full.Origin.X)<=span.X &&
                    Mathf.Abs(t.Center.Y-full.Origin.Y)<=span.Y).ToArray();
                var needed=local.SelectMany(t=>t.Tile.Boundary).ToHashSet();
                var expected=full.Tiles.Where(t=>t.Tile.Boundary.Any(needed.Contains)).ToArray();
                var by=bounded.Tiles.ToDictionary(t=>t.Tile.State.Tile);
                if(expected.Any(t=>!by.TryGetValue(t.Tile.State.Tile,out var row)||
                    row.Center!=t.Center||!row.Polygon.SequenceEqual(t.Polygon)))
                    throw new InvalidOperationException("Bounded review lost a local polygon or incident neighbor.");
                var expectedRivers=source.Rivers.Where(r=>bounded.Vertices.ContainsKey(r.From)&&bounded.Vertices.ContainsKey(r.To)).Select(r=>r.Edge).ToHashSet();
                if(!expectedRivers.SetEquals(index.RiversFor(bounded.Vertices).Select(r=>r.Edge)))
                    throw new InvalidOperationException("Local river index differs from full scan.");
                if(index.WindowRadius(size,scale)<0.7f&&bounded.Tiles.Count>=full.Tiles.Count)
                    throw new InvalidOperationException("Bounded review did not reduce the hemisphere projection.");
            }
        }
        GD.Print("GA_SUEF_REVIEW_CULLING_PASS local=true neighbors=true poles=true zoom=true");
    }
}
