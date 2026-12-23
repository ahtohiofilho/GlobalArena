namespace GlobalArena.World;

/// <summary>Detached counterpart of the existing connected-corner lake
/// and wetland proxy, with own-bank tier identity and one tile owner.
/// No new retention threshold or exact inundation-area claim.</summary>
public static class SuefTierRetentionFootprintLab
{
    public sealed record Footprint(StrategicCellId Cell,int Basin,int CoveredCorners,int ConnectedCorners,
        int TotalCorners,long DepthSumRaw,SuefTerrainKind OriginalTerrain,SuefTerrainKind Terrain);
    public sealed record Result(IReadOnlyList<Footprint> Spill,IReadOnlyList<Footprint> Retained,
        SuefTierWaterBalanceLab.Result Balance);

    public static Result Read(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefRetentionProjectionProfile profile,long lossCoefficient)
        =>ReadCore(topology,relief,geography,profile,lossCoefficient,null);

    // Detached re-projection of the same classification at supplied
    // conserved stages. Does not replace the accepted balance.
    internal static Result ReadAtBalance(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefRetentionProjectionProfile profile,
        long lossCoefficient,SuefTierWaterBalanceLab.Result balance)
        =>ReadCore(topology,relief,geography,profile,lossCoefficient,balance);

    private static Result ReadCore(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefRetentionProjectionProfile profile,
        long lossCoefficient,SuefTierWaterBalanceLab.Result? suppliedBalance)
    {
        if(profile.MinimumLakeDepthSumRaw<=0||lossCoefficient<0)throw new ArgumentOutOfRangeException(nameof(profile));
        var graph=geography.Graph;var audit=geography.Basins;
        var corners=graph.CornerNodes??throw new ArgumentException("Require bank corner mapping.");
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var owners=new Dictionary<int,int>();
        var basins=audit.Basins.ToDictionary(b=>b.Id);
        foreach(var b in audit.Basins)
            foreach(int n in b.Nodes)owners.Add(n,b.Id);
        var thresholds=ExperimentalPlanetMoistureQuartiles.Calculate(geography.Tiles.Select(t=>t.MoistureRaw).ToArray());
        var candidates=new List<(StrategicCellId Cell,int Basin,int Covered,int[] Nodes,SuefTerrainKind Terrain)>();
        foreach(var c in topology.Cells)
        {
            if(geography.Ocean.Contains(c.Id))continue;
            var tile=geography.Tiles[I(c.Id)];
            // Same center-neighborhood land relief convention as the
            // connected-ocean terrain candidate. Do not count seabed.
            long low=tile.ElevationRaw,high=low;
            foreach(var next in c.AdjacentCellIds)
            {
                if(geography.Ocean.Contains(next))continue;
                long h=geography.Tiles[I(next)].ElevationRaw;
                low=Math.Min(low,h);high=Math.Max(high,h);
            }
            var terrain=SuefTerrainClassifier.Classify(Math.Max(1L,tile.ElevationRaw-geography.SeaLevelRaw),
                high-low,tile.TemperatureRaw,ExperimentalPlanetMoistureQuartiles.Classify(tile.MoistureRaw,thresholds));
            var nodes=c.IncidentVertexIds.Select(v=>corners[(v,c.Id)]).ToArray();
            long center=checked(2L*tile.ElevationRaw);
            var best=nodes.Where(owners.ContainsKey).GroupBy(n=>owners[n])
                .Where(g=>basins[g.Key].LevelSumRaw>center)
                .OrderByDescending(g=>g.Count()).ThenByDescending(g=>basins[g.Key].LevelSumRaw-center)
                .ThenBy(g=>g.Key).FirstOrDefault();
            if(best is null||best.Count()*2<nodes.Length)continue;
            candidates.Add((c.Id,best.Key,best.Count(),nodes,terrain));
        }

        IReadOnlyList<Footprint> Footprints(IReadOnlyDictionary<int,long> levels)
        {
            int[] parent=Enumerable.Range(0,graph.Nodes.Count).ToArray();
            var wet=new bool[parent.Length];
            int Root(int n)
            {
                while(parent[n]!=n){parent[n]=parent[parent[n]];n=parent[n];}
                return n;
            }
            foreach(var link in graph.Links)
            {
                if(link.SeaContact||!owners.TryGetValue(link.A,out int a)||
                    !owners.TryGetValue(link.B,out int b)||a!=b||
                    !levels.TryGetValue(a,out long level)||link.SillSumRaw>=level)continue;
                wet[link.A]=wet[link.B]=true;
                int x=Root(link.A),y=Root(link.B);
                if(x!=y)parent[Math.Max(x,y)]=Math.Min(x,y);
            }
            var rows=new List<Footprint>();
            foreach(var c in candidates)
            {
                if(!levels.TryGetValue(c.Basin,out long level))continue;
                var tile=geography.Tiles[I(c.Cell)];
                long depth=checked(level-2L*tile.ElevationRaw);
                if(depth<=0)continue;
                // Never merge separate pockets or use another bank's
                // corner at the same geographic vertex.
                int connected=c.Nodes.Where(n=>wet[n]&&owners.GetValueOrDefault(n,-1)==c.Basin)
                    .GroupBy(Root).Select(g=>g.Count()).DefaultIfEmpty(0).Max();
                var r=new SuefRetentionTileReading(new PhysicalTacticalTileId(topology.Parameters,c.Cell),
                    c.Terrain,default,connected,c.Nodes.Length,depth,0);
                var terrain=SuefRetentionProjection.Classify(r,tile.TemperatureRaw,depth,profile.MinimumLakeDepthSumRaw);
                // Existing projection excludes an unchanged original
                // terrain before refining connected coverage. Preserve it.
                var potential=r with {CoveredCorners=c.Covered};
                if(SuefRetentionProjection.Classify(potential,tile.TemperatureRaw,depth,profile.MinimumLakeDepthSumRaw)==c.Terrain)
                    continue;
                rows.Add(new(c.Cell,c.Basin,c.Covered,connected,c.Nodes.Length,depth,c.Terrain,terrain));
            }
            return Array.AsReadOnly(rows.ToArray());
        }

        var spill=Footprints(basins.ToDictionary(p=>p.Key,p=>p.Value.LevelSumRaw));
        var balance=suppliedBalance??SuefTierWaterBalanceLab.Replay(graph,geography.Drainage,audit,
            SpillBands(topology,relief,geography,spill,lossCoefficient));
        if(balance.Basins.Count!=basins.Count||balance.Basins.Any(b=>
            !basins.TryGetValue(b.Basin,out var basin)||b.Balance.LevelSumRaw>basin.LevelSumRaw))
            throw new ArgumentException("Supplied balance has incompatible basin stages.");
        var retained=Footprints(balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw));
        return new(spill,retained,balance);
    }

    internal static IReadOnlyDictionary<int,IReadOnlyList<SuefLakeAreaBand>> SpillBands(
        StrategicTopology topology,SuefFaultBankRelief relief,SuefRecomposedFaultGeographyLab.Reading geography,
        IReadOnlyList<Footprint> spill,long lossCoefficient)
    {
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var bands=new Dictionary<int,IReadOnlyList<SuefLakeAreaBand>>();
        foreach(var group in spill.Where(r=>r.ConnectedCorners*2>=r.TotalCorners).GroupBy(r=>r.Basin))
        {
            var rows=new List<SuefLakeAreaBand>();
            foreach(var r in group.OrderBy(r=>r.Cell.Value))
            {
                long lo=relief.Center(r.Cell),hi=lo;
                foreach(var eid in topology.Cells[I(r.Cell)].IncidentEdgeIds)
                {
                    var p=relief.Bank(eid,r.Cell);
                    for(int j=0;j<5;j++){lo=Math.Min(lo,p.At(j));hi=Math.Max(hi,p.At(j));}
                }
                long floor=checked(2L*lo),full=Math.Max(checked(floor+1),checked(2L*hi));
                long area=1_000_000L*r.ConnectedCorners/r.TotalCorners;
                long temp=geography.Tiles[I(r.Cell)].TemperatureRaw;
                var water=temp<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                    SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
                rows.Add(new(floor,full,area,SuefLakeLossCandidate.TileDemand(water,temp,lossCoefficient)));
            }
            bands.Add(group.Key,Array.AsReadOnly(rows.ToArray()));
        }
        return bands;
    }

}
