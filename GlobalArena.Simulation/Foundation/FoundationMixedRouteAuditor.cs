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
    CivilizationId? InfrastructureOwner, ulong PhysicalHalfMicro, ulong TariffHalfMicro);

public sealed record FoundationMixedDeliveryEvidence(ulong DeliveryOrdinal,
    CommodityId Commodity, ulong CargoMicro, string CargoUnitCode,
    FoundationMixedLocation Origin, FoundationMixedLocation Destination,
    FoundationSpillMixedRoute Route);

public sealed record FoundationMixedDeliveryReceipt(ulong DeliveryOrdinal,
    CommodityId Commodity, ulong CargoMicro, FoundationMixedLocation Origin,
    FoundationMixedLocation Destination, IReadOnlyList<FoundationMixedDirectedStep> Steps,
    BigInteger PhysicalFreightScaled, BigInteger ExternalTollsScaled);

public sealed record FoundationMixedDirectedCargoLoad(FoundationMixedLocation From,
    FoundationMixedLocation To, FoundationMixedFreightLinkKind Kind,
    CommodityId Commodity, ulong CargoMicro);

public sealed record FoundationMixedOwnerToll(CivilizationId Owner, BigInteger IncomeScaled);

public sealed record FoundationMixedRouteAuditResult(CivilizationId Seller, string CargoUnitCode,
    IReadOnlyList<FoundationMixedDeliveryReceipt> Deliveries,
    IReadOnlyList<FoundationMixedDirectedCargoLoad> Loads,
    IReadOnlyList<FoundationMixedOwnerToll> OwnerTolls,
    ulong DeliveredCargoMicro, ulong TraversalCargoMicro,
    BigInteger PhysicalFreightScaled, BigInteger ExternalTollsScaled);

public sealed record FoundationAutonomyDeliveryEvidence(ulong DeliveryOrdinal,
    CommodityId Commodity, ulong CargoMicro, string CargoUnitCode,
    FoundationMixedLocation Origin, FoundationMixedLocation Destination,
    FoundationCoastalRouteResult Route);

