using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One explicitly stationary, pre-economic SUEF turn preview.
/// All people, positions, activities and occupations come from the current
/// verified session. No externally supplied worker-time slices, offers,
/// demand rows, stock, prior work or settlement receipts. Does not advance
/// the calendar or authorize a treasury credit.</summary>
internal sealed class SuefStationaryEconomicOpening
{
    internal WorldStateHash StateHash { get; }
    internal FoundationTemporalEconomicTurnInputs Calendar { get; }
    internal FoundationPhysicalCommodityMarketInputs Market { get; }
    internal SuefBoundNaturalLogistics.Opening Logistics { get; }
    internal SuefEconomicCycle Preview { get; }

    private SuefStationaryEconomicOpening(WorldStateHash hash,FoundationTemporalEconomicTurnInputs calendar,
        FoundationPhysicalCommodityMarketInputs market,SuefBoundNaturalLogistics.Opening logistics,
        SuefEconomicCycle preview)
    {
        StateHash=hash; Calendar=calendar; Market=market; Logistics=logistics; Preview=preview;
    }

    internal static SuefStationaryEconomicOpening Evaluate(Session session,SuefBoundNaturalLogistics logistics,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(logistics);
        ArgumentNullException.ThrowIfNull(settlement);
        ArgumentNullException.ThrowIfNull(policy);
        policy.RequireValid();
        var state=session.Current;
        var roster=state.Civilizations.Civilizations;
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        if (!ReferenceEquals(policy.Cargo,settlement.Cargo) ||
            !roster.ToHashSet().SetEquals(taxes.Keys) ||
            state.Workers.Workers.Any(w=>w.Activity==PhysicalWorkerActivity.Traveling))
            throw new ArgumentException("Stationary preview requires matching cargo, exact tax roster and no traveling workers.");
        // Scope derives from exactly this canonical session and rejects
        // initialized monetary ledgers or incompatible geography.
        var opening=logistics.Capture(session);
        var hash=new CanonicalWorldStateHasher().Compute(state);
        if (opening.StateHash!=hash)
            throw new InvalidOperationException("Logistics and workforce opening identities differ.");
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var timeline=state.Workers.Workers.Select(w=>new FoundationPersistentWorkerSlice(
            w.Id,w.TacticalTileId!.Value,0U,whole,w.Activity,w.Occupation!.Value,null)).ToArray();
        // Reuse the existing persistent calendar projection. Founder output
        // is the explicit opening quote, NOT a new terrain productivity law.
        var calendar=FoundationTemporalEconomicTurnProjector.ProjectPersistent(state,timeline,settlement.Demand,
            suefProduction:logistics.PrimaryProduction);
        var market=FoundationTemporalNativeMarketInputs.FromTemporal(state,calendar,settlement.Demand);
        var preview=SuefEconomicCycle.Close(1UL,null,policy,opening.Shared,opening.Land,
            market,taxes,roster,calendar.TotalProductionMicro);
        if (!ReferenceEquals(state,session.Current))
            throw new InvalidOperationException("Session changed during stationary preview.");
        return new(hash,calendar,market,opening,preview);
    }
}
