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

    public enum CutKind { Aperture,FaceContact,InteriorSeam,BorderQuarter,DestinationContact,DestinationAperture }
    public sealed record CutPart(CutKind Kind,int FirstFace,int SecondFace,long WidthPico);
    public sealed record Certificate(long WidthPico,IReadOnlyList<CutPart> Cut)
    {
        // Ordered mouth-to-ocean face paths. These are natural wet
        // channels, never the optional submerged incision overlay.
        public IReadOnlyList<SuefGeometricWater.Channel> Channels {get;init;}=Array.Empty<SuefGeometricWater.Channel>();
    }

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
        =>Solve(tile,sourceWidths,exit,mouthWidthPico,false).WidthPico;

    public static Certificate Certify(SuefGeometricWater.Tile tile,IReadOnlyDictionary<int,long> sourceWidths,
        SuefGeometricWater.Border exit,long mouthWidthPico)
        =>Solve(tile,sourceWidths,exit,mouthWidthPico,true);

    private static Certificate Solve(SuefGeometricWater.Tile tile,IReadOnlyDictionary<int,long> sourceWidths,
        SuefGeometricWater.Border exit,long mouthWidthPico,bool certify)
    {
        if(mouthWidthPico<=0||sourceWidths.Any(p=>p.Key<0||p.Key>=tile.Faces.Count||p.Value<0)||
            (exit.First!=tile.Cell&&exit.Second!=tile.Cell)||exit.Quarters.Count!=4||
            !tile.Faces.Any(f=>f.Edge==exit.Edge))
            throw new ArgumentException("Require a finite source and incident exit.");
        if(!tile.Open||!exit.DirectPassage)return new(0,Array.Empty<CutPart>());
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
        return SolveNetwork(tile,sourceWidths,exit,null,residual,source,gate,sink,sink,mouthWidthPico,certify);
    }

    // Two independent physical apertures on the same natural receiving
    // water tile. Caller fixes canonical mouth order before solving.
    public static Certificate CertifyBetween(SuefGeometricWater.Tile tile,
        IReadOnlyDictionary<int,long> sourceWidths,long sourceAperture,
        IReadOnlyDictionary<int,long> destinationWidths,long destinationAperture)
    {
        bool Invalid(IReadOnlyDictionary<int,long> widths)=>widths.Any(p=>p.Key<0||p.Key>=tile.Faces.Count||p.Value<0);
        if(sourceAperture<=0||destinationAperture<=0||Invalid(sourceWidths)||Invalid(destinationWidths))
            throw new ArgumentException("Require two finite physical apertures.");
        if(!tile.Open)return new(0,Array.Empty<CutPart>());
        int n=tile.Faces.Count+4,source=n-4,gate=n-3,destinationGate=n-2,sink=n-1;
        var residual=new long[n,n];
        residual[source,gate]=sourceAperture;
        residual[destinationGate,sink]=destinationAperture;
        foreach(var p in sourceWidths)residual[gate,p.Key]=Math.Min(p.Value,sourceAperture);
        foreach(var p in destinationWidths)residual[p.Key,destinationGate]=Math.Min(p.Value,destinationAperture);
        foreach(var seam in tile.Seams)
            residual[seam.First,seam.Second]=residual[seam.Second,seam.First]=Width(seam.Cut);
        return SolveNetwork(tile,sourceWidths,null,destinationWidths,residual,source,gate,destinationGate,sink,
            Math.Min(sourceAperture,destinationAperture),true);
    }

    private static Certificate SolveNetwork(SuefGeometricWater.Tile tile,IReadOnlyDictionary<int,long> sourceWidths,
        SuefGeometricWater.Border? exit,IReadOnlyDictionary<int,long>? destinationWidths,long[,] residual,
        int source,int gate,int destinationGate,int sink,long mouthWidthPico,bool certify)
    {
        int n=residual.GetLength(0);
        var initial=certify?(long[,])residual.Clone():null;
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
        if(!certify)return new(total,Array.Empty<CutPart>());
        // Canonical residual reachability gives a minimum cut. Audit
        // the original capacity of EACH crossing once, including zero
        // naturally dry cuts in the diagnostic only. No new resources.
        var reached=new bool[n];reached[source]=true;
        var remaining=new Queue<int>();remaining.Enqueue(source);
        while(remaining.TryDequeue(out int u))
            for(int v=0;v<n;v++)
                if(!reached[v]&&residual[u,v]>0)
                {reached[v]=true;remaining.Enqueue(v);}
        if(reached[sink])throw new InvalidOperationException("Incomplete maximum flow.");
        var parts=new List<CutPart>();
        void Crossing(int a,int b,CutKind kind,int first,int second)
        {
            if(!reached[a]||reached[b])return;
            parts.Add(new(kind,first,second,initial![a,b]));
        }
        Crossing(source,gate,CutKind.Aperture,-1,-1);
        foreach(var p in sourceWidths.OrderBy(p=>p.Key))
            Crossing(gate,p.Key,CutKind.FaceContact,p.Key,-1);
        foreach(var s in tile.Seams.OrderBy(s=>Math.Min(s.First,s.Second)).ThenBy(s=>Math.Max(s.First,s.Second)))
        {
            Crossing(s.First,s.Second,CutKind.InteriorSeam,Math.Min(s.First,s.Second),Math.Max(s.First,s.Second));
            Crossing(s.Second,s.First,CutKind.InteriorSeam,Math.Min(s.First,s.Second),Math.Max(s.First,s.Second));
        }
        if(exit is not null)
            foreach(var f in tile.Faces.Where(f=>f.Edge==exit.Edge).OrderBy(f=>f.Quarter))
                Crossing(f.Index,sink,CutKind.BorderQuarter,f.Index,f.Quarter);
        if(destinationWidths is not null)
        {
            foreach(var p in destinationWidths.OrderBy(p=>p.Key))
                Crossing(p.Key,destinationGate,CutKind.DestinationContact,p.Key,-1);
            Crossing(destinationGate,sink,CutKind.DestinationAperture,-1,-1);
        }
        if(parts.Aggregate(0L,(sum,p)=>checked(sum+p.WidthPico))!=total)
            throw new InvalidOperationException("Minimum cut does not reconcile with maximum flow.");
        // Decompose only net flow; cancel opposite directions before
        // extracting paths. The source gate and sink are NOT seams.
        var net=new long[n,n];
        for(int i=0;i<n;i++)for(int j=0;j<n;j++)
            net[i,j]=Math.Max(0L,initial![i,j]-residual[i,j]);
        var channels=new List<SuefGeometricWater.Channel>();
        long accounted=0;
        while(accounted<total)
        {
            Array.Fill(parent,-1);parent[source]=source;
            var queue=new Queue<int>();queue.Enqueue(source);
            while(queue.TryDequeue(out int u)&&parent[sink]<0)
                for(int v=0;v<n;v++)
                    if(parent[v]<0&&net[u,v]>0)
                    {parent[v]=u;queue.Enqueue(v);}
            if(parent[sink]<0)throw new InvalidOperationException("Incomplete natural mouth flow decomposition.");
            long width=total-accounted;
            for(int v=sink;v!=source;v=parent[v])width=Math.Min(width,net[parent[v],v]);
            var faces=new List<int>();
            for(int v=sink;v!=source;v=parent[v])
            {
                net[parent[v],v]-=width;
                if(v<tile.Faces.Count)faces.Add(v);
            }
            faces.Reverse();
            if(faces.Count==0)throw new InvalidOperationException("Missing receiving-water face.");
            channels.Add(new(width,faces.AsReadOnly()){WidthScale=SuefGeometricWater.EffectiveScale});
            accounted=checked(accounted+width);
        }
        return new(total,parts.AsReadOnly()){Channels=channels.AsReadOnly()};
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
