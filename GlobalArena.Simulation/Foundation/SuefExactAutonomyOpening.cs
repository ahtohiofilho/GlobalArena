using GlobalArena.World;
using GlobalArena.Runtime;
using SuefAquaticHistory = GlobalArena.Simulation.Foundation.SuefAquaticResourceScope.SuefAquaticHistory;

namespace GlobalArena.Simulation.Foundation;

// Only the scope can supply the prepared physical prices and terminal
// admissions. This frozen read model is not a settlement authorization.
internal sealed class SuefExactAutonomyOpening
{
    internal SuefAquaticResourceScope Scope {get;}
    internal SuefAquaticHistory? Prior {get;}
    internal uint Penalty {get;}
    internal SuefFrozenMixedFreight Graph {get;}
    internal ulong SeaReference {get;}
    internal SuefInteriorWaterTransit? Interior {get;}
    internal SuefShorelineTransit? Shoreline {get;}
    internal bool TracksRiverArrival=>Shoreline is not null;
    private readonly Dictionary<FoundationAquaticBankAccess,ulong> _capabilities;
    private readonly Dictionary<FoundationAquaticBankAccess,SuefCoastalScaleQuote> _stops;
    private readonly Dictionary<(FoundationMixedLocation From,FoundationMixedLocation To),FoundationWideMoney> _rates;
    private readonly HashSet<StrategicCellId> _ground;
    private readonly ulong _reference;
    private readonly Dictionary<FoundationSpillMixedLink,FoundationDirectAutonomyRoutePreview.SeaMeasure>? _seaMeasures;
    internal bool UsesFractionalSea=>_seaMeasures is not null;
    internal ulong SeaDistanceScale=>UsesFractionalSea?FoundationMaritimeAutonomyPreview.DistanceScale:1UL;
    private readonly FoundationMaritimeAutonomyLaw _law;
    private readonly Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,FoundationWideMoney>? _interiorPrice;

    internal SuefExactAutonomyOpening(SuefAquaticResourceScope scope,SuefAquaticHistory? prior,uint penalty,
        SuefFrozenMixedFreight graph,IReadOnlyDictionary<FoundationAquaticBankAccess,ulong> capabilities,
        ulong seaReference,ulong reference,FoundationMaritimeAutonomyLaw law,
        IEnumerable<SuefCoastalScaleQuote> stops,
        IReadOnlyDictionary<(FoundationMixedLocation From,FoundationMixedLocation To),FoundationWideMoney> rates,
        SuefInteriorWaterTransit? interior,
        Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,FoundationWideMoney>? interiorPrice,
        IReadOnlyDictionary<FoundationSpillMixedLink,FoundationDirectAutonomyRoutePreview.SeaMeasure>? seaMeasures=null,
        SuefShorelineTransit? shoreline=null)
    {
        if(seaMeasures is not null&&!scope.UsesShorelineResources&&(prior is not null||penalty!=0U))
            throw new ArgumentException("Fractional shoreline experiment requires an unpriced opening.");
        _seaMeasures=seaMeasures?.ToDictionary(p=>p.Key,p=>p.Value);
        Scope=scope;Prior=prior;Penalty=penalty;Graph=graph;SeaReference=seaReference;Interior=interior;
        _reference=reference;_law=law;_capabilities=capabilities.ToDictionary(p=>p.Key,p=>p.Value);
        _stops=stops.ToDictionary(s=>s.Access);_rates=rates.ToDictionary(p=>p.Key,p=>p.Value);
        _interiorPrice=interiorPrice;Shoreline=shoreline;
        _ground=graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
            .Select(n=>new StrategicCellId(n.Ordinal)).ToHashSet();
    }

    internal ulong Capability(FoundationAquaticBankAccess access)
        =>_capabilities.TryGetValue(access,out ulong value)?value:
            throw new InvalidOperationException("Unadmitted exact terminal.");
    internal SuefCoastalScaleQuote? Stop(FoundationAquaticBankAccess access)=>_stops.GetValueOrDefault(access);
    internal ulong SeaQuote(ulong distance,ulong capability)=>distance==0?0UL:
        UsesFractionalSea?FoundationMaritimeAutonomyPreview.QuoteFractional(SeaReference,distance,_reference,capability,_law):
        FoundationMaritimeAutonomyPreview.Quote(SeaReference,distance,_reference,capability,_law);

