using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// One physical, bidirectional commissioned electrical crossing per fine
// border. Capacity is sending-end energy per turn, shared by both
// directions; retention is an explicit fraction in millionths.
// No road, river, port, natural freight edge or monetary tariff implies
// an electrical connection. These rows are detached reference inputs.
internal sealed record FoundationElectricalLine(
    PhysicalTacticalEdgeId Edge,CivilizationId Owner,ulong CapacityMicroPerTurn,uint RetentionMicro);
internal sealed record FoundationElectricalAccessGrant(
    PhysicalTacticalEdgeId Edge,CivilizationId Owner,CivilizationId Operator);
internal sealed record FoundationElectricalCrossing(
    FoundationElectricalLine Line,PhysicalTacticalTileId From,PhysicalTacticalTileId To);
internal sealed record FoundationElectricalTransferLeg(
    FoundationElectricalCrossing Crossing,ulong InputMicro,ulong OutputMicro)
{
    internal ulong LossMicro=>InputMicro-OutputMicro;
}
internal sealed record FoundationElectricalTransferQuote(
    ulong InjectedMicro,ulong DeliveredMicro,IReadOnlyList<FoundationElectricalTransferLeg> Legs)
{
    internal ulong LossMicro=>InjectedMicro-DeliveredMicro;
}

internal sealed class FoundationElectricalRoute
{
    internal PhysicalTacticalTileId Source { get; }
    internal PhysicalTacticalTileId Destination { get; }
    internal IReadOnlyList<FoundationElectricalCrossing> Crossings { get; }
    internal FoundationElectricalRoute(PhysicalTacticalTileId source,PhysicalTacticalTileId destination,
        IEnumerable<FoundationElectricalCrossing> crossings)
    {
        Source=source;Destination=destination;
        Crossings=Array.AsReadOnly(crossings.ToArray());
    }

    // Quote ONE isolated transfer. The admitted energy must fit every
    // sending-end capacity; loss is rounded down in delivered energy at
    // each hop. No clipping, phantom energy, reservation or allocation.
    // Collective balancing must share residual line capacity separately.
    internal FoundationElectricalTransferQuote Quote(ulong injectedMicro)
    {
        if(injectedMicro==0UL)throw new ArgumentOutOfRangeException(nameof(injectedMicro));
        var legs=new List<FoundationElectricalTransferLeg>();
        ulong quantity=injectedMicro;
        foreach(var crossing in Crossings)
        {
            if(quantity>crossing.Line.CapacityMicroPerTurn)
                throw new InvalidOperationException("Transfer exceeds electrical sending-end capacity.");
            ulong delivered=checked((ulong)((UInt128)quantity*crossing.Line.RetentionMicro/
                FoundationElectricalNetwork.RetentionScale));
            legs.Add(new(crossing,quantity,delivered));
            quantity=delivered;
        }
        return new(injectedMicro,quantity,Array.AsReadOnly(legs.ToArray()));
    }
}

// Sparse, immutable network of explicitly commissioned lines. Bind every
// crossing to actual topology incidence; no all-world/all-pairs matrix.
// A transfer operator may use its own lines or specifically granted
// foreign lines. This is electrical access, not civil territorial title,
// permission to construct, a consumer contract, or a monetary market.
internal sealed class FoundationElectricalNetwork
{
    internal const uint RetentionScale=1_000_000U;
    internal GoldbergParameters Physical { get; }
    internal IReadOnlyList<FoundationElectricalLine> Lines { get; }
    internal IReadOnlyList<FoundationElectricalAccessGrant> Grants { get; }
    private readonly HashSet<CivilizationId> _owners;
    private readonly HashSet<(PhysicalTacticalEdgeId Edge,CivilizationId Operator)> _granted;
    private readonly Dictionary<PhysicalTacticalTileId,FoundationElectricalCrossing[]> _adjacent;

    internal FoundationElectricalNetwork(StrategicTopology topology,
        IEnumerable<CivilizationId> owners,IEnumerable<FoundationElectricalLine> commissionedLines,
        IEnumerable<FoundationElectricalAccessGrant>? grants=null)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(owners);
        ArgumentNullException.ThrowIfNull(commissionedLines);
        Physical=topology.Parameters;
        var ownerRows=owners.ToArray();
        _owners=ownerRows.ToHashSet();
        if(ownerRows.Length==0 || ownerRows.Any(o=>!o.IsValid) || _owners.Count!=ownerRows.Length)
            throw new ArgumentException("Require unique valid civilization identities.");
        var rows=commissionedLines.ToArray();
        if(rows.Any(l=>l is null || !l.Edge.IsValid || l.Edge.FineGoldbergParameters!=Physical ||
            !_owners.Contains(l.Owner) || l.CapacityMicroPerTurn==0UL ||
            l.RetentionMicro==0U || l.RetentionMicro>RetentionScale) ||
            rows.Select(l=>l.Edge).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique compatible commissioned electrical lines with positive capacity and retention.");
        Lines=Array.AsReadOnly(rows.OrderBy(l=>l.Edge.FineStrategicEdgeId.Value).ToArray());
        var byEdge=Lines.ToDictionary(l=>l.Edge);
        var grantRows=grants?.ToArray()??Array.Empty<FoundationElectricalAccessGrant>();
        if(grantRows.Any(g=>g is null || !byEdge.TryGetValue(g.Edge,out var l) || l.Owner!=g.Owner ||
            !_owners.Contains(g.Operator) || g.Operator==g.Owner) ||
            grantRows.Select(g=>(g.Edge,g.Operator)).Distinct().Count()!=grantRows.Length)
            throw new ArgumentException("Require unique explicit foreign-line grants from the line owner.");
        Grants=Array.AsReadOnly(grantRows.OrderBy(g=>g.Edge.FineStrategicEdgeId.Value)
            .ThenBy(g=>g.Operator.Value).ToArray());
        _granted=Grants.Select(g=>(g.Edge,g.Operator)).ToHashSet();

        var directed=new List<FoundationElectricalCrossing>();
        foreach(var line in Lines)
        {
            var edge=topology.Edges[checked((int)line.Edge.FineStrategicEdgeId.Value-1)];
            var a=new PhysicalTacticalTileId(Physical,edge.IncidentCellIds[0]);
            var b=new PhysicalTacticalTileId(Physical,edge.IncidentCellIds[1]);
            directed.Add(new(line,a,b));directed.Add(new(line,b,a));
        }
        _adjacent=directed.GroupBy(c=>c.From).ToDictionary(g=>g.Key,
            g=>g.OrderBy(c=>c.Line.Edge.FineStrategicEdgeId.Value).ToArray());
    }

