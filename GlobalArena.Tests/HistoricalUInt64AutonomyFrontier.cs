// Test-only frozen baseline from #1724 f7ff3a3ae1444cfc24b202f773d961822dcc0029.
// Only namespace, class name/accessibility and duplicate result declaration changed.
// Do not maintain as a second production routing algorithm.
using GlobalArena.World;

using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

/// <summary>Exact search directly on the signed physical graph, avoiding
/// enumeration of terminal pairs. Water states carry the current service
/// capability, sea distance and additive cost excluding that service's
/// sea quote. Ground states carry only total cost. No range or label cap.</summary>
internal sealed class HistoricalUInt64AutonomyFrontier
{
    private sealed record Arc(FoundationMixedLocation To, FoundationSpillMixedLink Link,
        ulong Additive, ulong SeaDistance, ulong Capability,
        FoundationCoastalRouteStep? GroundWitness);
    private sealed record Label(FoundationMixedLocation At, ulong Base, ulong Distance,
        ulong Capability, ulong Total, Label? Parent, Arc? Via, SuefCoastalScaleQuote? Scale,
        FoundationMixedLocation? Arrival,ulong InteriorHalfMicro);

    private readonly Func<ulong,ulong,ulong> _seaQuote;
    private readonly Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,bool>? _interior;
    private readonly Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,ulong>? _interiorPrice;
    private readonly Dictionary<FoundationMixedLocation, List<Arc>> _adj;
    private readonly Dictionary<FoundationMixedLocation,SuefCoastalScaleQuote[]> _scales;

    public HistoricalUInt64AutonomyFrontier(FoundationMaritimeLegIndex index)
        : this(index, index.Ports) { }

    internal HistoricalUInt64AutonomyFrontier(FoundationMaritimeLegIndex index,
        IEnumerable<FoundationAquaticBankAccess> terminals)
        : this(index.Graph.Locations,index.Graph.Links,RequireTerminals(index,terminals),
            index.IncludesRiverNavigation,index.SeaReference,index.OriginCapability,index.SeaQuote)
    { }

    private static IReadOnlySet<FoundationAquaticBankAccess> RequireTerminals(
        FoundationMaritimeLegIndex index,IEnumerable<FoundationAquaticBankAccess> terminals)
    {
        ArgumentNullException.ThrowIfNull(index);
        var allowed=terminals.ToHashSet();
        if (allowed.Any(p=>!index.ContainsTerminal(p)))
            throw new ArgumentException("Unknown service terminal.",nameof(terminals));
        return allowed;
    }

