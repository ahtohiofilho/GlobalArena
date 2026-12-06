using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Internal derived close evidence, not a public client payload,
/// persistent quote state, or authority to activate congestion. Unlike
/// participant geometry, each physical traversal is attributed once.</summary>
internal sealed class FoundationSettledLogisticsCargo
{
    internal ulong Cycle { get; }
    internal RuntimeWorldBinding Binding { get; }
    internal string CargoUnitCode { get; }
    internal IReadOnlyList<FoundationLogisticsResourceLoad> Rows { get; }

    internal FoundationSettledLogisticsCargo(ulong cycle, RuntimeWorldBinding binding,
        string cargoUnitCode, IEnumerable<FoundationLogisticsResourceLoad> rows)
    {
        if (cycle == 0 || string.IsNullOrWhiteSpace(cargoUnitCode) ||
            cargoUnitCode != cargoUnitCode.Trim())
            throw new ArgumentException("Invalid logistics cargo chronology or unit.");
        Cycle = cycle;
        Binding = binding ?? throw new ArgumentNullException(nameof(binding));
        CargoUnitCode = cargoUnitCode;
        var sorted = rows.OrderBy(r => r.Resource.Kind).ThenBy(r => r.Resource.Primary)
            .ThenBy(r => r.Resource.Secondary).ToArray();
        if (sorted.Any(r => r.CargoMicro == 0 || r.Resource.Primary == 0 ||
                !Enum.IsDefined(r.Resource.Kind) ||
                (r.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing
                    ? r.Resource.Secondary != 0 : r.Resource.Secondary == 0)) ||
            sorted.Select(r => r.Resource).Distinct().Count() != sorted.Length)
            throw new ArgumentException("Invalid or duplicate physical resource load.", nameof(rows));
        Rows = Array.AsReadOnly(sorted);
    }

    // Internal read-side adapter for the simulation's next-cycle policy
    // and regression tests. Runtime's money-credit capability remains
    // restricted to the simulation assembly. No client-facing API.
    internal static IReadOnlyList<FoundationLogisticsResourceLoad>? ReadPersistedRows(
        CivilizationTreasuryRuntimeState treasury)
    {
        ArgumentNullException.ThrowIfNull(treasury);
        var rows = treasury.LastSettledLogisticsCargo;
        return rows is null ? null : Array.AsReadOnly(rows.Select(r =>
            new FoundationLogisticsResourceLoad(
                new FoundationLogisticsResourceKey((FoundationLogisticsResourceKind)r.Kind,
                    r.Primary, r.Secondary), r.CargoMicro)).ToArray());
    }

    internal bool Identical(FoundationSettledLogisticsCargo other) =>
        Cycle == other.Cycle && Binding == other.Binding &&
        CargoUnitCode == other.CargoUnitCode && Rows.SequenceEqual(other.Rows);
}
