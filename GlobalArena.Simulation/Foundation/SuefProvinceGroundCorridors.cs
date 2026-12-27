using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached ground-only prototype. The external graph receives these
// provincial endpoints and quotes, never the local anchors or fine paths.
internal readonly record struct SuefProvinceGroundCorridorKey(
    SuefProvinceLocalDomainKey From,SuefProvinceLocalDomainKey To);
internal sealed record SuefProvinceGroundCorridorQuote(SuefProvinceGroundCorridorKey Key,
    BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro,ulong BottleneckReferenceCargoMicro);
internal sealed record SuefProvinceGroundCorridorUse(SuefProvinceGroundCorridorKey Key,ulong CargoMicro);

// Physical-side inputs. The reference load is a congestion scale, NOT a
// hard capacity. No new transport law or tariff is introduced.
internal sealed record SuefProvinceGroundCostLink(PhysicalTacticalTileId A,PhysicalTacticalTileId B,
    PhysicalTacticalEdgeId Edge,ulong AB,ulong BA,ulong Tariff,ulong ReferenceCargo);
internal sealed record SuefProvinceGroundCostAdmission(CivilizationId Owner,
    IReadOnlyList<PhysicalTacticalTileId> Land,IReadOnlyList<SuefProvinceGroundCostLink> Links)
{
    internal static SuefProvinceGroundCostAdmission From(SuefFrozenLandFreight land)
    {
        var nodes=land.KnownLand.ToDictionary(t=>t.FineStrategicCellId.Value);
        return new(land.Seller,land.KnownLand,Array.AsReadOnly(land.MixedGroundLinks.Select(l=>
            new SuefProvinceGroundCostLink(nodes[l.A.Ordinal],nodes[l.B.Ordinal],
                l.InventoryEdge??throw new InvalidOperationException("Ground quote lacks its resource identity."),
                l.AtoBHalfMicro,l.BtoAHalfMicro,l.SellerTariffHalfMicro,l.ReferenceCargoMicro)).ToArray()));
    }
}

internal enum SuefProvinceGroundAnchorPolicy { HighestReferenceDemand, LowestBorderId, HighestPriorConsumption }

// One representative anchor per admitted local domain with border contact and one
// witnessed corridor per directed neighboring domain pair. This is a
// deliberately sparse candidate, not an exact all-interface overlay.
// Producer/consumer-to-anchor costs are NOT yet represented.
internal sealed class SuefProvinceGroundCorridors
{
    private sealed record Arc(PhysicalTacticalTileId From,PhysicalTacticalTileId To,
        PhysicalTacticalEdgeId Edge,ulong Rate,ulong Tariff,ulong Reference);
    private sealed record Label(BigInteger Cost,Arc? Step);
    private sealed record Trees(PhysicalTacticalTileId Anchor,
        Dictionary<PhysicalTacticalTileId,Label> Forward,Dictionary<PhysicalTacticalTileId,Label> Reverse);
    private readonly Dictionary<SuefProvinceGroundCorridorKey,Arc[]> _witnesses;
    private readonly Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId> _anchors;
    // Physical-side diagnostic only. Not part of an external corridor quote.
    internal PhysicalTacticalTileId AnchorOf(SuefProvinceLocalDomainKey key)=>_anchors[key];
    internal ulong SourceCycle {get;}
    internal IReadOnlyList<SuefProvinceGroundCorridorQuote> Quotes {get;}
    internal int LocalSearches {get;}
    internal int PhysicalBorderLinks {get;}
    private SuefProvinceGroundCorridors(ulong cycle,SuefProvinceGroundCorridorQuote[] quotes,
        Dictionary<SuefProvinceGroundCorridorKey,Arc[]> witnesses,int searches,int borders,
        Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId> anchors)
    {
        SourceCycle=cycle;Quotes=Array.AsReadOnly(quotes);_witnesses=witnesses;
        LocalSearches=searches;PhysicalBorderLinks=borders;_anchors=anchors;
    }

