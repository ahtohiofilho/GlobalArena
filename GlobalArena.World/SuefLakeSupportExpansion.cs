namespace GlobalArena.World;

// Extend only the existing modeled basins, only onto the previously
// identified spill wetland envelope, and only through certified wet paths.
public static class SuefLakeSupportExpansion
{
    public readonly record struct WetFace(int Basin,long LevelSumRaw,long AreaMicro,long StorageSumRaw);
    public sealed record Reading(int AddedFaces,int AddedWetFaces,long AddedAreaMicro,long AddedStorageRaw,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,WetFace> WetFaces);

    internal static HashSet<SuefRetainedLakeFringe.LakeFace> Extend(SuefPreparedFaultWorld world,
        Dictionary<SuefRetainedLakeFringe.LakeFace,int> support)
    {
        var geo=world.Geography;var topology=world.Topology;
        var modeled=support.Values.ToHashSet();
        var owners=geo.Basins.Basins.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id)))
            .ToDictionary(x=>x.Node,x=>x.Basin);
        var spills=geo.Basins.Basins.ToDictionary(b=>b.Id,b=>b.LevelSumRaw);
        var extra=new Dictionary<SuefRetainedLakeFringe.LakeFace,int>();
        foreach(var wetland in world.Retention.Spill.Where(r=>r.Terrain==SuefTerrainKind.Wetland&&
            r.ConnectedCorners*2>=r.TotalCorners&&modeled.Contains(r.Basin)))
        {
            foreach(var eid in topology.Cells[checked((int)wetland.Cell.Value-1)].IncidentEdgeIds)
                for(int q=0;q<4;q++)
                {
                    var k=new SuefRetainedLakeFringe.LakeFace(wetland.Cell,eid,q);
                    if(!support.ContainsKey(k))extra.Add(k,wetland.Basin);
                }
        }
        var added=new HashSet<SuefRetainedLakeFringe.LakeFace>();
        var baseGroups=support.GroupBy(p=>p.Value).ToDictionary(g=>g.Key,g=>g.Select(p=>p.Key).ToArray());
        foreach(var group in extra.GroupBy(p=>p.Value).OrderBy(g=>g.Key))
        {
            int basin=group.Key;long spill=spills[basin];
            var keys=baseGroups[basin].Concat(group.Select(p=>p.Key)).OrderBy(k=>k.Cell.Value)
                .ThenBy(k=>k.Edge.Value).ThenBy(k=>k.Quarter).ToArray();
            // Reachability uses heights only. No area weights needed here.
            var faces=keys.Select(k=>{
                var bank=world.Relief.Bank(k.Edge,k.Cell);
                return new SuefLakeFaceHypsometry.Face(checked(2L*world.Relief.Center(k.Cell)),
                    checked(2L*bank.At(k.Quarter)),checked(2L*bank.At(k.Quarter+1)),0);
            }).ToArray();
            var passages=SuefLakeStageConnectivity.BuildPassages(world,basin,keys,faces,owners);
            var seeds=Enumerable.Range(0,keys.Length).Where(i=>support.ContainsKey(keys[i]));
            var reached=SuefLakeStageConnectivity.Reachable(faces,passages,seeds,spill);
            for(int i=0;i<keys.Length;i++)
                if(reached[i]&&extra.ContainsKey(keys[i]))
                {
                    support.Add(keys[i],basin);
                    added.Add(keys[i]);
                }
        }
        return added;
    }

    internal static Reading Project(IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,int> support,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeFaceHypsometry.Face> geometry,
        IReadOnlySet<SuefRetainedLakeFringe.LakeFace> added,SuefTierWaterBalanceLab.Result balance)
    {
        var stages=balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var wet=new Dictionary<SuefRetainedLakeFringe.LakeFace,WetFace>();
        int count=0;long area=0,storage=0;
        foreach(var p in support.OrderBy(p=>p.Key.Cell.Value).ThenBy(p=>p.Key.Edge.Value).ThenBy(p=>p.Key.Quarter))
        {
            var f=geometry[p.Key];long level=stages[p.Value];
            if(f.Floor>=level)continue;
            var row=new WetFace(p.Value,level,f.AreaAt(level),f.StorageAt(level));
            wet.Add(p.Key,row);
            if(added.Contains(p.Key))
            {
                count++;area=checked(area+row.AreaMicro);storage=checked(storage+row.StorageSumRaw);
            }
        }
        return new(added.Count,count,area,storage,
            new System.Collections.ObjectModel.ReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,WetFace>(wet));
    }
}
