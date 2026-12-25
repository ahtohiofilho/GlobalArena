using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Ordered, directed traversal evidence. A bank, a crossing and
/// a water junction are distinct identities, even at the same river.</summary>
public sealed record FoundationMixedDirectedStep(
    FoundationMixedLocation From, FoundationMixedLocation To,
    FoundationMixedFreightLinkKind Kind, StrategicEdgeId? GroundEdge,
    FoundationAquaticBankAccess? PortAccess, PhysicalTacticalEdgeId? InventoryEdge,
    CivilizationId? InfrastructureOwner, ulong PhysicalHalfMicro, ulong TariffHalfMicro)
{
    private FoundationWideMoney _physical=new(PhysicalHalfMicro);
    public ulong PhysicalHalfMicro {get=>_physical.ToUInt64();init=>_physical=new(value);}
    internal FoundationWideMoney PhysicalExact {get=>_physical;init=>_physical=value;}
    public override string ToString()=>$"{From} -> {To}: {Kind} physical={_physical.Exact} tariff={TariffHalfMicro}";
}

public sealed record FoundationMixedDeliveryEvidence(ulong DeliveryOrdinal,
    CommodityId Commodity, ulong CargoMicro, string CargoUnitCode,
    FoundationMixedLocation Origin, FoundationMixedLocation Destination,
    FoundationSpillMixedRoute Route);

public sealed record FoundationMixedDeliveryReceipt(ulong DeliveryOrdinal,
    CommodityId Commodity, ulong CargoMicro, FoundationMixedLocation Origin,
    FoundationMixedLocation Destination, IReadOnlyList<FoundationMixedDirectedStep> Steps,
    BigInteger PhysicalFreightScaled, BigInteger ExternalTollsScaled)
{
    public IReadOnlyList<FoundationCoastalScaleReceipt> CoastalScales { get; init; } =
        Array.Empty<FoundationCoastalScaleReceipt>();
}

/// <summary>Stationary resource use after this many real directed steps.
/// No artificial traversal or second port transfer.</summary>
public sealed record FoundationCoastalScaleReceipt(int AfterTraversalSteps,
    FoundationAquaticBankAccess Access,PhysicalTacticalEdgeId InventoryEdge,
    CivilizationId? InfrastructureOwner,ulong PhysicalHalfMicro,ulong TariffHalfMicro);

public sealed record FoundationCoastalScaleCargoLoad(FoundationAquaticBankAccess Access,
    CommodityId Commodity,ulong CargoMicro);

public sealed record FoundationMixedDirectedCargoLoad(FoundationMixedLocation From,
    FoundationMixedLocation To, FoundationMixedFreightLinkKind Kind,
    CommodityId Commodity, ulong CargoMicro);

public sealed record FoundationMixedOwnerToll(CivilizationId Owner, BigInteger IncomeScaled);

public sealed record FoundationMixedRouteAuditResult(CivilizationId Seller, string CargoUnitCode,
    IReadOnlyList<FoundationMixedDeliveryReceipt> Deliveries,
    IReadOnlyList<FoundationMixedDirectedCargoLoad> Loads,
    IReadOnlyList<FoundationMixedOwnerToll> OwnerTolls,
    ulong DeliveredCargoMicro, ulong TraversalCargoMicro,
    BigInteger PhysicalFreightScaled, BigInteger ExternalTollsScaled)
{
    public IReadOnlyList<FoundationCoastalScaleCargoLoad> CoastalScaleLoads { get; init; } =
        Array.Empty<FoundationCoastalScaleCargoLoad>();
    public ulong CoastalScaleCargoMicro { get; init; }
    internal IReadOnlyList<SuefInteriorWaterTransit.Receipt> InteriorTransits {get;init;}=
        Array.Empty<SuefInteriorWaterTransit.Receipt>();
    internal IReadOnlyList<SuefShorelineTransit.Receipt> ShorelineTransits {get;init;}=
        Array.Empty<SuefShorelineTransit.Receipt>();
}

public sealed record FoundationAutonomyDeliveryEvidence(ulong DeliveryOrdinal,
    CommodityId Commodity, ulong CargoMicro, string CargoUnitCode,
    FoundationMixedLocation Origin, FoundationMixedLocation Destination,
    FoundationCoastalRouteResult Route);

internal sealed record FoundationExactAutonomyDeliveryEvidence(ulong DeliveryOrdinal,
    CommodityId Commodity,ulong CargoMicro,string CargoUnitCode,FoundationMixedLocation Origin,
    FoundationMixedLocation Destination,FoundationExactAutonomySearchResult Route);

