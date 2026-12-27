using Godot;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // The globe needs only exposed river centerlines. Read the existing
    // disclosed projection; no world reference, hydraulic solve, width
    // mesh or separate river threshold. Cache spherical endpoint pairs
    // with the strategic rows, independently of the camera.
    private static Vector3[] StrategicRiverSegments(SuefPlayerMap source)
    {
        var scoped=source.ScopedLakeReview;
        if(scoped is not null?scoped.Rivers.Count==0:source.Rivers.Count==0)
            return Array.Empty<Vector3>();
        var cells=new HashSet<StrategicCellId>();
        var needed=new HashSet<StrategicVertexId>();
        if(scoped is not null)
            foreach(var reach in scoped.Rivers)
            {
                cells.Add(reach.Bank);
                if(reach.Continuation is { } mouth)
                {cells.Add(mouth.Receiver);needed.Add(mouth.Vertex);}
            }
        else foreach(var river in source.Rivers)
        {
            needed.Add(river.From);needed.Add(river.To);
            if(river.Mouth is { } mouth)cells.Add(mouth.Water);
        }
        var tiles=source.Tiles.Where(t=>cells.Contains(t.State.Tile.FineStrategicCellId))
            .ToDictionary(t=>t.State.Tile.FineStrategicCellId);
        var banks=new Dictionary<StrategicEdgeId,SuefMapReliefBank>();
        if(scoped is not null)
            foreach(var reach in scoped.Rivers)
            {
                var bank=tiles[reach.Bank].ReliefBanks.Single(b=>b.Edge.FineStrategicEdgeId==reach.Edge);
                banks.Add(reach.Edge,bank);
                needed.Add(bank.From);needed.Add(bank.To);
            }
        var vertices=source.PhysicalVertices.Where(v=>needed.Contains(v.Id))
            .ToDictionary(v=>v.Id,v=>V(v.Position));
        var lines=new List<Vector3>();
        void Segment(Vector3 a,Vector3 b)
        {lines.Add(a.Normalized());lines.Add(b.Normalized());}
        void Approach(StrategicVertexId from,StrategicCellId receiver,decimal fraction)
        {
            var a=vertices[from];
            Segment(a,a.Lerp(V(tiles[receiver].Center),(float)fraction));
        }
        if(scoped is not null)
        {
            // The intervals are oriented by the physical bank endpoints,
            // not by flow direction. Preserve wet gaps and actual mouths.
            foreach(var reach in scoped.Rivers)
            {
                var bank=banks[reach.Edge];var a=vertices[bank.From];var b=vertices[bank.To];
                foreach(var interval in reach.Exposed)
                    Segment(a.Lerp(b,(float)interval.Start),a.Lerp(b,(float)interval.End));
                if(reach.Continuation is { } mouth)
                    Approach(mouth.Vertex,mouth.Receiver,mouth.Approach.ShoreFraction!.Value);
            }
        }
        else foreach(var river in source.Rivers)
        {
            Segment(vertices[river.From],vertices[river.To]);
            if(river.Mouth is { } mouth)Approach(river.To,mouth.Water,mouth.ShoreFraction);
        }
        return lines.ToArray();
    }

    private static Vector2[] ProjectStrategicRivers(Vector3[] lines,Vector3 normal,Vector3 up,
        Vector3 right,Vector2 origin,float scale)
    {
        if(lines.Length==0)return Array.Empty<Vector2>();
        var projected=new List<Vector2>(lines.Length);
        Vector2 Point(Vector3 p)=>origin+new Vector2(p.Dot(right),-p.Dot(up))*scale;
        for(int i=0;i<lines.Length;i+=2)
        {
            var a=lines[i];var b=lines[i+1];
            float da=a.Dot(normal),db=b.Dot(normal);
            if(da<=0f&&db<=0f)continue;
            // Clip a limb crossing on the sphere, rather than losing
            // the entire segment or drawing the hidden hemisphere.
            if(da<0f)a=a.Lerp(b,da/(da-db)).Normalized();
            else if(db<0f)b=a.Lerp(b,da/(da-db)).Normalized();
            projected.Add(Point(a));projected.Add(Point(b));
        }
        return projected.ToArray();
    }

    private void VerifyStrategicRivers(StrategicRows source,StrategicView view)
    {
        var scoped=source.Source.ScopedLakeReview;
        int expected=scoped is not null?
            scoped.Rivers.Sum(r=>r.Exposed.Count+(r.Continuation is null?0:1)):
            source.Source.Rivers.Sum(r=>1+(r.Mouth is null?0:1));
        if(source.RiverSegments.Length!=2*expected||view.Rivers.Length%2!=0||
            view.Rivers.Length>source.RiverSegments.Length||
            view.Rivers.Any(p=>!float.IsFinite(p.X)||!float.IsFinite(p.Y)||
                (p-view.Origin).Length()>view.Scale+.1f)||
            !ReferenceEquals(view,ProjectStrategic()))
            throw new InvalidOperationException("Strategic river scope, clipping or cache differs.");
        if(source.Source.GeographyReview&&expected==0)
            throw new InvalidOperationException("Expected actual disclosed strategic rivers in full geography.");
        // A front-to-back segment must reach the visible limb, a fully
        // rear segment must disappear. No dependence on a chosen seed.
        var a=new Vector3(1,0,1).Normalized();var b=new Vector3(1,0,-1).Normalized();
        var witness=ProjectStrategicRivers(new[]{a,b,b,new Vector3(0,0,-1)},
            Vector3.Back,Vector3.Up,Vector3.Right,Vector2.Zero,1f);
        if(witness.Length!=2||Mathf.Abs(witness[1].Length()-1f)>.0001f)
            throw new InvalidOperationException("Strategic river limb witness failed.");
        GD.Print($"GA_WORLDGEN22D_RIVERS review={source.Source.GeographyReview} source_segments={expected} visible_segments={view.Rivers.Length/2} cached=true scope=true limb=true");
    }
}