/// <summary>Structural and monetary audit of frozen seller graphs. Both
/// additive legacy routes and segmented autonomy routes use one receipt
/// and load/toll aggregation. No authority to publish economic settlement.</summary>
public static class FoundationMixedRouteAuditor
{
    private sealed record Input(ulong Ordinal, CommodityId Commodity, ulong Cargo,
        string Unit, FoundationMixedLocation Origin, FoundationMixedLocation Destination,
        ulong Cost, Func<HashSet<FoundationSpillMixedLink>, IReadOnlyList<FoundationMixedDirectedStep>> Build);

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
                d.Origin, d.Destination, d.Route.CostHalfMicro, known => LegacySteps(d, known));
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
        return AuditCore(graph.Seller,graph.Locations,graph.Links,cargoUnitCode,
            AutonomyInputs(deliveries,opening.Terminal,opening.OriginCapability,opening.SeaReference,
                opening.SeaQuote,true),graph.HasRiverBankTitle);
    }

    private static IEnumerable<Input> AutonomyInputs(IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries,
        Func<FoundationAquaticBankAccess,FoundationSpillMixedLink> terminal,
        Func<FoundationAquaticBankAccess,ulong> originCapability,ulong seaReference,
        Func<ulong,ulong,ulong> seaQuote,bool includesRiverNavigation)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        return deliveries.Select(d =>
        {
            if (d is null || d.Route?.Steps is null)
                throw new ArgumentException("Invalid autonomy delivery.");
            return new Input(d.DeliveryOrdinal, d.Commodity, d.CargoMicro, d.CargoUnitCode,
                d.Origin, d.Destination, d.Route.CostHalfMicro,
                known => AutonomySteps(d,known,terminal,originCapability,seaReference,seaQuote,includesRiverNavigation));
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
        var at = delivery.Origin;
        var visited = new HashSet<FoundationMixedLocation> { at };
        var steps = new List<FoundationMixedDirectedStep>();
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
        Func<ulong,ulong,ulong> seaQuote,bool includesRiverNavigation)
    {
        var at = delivery.Origin;
        var visitedLand = new HashSet<ulong> { at.Ordinal };
        var steps = new List<FoundationMixedDirectedStep>();
        foreach (var part in delivery.Route.Steps)
        {
            if (part is null || at.Kind != FoundationMixedLocationKind.GroundTile ||
                part.FromLand != at.Ordinal || !visitedLand.Add(part.ToLand))
                throw new InvalidOperationException("Invalid or repeated land service boundary.");
            int before = steps.Count;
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
                // Until the next detached audit increment, never accept a
                // stationary operation as ordinary additive/continuous freight.
                if (leg.CoastalScales is null || leg.CoastalScales.Count!=0)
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
                ulong distance = 0, sea = 0, river = 0, seaConsolidation = 0;
                var visitedWater = new HashSet<FoundationMixedLocation> { at };
                foreach (var link in leg.AquaticWitness)
                {
                    var step = Directed(link, at, known);
                    if (step.Kind != FoundationMixedFreightLinkKind.Aquatic ||
                        step.To.Kind == FoundationMixedLocationKind.GroundTile ||
                        step.TariffHalfMicro != 0 || !visitedWater.Add(step.To) ||
                        (!includesRiverNavigation &&
                         (at.Kind != FoundationMixedLocationKind.SeaTile ||
                          step.To.Kind != FoundationMixedLocationKind.SeaTile)))
                        throw new InvalidOperationException("Invalid continuous aquatic witness.");
                    ulong d = (at.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL) +
                        (step.To.Kind == FoundationMixedLocationKind.SeaTile ? 1UL : 0UL);
                    ulong riverStep = checked(step.PhysicalHalfMicro - d * seaReference);
                    distance = checked(distance + d);
                    ulong nextSea = seaQuote(distance, capability);
                    steps.Add(step with { PhysicalHalfMicro = checked(riverStep + nextSea - sea) });
                    sea = nextSea;
                    ulong seaCharge = d == 2UL ? riverStep : link.MouthSeaConsolidationHalfMicro;
                    if (link.MouthSeaConsolidationHalfMicro != 0 && d != 1UL)
                        throw new InvalidOperationException("Mouth memory requires one sea half.");
                    seaConsolidation = checked(seaConsolidation + seaCharge);
                    river = checked(river + riverStep - seaCharge);
                    at = step.To;
                }
                if (at != FoundationMixedLocation.Water(leg.Destination.Water))
                    throw new InvalidOperationException("Service did not reach arrival terminal.");
                var arrival = Directed(terminal(leg.Destination), at, known);
                steps.Add(arrival);
                at = arrival.To;
                if (leg.OriginCapabilityMicro != capability || leg.DistanceHalfEdges != distance ||
                    leg.SeaPhysicalHalfMicro != sea || leg.RiverPhysicalHalfMicro != river ||
                    leg.SeaConsolidationHalfMicro != seaConsolidation ||
                    leg.DeparturePhysicalHalfMicro != departure.PhysicalHalfMicro ||
                    leg.ArrivalPhysicalHalfMicro != arrival.PhysicalHalfMicro ||
                    leg.DepartureTariffHalfMicro != departure.TariffHalfMicro ||
                    leg.ArrivalTariffHalfMicro != arrival.TariffHalfMicro)
                    throw new InvalidOperationException("Aquatic service price does not reconcile with frozen witness.");
            }
            if (at.Kind != FoundationMixedLocationKind.GroundTile || at.Ordinal != part.ToLand ||
                steps.Skip(before).Aggregate(0UL, (sum, step) =>
                    checked(sum + step.PhysicalHalfMicro + step.TariffHalfMicro)) != part.CostHalfMicro)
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
        Func<FoundationMixedDirectedStep,bool>? detachedRiverTitle=null)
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
        ulong delivered = 0, traversed = 0;
        BigInteger freight = BigInteger.Zero, tolls = BigInteger.Zero;
        foreach (var delivery in deliveries.OrderBy(d => d.Ordinal))
        {
            if (delivery.Ordinal == 0 || !ids.Add(delivery.Ordinal) ||
                !delivery.Commodity.IsValid || delivery.Cargo == 0 ||
                delivery.Unit != cargoUnitCode ||
                delivery.Origin.Kind != FoundationMixedLocationKind.GroundTile ||
                delivery.Destination.Kind != FoundationMixedLocationKind.GroundTile ||
                !locations.Contains(delivery.Origin) || !locations.Contains(delivery.Destination))
                throw new ArgumentException("Invalid or duplicate delivery evidence.", nameof(deliveries));
            var steps = delivery.Build(known);
            var at = delivery.Origin;
            ulong physicalRate = 0, tollRate = 0;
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
                physicalRate = checked(physicalRate + step.PhysicalHalfMicro);
                tollRate = checked(tollRate + toll);
                var key = (step.From, step.To, step.Kind, delivery.Commodity);
                loads[key] = checked(loads.GetValueOrDefault(key) + delivery.Cargo);
                traversed = checked(traversed + delivery.Cargo);
                at = step.To;
            }
            if (at != delivery.Destination || checked(physicalRate + tollRate) != delivery.Cost)
                throw new InvalidOperationException("Route endpoints or directed quote do not reconcile.");
            var f = factor * delivery.Cargo * physicalRate;
            var t = factor * delivery.Cargo * tollRate;
            freight += f; tolls += t;
            delivered = checked(delivered + delivery.Cargo);
            receipts.Add(new(delivery.Ordinal, delivery.Commodity, delivery.Cargo,
                delivery.Origin, delivery.Destination, Array.AsReadOnly(steps.ToArray()), f, t));
        }
        var orderedLoads = loads.OrderBy(p => p.Key.From.Kind).ThenBy(p => p.Key.From.Ordinal)
            .ThenBy(p => p.Key.To.Kind).ThenBy(p => p.Key.To.Ordinal).ThenBy(p => p.Key.Kind)
            .ThenBy(p => p.Key.Commodity.Value)
            .Select(p => new FoundationMixedDirectedCargoLoad(p.Key.From, p.Key.To, p.Key.Kind,
                p.Key.Commodity, p.Value)).ToArray();
        var ownerRows = owners.OrderBy(p => p.Key.Value)
            .Select(p => new FoundationMixedOwnerToll(p.Key, p.Value)).ToArray();
        if (orderedLoads.Aggregate(0UL, (sum, l) => checked(sum + l.CargoMicro)) != traversed ||
            ownerRows.Aggregate(BigInteger.Zero, (sum, o) => sum + o.IncomeScaled) != tolls)
            throw new InvalidOperationException("Cargo or third-party toll reconciliation failed.");
        return new(seller, cargoUnitCode, Array.AsReadOnly(receipts.ToArray()),
            Array.AsReadOnly(orderedLoads), Array.AsReadOnly(ownerRows), delivered, traversed, freight, tolls);
    }
}
