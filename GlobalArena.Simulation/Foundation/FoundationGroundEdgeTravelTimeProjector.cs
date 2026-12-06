using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// Physical turn-time policy, separate from cargo money. The length of
/// each fine edge is ONE logical crossing, regardless of geography.
/// Explicit natural time is a policy choice, not a conversion of tariffs
/// or of the freight PRICE to seconds, km or money.
/// </summary>
public sealed record FoundationGroundEdgeTravelTimePolicy(
    ulong NaturalCrossingTimeMicro)
{
    private RuntimeWorldBinding? RiverBinding { get; init; }
    private IReadOnlyDictionary<PhysicalTacticalEdgeId, long>? RiverFlows { get; init; }

    // Bind once to the same signed B.2 thermal geography used by mixed freight.
    // No extra topology, threshold, random draw or mutable route history.
    internal FoundationGroundEdgeTravelTimePolicy BindContinuousRiverResistance(
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography fine, FoundationFineFirstWorldgenIdentity signature)
    {
        RequireValid();
        var binding = RuntimeWorldBinding.FromFineFirst(world, incidence, fine, signature);
        if (RiverBinding is not null)
        {
            RequireWorld(binding);
            return this;
        }
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, fine);
        var flows = thermal.Readings.Where(r => r.Hydraulic.Edge.Flow.FlowRaw > 0L)
            .ToDictionary(r => new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, r.Hydraulic.Edge.Flow.Edge),
                r => r.Hydraulic.Edge.Flow.FlowRaw);
        return this with { RiverBinding = binding,
            RiverFlows = new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalTacticalEdgeId, long>(flows) };
    }

    internal void RequireWorld(RuntimeWorldBinding? binding)
    {
        if (RiverBinding is not null && RiverBinding != binding)
            throw new InvalidOperationException("River movement policy belongs to a different signed world.");
    }

    // Also used for existing AI investment quote parity, not for market
    // prices or cargo tariffs. Without the explicit profile this is identity.
    internal ulong ApplyRiverResistance(PhysicalTacticalEdgeId edge, ulong rate) =>
        RiverFlows is not null && RiverFlows.TryGetValue(edge, out long flow)
            ? FoundationRiverTransverseResistance.Apply(rate, flow) : rate;

    public void RequireValid()
    {
        if (NaturalCrossingTimeMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(NaturalCrossingTimeMicro));
    }
}

public sealed record FoundationGroundEdgeTravelTimeReading(
    PhysicalTacticalEdgeId Edge,
    ulong NaturalCrossingTimeMicro,
    ulong ImprovedCrossingTimeMicro,
    ulong CommittedInvestmentMoneyMicro,
    ulong NaturalPhysicalFreightMicro,
    ulong ImprovedPhysicalFreightMicro);

/// <summary>
/// R166 ties the PHYSICAL improvement ratio of the single existing
/// infrastructure inventory to walking time:
///
///    T(I) = max(1, ceil(T_natural * C(I) / C(0)))
///
/// C(I) comes from the actual authoritative R112 investment formula,
/// never cargo volume, tolls, ownership or a market price. This is an
/// explicit first candidate time response; no authoritative movement
/// policy is silently replaced.
/// </summary>
public static class FoundationGroundEdgeTravelTimeProjector
{
    public static FoundationGroundEdgeTravelTimeReading Quote(
        WorldState world,
        PhysicalTacticalWorkerMoveEventExecutor canonicalMovement,
        PhysicalTacticalTileId source,
        PhysicalTacticalTileId destination,
        FoundationGroundEdgeTravelTimePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(canonicalMovement);
        ArgumentNullException.ThrowIfNull(policy);
        policy.RequireValid();
        if (!world.Transport.IsInitialized || world.WorldBinding is null ||
            !world.Workers.HasAuthoritativeTacticalLocations)
            throw new InvalidOperationException(
                "Time quote requires the bound canonical physical transport ledger.");
        var edge = canonicalMovement.CheckEdge(source, destination)
            ?? throw new ArgumentException("A time quote requires a real traversed edge.");
        var record = world.Transport.Edges.SingleOrDefault(row => row.Edge == edge)
            ?? throw new InvalidOperationException(
                "Travel edge missing from authoritative physical transport inventory.");
        policy.RequireWorld(world.WorldBinding);
        // CheckEdge already rejects open sea and forbidden ground crossings.
        // Natural crossing time is separate from freight currency units.
        return FromInfrastructure(record, policy);
    }

    /// <summary>
    /// Pure duration conversion for the exact existing crossing ledger row.
    /// Does not read cargo, tariff, owner or settlement revenue.
    /// </summary>
    public static FoundationGroundEdgeTravelTimeReading FromInfrastructure(
        PhysicalTransportEdgeRuntimeRecord record,
        FoundationGroundEdgeTravelTimePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(policy);
        policy.RequireValid();
        ulong natural = record.FreePhysicalCostMicroPerWholeCargoUnit;
        ulong effective =
            FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(record);
        if (natural == 0UL || effective == 0UL || effective > natural)
            throw new InvalidOperationException(
                "Movement cannot improve from a nonpositive or inflated physical freight base.");
        // Geography changes the primitive time, not the edge length.
        // Apply the same normalized resistance once, before the existing
        // capital ratio; a pending crossing keeps its already booked time.
        ulong naturalTime = policy.ApplyRiverResistance(record.Edge, policy.NaturalCrossingTimeMicro);
        BigInteger numerator = (BigInteger)naturalTime * effective;
        BigInteger duration = (numerator + natural - 1UL) / natural;
        if (duration < BigInteger.One) duration = BigInteger.One;
        return new FoundationGroundEdgeTravelTimeReading(record.Edge,
            naturalTime,
            checked((ulong)duration),
            record.CommittedInvestmentMoneyMicro.GetValueOrDefault(),
            natural, effective);
    }

    /// <summary>
    /// The normal R165 Start validation still runs, including the signed
    /// G18 graph and the original worker's actual location and identity.
    /// </summary>
    public static (
        FoundationPhysicalEdgeTravelProgress Progress,
        FoundationGroundEdgeTravelTimeReading Quote)
        Start(
            WorldState world,
            PhysicalWorkerRuntimeRecord worker,
            PhysicalTacticalTileId destination,
            PhysicalTacticalWorkerMoveEventExecutor canonicalMovement,
            FoundationGroundEdgeTravelTimePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(worker);
        if (!world.Workers.Workers.Any(row => row.Id == worker.Id &&
                row == worker))
            throw new InvalidOperationException(
                "A movement time estimate must use a worker from this exact world.");
        var quote = Quote(world, canonicalMovement,
            worker.TacticalTileId ??
                throw new InvalidOperationException("Worker lacks a physical node."),
            destination, policy);
        var travel = FoundationFractionalEdgeTravelProjector.Start(
            worker, destination, quote.ImprovedCrossingTimeMicro,
            canonicalMovement);
        if (travel.Crossing != quote.Edge)
            throw new InvalidOperationException(
                "Canonical travel path and its time quote must refer to the same edge.");
        return (travel, quote);
    }
}
