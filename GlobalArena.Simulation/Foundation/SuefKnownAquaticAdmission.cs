using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Frozen experimental aquatic admission on an already revealed
/// physical territory. Knowledge is not a port license or ship capability.</summary>
public sealed record SuefKnownAquaticServices(
    IReadOnlyList<FoundationAquaticLocation> Water,
    IReadOnlyList<FoundationAquaticPortQuote> Ports,
    IReadOnlyList<SuefAdmittedWaterLink> Links);

/// <summary>Prepare the physical providers together; derive candidates only
/// from revealed tiles and incident geometry. Canonical river policy is
/// shared with the physical provider. No discovery mutation, inferred
/// operational permission, regional shortcut, or authoritative naval fog.
/// The caller supplies explicitly eligible terminal quotes for this snapshot.</summary>
public sealed class SuefKnownAquaticAdmission
{
    private readonly SuefRetentionIntegratedCandidate? _surface;
    private readonly SuefPreparedFaultWorld? _faultWorld;
    private readonly StrategicTopology _topology;
    private readonly HashSet<StrategicEdgeId> _positiveRiverEdges;
    private readonly Dictionary<StrategicEdgeId,StrategicCellId> _ownRiverBanks=new();
    public SuefPreparedLandTopology LandTopology { get; }
    public SuefPreparedAquaticFreight WaterFreight { get; }

    public SuefKnownAquaticAdmission(SuefRetentionIntegratedCandidate surface,ulong seaRate)
    {
        ArgumentNullException.ThrowIfNull(surface);
        _surface=surface;
        _topology=surface.Source.World.PhysicalTopology;
        _positiveRiverEdges=surface.GameplayRivers
            .Select(r=>r.Residual.Edge).ToHashSet();
        LandTopology=new(surface);
        WaterFreight=new(surface,seaRate);
        if(LandTopology.Identity!=WaterFreight.Identity)
            throw new InvalidOperationException("Physical preparation identities disagree.");
    }