/// <summary>Structural and monetary audit of frozen seller graphs. Both
/// additive legacy routes and segmented autonomy routes use one receipt
/// and load/toll aggregation. No authority to publish economic settlement.</summary>
public static class FoundationMixedRouteAuditor
{
    private sealed record Input(ulong Ordinal, CommodityId Commodity, ulong Cargo,
        string Unit, FoundationMixedLocation Origin, FoundationMixedLocation Destination,
        FoundationWideMoney Cost, Func<HashSet<FoundationSpillMixedLink>,List<FoundationCoastalScaleReceipt>, IReadOnlyList<FoundationMixedDirectedStep>> Build);

    public static FoundationMixedRouteAuditResult Audit(
        FoundationSpillMixedFreightPreview graph, string cargoUnitCode,
        IEnumerable<FoundationMixedDeliveryEvidence> deliveries)
    {
        return AuditCore(graph, cargoUnitCode, LegacyInputs(deliveries));
    }

    // Detached SUEF candidate: same monetary and structural receipt
    // contract, without pretending to possess a signed FineFirst graph.
    internal static FoundationMixedRouteAuditResult AuditSuefCandidate(
        SuefFrozenMixedFreight graph, string cargoUnitCode,
        IEnumerable<FoundationMixedDeliveryEvidence> deliveries)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return AuditCore(graph.Seller, graph.Locations, graph.Links, cargoUnitCode, LegacyInputs(deliveries),
            graph.HasRiverBankTitle);
    }

    private static IEnumerable<Input> LegacyInputs(IEnumerable<FoundationMixedDeliveryEvidence> deliveries)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        return deliveries.Select(d =>
        {
            if (d is null || d.Route?.Links is null)
                throw new ArgumentException("Invalid legacy delivery.");
            return new Input(d.DeliveryOrdinal, d.Commodity, d.CargoMicro, d.CargoUnitCode,
                d.Origin, d.Destination, new FoundationWideMoney(d.Route.CostHalfMicro), (known,_) => LegacySteps(d, known));
        });
    }

    public static FoundationMixedRouteAuditResult AuditAutonomy(
        FoundationMaritimeLegIndex index, string cargoUnitCode,
        IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(deliveries);
        return AuditCore(index.Graph, cargoUnitCode, AutonomyInputs(deliveries,index.Terminal,
            index.OriginCapability,index.SeaReference,index.SeaQuote,index.IncludesRiverNavigation));
    }

    internal static FoundationMixedRouteAuditResult AuditSuefAutonomy(SuefAutonomyOpening opening,
        string cargoUnitCode,IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries)
    {
        ArgumentNullException.ThrowIfNull(opening);
        var graph=opening.Graph;
        var book=opening.Scope.Interior;
        var result=AuditCore(graph.Seller,graph.Locations,graph.Links,cargoUnitCode,
            AutonomyInputs(deliveries,opening.Terminal,opening.OriginCapability,opening.SeaReference,
                opening.SeaQuote,true,arrivalAware:book is not null,interiorPrice:opening.InteriorPrice),graph.HasRiverBankTitle);
        return WithInterior(result,book);
    }

    internal static FoundationMixedRouteAuditResult AuditSuefCoastalScales(SuefCoastalScaleOpening opening,
        string cargoUnitCode,IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries)
    {
        ArgumentNullException.ThrowIfNull(opening);
        var autonomy=opening.Autonomy;
        var graph=autonomy.Graph;
        var book=autonomy.Scope.Interior;
        var result=AuditCore(graph.Seller,graph.Locations,graph.Links,cargoUnitCode,
            AutonomyInputs(deliveries,autonomy.Terminal,autonomy.OriginCapability,autonomy.SeaReference,
                autonomy.SeaQuote,true,opening.Read,book is not null,autonomy.InteriorPrice),graph.HasRiverBankTitle);
        return WithInterior(result,book);
    }

    // Independently replay an exact chronological witness against the
    // immutable opening. The search's labels, totals and charges are
    // assertions to check, never the authoritative monetary inputs.
    internal static FoundationMixedRouteAuditResult AuditSuefExact(SuefExactAutonomyOpening opening,
        string cargoUnitCode,IEnumerable<FoundationExactAutonomyDeliveryEvidence> deliveries,
        bool referenceAuditStorage=false)
    {
        ArgumentNullException.ThrowIfNull(opening);ArgumentNullException.ThrowIfNull(deliveries);
        var graph=opening.Graph;
        // Exclusive scratch owned by this synchronous audit, not by the
        // opening or the search. No delivery's visited state is retained.
        var scratch=referenceAuditStorage?null:new ExactAuditScratch();
        var inputs=deliveries.Select(d=>
        {
            if(d is null||d.Route?.Steps is null)throw new ArgumentException("Invalid exact delivery.");
            return new Input(d.DeliveryOrdinal,d.Commodity,d.CargoMicro,d.CargoUnitCode,
                d.Origin,d.Destination,d.Route.Cost,(known,scales)=>ExactSteps(opening,d,known,scales,scratch));
        });
        var result=WithInterior(AuditCore(graph.Seller,graph.Locations,graph.Links,cargoUnitCode,
            inputs,graph.HasRiverBankTitle,exactMoney:true,ownedReadOnlySteps:!referenceAuditStorage),opening.Interior);
        return opening.Shoreline is { } shoreline?
            result with {ShorelineTransits=shoreline.ReadReceipts(result.Deliveries)}:result;
    }

    private sealed class ExactAuditScratch
    {
        internal readonly HashSet<FoundationMixedLocation> Land=new();
        internal readonly HashSet<(FoundationMixedLocation At,FoundationMixedLocation? Arrival)> Water=new();
    }

    private static IReadOnlyList<FoundationMixedDirectedStep> ExactSteps(SuefExactAutonomyOpening opening,
        FoundationExactAutonomyDeliveryEvidence delivery,HashSet<FoundationSpillMixedLink> known,
        List<FoundationCoastalScaleReceipt> scales,ExactAuditScratch? scratch)
    {
        var at=delivery.Origin;
        var visitedLand=scratch?.Land??new HashSet<FoundationMixedLocation>();
        var visitedWater=scratch?.Water??new HashSet<(FoundationMixedLocation At,FoundationMixedLocation? Arrival)>();
        visitedLand.Clear();visitedWater.Clear();visitedLand.Add(at);
        FoundationMixedLocation? previous=null;
        ulong distance=0,capability=0,sea=0;
        FoundationWideMoney total=default;
        // At most one directed traversal per chronological witness.
        // Stationary operations occupy their own separate receipt list.
        var steps=scratch is null?new List<FoundationMixedDirectedStep>():
            new List<FoundationMixedDirectedStep>(delivery.Route.Steps.Count);
        foreach(var witness in delivery.Route.Steps)
        {
            if(witness is null||witness.From!=at)throw new InvalidOperationException("Discontinuous exact witness.");
            FoundationWideMoney additive,interior=default;
            ulong delta=0;
            if(witness.Stop is { } stop)
            {
                var quote=opening.Stop(stop.Access);
                if(witness.Link is not null||quote is null||quote!=stop||at!=quote.At||witness.To!=at||
                    at.Kind!=FoundationMixedLocationKind.SeaTile||distance==0)
                    throw new InvalidOperationException("Invalid exact stationary stop.");
                scales.Add(new(steps.Count,quote.Access,quote.InventoryEdge,quote.InfrastructureOwner,
                    quote.PhysicalHalfMicro,quote.TariffHalfMicro));
                additive=new(quote.TotalHalfMicro);
                total+=additive;distance=0;sea=0;
                visitedWater.Clear();visitedWater.Add((at,previous));
            }
            else
            {
                var link=witness.Link??throw new InvalidOperationException("Missing exact link.");
                var step=Directed(link,at,known);
                if(step.To!=witness.To||!opening.Allows(previous,at,step.To))
                    throw new InvalidOperationException("Unavailable exact continuation.");
                var physical=opening.Directed(at,step.To);
                additive=physical+new FoundationWideMoney(step.TariffHalfMicro);
                switch(step.Kind)
                {
                    case FoundationMixedFreightLinkKind.Ground:
                        if(at.Kind!=FoundationMixedLocationKind.GroundTile||
                            step.To.Kind!=FoundationMixedLocationKind.GroundTile||!visitedLand.Add(step.To))
                            throw new InvalidOperationException("Invalid exact ground boundary.");
                        previous=null;break;
                    case FoundationMixedFreightLinkKind.PortAccess:
                        var access=step.PortAccess??throw new InvalidOperationException("Missing exact terminal.");
                        ulong originCapability=opening.Capability(access);
                        if(at.Kind==FoundationMixedLocationKind.GroundTile&&
                            at==FoundationMixedLocation.Ground(access.Land)&&step.To==FoundationMixedLocation.Water(access.Water))
                        {
                            capability=originCapability;distance=0;sea=0;
                            previous=opening.TracksRiverArrival&&step.To.Kind==FoundationMixedLocationKind.SeaTile?at:null;
                            visitedWater.Clear();visitedWater.Add((step.To,previous));
                        }
                        else if(at==FoundationMixedLocation.Water(access.Water)&&
                            step.To==FoundationMixedLocation.Ground(access.Land)&&visitedLand.Add(step.To)&&capability!=0)
                        {
                            if(opening.TracksRiverArrival)
                            {
                                interior=opening.InteriorPrice(previous,at,step.To);
                                physical+=interior;
                            }
                            capability=0;distance=0;sea=0;previous=null;visitedWater.Clear();
                        }
                        else throw new InvalidOperationException("Invalid exact paid terminal.");
                        break;
                    case FoundationMixedFreightLinkKind.Aquatic:
                        if(at.Kind==FoundationMixedLocationKind.GroundTile||step.To.Kind==FoundationMixedLocationKind.GroundTile||
                            capability==0||step.TariffHalfMicro!=0)
                            throw new InvalidOperationException("Invalid exact aquatic segment.");
                        var measure=opening.MeasureSea(link);
                        delta=measure.Distance;
                        additive=physical-new FoundationWideMoney(measure.FreeHalfMicro);
                        interior=opening.InteriorPrice(previous,at,step.To);
                        var arrival=opening.Interior is not null&&
                            (at.Kind==FoundationMixedLocationKind.SeaTile||
                                (opening.TracksRiverArrival&&at.Kind==FoundationMixedLocationKind.RiverEdge))&&
                            step.To.Kind==FoundationMixedLocationKind.SeaTile?at:(FoundationMixedLocation?)null;
                        if(!visitedWater.Add((step.To,arrival)))
                            throw new InvalidOperationException("Repeated exact aquatic arrival.");
                        previous=arrival;distance=checked(distance+delta);
                        ulong nextSea=opening.SeaQuote(distance,capability);
                        physical=additive+interior+new FoundationWideMoney(checked(nextSea-sea));
                        sea=nextSea;
                        break;
                    default:throw new InvalidOperationException("Unknown exact resource kind.");
                }
                total+=physical+new FoundationWideMoney(step.TariffHalfMicro);
                steps.Add(scratch is not null&&step.PhysicalExact==physical?step:
                    step with {PhysicalExact=physical});at=step.To;
            }
            if(witness.SeaDistanceScale!=opening.SeaDistanceScale||
                witness.Additive!=additive||witness.Interior!=interior||witness.SeaDistance!=delta||
                witness.Capability!=capability||witness.TotalAfter!=total)
                throw new InvalidOperationException("Exact chronological price does not reconcile.");
        }
        if(at!=delivery.Destination||at.Kind!=FoundationMixedLocationKind.GroundTile||
            total!=delivery.Route.Cost||capability!=0)
            throw new InvalidOperationException("Exact delivery endpoints or total do not reconcile.");
        // Every delivery still owns its own immutable ordered collection.
        // No reference to the reusable visited sets is exposed.
        return scratch is null?steps:steps.AsReadOnly();
    }

    private static FoundationMixedRouteAuditResult WithInterior(FoundationMixedRouteAuditResult result,SuefInteriorWaterTransit? book)
        =>book is null?result:result with {InteriorTransits=book.ReadReceipts(result.Deliveries)};

    private static IEnumerable<Input> AutonomyInputs(IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries,
        Func<FoundationAquaticBankAccess,FoundationSpillMixedLink> terminal,
        Func<FoundationAquaticBankAccess,ulong> originCapability,ulong seaReference,
        Func<ulong,ulong,ulong> seaQuote,bool includesRiverNavigation,
        Func<FoundationAquaticBankAccess,SuefCoastalScaleQuote?>? readScale=null,bool arrivalAware=false,
        Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,ulong>? interiorPrice=null)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        return deliveries.Select(d =>
        {
            if (d is null || d.Route?.Steps is null)
                throw new ArgumentException("Invalid autonomy delivery.");
            return new Input(d.DeliveryOrdinal, d.Commodity, d.CargoMicro, d.CargoUnitCode,
                d.Origin, d.Destination, new FoundationWideMoney(d.Route.CostHalfMicro),
                (known,scales) => AutonomySteps(d,known,terminal,originCapability,seaReference,seaQuote,includesRiverNavigation,scales,readScale,arrivalAware,interiorPrice));
        });
    }

    private static FoundationMixedDirectedStep Directed(FoundationSpillMixedLink link,
        FoundationMixedLocation from, HashSet<FoundationSpillMixedLink> known)
    {
        if (link is null || !known.Contains(link) || (from != link.A && from != link.B))
            throw new InvalidOperationException("Unknown, altered or discontinuous frozen link.");
        bool forward = from == link.A;
        return new(from, forward ? link.B : link.A, link.Kind, link.GroundEdge, link.PortAccess,
            link.InventoryEdge, link.InfrastructureOwner,
            forward ? link.AtoBHalfMicro : link.BtoAHalfMicro, link.SellerTariffHalfMicro);
    }

    private static IReadOnlyList<FoundationMixedDirectedStep> LegacySteps(
        FoundationMixedDeliveryEvidence delivery, HashSet<FoundationSpillMixedLink> known)
    {
        if(delivery.Route.Links.Count==0) return Array.Empty<FoundationMixedDirectedStep>();
        var at = delivery.Origin;
        var visited = new HashSet<FoundationMixedLocation> { at };
        var steps = new List<FoundationMixedDirectedStep>(delivery.Route.Links.Count);
        foreach (var link in delivery.Route.Links)
        {
            var step = Directed(link, at, known);
            if (!visited.Add(step.To)) throw new InvalidOperationException("Repeated route position.");
            steps.Add(step);
            at = step.To;
        }
        return steps;
    }

    private static IReadOnlyList<FoundationMixedDirectedStep> AutonomySteps(
        FoundationAutonomyDeliveryEvidence delivery,HashSet<FoundationSpillMixedLink> known,
        Func<FoundationAquaticBankAccess,FoundationSpillMixedLink> terminal,
        Func<FoundationAquaticBankAccess,ulong> originCapability,ulong seaReference,
        Func<ulong,ulong,ulong> seaQuote,bool includesRiverNavigation,
        List<FoundationCoastalScaleReceipt> scales,
        Func<FoundationAquaticBankAccess,SuefCoastalScaleQuote?>? readScale,bool arrivalAware,
        Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,ulong>? interiorPrice)
    {
        if(delivery.Route.Steps.Count==0) return Array.Empty<FoundationMixedDirectedStep>();
        var at = delivery.Origin;
        var visitedLand = new HashSet<ulong> { at.Ordinal };
        var steps = new List<FoundationMixedDirectedStep>(delivery.Route.Steps.Count);
        foreach (var part in delivery.Route.Steps)
        {
            if (part is null || at.Kind != FoundationMixedLocationKind.GroundTile ||
                part.FromLand != at.Ordinal || !visitedLand.Add(part.ToLand))
                throw new InvalidOperationException("Invalid or repeated land service boundary.");
            int before = steps.Count;
            int scalesBefore=scales.Count;
            if (part.GroundLink is { } ground)
            {
                if (part.MaritimeLeg is not null || ground.Kind != FoundationMixedFreightLinkKind.Ground)
                    throw new InvalidOperationException("Ground step must contain only a ground link.");
                var step = Directed(ground, at, known);
                steps.Add(step);
                at = step.To;
            }
            else
            {
                var leg = part.MaritimeLeg ?? throw new InvalidOperationException("Missing paid aquatic service.");
                if (leg.CoastalScales is null || (readScale is null && leg.CoastalScales.Count!=0))
                    throw new InvalidOperationException("Coastal stop witness requires explicit audit.");
                if (leg.Origin.Land.Value != at.Ordinal || leg.Destination.Land.Value != part.ToLand ||
                    leg.AquaticWitness is null)
                    throw new InvalidOperationException("Service terminals do not match route.");
                var departure = Directed(terminal(leg.Origin), at, known);
                if (departure.To != FoundationMixedLocation.Water(leg.Origin.Water))
                    throw new InvalidOperationException("Invalid departure terminal.");
                steps.Add(departure);
                at = departure.To;
                ulong capability = originCapability(leg.Origin);
                ulong distance = 0, segmentDistance=0, sea = 0, settledSea=0, river = 0, seaConsolidation = 0;
                int traversedLinks=0, scaleIndex=0;
                FoundationMixedLocation? previousSea=null;
                var visitedWater = new HashSet<(FoundationMixedLocation At,FoundationMixedLocation? Arrival)> { (at,null) };
                foreach (var link in leg.AquaticWitness)
                {
                    // Ordered stop witnesses apply before the next real
                    // water link, never before departure or after arrival.
                    if (scaleIndex<leg.CoastalScales.Count &&
                        leg.CoastalScales[scaleIndex].AfterAquaticLinks==traversedLinks)
                    {
                        var witness=leg.CoastalScales[scaleIndex++];
                        var quote=readScale?.Invoke(witness.Access);
                        if (quote is null || quote.At!=at || segmentDistance==0UL ||
                            quote.PhysicalHalfMicro!=witness.PhysicalHalfMicro ||
                            quote.TariffHalfMicro!=witness.TariffHalfMicro)
                            throw new InvalidOperationException("Unknown, misplaced or altered coastal stop.");
                        scales.Add(new(steps.Count,quote.Access,quote.InventoryEdge,quote.InfrastructureOwner,
                            quote.PhysicalHalfMicro,quote.TariffHalfMicro));
                        settledSea=checked(settledSea+sea);
                        sea=0UL; segmentDistance=0UL;
                        // Positive-cost detour to a stop may revisit a node
                        // in a new segment, but not within a single segment.
                        visitedWater.Clear(); visitedWater.Add((at,previousSea));
                    }
                    var step = Directed(link, at, known);
                    FoundationMixedLocation? nextArrival=arrivalAware&&at.Kind==FoundationMixedLocationKind.SeaTile&&
                        step.To.Kind==FoundationMixedLocationKind.SeaTile?at:null;
                    if (step.Kind != FoundationMixedFreightLinkKind.Aquatic ||
                        step.To.Kind == FoundationMixedLocationKind.GroundTile ||
                        step.TariffHalfMicro != 0 || !visitedWater.Add((step.To,nextArrival)) ||
                        (!includesRiverNavigation &&
                         (at.Kind != FoundationMixedLocationKind.SeaTile ||
                          step.To.Kind != FoundationMixedLocationKind.SeaTile)))
                        throw new InvalidOperationException("Invalid continuous aquatic witness.");
                    ulong d = (at.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL) +
                        (step.To.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL);
                    ulong riverStep = checked(step.PhysicalHalfMicro - d * seaReference);
                    distance = checked(distance + d);
                    segmentDistance=checked(segmentDistance+d);
                    ulong nextSea = seaQuote(segmentDistance, capability);
                    ulong interiorCharge=interiorPrice?.Invoke(previousSea,at,step.To)??0UL;
                    steps.Add(step with { PhysicalHalfMicro = checked(riverStep + nextSea - sea + interiorCharge) });
                    sea = nextSea;
                    ulong seaCharge = d == 2UL ? riverStep : link.MouthSeaConsolidationHalfMicro;
                    if (link.MouthSeaConsolidationHalfMicro != 0 && d != 1UL)
                        throw new InvalidOperationException("Mouth memory requires one sea half.");
                    seaConsolidation = checked(seaConsolidation + seaCharge + interiorCharge);
                    river = checked(river + riverStep - seaCharge);
                    at = step.To;previousSea=nextArrival;
                    traversedLinks++;
                }
                if (scaleIndex!=leg.CoastalScales.Count)
                    throw new InvalidOperationException("Unconsumed or unordered coastal stop witness.");
                if (at != FoundationMixedLocation.Water(leg.Destination.Water))
                    throw new InvalidOperationException("Service did not reach arrival terminal.");
                var arrival = Directed(terminal(leg.Destination), at, known);
                steps.Add(arrival);
                at = arrival.To;
                if (leg.OriginCapabilityMicro != capability || leg.DistanceHalfEdges != distance ||
                    leg.SeaPhysicalHalfMicro != checked(settledSea+sea) || leg.RiverPhysicalHalfMicro != river ||
                    leg.SeaConsolidationHalfMicro != seaConsolidation ||
                    leg.DeparturePhysicalHalfMicro != departure.PhysicalHalfMicro ||
                    leg.ArrivalPhysicalHalfMicro != arrival.PhysicalHalfMicro ||
                    leg.DepartureTariffHalfMicro != departure.TariffHalfMicro ||
                    leg.ArrivalTariffHalfMicro != arrival.TariffHalfMicro)
                    throw new InvalidOperationException("Aquatic service price does not reconcile with frozen witness.");
            }
            // Validate the identical newly appended ranges directly.
            // Avoid iterator/delegate allocation per land/service boundary.
            if (at.Kind != FoundationMixedLocationKind.GroundTile || at.Ordinal != part.ToLand)
                throw new InvalidOperationException("Service boundary or cost does not reconcile.");
            ulong stepTotal=0UL,scaleTotal=0UL;
            for(int i=before;i<steps.Count;i++)
                stepTotal=checked(stepTotal+steps[i].PhysicalHalfMicro+steps[i].TariffHalfMicro);
            for(int i=scalesBefore;i<scales.Count;i++)
                scaleTotal=checked(scaleTotal+scales[i].PhysicalHalfMicro+scales[i].TariffHalfMicro);
            if(stepTotal!=checked(part.CostHalfMicro-scaleTotal))
                throw new InvalidOperationException("Service boundary or cost does not reconcile.");
        }
        return steps;
    }

    private static FoundationMixedRouteAuditResult AuditCore(
        FoundationSpillMixedFreightPreview graph, string cargoUnitCode, IEnumerable<Input> deliveries)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.QuotedSeller is not { } seller)
            throw new ArgumentException("A snapshot seller and explicit common cargo unit are required.");
        return AuditCore(seller, graph.Locations, graph.Links, cargoUnitCode, deliveries);
    }

    private static FoundationMixedRouteAuditResult AuditCore(CivilizationId seller,
        IReadOnlyList<FoundationMixedLocation> graphLocations, IReadOnlyList<FoundationSpillMixedLink> graphLinks,
        string cargoUnitCode, IEnumerable<Input> deliveries,
        Func<FoundationMixedDirectedStep,bool>? detachedRiverTitle=null,bool exactMoney=false,bool ownedReadOnlySteps=false)
    {
        if (string.IsNullOrWhiteSpace(cargoUnitCode) || cargoUnitCode != cargoUnitCode.Trim())
            throw new ArgumentException("A snapshot seller and explicit common cargo unit are required.");
        var factor = BigInteger.DivRem(GlobalArenaMoneyScale.ExactScaledPerUnit,
            new BigInteger(2_000_000_000_000UL), out var remainder);
        if (remainder != BigInteger.Zero) throw new InvalidOperationException("Inexact money scale.");
        var known = graphLinks.ToHashSet();
        var locations = graphLocations.ToHashSet();
        var ids = new HashSet<ulong>();
        var receipts = new List<FoundationMixedDeliveryReceipt>();
        var loads = new Dictionary<(FoundationMixedLocation From, FoundationMixedLocation To,
            FoundationMixedFreightLinkKind Kind, CommodityId Commodity), ulong>();
        var owners = new Dictionary<CivilizationId, BigInteger>();
        var scaleLoads=new Dictionary<(FoundationAquaticBankAccess Access,CommodityId Commodity),ulong>();
        ulong delivered = 0, traversed = 0, scaleCargo=0;
        BigInteger freight = BigInteger.Zero, tolls = BigInteger.Zero;
        // Local scratch only: every published receipt freezes its own array.
        var scales=new List<FoundationCoastalScaleReceipt>();
        foreach (var delivery in deliveries.OrderBy(d => d.Ordinal))
        {
            if (delivery.Ordinal == 0 || !ids.Add(delivery.Ordinal) ||
                !delivery.Commodity.IsValid || delivery.Cargo == 0 ||
                delivery.Unit != cargoUnitCode ||
                delivery.Origin.Kind != FoundationMixedLocationKind.GroundTile ||
                delivery.Destination.Kind != FoundationMixedLocationKind.GroundTile ||
                !locations.Contains(delivery.Origin) || !locations.Contains(delivery.Destination))
                throw new ArgumentException("Invalid or duplicate delivery evidence.", nameof(deliveries));
            scales.Clear();
            var steps = delivery.Build(known,scales);
            var at = delivery.Origin;
            FoundationWideMoney physicalRate=default,tollRate=default;
            foreach (var step in steps)
            {
                if (step.From != at || !locations.Contains(step.To))
                    throw new InvalidOperationException("Discontinuous directed receipt.");
                ulong toll = step.TariffHalfMicro;
                if (toll != 0)
                {
                    // Native signed callers still require a physical inventory
                    // edge. Only AuditSuefCandidate supplies a separately
                    // checked, seller-scoped river-bank title witness.
                    if ((step.InventoryEdge is null && detachedRiverTitle?.Invoke(step)!=true) ||
                        step.InfrastructureOwner is not { } owner || owner == seller)
                        throw new InvalidOperationException("Toll requires real third-party title.");
                    owners[owner] = owners.GetValueOrDefault(owner) + factor * delivery.Cargo * toll;
                }
                physicalRate+=step.PhysicalExact;
                tollRate+=new FoundationWideMoney(toll);
                var key = (step.From, step.To, step.Kind, delivery.Commodity);
                loads[key] = checked(loads.GetValueOrDefault(key) + delivery.Cargo);
                traversed = checked(traversed + delivery.Cargo);
                at = step.To;
            }
            foreach(var scale in scales)
            {
                if (scale.AfterTraversalSteps<=0 || scale.AfterTraversalSteps>=steps.Count ||
                    steps[scale.AfterTraversalSteps-1].To!=FoundationMixedLocation.Water(scale.Access.Water) ||
                    steps[scale.AfterTraversalSteps].From!=FoundationMixedLocation.Water(scale.Access.Water))
                    throw new InvalidOperationException("Stationary receipt must join consecutive real traversals.");
                if (scale.TariffHalfMicro!=0UL)
                {
                    if (!scale.InventoryEdge.IsValid || scale.InfrastructureOwner is not { } owner || owner==seller)
                        throw new InvalidOperationException("Coastal stop toll requires foreign title.");
                    owners[owner]=owners.GetValueOrDefault(owner)+factor*delivery.Cargo*scale.TariffHalfMicro;
                }
                physicalRate+=new FoundationWideMoney(scale.PhysicalHalfMicro);
                tollRate+=new FoundationWideMoney(scale.TariffHalfMicro);
                var key=(scale.Access,delivery.Commodity);
                scaleLoads[key]=checked(scaleLoads.GetValueOrDefault(key)+delivery.Cargo);
                scaleCargo=checked(scaleCargo+delivery.Cargo);
            }
            if(!exactMoney)_=(physicalRate+tollRate).ToUInt64();
            if (at != delivery.Destination || physicalRate + tollRate != delivery.Cost)
                throw new InvalidOperationException("Route endpoints or directed quote do not reconcile.");
            var f = factor * delivery.Cargo * physicalRate.Exact;
            var t = factor * delivery.Cargo * tollRate.Exact;
            freight += f; tolls += t;
            delivered = checked(delivered + delivery.Cargo);
            receipts.Add(new(delivery.Ordinal, delivery.Commodity, delivery.Cargo,
                delivery.Origin, delivery.Destination,
                steps.Count==0?Array.Empty<FoundationMixedDirectedStep>():
                    ownedReadOnlySteps?steps:Array.AsReadOnly(steps.ToArray()), f, t)
                { CoastalScales=scales.Count==0?Array.Empty<FoundationCoastalScaleReceipt>():Array.AsReadOnly(scales.ToArray()) });
        }
        var orderedLoads = loads.OrderBy(p => p.Key.From.Kind).ThenBy(p => p.Key.From.Ordinal)
            .ThenBy(p => p.Key.To.Kind).ThenBy(p => p.Key.To.Ordinal).ThenBy(p => p.Key.Kind)
            .ThenBy(p => p.Key.Commodity.Value)
            .Select(p => new FoundationMixedDirectedCargoLoad(p.Key.From, p.Key.To, p.Key.Kind,
                p.Key.Commodity, p.Value)).ToArray();
        var ownerRows = owners.OrderBy(p => p.Key.Value)
            .Select(p => new FoundationMixedOwnerToll(p.Key, p.Value)).ToArray();
        var orderedScaleLoads=scaleLoads.OrderBy(p=>p.Key.Access.Land.Value)
            .ThenBy(p=>p.Key.Access.Water.Ordinal).ThenBy(p=>p.Key.Commodity.Value)
            .Select(p=>new FoundationCoastalScaleCargoLoad(p.Key.Access,p.Key.Commodity,p.Value)).ToArray();
        if (orderedScaleLoads.Aggregate(0UL,(sum,l)=>checked(sum+l.CargoMicro))!=scaleCargo ||
            orderedLoads.Aggregate(0UL, (sum, l) => checked(sum + l.CargoMicro)) != traversed ||
            ownerRows.Aggregate(BigInteger.Zero, (sum, o) => sum + o.IncomeScaled) != tolls)
            throw new InvalidOperationException("Cargo or third-party toll reconciliation failed.");
        return new(seller, cargoUnitCode, Array.AsReadOnly(receipts.ToArray()),
            Array.AsReadOnly(orderedLoads), Array.AsReadOnly(ownerRows), delivered, traversed, freight, tolls)
            { CoastalScaleLoads=Array.AsReadOnly(orderedScaleLoads),CoastalScaleCargoMicro=scaleCargo };
    }
}
