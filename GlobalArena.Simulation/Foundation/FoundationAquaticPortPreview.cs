using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Potential port access, not a constructed asset or debit.</summary>
public sealed record FoundationAquaticPortQuote(
    FoundationAquaticBankAccess Access,
    ulong NaturalUnitCostMicro,
    ulong ReferenceConstructionMoneyMicro,
    ulong ReferenceCargoMicro,
    CivilizationId? HypotheticalOwner = null,
    ulong HypotheticalActivatedCapitalMicro = 0UL)
{
    public ulong EffectiveUnitCostMicro =>
        FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            NaturalUnitCostMicro, HypotheticalActivatedCapitalMicro, ReferenceConstructionMoneyMicro);
}

/// <summary>Detached immutable port projection using the existing coastal
/// cost band and universal capital response for both sea and river access.
/// No actual investment, authorization or runtime state is installed.</summary>
public sealed class FoundationAquaticPortPreview
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public FoundationFineRiverThresholds Thresholds { get; }
    public IReadOnlyList<FoundationAquaticPortQuote> Ports { get; }

    private FoundationAquaticPortPreview(FoundationFineFirstWorldgenIdentity identity,
        FoundationFineRiverThresholds thresholds, FoundationAquaticPortQuote[] ports)
    {
        SourceIdentity = identity;
        Thresholds = thresholds;
        Ports = Array.AsReadOnly(ports);
    }

    public static FoundationAquaticPortPreview Generate(
        FoundationFineAquaticTopology topology,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(operatingPolicy);
        ArgumentNullException.ThrowIfNull(monetaryPolicy);
        if (operatingPolicy.Coast.CargoMicroAtReferenceLoad == ulong.MaxValue)
            throw new ArgumentException("Port access requires finite reference capacity.", nameof(operatingPolicy));
        return new(topology.SourceIdentity, topology.Thresholds,
            topology.BankAccesses.Select(a => new FoundationAquaticPortQuote(a,
                operatingPolicy.Coast.FreePhysicalCostMicroPerWholeCargoUnit,
                monetaryPolicy.CoastBaseCostMoneyMicro,
                operatingPolicy.Coast.CargoMicroAtReferenceLoad)).ToArray());
    }

    /// <summary>Counterfactual activated investment only. No funds or title
    /// are actually changed. The first hypothetical investor owns this access.</summary>
    public FoundationAquaticPortPreview WithHypotheticalActivatedInvestment(
        FoundationAquaticBankAccess access, CivilizationId investor, ulong moneyMicro)
    {
        if (!investor.IsValid || moneyMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(moneyMicro));
        var index = -1;
        for (int i = 0; i < Ports.Count; i++)
            if (Ports[i].Access == access) { index = i; break; }
        if (index < 0)
            throw new InvalidOperationException("Unknown aquatic bank access.");
        var prior = Ports[index];
        if (prior.HypotheticalOwner is { } owner && owner != investor)
            throw new InvalidOperationException("Foreign title transfer is not authorized.");
        var rows = Ports.ToArray();
        rows[index] = prior with
        {
            HypotheticalOwner = investor,
            HypotheticalActivatedCapitalMicro = checked(prior.HypotheticalActivatedCapitalMicro + moneyMicro)
        };
        return new(SourceIdentity, Thresholds, rows);
    }
}
