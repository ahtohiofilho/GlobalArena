namespace GlobalArena.World;

/// <summary>Detached physical water-contact witness on sampled bank fans.
/// Sea can cross a shared boundary only at a point where both banks are
/// at or below the datum. The largest connected component remains the
/// ocean. This is a cell-center connectivity proxy, not inundation mesh.</summary>
public static class SuefFaultOceanContactLab
{
    public sealed record Audit(SuefOceanConnectivityReading CenterOnly,SuefOceanConnectivityReading Sampled,
        int BlockedBelowDatumEdges,int SplitBlockedEdges,int ChangedOceanTiles,
        int SplitCoastalEdges,int SampledSeaFacingWalls,int SplitCoastalVertices,
        int LowestTierWithoutOceanBank,int ElevatedOceanBankVertices);

    public static long CrossingCrestSumRaw(SuefFaultBankRelief.Profile a,SuefFaultBankRelief.Profile b)
    {
        long best=long.MaxValue;
        for(int i=0;i<5;i++)
        {
            best=Math.Min(best,checked(2L*Math.Max(a.At(i),b.At(i))));
            if(i==4)continue;
            decimal d0=(decimal)a.At(i)-b.At(i),d1=(decimal)a.At(i+1)-b.At(i+1);
            if(d0==0||d1==0||Math.Sign(d0)==Math.Sign(d1))continue;
            // A minimum of the upper envelope can occur between samples.
            decimal u=Math.Abs(d0)/(Math.Abs(d0)+Math.Abs(d1));
            decimal h=a.At(i)+((decimal)a.At(i+1)-a.At(i))*u;
            best=Math.Min(best,checked((long)decimal.Ceiling(2*h)));
        }
        return best;
    }

    public static Audit Read(StrategicTopology topology,SuefFaultBankRelief relief,long seaLevelRaw)
    {
        ArgumentNullException.ThrowIfNull(topology);ArgumentNullException.ThrowIfNull(relief);
        int I(ulong id)=>checked((int)id-1);
        long sea=checked(2L*seaLevelRaw);
        var heights=topology.Cells.Select(c=>relief.Center(c.Id)).ToArray();
        var center=SuefOceanConnectivity.Read(topology,heights,seaLevelRaw);
        var open=new bool[topology.Edges.Count];int blocked=0,splitBlocked=0;
        foreach(var e in topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(heights[I(a.Value)]>seaLevelRaw||heights[I(b.Value)]>seaLevelRaw)continue;
            open[I(e.Id.Value)]=CrossingCrestSumRaw(relief.Bank(e.Id,a),relief.Bank(e.Id,b))<=sea;
            if(!open[I(e.Id.Value)]){blocked++;if(relief.IsSplit(e.Id))splitBlocked++;}
        }
        var visited=new bool[heights.Length];var components=new List<SuefOceanComponent>();
        foreach(var c in topology.Cells)
        {
            if(visited[I(c.Id.Value)]||heights[I(c.Id.Value)]>seaLevelRaw)continue;
            var members=new List<StrategicCellId>();var queue=new Queue<StrategicCellId>();
            visited[I(c.Id.Value)]=true;queue.Enqueue(c.Id);
            while(queue.TryDequeue(out var at))
            {
                members.Add(at);
                foreach(var eid in topology.Cells[I(at.Value)].IncidentEdgeIds)
                {
                    if(!open[I(eid.Value)])continue;
                    var e=topology.Edges[I(eid.Value)];
                    var next=e.IncidentCellIds[0]==at?e.IncidentCellIds[1]:e.IncidentCellIds[0];
                    if(!visited[I(next.Value)]){visited[I(next.Value)]=true;queue.Enqueue(next);}
                }
            }
            components.Add(new(c.Id,Array.AsReadOnly(members.OrderBy(id=>id.Value).ToArray())));
        }
        var ordered=components.OrderByDescending(c=>c.Tiles.Count).ThenBy(c=>c.Id.Value).ToArray();
        var ocean=ordered.Length==0?new HashSet<StrategicCellId>():ordered[0].Tiles.ToHashSet();
        var sampled=new SuefOceanConnectivityReading(Array.AsReadOnly(ordered),ocean);
        int changed=center.OceanTiles.Except(ocean).Count()+ocean.Except(center.OceanTiles).Count();
        int splitCoast=0,walls=0,splitVertices=0,wrongLowest=0,elevatedOcean=0;
        foreach(var eid in relief.SplitEdges)
        {
            var e=topology.Edges[I(eid.Value)];
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(ocean.Contains(a)==ocean.Contains(b))continue;
            splitCoast++;
            var wet=relief.Bank(eid,ocean.Contains(a)?a:b);
            var dry=relief.Bank(eid,ocean.Contains(a)?b:a);
            // Five actual samples only; no assertion about the full
            // shoreline or whether a vessel can dock.
            if(Enumerable.Range(0,5).Any(i=>wet.At(i)<=seaLevelRaw&&dry.At(i)>seaLevelRaw))walls++;
        }
        foreach(var v in topology.Vertices)
        {
            if(!v.IncidentCellIds.Any(ocean.Contains)||v.IncidentCellIds.All(ocean.Contains))continue;
            var banks=new Dictionary<StrategicCellId,long>();
            foreach(var eid in v.IncidentEdgeIds)
            {
                var e=topology.Edges[I(eid.Value)];
                int sample=e.IncidentVertexIds[0]==v.Id?0:4;
                foreach(var id in e.IncidentCellIds)
                {
                    long h=relief.Bank(eid,id).At(sample);
                    if(banks.TryGetValue(id,out long prior)&&prior!=h)throw new InvalidOperationException("Inconsistent corner.");
                    banks[id]=h;
                }
            }
            if(banks.Values.Distinct().Count()<2)continue;
            splitVertices++;
            long lowest=banks.Values.Min(),wetLowest=banks.Where(p=>ocean.Contains(p.Key)).Min(p=>p.Value);
            if(wetLowest>lowest)wrongLowest++;
            if(wetLowest>seaLevelRaw)elevatedOcean++;
        }
        return new(center,sampled,blocked,splitBlocked,changed,splitCoast,walls,splitVertices,wrongLowest,elevatedOcean);
    }
}
