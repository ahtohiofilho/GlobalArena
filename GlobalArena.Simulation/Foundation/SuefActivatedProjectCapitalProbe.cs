using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>LAB-06B read-only subtotal of activated construction-project
/// money on distinct physical crossings. The supplied snapshot and footprint
/// must refer to the same world; topology-qualified IDs alone do not establish
/// world provenance. Not total historical transport capital, a funding
/// executor, activation command, or a second authoritative capital ledger.</summary>
public static class SuefActivatedProjectCapitalProbe
{
    public static IReadOnlyDictionary<PhysicalTacticalEdgeId, ulong> ByFootprint(
        IEnumerable<PhysicalTacticalEdgeId> footprint, FoundationConstructionRuntimeState construction)
    {
        ArgumentNullException.ThrowIfNull(footprint);
        ArgumentNullException.ThrowIfNull(construction);
        if (!construction.IsInitialized)
            throw new ArgumentException("Construction snapshot must be initialized.", nameof(construction));
        var edges = footprint.Distinct().ToArray();
        if (edges.Any(e => !e.IsValid))
            throw new ArgumentException("Invalid physical crossing.", nameof(footprint));
        var result = edges.ToDictionary(e => e, _ => 0UL);
        foreach (var project in construction.Projects)
        {
            // Runtime construction state already enforces unique project
            // identity and complete work before activation.
            if (project.IsActivated && result.TryGetValue(project.Edge, out ulong stock))
                result[project.Edge] = checked(stock + project.FundedMoneyMicro);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalTacticalEdgeId, ulong>(result);
    }
}
