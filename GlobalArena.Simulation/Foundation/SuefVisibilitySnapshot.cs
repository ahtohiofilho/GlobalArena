using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefOwnerVisibility(
    IReadOnlyList<PhysicalTacticalTileId> KnownByScouts,
    IReadOnlyList<PhysicalTacticalTileId> UnitVisible,
    IReadOnlyList<PhysicalTacticalTileId> CommercialVisible,
    IReadOnlyList<PhysicalTacticalTileId> Visible)
{
    internal IReadOnlyList<SuefDetectedMilitaryUnit> DetectedMilitary {get;init;}=Array.Empty<SuefDetectedMilitaryUnit>();
}

/// <summary>Owner-scoped fog read model, not a new exploration or transport
/// authority. Actual settled sales maintain visibility for their seller only.
/// A new close replaces the current commercial footprint. River reaches are
/// physical edges; both incident tiles form their exact footprint, no extra
/// commercial sight ring. The unit one-ring remains the laboratory convention.
/// </summary>
internal sealed class SuefVisibilitySnapshot
{
    private readonly Dictionary<CivilizationId,SuefOwnerVisibility> _owners;
    private SuefVisibilitySnapshot(Dictionary<CivilizationId,SuefOwnerVisibility> owners)=>_owners=owners;
    internal SuefOwnerVisibility For(CivilizationId owner)=>
        _owners.TryGetValue(owner,out var value)?value:throw new ArgumentException("Unknown civilization visibility scope.",nameof(owner));

    internal static SuefVisibilitySnapshot Build(WorldState state,SuefPreparedWorldGeography geography,
        SuefFirstEconomicPublication? previous,SuefMilitaryDetectionPolicy? detection=null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(geography);
        if(state.WorldBinding!=RuntimeWorldBinding.FromSuef(geography) || state.SuefExploration is null ||
            (previous is null?state.Revision!=0UL:!ReferenceEquals(previous.State,state)))
            throw new InvalidOperationException("Visibility needs the exact accepted SUEF opening or close.");
        return BuildCore(state,geography.Surface.Source.World.PhysicalTopology,previous?.Economic,detection);
    }

