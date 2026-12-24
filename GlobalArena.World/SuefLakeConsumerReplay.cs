namespace GlobalArena.World;

// Detached consumer replay. Existing classifications and shoreline traversal
// are evaluated at the same candidate stages, without publishing them.
public static class SuefLakeConsumerReplay
{
    public sealed record Reading(int TerrainChanged,int SurfaceChanged,int MoistureChanged,
        int FlowChanged,int RiversAdded,int RiversRemoved,int RiverFlowChanged,
        int ModeledWetlandCells,int OmittedWetlandCells,long OmittedWetlandAreaMicro,
        long CandidateAreaMicro,long SharedAreaMicro,long SupportOnlyAreaMicro,long ProjectionOnlyAreaMicro,
        int OtherOwnerFaces,int LakeTiles,int FringeFaces,long ReplayMilliseconds,
        IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> Soil,SuefTierRetentionFootprintLab.Result Retention,SuefTierRiverMaterializationLab.Result Rivers);

    internal static Reading Read(SuefPreparedFaultWorld world,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,int> support,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeFaceHypsometry.Face> geometry,
        SuefTierWaterBalanceLab.Result balance)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var topology=world.Topology;var geo=world.Geography;var surface=world.Donor.Surface;
        var retained=SuefTierRetentionFootprintLab.ReadAtBalance(topology,world.Relief,geo,
            surface.GeometryProfile,surface.Loss.CoefficientRaw,balance);
        var soil=SuefTierEffectiveMoistureLab.Read(topology,world.Relief,geo,retained);
        var rivers=SuefTierRiverMaterializationLab.Read(topology,world.Relief,geo,retained,
            surface.GameplayRiverCutoffRaw!.Value,surface.GameplayTributaryCutoffRaw!.Value,
            surface.GameplayMouthCutoffRaw!.Value);
        var fringe=SuefRetainedLakeFringe.Read(world,retained,soil,false);
        var levels=balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var modeled=support.Values.ToHashSet();
        var lakes=retained.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToArray();
        var projection=new Dictionary<SuefRetainedLakeFringe.LakeFace,int>();
        foreach(var lake in lakes)
            foreach(var eid in topology.Cells[checked((int)lake.Cell.Value-1)].IncidentEdgeIds)
                for(int q=0;q<4;q++)projection.Add(new(lake.Cell,eid,q),lake.Basin);
        foreach(var p in fringe)projection.Add(p.Key,p.Value.Basin);

        // Use identical integer face weights for every comparison, even
        // for faces not admitted in 18E. An omitted wetland measurement
        // is only a geometric upper envelope, not a connectivity claim.
        var weights=new Dictionary<StrategicCellId,IReadOnlyDictionary<StrategicEdgeId,int[]>>();
        SuefLakeFaceHypsometry.Face Face(SuefRetainedLakeFringe.LakeFace k)
        {
            if(geometry.TryGetValue(k,out var known))return known;
            if(!weights.TryGetValue(k.Cell,out var w))
                weights.Add(k.Cell,w=SuefGeometricProductiveArea.FaceAreaWeights(topology,world.Geometry,k.Cell));
            var b=world.Relief.Bank(k.Edge,k.Cell);
            return new(checked(2L*world.Relief.Center(k.Cell)),checked(2L*b.At(k.Quarter)),
                checked(2L*b.At(k.Quarter+1)),w[k.Edge][k.Quarter]);
        }

        long total=0,shared=0,onlySupport=0,onlyProjection=0;
        int otherOwner=0;
        foreach(var p in support)
        {
            long area=Face(p.Key).AreaAt(levels[p.Value]);
            total=checked(total+area);
            if(projection.TryGetValue(p.Key,out int owner)&&owner==p.Value)
                shared=checked(shared+area);
            else
            {
                onlySupport=checked(onlySupport+area);
                if(area>0&&projection.ContainsKey(p.Key))otherOwner++;
            }
        }
        foreach(var p in projection)
        {
            if(!modeled.Contains(p.Value))continue; // legacy fallback not comparable
            if(!support.TryGetValue(p.Key,out int owner)||owner!=p.Value)
                onlyProjection=checked(onlyProjection+Face(p.Key).AreaAt(levels[p.Value]));
        }
        if(total!=shared+onlySupport)throw new InvalidOperationException("Incomplete area partition.");

        var wetlands=retained.Spill.Where(r=>r.Terrain==SuefTerrainKind.Wetland&&
            r.ConnectedCorners*2>=r.TotalCorners&&modeled.Contains(r.Basin)).ToArray();
        int omitted=0;long omittedArea=0;
        foreach(var wetland in wetlands)
        {
            long missing=0;
            foreach(var eid in topology.Cells[checked((int)wetland.Cell.Value-1)].IncidentEdgeIds)
                for(int q=0;q<4;q++)
                {
                    var k=new SuefRetainedLakeFringe.LakeFace(wetland.Cell,eid,q);
                    if(!support.ContainsKey(k))missing=checked(missing+Face(k).AreaAt(levels[wetland.Basin]));
                }
            if(missing>0){omitted++;omittedArea=checked(omittedArea+missing);}
        }
        int terrain=0,surfaces=0,moisture=0,flow=0;
        for(int i=0;i<soil.Count;i++)
        {
            var a=world.Soil[i];var b=soil[i];
            if(a.Cell!=b.Cell)throw new InvalidOperationException("Mismatched replay soil.");
            if(a.Terrain!=b.Terrain)terrain++;
            if(SuefTerrainClassifier.Surface(a.Terrain)!=SuefTerrainClassifier.Surface(b.Terrain))surfaces++;
            if(a.EffectiveMoistureRaw!=b.EffectiveMoistureRaw)moisture++;
            if(a.IncidentFlowRaw!=b.IncidentFlowRaw)flow++;
            if(geo.Ocean.Contains(a.Cell)&&a!=b)throw new InvalidOperationException("Ocean soil changed in lake replay.");
        }
        var oldRivers=world.Rivers.Rivers.ToDictionary(r=>r.Flow.Link);
        var newRivers=rivers.Rivers.ToDictionary(r=>r.Flow.Link);
        int added=newRivers.Keys.Count(k=>!oldRivers.ContainsKey(k));
        int removed=oldRivers.Keys.Count(k=>!newRivers.ContainsKey(k));
        int changed=newRivers.Count(p=>oldRivers.TryGetValue(p.Key,out var old)&&old.Flow.Raw!=p.Value.Flow.Raw);
        return new(terrain,surfaces,moisture,flow,added,removed,changed,wetlands.Length,omitted,omittedArea,
            total,shared,onlySupport,onlyProjection,otherOwner,lakes.Length,fringe.Count,watch.ElapsedMilliseconds,soil,retained,rivers);
    }
}
