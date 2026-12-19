namespace GlobalArena.World;

public sealed record SuefOceanComponent(StrategicCellId Id,IReadOnlyList<StrategicCellId> Tiles);
public sealed record SuefOceanConnectivityReading(IReadOnlyList<SuefOceanComponent> Components,
    IReadOnlySet<StrategicCellId> OceanTiles);

// The largest edge-connected below-datum water body is the reference
// ocean. Other components are inland depressions, not infinite sea sinks.
// No size threshold, height modification or new water source.
public static class SuefOceanConnectivity
{
    public static SuefOceanConnectivityReading Read(StrategicTopology topology,
        IReadOnlyList<long> heights,long sea)
    {
        ArgumentNullException.ThrowIfNull(topology);
        if(heights.Count!=topology.Cells.Count)throw new ArgumentException("Incomplete elevation field.");
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var visited=new bool[heights.Count];
        var components=new List<SuefOceanComponent>();
        foreach(var cell in topology.Cells)
        {
            if(visited[I(cell.Id)]||heights[I(cell.Id)]>sea)continue;
            var members=new List<StrategicCellId>();
            var queue=new Queue<StrategicCellId>();
            visited[I(cell.Id)]=true;queue.Enqueue(cell.Id);
            while(queue.TryDequeue(out var at))
            {
                members.Add(at);
                foreach(var next in topology.Cells[I(at)].AdjacentCellIds)
                    if(!visited[I(next)]&&heights[I(next)]<=sea)
                    {visited[I(next)]=true;queue.Enqueue(next);}
            }
            components.Add(new(cell.Id,Array.AsReadOnly(members.OrderBy(id=>id.Value).ToArray())));
        }
        var ordered=components.OrderByDescending(c=>c.Tiles.Count).ThenBy(c=>c.Id.Value).ToArray();
        return new(Array.AsReadOnly(ordered),ordered.Length==0?new HashSet<StrategicCellId>():ordered[0].Tiles.ToHashSet());
    }
}