    // Same search and witness construction for a detached prepared subset.
    // No signed native graph or new maritime cost law is fabricated.
    internal HistoricalUInt64AutonomyFrontier(
        IReadOnlyList<FoundationMixedLocation> locations,IReadOnlyList<FoundationSpillMixedLink> links,
        IReadOnlySet<FoundationAquaticBankAccess> allowed,bool includesRiverNavigation,
        ulong seaReference,Func<FoundationAquaticBankAccess,ulong> originCapability,
        Func<ulong,ulong,ulong> seaQuote,IEnumerable<SuefCoastalScaleQuote>? coastalScales=null,
        Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,bool>? interior=null,
        Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,ulong>? interiorPrice=null)
    {
        _seaQuote=seaQuote;_interior=interior;_interiorPrice=interiorPrice;
        if(interiorPrice is not null&&interior is null)throw new ArgumentException("Interior price requires continuity.");
        _adj=locations.ToDictionary(n=>n,_=>new List<Arc>());
        var stops=coastalScales?.ToArray() ?? Array.Empty<SuefCoastalScaleQuote>();
        if (stops.Any(p=>p is null || p.Access.Water.Kind!=FoundationAquaticLocationKind.SeaTile ||
            !_adj.ContainsKey(p.At) || !_adj.ContainsKey(FoundationMixedLocation.Ground(p.Access.Land)) ||
            !p.InventoryEdge.IsValid || p.PhysicalHalfMicro==0UL ||
            p.Resource!=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                p.Access.Land.Value,p.Access.Water.Ordinal) ||
            (p.TariffHalfMicro!=0UL)!=(p.InfrastructureOwner is { IsValid:true })) ||
            stops.Select(p=>p.Access).Distinct().Count()!=stops.Length)
            throw new ArgumentException("Invalid or unknown coastal stop quote.",nameof(coastalScales));
        _scales=stops.GroupBy(p=>p.At).ToDictionary(p=>p.Key,p=>p.OrderBy(x=>x.TotalHalfMicro)
            .ThenBy(x=>x.Access.Land.Value).ToArray());
        void Add(FoundationMixedLocation from, FoundationMixedLocation to, FoundationSpillMixedLink l, ulong rate)
        {
            ulong d = 0, capability = 0;
            ulong additive = checked(rate + l.SellerTariffHalfMicro);
            if (l.Kind == FoundationMixedFreightLinkKind.Aquatic)
            {
                d = (from.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL) +
                    (to.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL);
                if (l.SellerTariffHalfMicro != 0UL)
                    throw new InvalidOperationException("Unexpected aquatic toll.");
                additive = checked(rate - d * seaReference);
            }
            else if (l.Kind == FoundationMixedFreightLinkKind.PortAccess &&
                from.Kind == FoundationMixedLocationKind.GroundTile)
                capability = originCapability(l.PortAccess!.Value);
            // A directed ground witness is immutable and depends only on
            // this frozen seller graph, never on a searched destination.
            var groundWitness=l.Kind==FoundationMixedFreightLinkKind.Ground
                ? new FoundationCoastalRouteStep(from.Ordinal,to.Ordinal,additive,l,null)
                : null;
            _adj[from].Add(new(to, l, additive, d, capability,groundWitness));
        }
        foreach (var l in links)
        {
            if (l.Kind == FoundationMixedFreightLinkKind.PortAccess &&
                (l.PortAccess is not { } p || !allowed.Contains(p))) continue;
            if (l.Kind == FoundationMixedFreightLinkKind.Aquatic && !includesRiverNavigation &&
                (l.A.Kind != FoundationMixedLocationKind.SeaTile || l.B.Kind != FoundationMixedLocationKind.SeaTile))
                continue;
            Add(l.A, l.B, l, l.AtoBHalfMicro);
            Add(l.B, l.A, l, l.BtoAHalfMicro);
        }
        foreach (var list in _adj.Values)
            list.Sort((a,b) =>
            {
                int c = a.To.Kind.CompareTo(b.To.Kind);
                return c != 0 ? c : a.To.Ordinal.CompareTo(b.To.Ordinal);
            });
    }

    public FoundationDirectAutonomySearchResult? FindRoute(StrategicCellId origin, StrategicCellId destination) =>
        FindRoutes(origin, new[] { destination })[destination];

    // A single destination-independent frontier for a frozen seller graph.
    // Settling a requested ground label produces exactly the same prefix and
    // witness as stopping the existing single-destination search there.
    public IReadOnlyDictionary<StrategicCellId, FoundationDirectAutonomySearchResult?> FindRoutes(
        StrategicCellId origin, IEnumerable<StrategicCellId> destinations)
        => FindRoutesCore(origin,destinations,true);

    // Only the witness materialization differs; the frontier and
    // settlement order are identical on both paths.
    internal IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?> FindRoutesReference(
        StrategicCellId origin,IEnumerable<StrategicCellId> destinations)
        => FindRoutesCore(origin,destinations,false);

    private IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?> FindRoutesCore(
        StrategicCellId origin,IEnumerable<StrategicCellId> destinations,bool compactGroundWitness)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        var start = FoundationMixedLocation.Ground(origin);
        var targets = destinations.Distinct().ToDictionary(d => FoundationMixedLocation.Ground(d), d => d);
        if (!_adj.ContainsKey(start) || targets.Keys.Any(d => !_adj.ContainsKey(d)))
            throw new ArgumentException("Unknown ground endpoint.");
        var results = targets.Values.ToDictionary(d => d, _ => (FoundationDirectAutonomySearchResult?)null);
        if (targets.Count == 0) return results;
        var ground = new Dictionary<FoundationMixedLocation, Label>();
        var water = new Dictionary<(FoundationMixedLocation At,FoundationMixedLocation? Arrival), List<Label>>();
        var prices = new Dictionary<(ulong Distance, ulong Capability), ulong>();
        ulong Sea(ulong d, ulong f)
        {
            if (d == 0) return 0;
            var key = (d,f);
            if (!prices.TryGetValue(key, out ulong p))
                prices.Add(key, p = _seaQuote(d,f));
            return p;
        }
        var queue = new PriorityQueue<Label, (ulong Cost, byte Kind, ulong Node, long Order)>();
        long accepted = 0, expandedWater = 0, arcs = 0;
        int expandedGround = 0;

        // Base excludes ONLY the current sea quote. Comparing total
        // monetary cost alone would not be safe for future continuation.
        // A lower base, shorter sea distance and at least equal capability
        // dominate for every common remaining aquatic path and arrival.
        void Insert(FoundationMixedLocation at, ulong b, ulong d, ulong f, Label? parent, Arc? via,
            SuefCoastalScaleQuote? scale=null,ulong interiorHalfMicro=0UL)
        {
            // Only sea-to-sea arrival context is active in this increment.
            // Keep it across a stationary stop: a stop is not teleportation.
            FoundationMixedLocation? arrival=_interior is null||at.Kind!=FoundationMixedLocationKind.SeaTile?null:
                scale is not null?parent?.Arrival:
                parent?.At.Kind==FoundationMixedLocationKind.SeaTile?parent.At:null;
            List<Label>? set = null;
            if (at.Kind == FoundationMixedLocationKind.GroundTile)
            {
                if (ground.TryGetValue(at, out var old) && old.Total <= b) return;
            }
            else
            {
                var key=(at,arrival);
                if (!water.TryGetValue(key, out set)) water.Add(key, set = new());
                foreach (var x in set)
                    if (x.Base <= b && x.Distance <= d && x.Capability >= f) return;
                for (int i = set.Count - 1; i >= 0; i--)
                {
                    var x = set[i];
                    if (b <= x.Base && d <= x.Distance && f >= x.Capability) set.RemoveAt(i);
                }
            }
            ulong total = checked(b + Sea(d,f));
            var label = new Label(at,b,d,f,total,parent,via,scale,arrival,interiorHalfMicro);
            if (set is null) ground[at] = label; else set.Add(label);
            queue.Enqueue(label, (total,(byte)at.Kind,at.Ordinal,checked(++accepted)));
        }
        Insert(start,0,0,0,null,null);
        while (queue.TryDequeue(out var label, out _))
        {
            bool land = label.At.Kind == FoundationMixedLocationKind.GroundTile;
            if (land)
            {
                if (!ReferenceEquals(ground[label.At],label)) continue;
                expandedGround = checked(expandedGround + 1);
                if (targets.Remove(label.At, out var destination))
                {
                    results[destination] = BuildResult(label);
                    if (targets.Count == 0) break;
                }
            }
            else
            {
                if (!water[(label.At,label.Arrival)].Any(x => ReferenceEquals(x,label))) continue;
                expandedWater = checked(expandedWater + 1);
            }
            // Settle the current sea segment and pay exactly one stationary
            // operation. Positive distance prevents consecutive free resets.
            // All stops at this water node have identical continuation state;
            // only the least costly admitted stop can be optimal (stable tie).
            if (!land && label.Distance>0UL && _scales.TryGetValue(label.At,out var stopsHere))
            {
                var stop=stopsHere[0];
                Insert(label.At,checked(label.Total+stop.TotalHalfMicro),0UL,label.Capability,label,null,stop);
            }
            foreach (var arc in _adj[label.At])
            {
                arcs = checked(arcs + 1);
                if(_interior is not null&&!_interior(label.Arrival,label.At,arc.To))continue;
                if (arc.To.Kind == FoundationMixedLocationKind.GroundTile)
                    Insert(arc.To, checked(label.Total + arc.Additive), 0, 0, label, arc);
                else if (land)
                    Insert(arc.To, checked(label.Total + arc.Additive), 0, arc.Capability, label, arc);
                else
                {
                    ulong charge=_interiorPrice?.Invoke(label.Arrival,label.At,arc.To)??0UL;
                    Insert(arc.To, checked(label.Base + arc.Additive+charge),
                        checked(label.Distance + arc.SeaDistance), label.Capability, label, arc,interiorHalfMicro:charge);
                }
            }
        }
        return results;

        // Reconstruct only requested settled walks, keeping the original
        // deterministic witness and independent nonlinear audit contract.
        FoundationDirectAutonomySearchResult BuildResult(Label winner)
        {
            if(compactGroundWitness)
            {
                int count=0;
                bool groundOnly=true;
                for(var at=winner;at.Parent is not null;at=at.Parent)
                {
                    if(at.Scale is not null || at.Via?.GroundWitness is null)
                    { groundOnly=false; break; }
                    count=checked(count+1);
                }
                if(groundOnly)
                {
                    // Parent links already establish the exact winning
                    // order. Fill the result directly from back to front;
                    // no intermediate chain or duplicate step records.
                    var directSteps=new FoundationCoastalRouteStep[count];
                    var at=winner;
                    for(int i=count-1;i>=0;i--)
                    {
                        directSteps[i]=at.Via!.GroundWitness!;
                        at=at.Parent!;
                    }
                    ulong total=0UL;
                    foreach(var step in directSteps)
                        total=checked(total+step.CostHalfMicro);
                    if(total!=winner.Total)
                        throw new InvalidOperationException("Direct search did not reconcile.");
                    return new(new(winner.Total,Array.AsReadOnly(directSteps),expandedGround,0,0),
                        expandedWater,arcs,accepted,prices.Count);
                }
            }
            var chain = new List<Label>();
            for (var at = winner; at.Parent is not null; at = at.Parent) chain.Add(at);
            chain.Reverse();
            var steps = new List<FoundationCoastalRouteStep>();
            for (int i = 0; i < chain.Count;)
            {
                var first = chain[i++];
                var departure = first.Via!;
                var from = first.Parent!.At.Ordinal;
                if (departure.Link.Kind == FoundationMixedFreightLinkKind.Ground)
                {
                    steps.Add(new(from, first.At.Ordinal, departure.Additive, departure.Link, null));
                    continue;
                }
                if (departure.Link.Kind != FoundationMixedFreightLinkKind.PortAccess)
                    throw new InvalidOperationException("Missing paid departure.");
                var witness = new List<FoundationSpillMixedLink>();
                ulong river = 0, seaConsolidation = 0, seaPhysical=0, totalDistance=0;
                var coastalStops=new List<FoundationCoastalScaleWitness>();
                var last = first;
                while (i < chain.Count && (chain[i].Scale is not null ||
                    chain[i].Via!.Link.Kind == FoundationMixedFreightLinkKind.Aquatic))
                {
                    last = chain[i++];
                    if (last.Scale is { } stop)
                    {
                        var parent=last.Parent!;
                        if (last.At!=parent.At || last.At!=stop.At || parent.Distance==0UL ||
                            last.Distance!=0UL || last.Capability!=parent.Capability)
                            throw new InvalidOperationException("Invalid stationary stop witness.");
                        seaPhysical=checked(seaPhysical+Sea(parent.Distance,parent.Capability));
                        coastalStops.Add(new(witness.Count,stop.Access,stop.PhysicalHalfMicro,stop.TariffHalfMicro));
                        continue;
                    }
                    witness.Add(last.Via!.Link);
                    totalDistance=checked(totalDistance+last.Via.SeaDistance);
                    ulong seaCharge = last.Via.SeaDistance == 2UL
                        ? last.Via.Additive : last.Via.Link.MouthSeaConsolidationHalfMicro;
                    seaConsolidation = checked(seaConsolidation + seaCharge + last.InteriorHalfMicro);
                    river = checked(river + last.Via.Additive - seaCharge);
                }
                seaPhysical=checked(seaPhysical+Sea(last.Distance,last.Capability));
                if (i >= chain.Count || chain[i].Via!.Link.Kind != FoundationMixedFreightLinkKind.PortAccess)
                    throw new InvalidOperationException("Missing paid arrival.");
                var arrived = chain[i++];
                var arrival = arrived.Via!;
                var leg = new FoundationMaritimeLegQuote(departure.Link.PortAccess!.Value,
                    arrival.Link.PortAccess!.Value, totalDistance, last.Capability,
                    checked(departure.Additive - departure.Link.SellerTariffHalfMicro),
                    checked(arrival.Additive - arrival.Link.SellerTariffHalfMicro),
                    departure.Link.SellerTariffHalfMicro, arrival.Link.SellerTariffHalfMicro,
                    seaPhysical, Array.AsReadOnly(witness.ToArray()), river) {
                        SeaConsolidationHalfMicro = seaConsolidation,
                        CoastalScales=Array.AsReadOnly(coastalStops.ToArray()) };
                steps.Add(new(from, arrived.At.Ordinal, leg.TotalHalfMicro, null, leg));
            }
            if (steps.Aggregate(0UL, (sum,s) => checked(sum + s.CostHalfMicro)) != winner.Total)
                throw new InvalidOperationException("Direct search did not reconcile.");
            return new(new(winner.Total, Array.AsReadOnly(steps.ToArray()), expandedGround, 0, 0),
                expandedWater, arcs, accepted, prices.Count);
        }
    }
}
