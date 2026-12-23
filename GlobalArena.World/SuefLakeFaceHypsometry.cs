using System.Numerics;

namespace GlobalArena.World;

// Detached comparison on the existing spill footprint and its certified
// fringe. Fixed support is an approximation at lower stages: no claim
// that every submerged pocket remains hydraulically connected there.
public static class SuefLakeFaceHypsometry
{
    public readonly record struct Face(long A,long B,long C,int FullAreaMicro)
    {
        public long Floor=>Math.Min(A,Math.Min(B,C));
        public long AreaAt(long level)=>checked((long)FullAreaMicro*
            SuefGeometricProductiveArea.WetAreaMicro(A,B,C,level)/1_000_000L);

        // Integral of the triangular submerged fraction. Height is the
        // existing doubled index; volume is in reference-tile height units.
        public long StorageAt(long level)
        {
            var h=new[]{A,B,C};Array.Sort(h);
            BigInteger a=h[0],b=h[1],c=h[2],s=level;
            if(s<=a)return 0;
            BigInteger n,d;
            if(s>=c){n=3*s-a-b-c;d=3;}
            else if(s<=b)
            {
                n=BigInteger.Pow(s-a,3);d=3*(b-a)*(c-a);
            }
            else
            {
                var span=(c-a)*(c-b);
                n=(3*s-a-b-c)*span+BigInteger.Pow(c-s,3);
                d=3*span;
            }
            return checked((long)(n*FullAreaMicro/(d*1_000_000L)));
        }
    }

    public sealed record TileFaces(StrategicCellId Cell,long FullLossRaw,IReadOnlyList<Face> Faces)
    {
        public long AreaAt(long level)=>Faces.Sum(f=>f.AreaAt(level));
        public long LossAt(long level)=>checked((long)((Int128)FullLossRaw*AreaAt(level)/1_000_000L));
    }

    public sealed record Comparison(SuefTierWaterBalanceLab.Result Candidate,int GeometricBasins,
        int FringeFaces,int FringeCells,long GeometricAreaAtOldLevelsMicro,long GeometricStorageAtOldLevels,
        long PriorAreaMicro,long PriorStorage,long PriorPotentialLossRaw,long GeometricPotentialLossAtOldLevelsRaw,
        IReadOnlyList<SuefLakeStageConnectivity.BasinReading> Connectivity,SuefLakeConsumerReplay.Reading Consumers,
        SuefLakeSupportExpansion.Reading Support);

    public static SuefLakeBalance Solve(long supply,long spill,IReadOnlyList<TileFaces> tiles)
    {
        if(supply<0||tiles.Any(t=>t.FullLossRaw<0||t.Faces.Any(f=>f.FullAreaMicro<0)||
            t.Faces.Sum(f=>(long)f.FullAreaMicro)>1_000_000L))
            throw new ArgumentException("Invalid geometric basin budget.");
        long floor=tiles.SelectMany(t=>t.Faces).Select(f=>f.Floor).Append(spill).Min();
        long Demand(long level)=>tiles.Sum(t=>t.LossAt(level));
        long level=spill;
        if(supply==0)level=floor;
        else if(Demand(spill)>=supply)
        {
            long lo=floor,hi=spill;
            while(lo<hi)
            {
                long mid=lo+(hi-lo)/2;
                if(Demand(mid)>=supply)hi=mid;else lo=mid+1;
            }
            level=lo;
        }
        long potential=Demand(level),loss=Math.Min(supply,potential);
        return new(level,supply,loss,supply-loss,tiles.Sum(t=>t.AreaAt(level)),
            tiles.Sum(t=>t.Faces.Sum(f=>f.StorageAt(level))),potential);
    }