    internal static SuefProvinceGroundCorridors Prepare(SuefProvinceLocalEconomy local,
        IEnumerable<SuefProvinceGroundCostAdmission> admissions,
        SuefProvinceGroundAnchorPolicy anchorPolicy=SuefProvinceGroundAnchorPolicy.HighestPriorConsumption,
        SuefProvinceConsumptionHistory? history=null)
    {
        ArgumentNullException.ThrowIfNull(local);ArgumentNullException.ThrowIfNull(admissions);
        if(!Enum.IsDefined(anchorPolicy))throw new ArgumentOutOfRangeException(nameof(anchorPolicy));
        history?.RequirePrevious(local.Gross.SourceCycle);
        if(anchorPolicy==SuefProvinceGroundAnchorPolicy.HighestPriorConsumption&&
            local.Gross.SourceCycle>1UL&&history is null)
            throw new ArgumentException("Require previous settled consumption for a subsequent opening.");
        var scopes=admissions.OrderBy(a=>a.Owner.Value).ToArray();
        if(scopes.Any(s=>!s.Owner.IsValid)||scopes.Select(s=>s.Owner).Distinct().Count()!=scopes.Length||
            !local.Domains.Select(d=>d.Key.Owner).ToHashSet().IsSubsetOf(scopes.Select(s=>s.Owner)))
            throw new ArgumentException("Require matching owner scopes.");
        var quotes=new List<SuefProvinceGroundCorridorQuote>();
        var witnesses=new Dictionary<SuefProvinceGroundCorridorKey,Arc[]>();
        var selectedAnchors=new Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId>();
        int searches=0,borders=0;
        foreach(var scope in scopes)
        {
            var domains=local.Domains.Where(d=>d.Key.Owner==scope.Owner).ToArray();
            var domainSizes=domains.ToDictionary(d=>d.Key,d=>d.GroundNodes);
            var nodes=scope.Land.ToDictionary(t=>t,t=>local.DomainOf(scope.Owner,t));
            if(nodes.Count!=domains.Sum(d=>d.GroundNodes))
                throw new ArgumentException("Incomplete local ground inventory.");
            var outgoing=nodes.Keys.ToDictionary(t=>t,t=>new List<Arc>());
            var incoming=nodes.Keys.ToDictionary(t=>t,t=>new List<Arc>());
            var crossings=new List<Arc>();
            var edgeIds=new HashSet<PhysicalTacticalEdgeId>();
            var pairs=new HashSet<(PhysicalTacticalTileId,PhysicalTacticalTileId)>();
            var internalCounts=new Dictionary<SuefProvinceLocalDomainKey,int>();
            var borderCounts=new Dictionary<SuefProvinceLocalDomainKey,int>();
            var anchors=new Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId>();
            void Anchor(PhysicalTacticalTileId tile)
            {
                var key=nodes[tile];
                if(!anchors.TryGetValue(key,out var old)||tile.FineStrategicCellId.Value<old.FineStrategicCellId.Value)
                    anchors[key]=tile;
            }
            foreach(var link in scope.Links.OrderBy(l=>l.Edge.FineStrategicEdgeId.Value))
            {
                if(!nodes.ContainsKey(link.A)||!nodes.ContainsKey(link.B)||link.A==link.B||
                    !link.Edge.IsValid||link.A.FineGoldbergParameters!=link.Edge.FineGoldbergParameters||
                    link.B.FineGoldbergParameters!=link.Edge.FineGoldbergParameters||
                    link.AB==0UL||link.BA==0UL||link.AB==ulong.MaxValue||link.BA==ulong.MaxValue||
                    link.ReferenceCargo==0UL||!edgeIds.Add(link.Edge)||
                    !pairs.Add(link.A.FineStrategicCellId.Value<link.B.FineStrategicCellId.Value?(link.A,link.B):(link.B,link.A)))
                    throw new ArgumentException("Invalid or duplicate admitted ground quote.");
                var a=nodes[link.A];var b=nodes[link.B];
                var ab=new Arc(link.A,link.B,link.Edge,link.AB,link.Tariff,link.ReferenceCargo);
                var ba=new Arc(link.B,link.A,link.Edge,link.BA,link.Tariff,link.ReferenceCargo);
                if(a==b)
                {
                    outgoing[ab.From].Add(ab);incoming[ab.To].Add(ab);
                    outgoing[ba.From].Add(ba);incoming[ba.To].Add(ba);
                    internalCounts[a]=checked(internalCounts.GetValueOrDefault(a)+1);
                }
                else
                {
                    if(a.Province==b.Province)throw new ArgumentException("Quote joins previously disconnected local domains.");
                    crossings.Add(ab);crossings.Add(ba);borders++;
                    Anchor(link.A);Anchor(link.B);
                    borderCounts[a]=checked(borderCounts.GetValueOrDefault(a)+1);
                    borderCounts[b]=checked(borderCounts.GetValueOrDefault(b)+1);
                }
            }
            if(domains.Any(d=>internalCounts.GetValueOrDefault(d.Key)!=d.InternalLinks||
                borderCounts.GetValueOrDefault(d.Key)!=d.BorderContacts))
                throw new ArgumentException("Ground quotes do not match local topology counts.");
            // Only domains with an admitted border participate here. The
            // economic representative may lie anywhere inside its domain.
            // Historical gross receipts take precedence among currently
            // demanded locations; abandoned sites cannot become ghost hubs.
            // If no candidate has positive history use current reference
            // demand, then the deterministic border fallback for transit.
            // One scan, no price calculation or additional route search.
            if(anchorPolicy!=SuefProvinceGroundAnchorPolicy.LowestBorderId)
                foreach(var (tile,key) in nodes)
                {
                    if(!anchors.TryGetValue(key,out var old))continue;
                    ulong demand=local.ReferenceDemandAt(scope.Owner,tile);
                    if(demand==0UL)continue;
                    ulong previous=local.ReferenceDemandAt(scope.Owner,old);
                    BigInteger value=anchorPolicy==SuefProvinceGroundAnchorPolicy.HighestPriorConsumption&&history is not null
                        ?history.ValueAt(scope.Owner,tile):BigInteger.Zero;
                    BigInteger oldValue=previous>0UL&&anchorPolicy==SuefProvinceGroundAnchorPolicy.HighestPriorConsumption&&history is not null
                        ?history.ValueAt(scope.Owner,old):BigInteger.Zero;
                    int comparison=value.CompareTo(oldValue);
                    if(value.IsZero&&oldValue.IsZero)comparison=demand.CompareTo(previous);
                    if(comparison>0||(comparison==0&&tile.FineStrategicCellId.Value<old.FineStrategicCellId.Value))
                        anchors[key]=tile;
                }
            foreach(var (key,anchor) in anchors)selectedAnchors.Add(key,anchor);
            Dictionary<PhysicalTacticalTileId,Label> Search(PhysicalTacticalTileId anchor,bool reverse)
            {
                var labels=new Dictionary<PhysicalTacticalTileId,Label>{{anchor,new(BigInteger.Zero,null)}};
                var queue=new PriorityQueue<PhysicalTacticalTileId,(BigInteger Cost,ulong Tile)>();
                queue.Enqueue(anchor,(BigInteger.Zero,anchor.FineStrategicCellId.Value));
                while(queue.TryDequeue(out var tile,out var priority))
                {
                    if(labels[tile].Cost!=priority.Cost)continue;
                    foreach(var arc in reverse?incoming[tile]:outgoing[tile])
                    {
                        var next=reverse?arc.From:arc.To;
                        var cost=priority.Cost+arc.Rate+arc.Tariff;
                        if(labels.TryGetValue(next,out var old)&&old.Cost<=cost)continue;
                        labels[next]=new(cost,arc);
                        queue.Enqueue(next,(cost,next.FineStrategicCellId.Value));
                    }
                }
                return labels;
            }
            var trees=new Dictionary<SuefProvinceLocalDomainKey,Trees>();
            foreach(var (key,anchor) in anchors)
            {
                var forward=Search(anchor,false);var reverse=Search(anchor,true);
                var count=domainSizes[key];
                if(forward.Count!=count||reverse.Count!=count)
                    throw new InvalidOperationException("Local representative cannot reach its admitted domain.");
                trees.Add(key,new(anchor,forward,reverse));searches+=2;
            }
            // Candidate cost includes both local legs, not just the border.
            // Keep a real route, never average the cost of fictitious routes.
            var best=new Dictionary<SuefProvinceGroundCorridorKey,(BigInteger Cost,Arc Crossing)>();
            foreach(var crossing in crossings)
            {
                var key=new SuefProvinceGroundCorridorKey(nodes[crossing.From],nodes[crossing.To]);
                var cost=trees[key.From].Forward[crossing.From].Cost+crossing.Rate+crossing.Tariff+
                    trees[key.To].Reverse[crossing.To].Cost;
                if(!best.TryGetValue(key,out var old)||cost<old.Cost)best[key]=(cost,crossing);
            }
            foreach(var (key,candidate) in best)
            {
                var source=trees[key.From];var target=trees[key.To];var crossing=candidate.Crossing;
                var path=new List<Arc>();var cursor=crossing.From;
                while(cursor!=source.Anchor)
                {
                    var step=source.Forward[cursor].Step!;path.Add(step);cursor=step.From;
                }
                path.Reverse();path.Add(crossing);cursor=crossing.To;
                while(cursor!=target.Anchor)
                {
                    var step=target.Reverse[cursor].Step!;path.Add(step);cursor=step.To;
                }
                BigInteger physical=path.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.Rate);
                BigInteger tariff=path.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.Tariff);
                if(physical+tariff!=candidate.Cost)throw new InvalidOperationException("Corridor cost lost a local leg.");
                quotes.Add(new(key,physical,tariff,path.Min(a=>a.Reference)));
                witnesses.Add(key,path.ToArray());
            }
        }
        var ordered=quotes.OrderBy(q=>q.Key.From.Owner.Value).ThenBy(q=>q.Key.From.Province.Value)
            .ThenBy(q=>q.Key.From.Ordinal).ThenBy(q=>q.Key.To.Province.Value).ThenBy(q=>q.Key.To.Ordinal).ToArray();
        return new(local.Gross.SourceCycle,ordered,witnesses,searches,borders,selectedAnchors);
    }

    // Physical-side audit only: every use of an overlapping corridor,
    // including the reverse direction and other owners, contributes to
    // the SAME actual resource load. No congestion update or cash debit.
    internal IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> ReadPhysicalLoads(
        IEnumerable<SuefProvinceGroundCorridorUse> uses)
    {
        var loads=new Dictionary<PhysicalTacticalEdgeId,ulong>();
        foreach(var use in uses)
        {
            if(use.CargoMicro==0UL||!_witnesses.TryGetValue(use.Key,out var path))
                throw new ArgumentException("Require a positive known corridor use.");
            foreach(var arc in path)loads[arc.Edge]=checked(loads.GetValueOrDefault(arc.Edge)+use.CargoMicro);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalTacticalEdgeId,ulong>(loads);
    }
}
