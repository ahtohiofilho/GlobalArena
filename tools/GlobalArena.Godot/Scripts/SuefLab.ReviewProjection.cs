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
        internal float WindowRadius(Vector2 size,float scale,long focusRaw=0L)
        {
            float tilePixels=Math.Max(2f,scale*1.1f/Source.Physical.M);
            var span=ReliefWindowSpan(size,tilePixels,_strategicCamera,ReliefHeightPixels(Source,scale,_strategicCamera,focusRaw));
            return span.Length()/scale+2*MaxCornerChord+0.0001f;
        }

        internal IReadOnlyList<SuefMapTile> Candidates(Vector3 normal,Vector2 size,float scale,long focusRaw=0L)
        {
            float radius=WindowRadius(size,scale,focusRaw);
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

    // Restrict work before constructing screen polygons. The spatial
    // index returns whole buckets; many rows do not touch the eventual
    // resident rectangle or its incident neighbors. Preserve the exact
    // original candidate order and float projection of retained rows.
    private LocalView ProjectReviewRelief(ReviewProjectionIndex index,Vector2 origin,float scale,Vector2 size,Vector3 normal,Vector3 up,Vector3 right)
    {
        var candidates=index.Candidates(normal,size,scale,_civilianFocusRaw);
        Vector2 Point(SphericalPoint3 p)
        {var v=V(p);return origin+new Vector2(v.Dot(right),-v.Dot(up))*scale;}
        bool Front(SphericalPoint3 p)=>V(p).Dot(normal)>0f;
        float tilePixels=Math.Max(2f,scale*1.1f/index.Source.Physical.M);
        var span=ReliefWindowSpan(size,tilePixels,RecomposedCivilianPreview,ReliefHeightPixels(index.Source,scale,RecomposedCivilianPreview,_civilianFocusRaw));
        var projectedCenters=new Vector2[candidates.Count];
        var front=new bool[candidates.Count];
        var needed=new HashSet<StrategicVertexId>();
        for(int i=0;i<candidates.Count;i++)
        {
            var tile=candidates[i];
            if(!Front(tile.Center))continue;
            var center=Point(tile.Center);
            projectedCenters[i]=center;front[i]=true;
            if(Mathf.Abs(center.X-origin.X)>span.X||Mathf.Abs(center.Y-origin.Y)>span.Y)continue;
            bool valid=true;
            foreach(var id in tile.Boundary)
                if(!Front(index.Vertices[id].Position)){valid=false;break;}
            if(!valid)continue;
            foreach(var id in tile.Boundary)needed.Add(id);
        }
        var rows=new List<ViewTile>();
        var vertices=new Dictionary<StrategicVertexId,Vector2>(needed.Count);
        for(int i=0;i<candidates.Count;i++)
        {
            if(!front[i])continue;
            var tile=candidates[i];
            bool incident=false;
            foreach(var id in tile.Boundary)
                if(needed.Contains(id)){incident=true;break;}
            if(!incident)continue;
            bool valid=true;
            foreach(var id in tile.Boundary)
                if(!Front(index.Vertices[id].Position)){valid=false;break;}
            if(!valid)continue;
            var polygon=new Vector2[tile.Boundary.Count];
            for(int j=0;j<polygon.Length;j++)
            {
                var id=tile.Boundary[j];
                if(!vertices.TryGetValue(id,out var point))
                {
                    point=Point(index.Vertices[id].Position);vertices.Add(id,point);
                }
                polygon[j]=point;
            }
            rows.Add(new ViewTile(tile,projectedCenters[i],polygon));
        }
        return new LocalView(rows,vertices,Array.Empty<Vector2[]>(),origin,scale);
    }

    private LocalView ProjectRelief()
    {
        var source=DisplayMap;
        var size=_canvas.Size;
        if(!RecomposedCivilianPreview||!source.GeographyReview||!source.CalibratedRelief||
            source.ScopedLakeReview is null||_atlas||size.X<2f||size.Y<2f)return Project();
        using var perf=_perf.Measure(PerfPhase.Projection);
        using var build=_perf.Measure(PerfPhase.ProjectionBuild);
        var center=_navigation.Center(NorthAxis);
        var up=ViewNorth(_navigation);
        return ProjectReviewRelief(ReviewIndex(source),size*.5f,ProjectionScale(),size,
            center,up,up.Cross(center).Normalized());
    }

    private void VerifyReviewReliefProjection()
    {
        var source=DisplayMap;
        var size=_canvas.Size;
        var index=ReviewIndex(source);
        foreach(float zoom in new[]{StrategicMinZoom,1f,StrategicMaxZoom})
        {
            float scale=Math.Max(20f,Math.Min(size.X,size.Y))*source.Physical.M*.15f*zoom;
            var center=_navigation.Center(NorthAxis);
            var up=ViewNorth(_navigation);
            var right=up.Cross(center).Normalized();
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            var reference=ProjectAt(size*.5f,scale,false,source:source,tacticalSize:size);
            long referenceBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            bytes=GC.GetAllocatedBytesForCurrentThread();
            var compact=ProjectReviewRelief(index,size*.5f,scale,size,center,up,right);
            long compactBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            float tilePixels=Math.Max(2f,scale*1.1f/source.Physical.M);
            var span=ReliefWindowSpan(size,tilePixels,RecomposedCivilianPreview,ReliefHeightPixels(source,scale,RecomposedCivilianPreview,_civilianFocusRaw));
            var needed=reference.Tiles.Where(t=>Mathf.Abs(t.Center.X-reference.Origin.X)<=span.X&&
                Mathf.Abs(t.Center.Y-reference.Origin.Y)<=span.Y).SelectMany(t=>t.Tile.Boundary).ToHashSet();
            var expected=reference.Tiles.Where(t=>t.Tile.Boundary.Any(needed.Contains)).ToArray();
            if(expected.Length!=compact.Tiles.Count)throw new InvalidOperationException("Compact relief projection changed incident row count.");
            for(int i=0;i<expected.Length;i++)
            {
                var a=expected[i];var b=compact.Tiles[i];
                if(a.Tile!=b.Tile||a.Center!=b.Center||!a.Polygon.SequenceEqual(b.Polygon))
                    throw new InvalidOperationException("Compact relief projection changed an incident row.");
            }
            foreach(var pair in compact.Vertices)
                if(!reference.Vertices.TryGetValue(pair.Key,out var p)||p!=pair.Value)
                    throw new InvalidOperationException("Compact relief projection changed a vertex.");
            GD.Print(FormattableString.Invariant($"GA_PERF04A_PROJECT zoom={zoom:F2} reference={reference.Tiles.Count} compact={compact.Tiles.Count} parity=true reference_bytes={referenceBytes} compact_bytes={compactBytes}"));
        }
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
                    ReliefHeightPixels(source,scale,RecomposedCivilianPreview,_civilianFocusRaw));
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
                if(index.WindowRadius(size,scale,_civilianFocusRaw)<0.7f&&bounded.Tiles.Count>=full.Tiles.Count)
                    throw new InvalidOperationException("Bounded review did not reduce the hemisphere projection.");
            }
        }
        GD.Print("GA_SUEF_REVIEW_CULLING_PASS local=true neighbors=true poles=true zoom=true");
    }
}