    // Shared physical assets are not copied per operator. A grant affects
    // only access; it does not duplicate capacity or grant ownership.
    internal bool CanOperate(CivilizationId actor,FoundationElectricalLine line)
        =>_owners.Contains(actor) && (line.Owner==actor || _granted.Contains((line.Edge,actor)));

    // Deterministic minimum-hop diagnostic path with canonical edge-order
    // tie breaking. This is NOT a least-loss, cheapest, max-flow or
    // simultaneous dispatch algorithm. Visit each reachable node once.
    internal void RequireEndpoint(CivilizationId owner,PhysicalTacticalTileId node)
    {
        if(!_owners.Contains(owner) || !node.IsValid || node.FineGoldbergParameters!=Physical)
            throw new ArgumentException("Require a known owner and compatible electrical endpoint.");
    }

    internal FoundationElectricalRoute? FindRoute(CivilizationId actor,
        PhysicalTacticalTileId source,PhysicalTacticalTileId destination,
        Func<FoundationElectricalLine,bool>? available=null)
    {
        RequireEndpoint(actor,source);RequireEndpoint(actor,destination);
        if(source==destination)return new(source,destination,Array.Empty<FoundationElectricalCrossing>());
        var visited=new HashSet<PhysicalTacticalTileId>{source};
        var predecessor=new Dictionary<PhysicalTacticalTileId,FoundationElectricalCrossing>();
        var queue=new Queue<PhysicalTacticalTileId>();queue.Enqueue(source);
        while(queue.TryDequeue(out var node))
        {
            if(!_adjacent.TryGetValue(node,out var next))continue;
            foreach(var crossing in next)
            {
                if(!CanOperate(actor,crossing.Line) ||
                    (available is not null && !available(crossing.Line)) || !visited.Add(crossing.To))continue;
                predecessor.Add(crossing.To,crossing);
                if(crossing.To==destination)
                {
                    var route=new List<FoundationElectricalCrossing>();
                    var cursor=destination;
                    while(cursor!=source)
                    {
                        var previous=predecessor[cursor];
                        route.Add(previous);cursor=previous.From;
                    }
                    route.Reverse();
                    return new(source,destination,route);
                }
                queue.Enqueue(crossing.To);
            }
        }
        return null;
    }

    // One ordered BFS for all reachable destinations of a seller.
    // The predecessor of each node is exactly the predecessor selected
    // by FindRoute's independent early-exit BFS. Rights are operator
    // specific; a foreign grant never creates an additional line.
    internal sealed class RouteTree
    {
        private readonly PhysicalTacticalTileId _source;
        private readonly Dictionary<PhysicalTacticalTileId,FoundationElectricalCrossing> _predecessor;
        internal RouteTree(PhysicalTacticalTileId source,
            Dictionary<PhysicalTacticalTileId,FoundationElectricalCrossing> predecessor)
        {_source=source;_predecessor=predecessor;}
        internal int EdgeCount=>_predecessor.Count;
        internal IEnumerable<PhysicalTacticalTileId> Nodes=>_predecessor.Keys.Append(_source);
        internal FoundationElectricalRoute? RouteTo(PhysicalTacticalTileId destination)
        {
            if(destination!=_source&&!_predecessor.ContainsKey(destination))return null;
            var route=new List<FoundationElectricalCrossing>();
            for(var cursor=destination;cursor!=_source;)
            {
                var crossing=_predecessor[cursor];
                route.Add(crossing);cursor=crossing.From;
            }
            route.Reverse();
            return new(_source,destination,route);
        }
    }

    internal RouteTree BuildRouteTree(CivilizationId actor,PhysicalTacticalTileId source,
        Func<FoundationElectricalLine,bool>? available=null,IEnumerable<PhysicalTacticalTileId>? targets=null)
    {
        RequireEndpoint(actor,source);
        var remaining=targets?.ToHashSet();
        remaining?.Remove(source);
        var predecessor=new Dictionary<PhysicalTacticalTileId,FoundationElectricalCrossing>();
        if(remaining is {Count:0})return new(source,predecessor);
        var queue=new Queue<PhysicalTacticalTileId>();queue.Enqueue(source);
        while(queue.TryDequeue(out var node))
        {
            if(!_adjacent.TryGetValue(node,out var next))continue;
            foreach(var crossing in next)
            {
                if(crossing.To==source||!CanOperate(actor,crossing.Line)||
                    (available is not null&&!available(crossing.Line))||
                    !predecessor.TryAdd(crossing.To,crossing))continue;
                remaining?.Remove(crossing.To);
                if(remaining is {Count:0})return new(source,predecessor);
                queue.Enqueue(crossing.To);
            }
        }
        return new(source,predecessor);
    }
}
