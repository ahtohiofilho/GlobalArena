using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Opening-only natural terrestrial/coastal provider. Coastal stock is
// geography, not permission to operate a port or settle freight.
internal sealed class SuefRecomposedGroundCoastProvider
{
    internal sealed record Coast(PhysicalTacticalEdgeId Edge,FoundationAquaticPortQuote Quote);
    internal sealed record Opening(SuefFrozenLandFreight Land,IReadOnlyList<Coast> Coasts);
    private readonly SuefPreparedFaultWorld _world;
    private readonly Dictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord> _rows;
    private readonly Dictionary<PhysicalTacticalEdgeId,ulong> _groundEffort;
    private readonly Dictionary<PhysicalTacticalEdgeId,SuefGeometricCrossing.Reading> _groundGeometry;
    internal RuntimeWorldBinding Binding {get;}
    private SuefPreparedLandFreight Ground {get;}
    internal IReadOnlyList<PhysicalTransportEdgeRuntimeRecord> Stock {get;}
    internal SuefRecomposedGroundCoastProvider(SuefPreparedFaultConsumers consumers)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        _world=consumers.World;Binding=RuntimeWorldBinding.FromRecomposedSuef(_world);
        Ground=SuefPreparedLandFreight.FromPreparedFault(consumers,out var inventory);
        Stock=inventory.Edges;
        _groundGeometry=consumers.Logistics.Quotes.Where(q=>q.GroundGeometry.HasValue)
            .ToDictionary(q=>new PhysicalTacticalEdgeId(_world.Topology.Parameters,q.Edge),q=>q.GroundGeometry!.Value);
        _rows=Stock.ToDictionary(r=>r.Edge);
        _groundEffort=consumers.Logistics.Quotes.Where(q=>q.GroundEffort.HasValue)
            .ToDictionary(q=>new PhysicalTacticalEdgeId(_world.Topology.Parameters,q.Edge),q=>q.GroundEffort!.Value);
    }
    internal PhysicalTransportEdgeRuntimeRecord NaturalStock(PhysicalTacticalEdgeId edge)=>_rows[edge];
    internal ulong GroundEffort(PhysicalTacticalEdgeId edge)=>_groundEffort[edge];
    // Direction is an explicit endpoint, not a new unit attribute.
    internal SuefGeometricCrossing.Reading GroundGeometry(PhysicalTacticalEdgeId edge,PhysicalTacticalTileId from)
    {
        var reading=_groundGeometry[edge];
        var cells=_world.Topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds;
        if(from==new PhysicalTacticalTileId(_world.Topology.Parameters,cells[0]))return reading;
        if(from==new PhysicalTacticalTileId(_world.Topology.Parameters,cells[1]))return reading.Reverse();
        throw new ArgumentException("Require an incident departure tile.",nameof(from));
    }

    internal Opening CaptureOpening(WorldState state,CivilizationId owner)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(state.WorldBinding!=Binding||state.Revision!=0UL||state.SuefExploration is null||
            state.Treasury.IsInitialized||state.Transport.IsInitialized||
            !state.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Require the exact recomposed natural opening and a roster owner.",nameof(state));
        var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(_world,state.SuefExploration.KnownByOwner(owner));
        return CaptureKnown(territory,owner);
    }

    // Detached quote for diagnostics. Exact surface-instance provenance;
    // no discovery, trading or operational right is conferred.
    internal Opening CaptureKnown(SuefRevealedTerritorySnapshot territory,CivilizationId owner,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)>? active=null,
        IReadOnlyDictionary<(CivilizationId Owner,CivilizationId Seller),ulong>? paidRates=null)
    {
        var land=active is null?Ground.FreezeTerritory(territory,owner):
            Ground.FreezeActivatedTerritory(territory,owner,active,paidRates);
        var known=territory.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
        var coast=new List<Coast>();
        foreach(var tile in land.KnownLand)
        {
            var id=tile.FineStrategicCellId;
            foreach(var e in _world.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds)
            {
                var edge=_world.Topology.Edges[checked((int)e.Value-1)];
                var wet=edge.IncidentCellIds.Single(c=>c!=id);
                if(!known.Contains(wet)||_world.SurfaceAt(wet)!=FoundationFineSurfaceKind.OpenWater)continue;
                var key=new PhysicalTacticalEdgeId(_world.Topology.Parameters,e);
                var row=_rows[key];
                var access=new FoundationAquaticBankAccess(id,FoundationAquaticLocation.Sea(wet));
                coast.Add(new(key,new FoundationAquaticPortQuote(access,row.FreePhysicalCostMicroPerWholeCargoUnit,
                    row.NaturalConstructionCostMoneyMicro!.Value,row.CargoMicroAtReferenceLoad)));
            }
        }
        return new(land,Array.AsReadOnly(coast.OrderBy(c=>c.Quote.Access.Land.Value)
            .ThenBy(c=>c.Quote.Access.Water.Ordinal).ToArray()));
    }
}
