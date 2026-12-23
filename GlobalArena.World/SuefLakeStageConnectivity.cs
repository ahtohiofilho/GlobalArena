using System.Numerics;

namespace GlobalArena.World;

// Detached connectivity witness on the 18E spill-admitted support.
// A positive-depth triangle is convex; a positive-length wet interval
// on a shared side is sufficient to connect its wet region to its neighbor.
// No disconnected pocket is deleted or assigned a new water balance here.
public static class SuefLakeStageConnectivity
{
    public readonly record struct Passage(int First,int Second,long A0,long A1,long B0,long B1)
    {
        public bool OpenAt(long level)=>WetOverlap(level,A0,A1,B0,B1);
    }

    // Both bank profiles use the same longitudinal orientation.
    // Exact strict comparison in the doubled height index; no epsilon,
    // point contact, or averaging of opposed fault banks.
    public static bool WetOverlap(long level,long a0,long a1,long b0,long b1)
    {
        if(a0<level&&b0<level||a1<level&&b1<level)return true;
        if(a0<level&&b1<level)
            return ((BigInteger)level-a0)*((BigInteger)b0-b1)>
                ((BigInteger)b0-level)*((BigInteger)a1-a0);
        if(b0<level&&a1<level)
            return ((BigInteger)level-b0)*((BigInteger)a0-a1)>
                ((BigInteger)a0-level)*((BigInteger)b1-b0);
        return false;
    }

    public readonly record struct StageReading(int WetFaces,int Components,int SplitSpillComponents,
        long AreaMicro,long StorageRaw,long SecondaryAreaMicro,long SecondaryStorageRaw);
    public sealed record BasinReading(int Basin,long Spill,long OldLevel,long CandidateLevel,
        StageReading AtSpill,StageReading AtOld,StageReading AtCandidate);

    public static StageReading Measure(IReadOnlyList<SuefLakeFaceHypsometry.Face> faces,
        IReadOnlyList<Passage> passages,long spill,long level)
    {
        if(level>spill)throw new ArgumentOutOfRangeException(nameof(level));
        int[] ComponentsAt(long h)
        {
            var parent=Enumerable.Range(0,faces.Count).Select(i=>faces[i].Floor<h?i:-1).ToArray();
            int Root(int i)
            {
                while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}
                return i;
            }
            foreach(var p in passages)
            {
                if(parent[p.First]<0||parent[p.Second]<0||!p.OpenAt(h))continue;
                int a=Root(p.First),b=Root(p.Second);
                if(a!=b)parent[Math.Max(a,b)]=Math.Min(a,b);
            }
            for(int i=0;i<parent.Length;i++)if(parent[i]>=0)parent[i]=Root(i);
            return parent;
        }

