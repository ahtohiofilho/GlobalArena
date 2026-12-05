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

/// <summary>R243Z: structural and monetary evidence for one frozen
/// seller-specific graph. No market clearing, commodity conversion,
/// tax, treasury mutation or authority to publish historical trade.</summary>
public static class FoundationMixedRouteAuditor
{
    public static FoundationMixedRouteAuditResult Audit(
        FoundationSpillMixedFreightPreview graph, string cargoUnitCode,
        IEnumerable<FoundationMixedDeliveryEvidence> deliveries)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(deliveries);
        if (graph.QuotedSeller is not { } seller || string.IsNullOrWhiteSpace(cargoUnitCode) ||
            cargoUnitCode != cargoUnitCode.Trim())
            throw new ArgumentException("A snapshot seller and explicit common cargo unit are required.");
        // 1e16 treasury units per money unit; cargo micro * half money micro
        // per whole cargo therefore uses exactly 5000 treasury units.
        var factor = BigInteger.DivRem(GlobalArenaMoneyScale.ExactScaledPerUnit,
            new BigInteger(2_000_000_000_000UL), out var remainder);
        if (remainder != BigInteger.Zero) throw new InvalidOperationException("Inexact money scale.");
        var known = graph.Links.ToHashSet();
        var locations = graph.Locations.ToHashSet();
        var ids = new HashSet<ulong>();
        var receipts = new List<FoundationMixedDeliveryReceipt>();
        var loads = new Dictionary<(FoundationMixedLocation From, FoundationMixedLocation To,
            FoundationMixedFreightLinkKind Kind, CommodityId Commodity), ulong>();
        var owners = new Dictionary<CivilizationId, BigInteger>();
        ulong delivered = 0, traversed = 0;
        BigInteger freight = BigInteger.Zero, tolls = BigInteger.Zero;
        foreach (var delivery in deliveries.OrderBy(d => d?.DeliveryOrdinal ?? 0UL))
        {
            if (delivery is null || delivery.DeliveryOrdinal == 0 || !ids.Add(delivery.DeliveryOrdinal) ||
                !delivery.Commodity.IsValid || delivery.CargoMicro == 0 ||
                delivery.CargoUnitCode != cargoUnitCode || delivery.Route?.Links is null ||
                delivery.Origin.Kind != FoundationMixedLocationKind.GroundTile ||
                delivery.Destination.Kind != FoundationMixedLocationKind.GroundTile ||
                !locations.Contains(delivery.Origin) || !locations.Contains(delivery.Destination))
                throw new ArgumentException("Invalid or duplicate delivery evidence.", nameof(deliveries));
            var at = delivery.Origin;
            var visited = new HashSet<FoundationMixedLocation> { at };
            var steps = new List<FoundationMixedDirectedStep>();
            ulong physicalRate = 0, tollRate = 0;
            foreach (var link in delivery.Route.Links)
            {
                if (link is null || !known.Contains(link) || (at != link.A && at != link.B))
                    throw new InvalidOperationException("Unknown, altered or discontinuous frozen link.");
                bool forward = at == link.A;
                var next = forward ? link.B : link.A;
                if (!visited.Add(next)) throw new InvalidOperationException("Repeated route position.");
                ulong rate = forward ? link.AtoBHalfMicro : link.BtoAHalfMicro;
                ulong toll = link.SellerTariffHalfMicro;
                if (toll != 0)
                {
                    if (link.InventoryEdge is null || link.InfrastructureOwner is not { } owner || owner == seller)
                        throw new InvalidOperationException("Toll requires real third-party title.");
                    owners[owner] = owners.GetValueOrDefault(owner) + factor * delivery.CargoMicro * toll;
                }
                physicalRate = checked(physicalRate + rate);
                tollRate = checked(tollRate + toll);
                steps.Add(new(at, next, link.Kind, link.GroundEdge, link.PortAccess,
                    link.InventoryEdge, link.InfrastructureOwner, rate, toll));
                var key = (at, next, link.Kind, delivery.Commodity);
                loads[key] = checked(loads.GetValueOrDefault(key) + delivery.CargoMicro);
                traversed = checked(traversed + delivery.CargoMicro);
                at = next;
            }
            if (at != delivery.Destination || checked(physicalRate + tollRate) != delivery.Route.CostHalfMicro)
                throw new InvalidOperationException("Route endpoints or directed quote do not reconcile.");
            var f = factor * delivery.CargoMicro * physicalRate;
            var t = factor * delivery.CargoMicro * tollRate;
            freight += f; tolls += t;
            delivered = checked(delivered + delivery.CargoMicro);
            receipts.Add(new(delivery.DeliveryOrdinal, delivery.Commodity, delivery.CargoMicro,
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