    internal static SuefKnownAquaticAdmission FromPreparedFault(SuefPreparedFaultConsumers consumers)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        return new(consumers);
    }

    private SuefKnownAquaticAdmission(SuefPreparedFaultConsumers consumers)
    {
        _faultWorld=consumers.World;_topology=_faultWorld.Topology;
        _positiveRiverEdges=_faultWorld.ConservedLakes is not null?consumers.Aquatic.Reaches.Keys.ToHashSet():
            _faultWorld.Rivers.Rivers.Where(r=>r.Edge.HasValue).Select(r=>r.Edge!.Value).ToHashSet();
        _ownRiverBanks=consumers.Aquatic.Reaches.Values.Where(r=>r.OwnBank.HasValue)
            .ToDictionary(r=>r.Edge,r=>r.OwnBank!.Value);
        LandTopology=SuefPreparedLandTopology.FromPreparedFault(_faultWorld);
        WaterFreight=SuefPreparedAquaticFreight.FromPreparedFault(consumers);
        if(LandTopology.RecomposedBinding!=WaterFreight.RecomposedBinding)
            throw new InvalidOperationException("Recomposed aquatic preparation identities disagree.");
    }

    private FoundationFineSurfaceKind SurfaceAt(StrategicCellId id)=>
        _faultWorld is { } fault?fault.SurfaceAt(id):_surface!.SurfaceAt(id);

    private bool Belongs(SuefRevealedTerritorySnapshot territory)=>
        _faultWorld is { } fault?territory.BelongsToFault(fault):territory.BelongsTo(_surface!);

    /// <summary>Existing physical resource identity for a river-side asset:
    /// land cell plus river edge, not the transverse GroundCrossing. Thermal
    /// availability and exploration constrain use, not the asset identity.</summary>
    internal FoundationLogisticsResourceKey? RiverBankResource(FoundationAquaticBankAccess access)
    {
        if (access.Water.Kind!=FoundationAquaticLocationKind.RiverEdge ||
            !access.Land.IsValid || access.Land.Value>(ulong)_topology.Cells.Count ||
            access.Water.Ordinal==0UL || access.Water.Ordinal>(ulong)_topology.Edges.Count)
            return null;
        var river=new StrategicEdgeId(access.Water.Ordinal);
        if (!_positiveRiverEdges.Contains(river)) return null;
        if(_faultWorld is { } fault&&fault.Relief.IsSplit(river)&&
            (!_ownRiverBanks.TryGetValue(river,out var bank)||bank!=access.Land))return null;
        var edge=_topology.Edges[checked((int)river.Value-1)];
        if (!edge.IncidentCellIds.Contains(access.Land) ||
            !edge.IncidentCellIds.All(c=>SurfaceAt(c)==FoundationFineSurfaceKind.Land))
            return null;
        return new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,
            access.Land.Value,river.Value);
    }

    /// <summary>Exact coastal crossing, not a river-bank asset identity.
    /// Only geographically valid open-water access can bind this inventory ID.</summary>
    internal PhysicalTacticalEdgeId? CoastalInventoryEdge(FoundationAquaticBankAccess access)
    {
        if (access.Water.Kind != FoundationAquaticLocationKind.SeaTile ||
            !access.Land.IsValid || access.Land.Value > (ulong)_topology.Cells.Count ||
            access.Water.Ordinal == 0UL || access.Water.Ordinal > (ulong)_topology.Cells.Count ||
            SurfaceAt(access.Land) != FoundationFineSurfaceKind.Land ||
            SurfaceAt(new StrategicCellId(access.Water.Ordinal)) != FoundationFineSurfaceKind.OpenWater)
            return null;
        var water = new StrategicCellId(access.Water.Ordinal);
        foreach (var id in _topology.Cells[checked((int)access.Land.Value-1)].IncidentEdgeIds)
            if (_topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Contains(water))
                return new PhysicalTacticalEdgeId(_topology.Parameters,id);
        return null;
    }

    /// <summary>Enumerate every known land/open-water boundary exactly
    /// once, using only incident edges of known land. No full planet scan,
    /// fog reveal, or permission to transfer cargo.</summary>
    internal IReadOnlyList<FoundationAquaticBankAccess> KnownCoastalAccesses(SuefRevealedTerritorySnapshot territory)
    {
        var land=LandTopology.CaptureTerritory(territory);
        var known=territory.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        var result=new List<FoundationAquaticBankAccess>();
        foreach(var tile in land.Land)
        {
            var id=tile.FineStrategicCellId;
            foreach(var neighbor in _topology.Cells[checked((int)id.Value-1)].AdjacentCellIds)
                if(known.Contains(neighbor) && SurfaceAt(neighbor)==FoundationFineSurfaceKind.OpenWater)
                    result.Add(new(id,FoundationAquaticLocation.Sea(neighbor)));
        }
        return Array.AsReadOnly(result.OrderBy(p=>p.Land.Value).ThenBy(p=>p.Water.Ordinal).ToArray());
    }

    private bool KnownRiverGeometry(StrategicEdge edge,IReadOnlySet<StrategicCellId> known,
        IReadOnlySet<StrategicCellId>? knownLand=null)
        =>edge.IncidentCellIds.All(c=>knownLand is null
            ?known.Contains(c)&&SurfaceAt(c)==FoundationFineSurfaceKind.Land:knownLand.Contains(c))&&
            edge.IncidentVertexIds.All(v=>_topology.Vertices[checked((int)v.Value-1)].IncidentCellIds.All(known.Contains));

    // A known navigable water position and join are shared by the
    // nautical clock and engagement admission. No freight/load quote
    // is needed merely to establish the geometry of an engagement.
    private bool KnownMilitaryWater(FoundationAquaticLocation at,IReadOnlySet<StrategicCellId> known)
    {
        if(!WaterFreight.IsMilitaryWater(at))return false;
        if(at.Kind==FoundationAquaticLocationKind.SeaTile)
            return known.Contains(new StrategicCellId(at.Ordinal));
        var id=new StrategicEdgeId(at.Ordinal);
        return _positiveRiverEdges.Contains(id)&&KnownRiverGeometry(_topology.Edges[checked((int)at.Ordinal-1)],known);
    }

    internal bool KnownMilitaryRiverBank(SuefRevealedTerritorySnapshot territory,FoundationAquaticBankAccess access)
    {
        ArgumentNullException.ThrowIfNull(territory);
        if(!Belongs(territory))
            throw new ArgumentException("Territory belongs to another physical surface.",nameof(territory));
        var known=territory.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        return RiverBankResource(access).HasValue&&known.Contains(access.Land)&&KnownMilitaryWater(access.Water,known);
    }

    internal bool KnownMilitaryWaterJoin(SuefRevealedTerritorySnapshot territory,
        FoundationAquaticLocation from,FoundationAquaticLocation to,bool allowSame=false)
    {
        ArgumentNullException.ThrowIfNull(territory);
        if(!Belongs(territory))
            throw new ArgumentException("Territory belongs to another physical surface.",nameof(territory));
        var known=territory.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        return KnownMilitaryWater(from,known)&&KnownMilitaryWater(to,known)&&
            (from==to?allowSame:WaterFreight.QuoteWaterLink(from,to) is not null);
    }

    // Local air/water engagement uses the actual river edge footprint:
    // cells incident to the edge or either endpoint. No extra ring
    // around a selected bank and no change to movement or occupancy.
    internal bool KnownMilitaryAirRiverRange(SuefRevealedTerritorySnapshot territory,
        PhysicalTacticalTileId air,PhysicalTacticalEdgeId river)
    {
        ArgumentNullException.ThrowIfNull(territory);
        if(!Belongs(territory))
            throw new ArgumentException("Territory belongs to another physical surface.",nameof(territory));
        if(!air.IsValid||!river.IsValid||air.FineGoldbergParameters!=_topology.Parameters||
            river.FineGoldbergParameters!=_topology.Parameters||
            air.FineStrategicCellId.Value>(ulong)_topology.Cells.Count||
            river.FineStrategicEdgeId.Value>(ulong)_topology.Edges.Count)return false;
        var known=territory.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        var water=FoundationAquaticLocation.River(river.FineStrategicEdgeId);
        if(!known.Contains(air.FineStrategicCellId)||!KnownMilitaryWater(water,known))return false;
        var edge=_topology.Edges[checked((int)river.FineStrategicEdgeId.Value-1)];
        return edge.IncidentCellIds.Contains(air.FineStrategicCellId)||
            edge.IncidentVertexIds.Any(v=>_topology.Vertices[checked((int)v.Value-1)]
                .IncidentCellIds.Contains(air.FineStrategicCellId));
    }

    internal SuefNauticalLeg? QuoteKnownNauticalLeg(SuefRevealedTerritorySnapshot territory,
        FoundationAquaticLocation from,FoundationAquaticLocation to,ulong cargo,long referenceFlow,
        ulong referenceCargo,uint sensitivity,ulong stillWaterDurationMicro,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? priorSurcharges=null)
        =>KnownMilitaryWaterJoin(territory,from,to)?WaterFreight.QuoteNauticalLeg(from,to,cargo,referenceFlow,referenceCargo,
            sensitivity,stillWaterDurationMicro,priorSurcharges):null;

    public SuefKnownAquaticServices Capture(SuefMovementExplorationCandidate scout,
        IEnumerable<FoundationAquaticPortQuote> eligiblePorts)
    {
        return CaptureTerritory(SuefRevealedTerritorySnapshot.FromScout(scout),eligiblePorts);
    }

    public SuefKnownAquaticServices CaptureTerritory(SuefRevealedTerritorySnapshot territory,
        IEnumerable<FoundationAquaticPortQuote> eligiblePorts)
    {
        ArgumentNullException.ThrowIfNull(territory);
        ArgumentNullException.ThrowIfNull(eligiblePorts);
        // Both modes use the same frozen knowledge and surface provenance.
        var land=LandTopology.CaptureTerritory(territory);
        var landIds=land.Land.Select(t=>t.FineStrategicCellId).ToHashSet();
        var known=territory.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        StrategicCell Cell(StrategicCellId id)=>_topology.Cells[checked((int)id.Value-1)];
        StrategicEdge Edge(StrategicEdgeId id)=>_topology.Edges[checked((int)id.Value-1)];
        StrategicVertex Vertex(StrategicVertexId id)=>_topology.Vertices[checked((int)id.Value-1)];
        var wet=known.Where(c=>SurfaceAt(c)==FoundationFineSurfaceKind.OpenWater)
            .Select(FoundationAquaticLocation.Sea).ToHashSet();
        foreach(var id in landIds.SelectMany(c=>Cell(c).IncidentEdgeIds).Distinct())
        {
            var edge=Edge(id);
            if(!KnownRiverGeometry(edge,known,landIds))continue;
            if(WaterFreight.QuoteReach(id).HasValue)
                wet.Add(FoundationAquaticLocation.River(id));
        }

        var ordered=wet.OrderBy(w=>w.Kind).ThenBy(w=>w.Ordinal).ToArray();
        var pairs=new List<SuefAdmittedWaterLink>();
        foreach(var a in ordered)
        {
            var candidates=new HashSet<FoundationAquaticLocation>();
            void AtVertex(StrategicVertexId id)
            {
                var vertex=Vertex(id);
                foreach(var c in vertex.IncidentCellIds) candidates.Add(FoundationAquaticLocation.Sea(c));
                foreach(var e in vertex.IncidentEdgeIds) candidates.Add(FoundationAquaticLocation.River(e));
            }
            if(a.Kind==FoundationAquaticLocationKind.SeaTile)
            {
                var tile=Cell(new StrategicCellId(a.Ordinal));
                foreach(var c in tile.AdjacentCellIds) candidates.Add(FoundationAquaticLocation.Sea(c));
                foreach(var v in tile.IncidentVertexIds) AtVertex(v);
            }
            else
            {
                foreach(var v in Edge(new StrategicEdgeId(a.Ordinal)).IncidentVertexIds) AtVertex(v);
            }
            foreach(var b in candidates.Where(wet.Contains).OrderBy(w=>w.Kind).ThenBy(w=>w.Ordinal))
            {
                // Canonical unordered pair; QuoteWaterLink validates the
                // exact physical join and both directional rate witnesses.
                if(((int)a.Kind,a.Ordinal).CompareTo(((int)b.Kind,b.Ordinal))>=0) continue;
                if(WaterFreight.QuoteWaterLink(a,b) is not null) pairs.Add(new(a,b));
            }
        }
        var ports=new List<FoundationAquaticPortQuote>();
        var admitted=new HashSet<FoundationAquaticBankAccess>();
        foreach(var p in eligiblePorts)
        {
            ArgumentNullException.ThrowIfNull(p);
            if(!landIds.Contains(p.Access.Land) || !wet.Contains(p.Access.Water)) continue;
            if(WaterFreight.QuotePortAccess(p) is null || !admitted.Add(p.Access))
                throw new ArgumentException("Invalid or duplicate known terminal.",nameof(eligiblePorts));
            ports.Add(p);
        }
        return new(Array.AsReadOnly(ordered),
            Array.AsReadOnly(ports.OrderBy(p=>p.Access.Land.Value).ThenBy(p=>p.Access.Water.Kind)
                .ThenBy(p=>p.Access.Water.Ordinal).ToArray()),Array.AsReadOnly(pairs.ToArray()));
    }
}