        var atSpill=ComponentsAt(spill);
        var atStage=level==spill?atSpill:ComponentsAt(level);
        var components=new Dictionary<int,(int Spill,long Area,long Storage)>();
        int wet=0;
        for(int i=0;i<faces.Count;i++)
        {
            int root=atStage[i];
            if(root<0)continue;
            wet++;
            if(atSpill[i]<0||atSpill[i]!=atSpill[root])
                throw new InvalidOperationException("Stage connectivity is not a subset of spill connectivity.");
            (int Spill,long Area,long Storage) row=components.GetValueOrDefault(root,(Spill:atSpill[i],Area:0L,Storage:0L));
            components[root]=(atSpill[i],checked(row.Area+faces[i].AreaAt(level)),
                checked(row.Storage+faces[i].StorageAt(level)));
        }
        long secondaryArea=0,secondaryStorage=0;
        int splits=0;
        foreach(var group in components.OrderBy(p=>p.Key).GroupBy(p=>p.Value.Spill))
        {
            if(group.Count()<2)continue;
            splits++;
            // Largest by wet area; deterministic ties. This is a magnitude
            // witness, NOT a choice of the actual surviving reservoir.
            var ordered=group.OrderByDescending(p=>p.Value.Area).ThenBy(p=>p.Key).Skip(1);
            secondaryArea=checked(secondaryArea+ordered.Sum(p=>p.Value.Area));
            secondaryStorage=checked(secondaryStorage+ordered.Sum(p=>p.Value.Storage));
        }
        return new(wet,components.Count,splits,components.Values.Sum(r=>r.Area),
            components.Values.Sum(r=>r.Storage),secondaryArea,secondaryStorage);
    }

    internal static IReadOnlyList<Passage> BuildPassages(SuefPreparedFaultWorld world,int basin,
        SuefRetainedLakeFringe.LakeFace[] keys,SuefLakeFaceHypsometry.Face[] faces,IReadOnlyDictionary<int,int> owners)
    {
        var topology=world.Topology;
        var geo=world.Geography;
        bool Owns(StrategicCellId c,StrategicVertexId v,int basin)=>
            geo.Graph.CornerNodes!.TryGetValue((v,c),out int node)&&owners.TryGetValue(node,out int owner)&&owner==basin;
        var index=keys.Select((k,i)=>(k,i)).ToDictionary(x=>x.k,x=>x.i);
        var passages=new List<Passage>();
        var corners=new Dictionary<(StrategicCellId,StrategicVertexId),List<(int Index,long Height)>>();
        void Corner(StrategicCellId cell,StrategicVertexId vertex,int i,long height)
        {
            var key=(cell,vertex);
            if(!corners.TryGetValue(key,out var list))corners.Add(key,list=new());
            list.Add((i,height));
        }
        for(int i=0;i<keys.Length;i++)
        {
            var k=keys[i];var f=faces[i];
            var edge=topology.Edges[checked((int)k.Edge.Value-1)];
            if(k.Quarter<3&&index.TryGetValue(k with {Quarter=k.Quarter+1},out int radial))
                passages.Add(new(i,radial,f.A,f.C,faces[radial].A,faces[radial].B));
            if(k.Quarter==0)Corner(k.Cell,edge.IncidentVertexIds[0],i,f.B);
            if(k.Quarter==3)Corner(k.Cell,edge.IncidentVertexIds[1],i,f.C);
            foreach(var other in edge.IncidentCellIds)
            {
                if(other.Value<=k.Cell.Value||!index.TryGetValue(k with {Cell=other},out int across))continue;
                // Preserve the shared fringe's conservative full-bank
                // basin certificate, including on lake-to-lake contacts.
                if(!edge.IncidentVertexIds.All(v=>Owns(k.Cell,v,basin)&&Owns(other,v,basin)))continue;
                var g=faces[across];
                passages.Add(new(i,across,f.B,f.C,g.B,g.C));
            }
        }
        foreach(var pair in corners.Values)
        {
            if(pair.Count!=2)continue; // missing neighbor is outside admitted support
            var a=pair[0];var b=pair[1];
            passages.Add(new(a.Index,b.Index,faces[a.Index].A,a.Height,faces[b.Index].A,b.Height));
        }
        return passages;
    }

    // Flood only through positive-depth faces and positive-length wet
    // passages. Seed order cannot affect the reachable set.
    public static IReadOnlyList<bool> Reachable(IReadOnlyList<SuefLakeFaceHypsometry.Face> faces,
        IReadOnlyList<Passage> passages,IEnumerable<int> seeds,long level)
    {
        var adjacent=Enumerable.Range(0,faces.Count).Select(_=>new List<int>()).ToArray();
        foreach(var p in passages)
        {
            if(faces[p.First].Floor>=level||faces[p.Second].Floor>=level||!p.OpenAt(level))continue;
            adjacent[p.First].Add(p.Second);adjacent[p.Second].Add(p.First);
        }
        var reached=new bool[faces.Count];var pending=new Queue<int>();
        foreach(int seed in seeds)
            if(!reached[seed]&&faces[seed].Floor<level){reached[seed]=true;pending.Enqueue(seed);}
        while(pending.TryDequeue(out int at))
            foreach(int next in adjacent[at])
                if(!reached[next]){reached[next]=true;pending.Enqueue(next);}
        return Array.AsReadOnly(reached);
    }

    internal static IReadOnlyList<BasinReading> Read(SuefPreparedFaultWorld world,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,int> support,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeFaceHypsometry.Face> geometry,
        SuefTierWaterBalanceLab.Result candidate)
    {
        var geo=world.Geography;
        var old=world.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var next=candidate.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var spills=geo.Basins.Basins.ToDictionary(b=>b.Id,b=>b.LevelSumRaw);
        var owners=geo.Basins.Basins.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id)))
            .ToDictionary(x=>x.Node,x=>x.Basin);
        var result=new List<BasinReading>();
        foreach(var group in support.GroupBy(p=>p.Value).OrderBy(g=>g.Key))
        {
            int basin=group.Key;
            var keys=group.Select(p=>p.Key).OrderBy(k=>k.Cell.Value).ThenBy(k=>k.Edge.Value)
                .ThenBy(k=>k.Quarter).ToArray();
            var faces=keys.Select(k=>geometry[k]).ToArray();
            var passages=BuildPassages(world,basin,keys,faces,owners);
            long spill=spills[basin],prior=old[basin],level=next[basin];
            var full=Measure(faces,passages,spill,spill);
            result.Add(new(basin,spill,prior,level,full,
                prior==spill?full:Measure(faces,passages,spill,prior),
                level==spill?full:level==prior?Measure(faces,passages,spill,prior):Measure(faces,passages,spill,level)));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}
