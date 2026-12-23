namespace GlobalArena.World;

/// <summary>Detached receiving-water continuity witness. The natural wet
/// radial interval touches two actual fan faces. Follow only existing
/// positive wet seams and equal-stage open-water border quarters.
/// A candidate mouth aperture is a SINGLE shared source bound, not
/// one independent capacity per face. The radial seam itself is along
/// the channel and is not a measurement of its transverse aperture.</summary>
public static class SuefMouthReceivingWater
{
    public sealed record Outlet(StrategicEdgeId Edge,StrategicCellId Neighbor,
        long NaturalBorderWidthPico,long ConditionalCorridorWidthPico);
    public sealed record Reading(bool Open,bool PositiveRadialContact,
        IReadOnlyList<int> SourceFaces,IReadOnlyList<Outlet> Outlets);

    private static long Width(SuefGeometricWater.Section s)=>
        s.EffectiveWidthPico??throw new ArgumentException("Require calibrated wet cuts.");

    // Individual outlet bound, not a simultaneous allocation among
    // outlets or a receipt. No new seam identity or congestion resource.
    public static long Corridor(SuefGeometricWater.Tile tile,IReadOnlyList<int> sourceFaces,
        SuefGeometricWater.Border exit,long mouthWidthPico)
    {
        if(sourceFaces.Count==0||sourceFaces.Distinct().Count()!=sourceFaces.Count)
            throw new ArgumentException("Require unique source faces.");
        return Corridor(tile,sourceFaces.ToDictionary(i=>i,_=>mouthWidthPico),exit,mouthWidthPico);
    }

    // Finite individual lateral contact slices, still sharing one
    // limiting mouth aperture. Empty positive overlap is zero contact.
    public static long Corridor(SuefGeometricWater.Tile tile,IReadOnlyDictionary<int,long> sourceWidths,
        SuefGeometricWater.Border exit,long mouthWidthPico)
    {
        if(mouthWidthPico<=0||sourceWidths.Any(p=>p.Key<0||p.Key>=tile.Faces.Count||p.Value<0)||
            (exit.First!=tile.Cell&&exit.Second!=tile.Cell)||exit.Quarters.Count!=4||
            !tile.Faces.Any(f=>f.Edge==exit.Edge))
            throw new ArgumentException("Require a finite source and incident exit.");
        if(!tile.Open||!exit.DirectPassage)return 0;
        // Separate source gate: two adjacent wet faces must not double
        // the width of the same proposed physical mouth.
        int n=tile.Faces.Count+3,source=n-3,gate=n-2,sink=n-1;
        var residual=new long[n,n];
        residual[source,gate]=mouthWidthPico;
        foreach(var p in sourceWidths)residual[gate,p.Key]=Math.Min(p.Value,mouthWidthPico);
        foreach(var s in tile.Seams)
            residual[s.First,s.Second]=residual[s.Second,s.First]=Width(s.Cut);
        foreach(var f in tile.Faces.Where(f=>f.Edge==exit.Edge))
            residual[f.Index,sink]=Math.Min(Width(f.Outer),Width(exit.Quarters[f.Quarter]));
        var parent=new int[n];
        long total=0;
        while(total<mouthWidthPico)
        {
            Array.Fill(parent,-1);parent[source]=source;
            var queue=new Queue<int>();queue.Enqueue(source);
            while(queue.TryDequeue(out int u)&&parent[sink]<0)
                for(int v=0;v<n;v++)
                    if(parent[v]<0&&residual[u,v]>0)
                    {parent[v]=u;queue.Enqueue(v);}
            if(parent[sink]<0)break;
            long flow=mouthWidthPico-total;
            for(int v=sink;v!=source;v=parent[v])flow=Math.Min(flow,residual[parent[v],v]);
            for(int v=sink;v!=source;v=parent[v])
            {
                int u=parent[v];residual[u,v]-=flow;
                residual[v,u]=checked(residual[v,u]+flow);
            }
            total=checked(total+flow);
        }
        return total;
    }

    public static Reading Read(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,
        long mouthWidthPico)
    {
        ArgumentNullException.ThrowIfNull(world);ArgumentNullException.ThrowIfNull(terminal);
        if(mouthWidthPico<=0||!terminal.Approach.RequiresContinuation||!terminal.Approach.HasPositiveWater)
            throw new ArgumentException("Require resolved exposed approach and positive candidate section.");
        var tile=world.WaterGeometry.Tiles[terminal.Water];
        StrategicEdge Edge(StrategicEdgeId id)=>world.Topology.Edges[checked((int)id.Value-1)];
        var touching=tile.Faces.Where(f=>
            (f.Quarter==0&&Edge(f.Edge).IncidentVertexIds[0]==terminal.Vertex)||
            (f.Quarter==3&&Edge(f.Edge).IncidentVertexIds[1]==terminal.Vertex))
            .Select(f=>f.Index).OrderBy(i=>i).ToArray();
        if(touching.Length!=2)throw new InvalidOperationException("Missing actual mouth radial faces.");
        var seam=tile.Seams.Single(s=>(s.First==touching[0]&&s.Second==touching[1])||
            (s.First==touching[1]&&s.Second==touching[0]));
        bool contact=Width(seam.Cut)>0;
        var exits=new List<Outlet>();
        foreach(var edge in world.Topology.Cells[checked((int)terminal.Water.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value))
        {
            if(!world.WaterGeometry.Borders.TryGetValue(edge,out var border)||!border.DirectPassage)continue;
            var neighbor=border.First==tile.Cell?border.Second:border.First;
            exits.Add(new(edge,neighbor,Width(border.Wet),
                tile.Open&&contact?Corridor(tile,touching,border,mouthWidthPico):0));
        }
        return new(tile.Open,contact,Array.AsReadOnly(touching),exits.AsReadOnly());
    }
}
