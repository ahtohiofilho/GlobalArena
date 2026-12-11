using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Native temporal source for a future SUEF journal close.
/// The existing native input projector verifies the calendar's baseline
/// identity and worker-time coverage. This object derives market inputs,
/// tax roster and ordinal rather than accepting independent substitutes.
/// It does NOT attest calendar replay, equate the SUEF and native
/// physical signatures, or authorize cash/state publication.</summary>
internal sealed class SuefTemporalMarketSource
{
    internal RuntimeWorldBinding Binding { get; }
    internal string BaselineIdentity { get; }
    internal ulong Ordinal { get; }
    internal FoundationPhysicalCommodityMarketInputs Market { get; }
    internal FoundationCommodityCargoConversionPolicy Cargo { get; }
    internal IReadOnlyDictionary<CivilizationId,uint> Taxes { get; }
    internal IReadOnlyList<CivilizationId> Civilizations { get; }
    internal ulong ProductionMicro { get; }

    private SuefTemporalMarketSource(WorldState beginning,FoundationTemporalEconomicTurnInputs calendar,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,FoundationPhysicalCommodityMarketInputs market,
        CivilizationId[] roster,Dictionary<CivilizationId,uint> taxes)
    {
        Binding=beginning.WorldBinding!;
        BaselineIdentity=calendar.Presence.BaselineIdentity;
        Ordinal=checked(beginning.Treasury.LastSettledEconomicCycleOrdinal+1UL);
        Market=market; Cargo=settlement.Cargo; ProductionMicro=calendar.TotalProductionMicro;
        Civilizations=Array.AsReadOnly(roster);
        Taxes=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,uint>(taxes);
    }

    internal static SuefTemporalMarketSource Capture(WorldState beginning,
        FoundationTemporalEconomicTurnInputs calendar,FoundationAuthoritativeEconomicSettlementPolicy settlement,
        FoundationInventoryDemandProjector? inventoryDemand=null)
    {
        ArgumentNullException.ThrowIfNull(beginning);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(settlement);
        if (beginning.WorldBinding is null || !beginning.Treasury.IsInitialized ||
            !beginning.Transport.IsInitialized ||
            (beginning.Treasury.HasClosedEconomicCycle &&
                beginning.Treasury.LastSettledCargoUnitCode!=settlement.Cargo.CargoUnitCode))
            throw new InvalidOperationException("Temporal source requires a bound monetary opening and unchanged cargo unit.");
        var roster=beginning.Civilizations.Civilizations.OrderBy(c=>c.Value).ToArray();
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        if (!roster.ToHashSet().SetEquals(taxes.Keys) ||
            !roster.SequenceEqual(beginning.Treasury.Accounts.Select(a=>a.Civilization)))
            throw new InvalidOperationException("Temporal source requires exact civilization, treasury and tax roster.");
        // Derive installed demand from the same opening, never accept
        // caller-supplied rows. Native projector checks provenance and totals.
        var installed=inventoryDemand?.Project(beginning) ?? Array.Empty<FoundationPhysicalPresenceDemand>();
        var market=FoundationTemporalNativeMarketInputs.FromTemporal(beginning,calendar,settlement.Demand,installed);
        if (market.TotalActiveCapacityMicroPerTurn!=calendar.TotalProductionMicro)
            throw new InvalidOperationException("Temporal source lost actual production.");
        return new(beginning,calendar,settlement,market,roster,taxes);
    }
}
