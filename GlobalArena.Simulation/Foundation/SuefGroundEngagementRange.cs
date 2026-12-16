using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Sparse owner-known ground graph. Range is a hop count, not transport
// effort, money, a discovery radius or physical line of sight.
internal sealed class SuefGroundEngagementRange
{
    private readonly ILookup<PhysicalTacticalTileId,PhysicalTacticalTileId> _neighbors;
    private readonly HashSet<PhysicalTacticalTileId> _currentSight;
    private readonly Dictionary<(PhysicalTacticalTileId Origin,uint Range),HashSet<PhysicalTacticalTileId>> _reachable=new();

    internal SuefGroundEngagementRange(IEnumerable<(PhysicalTacticalTileId A,PhysicalTacticalTileId B)> edges,
        IEnumerable<PhysicalTacticalTileId> currentSight)
    {
        _neighbors=edges.SelectMany(e=>new[]{(Origin:e.A,Target:e.B),(Origin:e.B,Target:e.A)})
            .ToLookup(e=>e.Origin,e=>e.Target);
        _currentSight=currentSight.ToHashSet();
    }

    internal bool CanReach(PhysicalTacticalTileId origin,PhysicalTacticalTileId target,uint range)
    {
        if(range==0U || origin==target)return false;
        // Preserve the existing adjacent known-crossing contract. Remote
        // targets need current unit sight, not historical or trade visibility.
        if(_neighbors[origin].Contains(target))return true;
        if(range==1U || !_currentSight.Contains(target))return false;
        if(!_reachable.TryGetValue((origin,range),out var visited))
        {
            visited=new(){origin};
            var pending=new Queue<(PhysicalTacticalTileId Tile,uint Depth)>();
            pending.Enqueue((origin,0U));
            while(pending.TryDequeue(out var step))
            {
                if(step.Depth>=range)continue;
                foreach(var n in _neighbors[step.Tile])
                    if(visited.Add(n))pending.Enqueue((n,step.Depth+1U));
            }
            _reachable.Add((origin,range),visited);
        }
        return visited.Contains(target);
    }
}