    internal FoundationDirectAutonomyRoutePreview.SeaMeasure MeasureSea(FoundationSpillMixedLink link)
    {
        if(link.Kind!=FoundationMixedFreightLinkKind.Aquatic)
            return default;
        if(_seaMeasures is not null&&_seaMeasures.TryGetValue(link,out var measure))return measure;
        ulong nominal=(link.A.Kind==FoundationMixedLocationKind.SeaTile?1UL:0UL)+
            (link.B.Kind==FoundationMixedLocationKind.SeaTile?1UL:0UL);
        return new(checked(nominal*SeaDistanceScale),checked(nominal*SeaReference));
    }
    internal FoundationWideMoney Directed(FoundationMixedLocation from,FoundationMixedLocation to)
        =>_rates.TryGetValue((from,to),out var value)?value:throw new InvalidOperationException("Unknown exact adjacency.");
    internal bool Allows(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
        =>Shoreline is not null?Shoreline.Allows(previous,at,next):
            Interior is null||Interior.Allows(previous,at,next);
    internal FoundationWideMoney InteriorPrice(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
        =>(_interiorPrice?.Invoke(previous,at,next)??default)+(Shoreline?.Price(previous,at,next)??default);

    // Same knowledge boundary as SuefAutonomyOpening.FindKnownRoutes.
    // Global demand can name markets outside this seller's revealed graph.
    // These targets have no available quote, not an invalid search origin.
    // Keep the low-level frontier strict and never add unknown endpoints.
    internal bool KnowsGround(StrategicCellId tile)=>_ground.Contains(tile);

    internal IReadOnlyDictionary<StrategicCellId,FoundationExactAutonomySearchResult?> FindKnownRoutes(
        FoundationDirectAutonomyRoutePreview search,StrategicCellId origin,IEnumerable<StrategicCellId> destinations,
        bool referenceExactWitness=false,bool referenceFreshWorkspace=false)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(destinations);
        if(!_ground.Contains(origin))throw new ArgumentException("Unknown detached origin.",nameof(origin));
        var targets=destinations.Distinct().ToArray();
        var found=search.FindExactRoutes(origin,targets.Where(_ground.Contains),referenceExactWitness,referenceFreshWorkspace);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId,FoundationExactAutonomySearchResult?>(
            targets.ToDictionary(t=>t,t=>found.GetValueOrDefault(t)));
    }

    internal FoundationDirectAutonomyRoutePreview CreateSearch()
        =>new(Graph.Locations,Graph.Links,_capabilities.Keys.ToHashSet(),true,SeaReference,Capability,
            SeaQuote,_stops.Values,Interior is null?null:Allows,exactRate:Directed,
            exactInteriorPrice:Interior is null?null:InteriorPrice,
            exactSeaMeasure:UsesFractionalSea?MeasureSea:null,seaDistanceScale:SeaDistanceScale,
            trackRiverArrival:TracksRiverArrival);
    // Detached provincial interface qualification: water and admitted
    // terminal services only. Retain the native autonomy, directional
    // rates, coastal stops and interior/shoreline continuity exactly.
    // No change to CreateSearch or the active fine-first allocator.
    internal FoundationDirectAutonomyRoutePreview CreateAquaticSearch()
    {
        var links=Graph.Links.Where(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground).ToArray();
        var nodes=links.SelectMany(l=>new[]{l.A,l.B})
            .Concat(_stops.Values.SelectMany(s=>new[]{s.At,FoundationMixedLocation.Ground(s.Access.Land)}))
            .Distinct().OrderBy(n=>n.Kind).ThenBy(n=>n.Ordinal).ToArray();
        return new(nodes,links,_capabilities.Keys.ToHashSet(),true,SeaReference,Capability,
            SeaQuote,_stops.Values,Interior is null?null:Allows,exactRate:Directed,
            exactInteriorPrice:Interior is null?null:InteriorPrice,
            exactSeaMeasure:UsesFractionalSea?MeasureSea:null,seaDistanceScale:SeaDistanceScale,
            trackRiverArrival:TracksRiverArrival);
    }
}