    internal static SuefVisibilitySnapshot BuildRecomposed(SuefRecomposedFirstPublication accepted,
        SuefPreparedFaultWorld world)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        ArgumentNullException.ThrowIfNull(world);
        var state=accepted.State;
        if(state.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world)||state.SuefExploration is null||
            accepted.Close.Economic.Ordinal!=state.Revision)
            throw new InvalidOperationException("Visibility needs the exact recomposed accepted close.");
        return BuildCore(state,world.Topology,accepted.Close.Economic,null);
    }

    internal static SuefVisibilitySnapshot BuildRecomposedGenesis(WorldState state,SuefPreparedFaultWorld world)
    {
        if(state.Revision!=0UL||state.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world)||state.SuefExploration is null)
            throw new ArgumentException("Require bound recomposed civilian genesis.");
        return BuildCore(state,world.Topology,null,null);
    }

    internal static SuefVisibilitySnapshot BuildProvincial(WorldState state,SuefPreparedFaultWorld world,
        SuefProvinceGroundFlowAudit flow)
    {
        if(state.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world)||state.SuefExploration is null||
            state.Revision!=flow.SourceCycle)
            throw new InvalidOperationException("Visibility requires a matching provincial close.");
        return BuildCore(state,world.Topology,null,null,flow.SellerFootprints);
    }

    private static SuefVisibilitySnapshot BuildCore(WorldState state,StrategicTopology topology,
        SuefEconomicCycle? previous,SuefMilitaryDetectionPolicy? detection,
        IReadOnlyDictionary<CivilizationId,IReadOnlyList<FoundationMixedLocation>>? provincial=null)
    {
        var exploration=state.SuefExploration??throw new InvalidOperationException("Visibility requires accepted exploration.");
        var units=state.Civilizations.Civilizations.ToDictionary(c=>c,_=>new HashSet<PhysicalTacticalTileId>());
        var trade=state.Civilizations.Civilizations.ToDictionary(c=>c,_=>new HashSet<PhysicalTacticalTileId>());
        PhysicalTacticalTileId Tile(ulong ordinal)
        {
            if(ordinal==0UL || ordinal>(ulong)topology.Cells.Count)
                throw new InvalidOperationException("Visibility tile outside bound topology.");
            return new(topology.Parameters,new StrategicCellId(ordinal));
        }
        foreach(var observation in exploration.Observations)
        {
            var node=observation.Position;
            var visible=units[observation.Owner];
            visible.Add(node);
            foreach(var neighbor in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds)
                visible.Add(Tile(neighbor.Value));
        }
        var submergedSight=state.Civilizations.Civilizations.ToDictionary(c=>c,_=>new HashSet<PhysicalTacticalTileId>());
        var military=state.Warfare.Units.Where(u=>u.IsActiveSuefUnit&&u.Position.HasValue).ToArray();
        var footprints=new Dictionary<SuefMilitaryPosition,IReadOnlyList<PhysicalTacticalTileId>>();
        IReadOnlyList<PhysicalTacticalTileId> Footprint(SuefMilitaryPosition p)
        {
            if(!footprints.TryGetValue(p,out var cells))
                footprints.Add(p,cells=SuefMilitaryDetection.Footprint(topology,p));
            return cells;
        }
        var byFootprint=military.SelectMany(u=>Footprint(u.Position!.Value).Select(t=>(Tile:t,Unit:u)))
            .ToLookup(r=>r.Tile,r=>r.Unit);
        if(detection is not null)
            foreach(var group in military.GroupBy(u=>u.Position!.Value))
            {
                // A river unit observes both incident banks and their
                // existing one-ring; it occupies neither bank.
                var ring=Footprint(group.Key).SelectMany(node=>
                    topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
                        .Select(n=>Tile(n.Value)).Append(node)).Distinct().ToArray();
                foreach(var unit in group)
                {
                    units[unit.Owner].UnionWith(ring);
                    if(detection.DetectsSubmerged(unit))submergedSight[unit.Owner].UnionWith(ring);
                }
            }
        void AddLocation(HashSet<PhysicalTacticalTileId> footprint,FoundationMixedLocation location)
        {
            switch(location.Kind)
            {
                case FoundationMixedLocationKind.GroundTile:
                case FoundationMixedLocationKind.SeaTile:
                    footprint.Add(Tile(location.Ordinal)); break;
                case FoundationMixedLocationKind.RiverEdge:
                    if(location.Ordinal==0UL || location.Ordinal>(ulong)topology.Edges.Count)
                        throw new InvalidOperationException("Visibility river outside bound topology.");
                    foreach(var bank in topology.Edges[checked((int)location.Ordinal-1)].IncidentCellIds)
                        footprint.Add(Tile(bank.Value));
                    break;
                default: throw new InvalidOperationException("Unsupported mixed visibility location.");
            }
        }
        if(previous is not null)
            foreach(var sale in previous.Result.Market.Sales)
            {
                if(sale.GoodsMicro==0UL) continue;
                var footprint=trade[sale.Seller];
                footprint.Add(sale.Source); footprint.Add(sale.Destination);
                // Route.Links is the expanded physical geometry of the
                // independently audited nonlinear route, including water.
                foreach(var link in sale.Route.Links)
                { AddLocation(footprint,link.A); AddLocation(footprint,link.B); }
            }
        if(provincial is not null)
            foreach(var (owner,locations) in provincial)
                foreach(var location in locations)AddLocation(trade[owner],location);
        static IReadOnlyList<PhysicalTacticalTileId> Ordered(IEnumerable<PhysicalTacticalTileId> nodes)=>
            Array.AsReadOnly(nodes.Distinct().OrderBy(n=>n.FineStrategicCellId.Value).ToArray());
        return new(units.ToDictionary(p=>p.Key,p=>new SuefOwnerVisibility(
            Ordered(exploration.Observations.Where(o=>o.Owner==p.Key).SelectMany(o=>o.KnownTiles)
                .Concat(exploration.MilitaryObservations.Where(o=>o.Owner==p.Key).SelectMany(o=>o.KnownTiles))
                .Concat(exploration.Passive?.Known(p.Key)??Array.Empty<PhysicalTacticalTileId>())),
            Ordered(p.Value),Ordered(trade[p.Key]),Ordered(p.Value.Concat(trade[p.Key])))
            {DetectedMilitary=detection is null?Array.Empty<SuefDetectedMilitaryUnit>():
                SuefMilitaryDetection.ReadPositions(p.Key,p.Value,submergedSight[p.Key],byFootprint,Footprint)}));
    }
}