    public static Comparison Compare(SuefPreparedFaultWorld world,bool expandWetlands=false)
    {
        var geo=world.Geography;var topology=world.Topology;
        var legacy=SuefTierRetentionFootprintLab.SpillBands(topology,world.Relief,geo,
            world.Retention.Spill,world.Donor.Surface.Loss.CoefficientRaw);
        var lakes=world.Retention.Spill.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToArray();
        var fringe=SuefRetainedLakeFringe.Read(world,true);
        var support=new Dictionary<SuefRetainedLakeFringe.LakeFace,int>();
        foreach(var lake in lakes)
            foreach(var eid in topology.Cells[checked((int)lake.Cell.Value-1)].IncidentEdgeIds)
                for(int q=0;q<4;q++)support.Add(new(lake.Cell,eid,q),lake.Basin);
        foreach(var row in fringe)support.Add(row.Key,row.Value.Basin);
        var added=expandWetlands?SuefLakeSupportExpansion.Extend(world,support):
            new HashSet<SuefRetainedLakeFringe.LakeFace>();
        var byBasin=new Dictionary<int,List<TileFaces>>();
        var geometry=new Dictionary<SuefRetainedLakeFringe.LakeFace,Face>();
        foreach(var cell in support.GroupBy(p=>p.Key.Cell).OrderBy(g=>g.Key.Value))
        {
            int i=checked((int)cell.Key.Value-1);
            var weights=SuefGeometricProductiveArea.FaceAreaWeights(topology,world.Geometry,cell.Key);
            long temp=geo.Tiles[i].TemperatureRaw;
            var water=temp<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
            long loss=SuefLakeLossCandidate.TileDemand(water,temp,world.Donor.Surface.Loss.CoefficientRaw);
            long center=checked(2L*world.Relief.Center(cell.Key));
            foreach(var basin in cell.GroupBy(p=>p.Value))
            {
                var faces=basin.OrderBy(p=>p.Key.Edge.Value).ThenBy(p=>p.Key.Quarter).Select(p=>{
                    var b=world.Relief.Bank(p.Key.Edge,cell.Key);int q=p.Key.Quarter;
                    var face=new Face(center,checked(2L*b.At(q)),checked(2L*b.At(q+1)),weights[p.Key.Edge][q]);
                    geometry.Add(p.Key,face);
                    return face;
                }).ToArray();
                if(!byBasin.TryGetValue(basin.Key,out var rows))byBasin.Add(basin.Key,rows=new());
                rows.Add(new(cell.Key,loss,Array.AsReadOnly(faces)));
            }
        }
        // Preserve legacy bands for basins without any lake at spill.
        // No changes to physical state, classifications, rivers or consumers.
        var candidate=SuefTierWaterBalanceLab.Replay(geo.Graph,geo.Drainage,geo.Basins,(b,supply)=>
            byBasin.TryGetValue(b.Id,out var rows)?Solve(supply,b.LevelSumRaw,rows):
            SuefLakeEquilibrium.Solve(supply,b.LevelSumRaw,legacy.TryGetValue(b.Id,out var bands)?bands:Array.Empty<SuefLakeAreaBand>()));
        long area=0,storage=0,oldArea=0,oldStorage=0,oldLoss=0,newLoss=0;
        foreach(var old in world.Retention.Balance.Basins)
        {
            if(!byBasin.TryGetValue(old.Basin,out var rows))continue;
            long level=old.Balance.LevelSumRaw;
            area=checked(area+rows.Sum(t=>t.AreaAt(level)));
            storage=checked(storage+rows.Sum(t=>t.Faces.Sum(f=>f.StorageAt(level))));
            newLoss=checked(newLoss+rows.Sum(t=>t.LossAt(level)));
            oldArea=checked(oldArea+old.Balance.AreaMicro);
            oldStorage=checked(oldStorage+old.Balance.StorageSumRaw);
            oldLoss=checked(oldLoss+old.Balance.PotentialLossRaw);
        }
        return new(candidate,byBasin.Count,fringe.Count,fringe.Keys.Select(k=>k.Cell).Distinct().Count(),
            area,storage,oldArea,oldStorage,oldLoss,newLoss,
            SuefLakeStageConnectivity.Read(world,support,geometry,candidate),
            SuefLakeConsumerReplay.Read(world,support,geometry,candidate),
            SuefLakeSupportExpansion.Project(support,geometry,added,candidate));
    }
}
