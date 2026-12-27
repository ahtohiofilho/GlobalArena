using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

/// <summary>
/// Money shares the EXACT rational domain of the existing precommit market
/// reconciler: 1 monetary unit = 1e16 scaled units. Capital quotes use
/// millionths of a monetary unit, hence factor 1e10. No route-level rounding.
/// </summary>
public static class GlobalArenaMoneyScale
{
    public const ulong MoneyMicroPerUnit = 1_000_000UL;
    public static readonly BigInteger ExactScaledPerUnit =
        new BigInteger(1_000_000UL) * 1_000_000UL * 10_000UL;
    public static readonly BigInteger ExactScaledPerMoneyMicro =
        ExactScaledPerUnit / MoneyMicroPerUnit;

    public static BigInteger FromMoneyMicro(ulong micro) =>
        new BigInteger(micro) * ExactScaledPerMoneyMicro;
}

/// <summary>
/// A civilization's authoritative monetary cash and investment outflow.
/// No material stores, resource inventory or buyer purse exists.
/// </summary>
public sealed record CivilizationCashAccount(
    CivilizationId Civilization, BigInteger CashScaled,
    BigInteger TotalInfrastructureInvestmentScaled)
{
    /// <summary>Verified cumulative economic income, not opening grants.</summary>
    public BigInteger TotalSettledEconomicIncomeScaled { get; init; }
    public BigInteger TotalNavalFareDebitsScaled { get; init; }
    public BigInteger TotalDemographicPurchaseDebitsScaled { get; init; }
    public BigInteger TotalSuefMaintenanceDebitsScaled { get; init; }
    public BigInteger TotalSuefMilitaryPurchaseDebitsScaled { get; init; }
}

/// <summary>
/// Persisted, trusted freight quotes derived ONLY from a settled economic
/// cycle's independently audited edge loads. They are physical costs,
/// not market prices, stock, or invented roads.
/// </summary>
public sealed record CivilizationSettledFreightQuote(
    PhysicalTacticalEdgeId Edge,
    ulong FreePhysicalCostMicroPerWholeCargoUnit,
    ulong ReferenceCargoMicro,
    ulong QuotedCongestionSurchargeMicroPerWholeCargoUnit);

/// <summary>
/// Opt-in complete treasury, indexed by canonical civilization identities.
/// Zero is a real zero; uninitialized means no authorized financial state.
/// Opening balances must be explicitly supplied at the initial-world
/// materialization boundary, and are never inferred from market proposals.
/// Subsequent cash CREDIT must be wired to a verified closed sales journal:
/// this class deliberately has no free "mint money" method.
/// </summary>
// Canonical sparse storage of the shared resource load encoding. Kind
// values 1..4 correspond to ground, maritime access, river bank, river half.
internal sealed record CivilizationSettledLogisticsResourceCargo(
    byte Kind, ulong Primary, ulong Secondary, ulong CargoMicro);

// Candidate congestion memory, in half-money-micro units. Sparse zero rows
// are implicit; the signed policy cannot be changed during a running trial.
internal sealed record CivilizationGroundConsolidationPolicy(uint VirginPenaltyMicro, uint RelaxationDenominator);
internal sealed record CivilizationGroundResidual(ulong Edge, uint ResidualMicro);
internal sealed record CivilizationUniversalConsolidationPolicy(uint VirginPenaltyMicro,
    uint RelaxationDenominator, ulong SeaLearningCargoMicro);
internal sealed record CivilizationUniversalResidual(byte Kind, ulong Primary, ulong Secondary, uint ResidualMicro);
internal sealed record CivilizationMaritimeAutonomyPolicy(ulong ReferenceAutonomyHalfEdges, byte Law);
internal sealed record CivilizationLogisticsCongestionPolicy(
    uint GroundMicro, uint PortMicro, uint RiverMicro, long RiverReferenceFlowRaw,
    ulong RiverReferenceCargoMicro, uint SmoothingDenominator, bool ApplyToMarket = false,
    CivilizationGroundConsolidationPolicy? GroundConsolidation = null,
    CivilizationMaritimeAutonomyPolicy? MaritimeAutonomy = null,
    bool ExcludeLongitudinalRiverCongestion = false,
    CivilizationUniversalConsolidationPolicy? UniversalConsolidation = null,
    bool ProceduralRiverNavigation = false,
    bool ProgressiveNaturalCosts = false,
    bool ReducedTransferCosts = false);
internal sealed record CivilizationLogisticsSurcharge(
    byte Kind, ulong Primary, ulong Secondary, ulong Forward, ulong Reverse);
internal sealed record CivilizationLogisticsCongestionMemory(
    CivilizationLogisticsCongestionPolicy Policy, IReadOnlyList<CivilizationLogisticsSurcharge> Rows,
    IReadOnlyList<CivilizationGroundResidual>? GroundResiduals = null,
    IReadOnlyList<CivilizationUniversalResidual>? UniversalResiduals = null);

public sealed record CivilizationObservedMarketPrice(
    PhysicalTacticalTileId Node, CommodityId Commodity, ulong PriceMicro, ulong ObservedCycleOrdinal);

public sealed class CivilizationTreasuryRuntimeState
{
    public static CivilizationTreasuryRuntimeState Uninitialized { get; } =
        new(false, Array.Empty<CivilizationCashAccount>());

    public bool IsInitialized { get; }
    public IReadOnlyList<CivilizationCashAccount> Accounts { get; }

    public ulong LastSettledEconomicCycleOrdinal { get; }
    public ulong? LastNavalSettlementCycleOrdinal { get; }
    internal ulong? LastSuefMaintenanceSettlementCycleOrdinal { get; }
    internal IReadOnlyList<SuefElectricalCapitalProject> SuefElectricalProjects { get; } = Array.Empty<SuefElectricalCapitalProject>();
    internal IReadOnlyList<SuefIndustrialCapitalProject> SuefIndustrialProjects { get; } = Array.Empty<SuefIndustrialCapitalProject>();
    public string? LastSettledCargoUnitCode { get; }
    public IReadOnlyList<CivilizationSettledFreightQuote>
        LastSettledFreightQuotes { get; }

    // Null preserves the historical state format; an empty non-null ledger
    // means the opt-in market has closed without a sale observation.
    internal IReadOnlyList<CivilizationObservedMarketPrice>? LocalPriceHistory { get; }

    // Null means the optional ledger has never been deployed. Non-null,
    // including empty, is the last consecutive closed cycle's cargo only.
    internal IReadOnlyList<CivilizationSettledLogisticsResourceCargo>? LastSettledLogisticsCargo { get; }

    internal CivilizationLogisticsCongestionMemory? LogisticsCongestionMemory { get; }

    public bool HasClosedEconomicCycle =>
        LastSettledEconomicCycleOrdinal > 0UL;

    private CivilizationTreasuryRuntimeState(
        bool initialized, CivilizationCashAccount[] accounts)
    {
        IsInitialized = initialized;
        Accounts = Array.AsReadOnly(accounts);
        LastSettledEconomicCycleOrdinal = 0UL;
        LastSettledCargoUnitCode = null;
        LastSettledFreightQuotes = Array.Empty<CivilizationSettledFreightQuote>();
    }

    private CivilizationTreasuryRuntimeState(
        CivilizationTreasuryRuntimeState source,
        CivilizationCashAccount[] accounts, ulong ordinal,
        string cargoUnitCode, CivilizationSettledFreightQuote[] quotes,
        IReadOnlyList<CivilizationObservedMarketPrice>? localPrices = null,
        ulong? navalSettlementOrdinal = null,
        IReadOnlyList<CivilizationSettledLogisticsResourceCargo>? logisticsCargo = null,
        CivilizationLogisticsCongestionMemory? congestionMemory = null,
        ulong? suefMaintenanceOrdinal = null,
        IReadOnlyList<SuefElectricalCapitalProject>? suefElectricalProjects = null,
        IReadOnlyList<SuefIndustrialCapitalProject>? suefIndustrialProjects = null)
    {
        IsInitialized = source.IsInitialized;
        Accounts = Array.AsReadOnly(accounts);
        LastSettledEconomicCycleOrdinal = ordinal;
        LastSettledCargoUnitCode = cargoUnitCode;
        LastSettledFreightQuotes = Array.AsReadOnly(quotes);
        LocalPriceHistory = localPrices ?? source.LocalPriceHistory;
        LastSettledLogisticsCargo = logisticsCargo ?? source.LastSettledLogisticsCargo;
        LogisticsCongestionMemory = congestionMemory ?? source.LogisticsCongestionMemory;
        LastNavalSettlementCycleOrdinal = navalSettlementOrdinal ?? source.LastNavalSettlementCycleOrdinal;
        LastSuefMaintenanceSettlementCycleOrdinal = suefMaintenanceOrdinal ?? source.LastSuefMaintenanceSettlementCycleOrdinal;
        SuefElectricalProjects = suefElectricalProjects ?? source.SuefElectricalProjects;
        SuefIndustrialProjects = suefIndustrialProjects ?? source.SuefIndustrialProjects;
    }

    public static CivilizationTreasuryRuntimeState CreateOpening(
        IEnumerable<(CivilizationId Civilization, ulong OpeningMoneyMicro)>
            balances)
    {
        ArgumentNullException.ThrowIfNull(balances);
        var records = balances.Select(x => new CivilizationCashAccount(
            x.Civilization,
            GlobalArenaMoneyScale.FromMoneyMicro(x.OpeningMoneyMicro),
            BigInteger.Zero))
            .OrderBy(x => x.Civilization.Value)
            .ToArray();
        if (records.Length == 0 ||
            records.Any(r => !r.Civilization.IsValid) ||
            records.Select(r => r.Civilization).Distinct().Count() !=
                records.Length)
            throw new ArgumentException(
                "An opening treasury must explicitly name each real " +
                "civilization exactly once.", nameof(balances));
        return new CivilizationTreasuryRuntimeState(true, records);
    }

    public CivilizationCashAccount Get(CivilizationId civilization) =>
        Accounts.FirstOrDefault(x => x.Civilization == civilization) ??
        throw new InvalidOperationException(
            "This civilization has no authorized treasury account.");

    // Separate from infrastructure: no investment capital is created.
    internal CivilizationTreasuryRuntimeState DebitVerifiedDemographicPurchases(
        IReadOnlyDictionary<CivilizationId, ulong> debits)
    {
        if (!IsInitialized || debits.Any(d => !d.Key.IsValid || d.Value == 0UL ||
            Get(d.Key).CashScaled < GlobalArenaMoneyScale.FromMoneyMicro(d.Value)))
            throw new InvalidOperationException("Demographic purchases require real available cash.");
        if (debits.Count == 0) return this;
        var next = Accounts.Select(row =>
        {
            if (!debits.TryGetValue(row.Civilization, out var money)) return row;
            var amount = GlobalArenaMoneyScale.FromMoneyMicro(money);
            return row with { CashScaled = row.CashScaled - amount,
                TotalDemographicPurchaseDebitsScaled = row.TotalDemographicPurchaseDebitsScaled + amount };
        }).ToArray();
        return HasClosedEconomicCycle
            ? new CivilizationTreasuryRuntimeState(this, next, LastSettledEconomicCycleOrdinal,
                LastSettledCargoUnitCode!, LastSettledFreightQuotes.ToArray())
            : new CivilizationTreasuryRuntimeState(true, next);
    }

    // Exact SUEF demographic debit, separate from infrastructure.
    internal CivilizationTreasuryRuntimeState DebitVerifiedSuefGrowth(
        IReadOnlyDictionary<CivilizationId,BigInteger> moneyMicro)
    {
        if(!HasClosedEconomicCycle || moneyMicro.Any(p=>!p.Key.IsValid || p.Value.Sign<=0 ||
            Get(p.Key).CashScaled<p.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro))
            throw new InvalidOperationException("SUEF growth requires sufficient exact cash.");
        if(moneyMicro.Count==0) return this;
        var next=Accounts.Select(a=>
        {
            if(!moneyMicro.TryGetValue(a.Civilization,out var amount)) return a;
            amount*=GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
            return a with { CashScaled=a.CashScaled-amount,
                TotalDemographicPurchaseDebitsScaled=a.TotalDemographicPurchaseDebitsScaled+amount };
        }).ToArray();
        return new(this,next,LastSettledEconomicCycleOrdinal,LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray());
    }

    internal CivilizationTreasuryRuntimeState DebitVerifiedSuefMilitaryPurchase(CivilizationId owner,ulong moneyMicro)
    {
        var amount=GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro);
        if(!HasClosedEconomicCycle || moneyMicro==0UL || Get(owner).CashScaled<amount)
            throw new InvalidOperationException("Military purchase requires earned available cash.");
        var next=Accounts.Select(a=>a.Civilization!=owner?a:a with {
            CashScaled=a.CashScaled-amount,TotalSuefMilitaryPurchaseDebitsScaled=a.TotalSuefMilitaryPurchaseDebitsScaled+amount}).ToArray();
        return new(this,next,LastSettledEconomicCycleOrdinal,LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray());
    }

    public CivilizationTreasuryRuntimeState DebitConstruction(
        CivilizationId civilization, ulong moneyMicro)
    {
        if (!IsInitialized || !civilization.IsValid || moneyMicro == 0UL)
            throw new InvalidOperationException(
                "An accepted investment must debit real positive cash " +
                "from an initialized civilization treasury.");
        var amount = GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro);
        var account = Get(civilization);
        if (account.CashScaled < amount)
            throw new InvalidOperationException(
                "Insufficient treasury cash: no virtual financing, " +
                "buyer wallets or negative construction balances.");
        var next = Accounts.Select(row => row.Civilization == civilization
            ? row with
            {
                CashScaled = row.CashScaled - amount,
                TotalInfrastructureInvestmentScaled =
                    row.TotalInfrastructureInvestmentScaled + amount
            }
            : row).ToArray();
        // Investment cannot erase the provenance of previous closed
        // economic cycles or their next-cycle congestion quotes.
        return HasClosedEconomicCycle
            ? new CivilizationTreasuryRuntimeState(
                this, next, LastSettledEconomicCycleOrdinal,
                LastSettledCargoUnitCode!,
                LastSettledFreightQuotes.ToArray())
            : new CivilizationTreasuryRuntimeState(true, next);
    }

    // Verified close only: bind actual electrical projects to the exact
    // construction debits, preserving immutable identity and monotone work.
    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefElectricalProjects(
        IReadOnlyList<SuefElectricalCapitalProject> projects)
    {
        ArgumentNullException.ThrowIfNull(projects);
        if(!HasClosedEconomicCycle || projects.Any(p=>p is null || !p.IsValid ||
            !Accounts.Any(a=>a.Civilization==p.Owner)) ||
            projects.Select(p=>p.Key).Distinct().Count()!=projects.Count ||
            projects.Where(p=>p.GeneratorId>0UL).Select(p=>p.GeneratorId).Distinct().Count()!=projects.Count(p=>p.GeneratorId>0UL) ||
            projects.Where(p=>p.GeneratorId>0UL && p.Edge.HasValue).Select(p=>p.Edge).Distinct().Count()!=projects.Count(p=>p.GeneratorId>0UL && p.Edge.HasValue))
            throw new InvalidOperationException("Require unique valid funded electrical projects.");
        var rows=projects.OrderBy(p=>p.GeneratorId==0UL?1:0).ThenBy(p=>p.GeneratorId)
            .ThenBy(p=>p.Edge?.FineStrategicEdgeId.Value??0UL).ToArray();
        var prior=SuefElectricalProjects.ToDictionary(p=>p.Key);
        var next=rows.ToDictionary(p=>p.Key);
        foreach(var p in prior.Values)
        {
            if(!next.TryGetValue(p.Key,out var updated) || updated.Owner!=p.Owner || updated.OriginalInvestor!=p.OriginalInvestor ||
                updated.Node!=p.Node || updated.Edge!=p.Edge || updated.Family!=p.Family ||
                updated.FundedMoneyMicro!=p.FundedMoneyMicro || updated.RequiredWorkMicro!=p.RequiredWorkMicro ||
                updated.CompletedWorkMicro<p.CompletedWorkMicro||updated.LostMoneyMicro!=p.LostMoneyMicro||updated.LossResidual!=p.LossResidual)
                throw new InvalidOperationException("Electrical project identity or progress changed illegally.");
        }
        var treasury=this;
        foreach(var p in rows.Where(p=>!prior.ContainsKey(p.Key)))
        {
            if(p.OriginalInvestor.HasValue||p.LostMoneyMicro!=0UL||!p.LossResidual.IsZero)
                throw new InvalidOperationException("New electrical capital cannot carry historical investor or loss.");
            treasury=treasury.DebitConstruction(p.Owner,p.FundedMoneyMicro);
        }
        if(rows.SequenceEqual(SuefElectricalProjects))return this;
        return new(treasury,treasury.Accounts.ToArray(),LastSettledEconomicCycleOrdinal,
            LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray(),
            suefElectricalProjects:Array.AsReadOnly(rows));
    }

    internal static bool MatchesElectricalLoss(SuefElectricalCapitalProject prior,SuefElectricalCapitalProject next)
        =>next.IsValid&&next.LostMoneyMicro>=prior.LostMoneyMicro&&(prior.Activated||prior==next)&&
            prior==(next with {LostMoneyMicro=prior.LostMoneyMicro,LossResidual=prior.LossResidual});

    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefElectricalLoss(ulong ordinal,
        IReadOnlyList<SuefElectricalCapitalProject> projects)
    {
        if(!HasClosedEconomicCycle||ordinal!=LastSettledEconomicCycleOrdinal||
            projects.Count!=SuefElectricalProjects.Count||!SuefElectricalProjects.Zip(projects,MatchesElectricalLoss).All(ok=>ok))
            throw new InvalidOperationException("Electrical loss must preserve commissioned identities and work.");
        if(projects.SequenceEqual(SuefElectricalProjects))return this;
        return new(this,Accounts.ToArray(),LastSettledEconomicCycleOrdinal,LastSettledCargoUnitCode!,
            LastSettledFreightQuotes.ToArray(),suefElectricalProjects:Array.AsReadOnly(projects.ToArray()));
    }

    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefGeneratorTransfers(IReadOnlyDictionary<ulong,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        if(!HasClosedEconomicCycle || transfers.Any(t=>t.Key==0UL || !Accounts.Any(a=>a.Civilization==t.Value) ||
            !SuefElectricalProjects.Any(p=>p.GeneratorId==t.Key)))
            throw new InvalidOperationException("Require verified generator identities.");
        var rows=SuefElectricalProjects.Select(p=>p.WithConquestOwner(transfers.GetValueOrDefault(p.GeneratorId,p.Owner))).ToArray();
        return new(this,Accounts.ToArray(),LastSettledEconomicCycleOrdinal,LastSettledCargoUnitCode!,
            LastSettledFreightQuotes.ToArray(),suefElectricalProjects:Array.AsReadOnly(rows));
    }

    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefLineTransfers(IReadOnlyDictionary<PhysicalTacticalEdgeId,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        if(!HasClosedEconomicCycle || transfers.Any(t=>!Accounts.Any(a=>a.Civilization==t.Value) ||
            !SuefElectricalProjects.Any(p=>p.GeneratorId==0UL && p.Edge==t.Key)))
            throw new InvalidOperationException("Require verified line identities.");
        var rows=SuefElectricalProjects.Select(p=>p.GeneratorId==0UL && p.Edge is { } edge
            ?p.WithConquestOwner(transfers.GetValueOrDefault(edge,p.Owner)):p).ToArray();
        return new(this,Accounts.ToArray(),LastSettledEconomicCycleOrdinal,LastSettledCargoUnitCode!,
            LastSettledFreightQuotes.ToArray(),suefElectricalProjects:Array.AsReadOnly(rows));
    }

    // Future verified industrial calendar only. No player or replay entry
    // point is enabled by this ledger contract.
    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefIndustrialProjects(
        IReadOnlyList<SuefIndustrialCapitalProject> projects)
    {
        ArgumentNullException.ThrowIfNull(projects);
        if(!HasClosedEconomicCycle || projects.Any(p=>p is null || !p.IsValid ||
            !Accounts.Any(a=>a.Civilization==p.Owner)) ||
            projects.Select(p=>p.Id).Distinct().Count()!=projects.Count)
            throw new InvalidOperationException("Require unique valid funded industrial projects.");
        var rows=projects.OrderBy(p=>p.Id).ToArray();
        var prior=SuefIndustrialProjects.ToDictionary(p=>p.Id);
        var next=rows.ToDictionary(p=>p.Id);
        foreach(var p in prior.Values)
        {
            if(!next.TryGetValue(p.Id,out var updated) || updated.Owner!=p.Owner || updated.OriginalInvestor!=p.OriginalInvestor ||
                updated.Node!=p.Node || updated.Family!=p.Family ||
                updated.FundedMoneyMicro!=p.FundedMoneyMicro || updated.RequiredWorkMicro!=p.RequiredWorkMicro ||
                updated.CompletedWorkMicro<p.CompletedWorkMicro || updated.LostMoneyMicro!=p.LostMoneyMicro ||
                updated.LossResidual!=p.LossResidual)
                throw new InvalidOperationException("Industrial project identity, loss or progress changed illegally.");
        }
        var treasury=this;
        foreach(var p in rows.Where(p=>!prior.ContainsKey(p.Id)))
        {
            if(p.OriginalInvestor.HasValue || p.LostMoneyMicro!=0UL || !p.LossResidual.IsZero)
                throw new InvalidOperationException("New industrial capital cannot carry prior investment identity or loss.");
            treasury=treasury.DebitConstruction(p.Owner,p.FundedMoneyMicro);
        }
        if(rows.SequenceEqual(SuefIndustrialProjects))return this;
        return new(treasury,treasury.Accounts.ToArray(),LastSettledEconomicCycleOrdinal,
            LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray(),
            suefIndustrialProjects:Array.AsReadOnly(rows));
    }

    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefIndustrialLoss(ulong ordinal,
        IReadOnlyList<SuefIndustrialCapitalProject> projects)
    {
        if(!HasClosedEconomicCycle || ordinal!=LastSettledEconomicCycleOrdinal ||
            projects.Count!=SuefIndustrialProjects.Count ||
            !SuefIndustrialProjects.Zip(projects,MatchesIndustrialLoss).All(ok=>ok))
            throw new InvalidOperationException("Industrial loss must preserve exact commissioned capital identities.");
        if(projects.SequenceEqual(SuefIndustrialProjects))return this;
        return new(this,Accounts.ToArray(),LastSettledEconomicCycleOrdinal,
            LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray(),
            suefIndustrialProjects:Array.AsReadOnly(projects.ToArray()));
    }

    internal CivilizationTreasuryRuntimeState ApplyVerifiedSuefIndustrialTransfers(
        IReadOnlyDictionary<ulong,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        if(!HasClosedEconomicCycle || transfers.Any(t=>!Accounts.Any(a=>a.Civilization==t.Value) ||
            !SuefIndustrialProjects.Any(p=>p.Id==t.Key)))
            throw new InvalidOperationException("Require verified industrial transfer identities.");
        var rows=SuefIndustrialProjects.Select(p=>p.WithConquestOwner(transfers.GetValueOrDefault(p.Id,p.Owner))).ToArray();
        return new(this,Accounts.ToArray(),LastSettledEconomicCycleOrdinal,
            LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray(),suefIndustrialProjects:Array.AsReadOnly(rows));
    }

    internal static bool MatchesIndustrialLoss(SuefIndustrialCapitalProject prior,SuefIndustrialCapitalProject next)
        =>next.IsValid && next.LostMoneyMicro>=prior.LostMoneyMicro &&
            (prior.Activated || prior==next) &&
            prior==(next with {LostMoneyMicro=prior.LostMoneyMicro,LossResidual=prior.LossResidual});

    /// <summary>
    /// Internal capability, available only to the simulation's validated
    /// system-event executor. There is deliberately NO public money-credit
    /// API for arbitrary market previews or client-provided revenues.
    /// </summary>
    internal CivilizationTreasuryRuntimeState DebitVerifiedNavalSettlement(
        ulong ordinal, IReadOnlyDictionary<CivilizationId, BigInteger> debits)
    {
        ArgumentNullException.ThrowIfNull(debits);
        if (!IsInitialized || !HasClosedEconomicCycle || ordinal != LastSettledEconomicCycleOrdinal ||
            (LastNavalSettlementCycleOrdinal.HasValue && ordinal <= LastNavalSettlementCycleOrdinal.Value) ||
            debits.Count != Accounts.Count ||
            Accounts.Any(a => !debits.TryGetValue(a.Civilization, out var amount) || amount.Sign < 0))
            throw new InvalidOperationException("Naval debit requires a unique verified closed economic cycle.");
        var next = Accounts.Select(a => a with
        {
            CashScaled = a.CashScaled - debits[a.Civilization],
            TotalNavalFareDebitsScaled = a.TotalNavalFareDebitsScaled + debits[a.Civilization]
        }).ToArray();
        return new CivilizationTreasuryRuntimeState(this, next, ordinal, LastSettledCargoUnitCode!,
            LastSettledFreightQuotes.ToArray(), navalSettlementOrdinal: ordinal);
    }

    private CivilizationCashAccount[] ApplyVerifiedCredits(
        IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled) =>
        Accounts.Select(account =>
        {
            BigInteger credit=creditsScaled[account.Civilization];
            return account with
            {
                CashScaled=account.CashScaled+credit,
                TotalSettledEconomicIncomeScaled=account.TotalSettledEconomicIncomeScaled+credit
            };
        }).ToArray();

    // SUEF has shared physical resource evidence, not the legacy complete
    // edge-quote ledger. Only its verified first-close transition may call
    // this narrow method. Never invent legacy quotes to satisfy a schema.
    internal CivilizationTreasuryRuntimeState CloseVerifiedSuefFirstCycle(
        string cargoUnitCode,IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled)
    {
        if (!IsInitialized || HasClosedEconomicCycle || string.IsNullOrWhiteSpace(cargoUnitCode) ||
            creditsScaled.Count!=Accounts.Count || Accounts.Any(a=>
                !creditsScaled.TryGetValue(a.Civilization,out var credit) || credit.Sign<0 ||
                !a.CashScaled.IsZero || !a.TotalInfrastructureInvestmentScaled.IsZero))
            throw new InvalidOperationException("SUEF first close requires complete verified credits and zero opening grants.");
        return new(this,ApplyVerifiedCredits(creditsScaled),1UL,cargoUnitCode,
            Array.Empty<CivilizationSettledFreightQuote>());
    }

    internal CivilizationTreasuryRuntimeState CloseVerifiedSuefNextCycle(
        ulong ordinal,string cargoUnitCode,IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled)
    {
        if (!IsInitialized || !HasClosedEconomicCycle ||
            ordinal!=checked(LastSettledEconomicCycleOrdinal+1UL) ||
            cargoUnitCode!=LastSettledCargoUnitCode || LastSettledFreightQuotes.Count!=0 ||
            creditsScaled.Count!=Accounts.Count || Accounts.Any(a=>
                !creditsScaled.TryGetValue(a.Civilization,out var credit) || credit.Sign<0 ||
                a.CashScaled+a.TotalInfrastructureInvestmentScaled+a.TotalDemographicPurchaseDebitsScaled+
                    a.TotalSuefMaintenanceDebitsScaled+a.TotalSuefMilitaryPurchaseDebitsScaled!=a.TotalSettledEconomicIncomeScaled) ||
            (LastSuefMaintenanceSettlementCycleOrdinal is { } prior && prior!=LastSettledEconomicCycleOrdinal))
            throw new InvalidOperationException("SUEF next close requires consecutive verified credits and unchanged cargo.");
        return new(this,ApplyVerifiedCredits(creditsScaled),ordinal,cargoUnitCode,
            Array.Empty<CivilizationSettledFreightQuote>());
    }

    // Verified SUEF publication only, after pre-sale growth reservations
    // and ordinary credits. Full realized burden may create a signed
    // balance; voluntary spending still requires sufficient real cash.
    internal CivilizationTreasuryRuntimeState DebitVerifiedSuefMaintenance(ulong ordinal,
        IReadOnlyDictionary<CivilizationId,BigInteger> realizedBurdens)
    {
        ArgumentNullException.ThrowIfNull(realizedBurdens);
        if(!HasClosedEconomicCycle || ordinal!=LastSettledEconomicCycleOrdinal ||
            (LastSuefMaintenanceSettlementCycleOrdinal is { } prior ? ordinal!=checked(prior+1UL) : ordinal!=1UL) ||
            LastSettledFreightQuotes.Count!=0 || LastNavalSettlementCycleOrdinal.HasValue ||
            realizedBurdens.Count!=Accounts.Count || Accounts.Any(a=>
                !realizedBurdens.TryGetValue(a.Civilization,out var burden) || burden.Sign<0))
            throw new InvalidOperationException("Maintenance settlement requires one consecutive complete verified SUEF close.");
        var next=Accounts.Select(a=>
        {
            var burden=realizedBurdens[a.Civilization];
            return a with {CashScaled=a.CashScaled-burden,
                TotalSuefMaintenanceDebitsScaled=a.TotalSuefMaintenanceDebitsScaled+burden};
        }).ToArray();
        return new(this,next,ordinal,LastSettledCargoUnitCode!,LastSettledFreightQuotes.ToArray(),
            suefMaintenanceOrdinal:ordinal);
    }

    internal CivilizationTreasuryRuntimeState CloseVerifiedEconomicCycle(
        ulong economicCycleOrdinal,
        string cargoUnitCode,
        IReadOnlyDictionary<CivilizationId, BigInteger> creditsScaled,
        IEnumerable<CivilizationSettledFreightQuote> nextFreightQuotes,
        IEnumerable<CivilizationObservedMarketPrice>? observedPrices = null,
        IEnumerable<CivilizationSettledLogisticsResourceCargo>? logisticsCargo = null,
        CivilizationLogisticsCongestionMemory? congestionMemory = null)
    {
        ArgumentNullException.ThrowIfNull(creditsScaled);
        ArgumentNullException.ThrowIfNull(nextFreightQuotes);
        if (!IsInitialized || economicCycleOrdinal == 0UL ||
            economicCycleOrdinal != checked(LastSettledEconomicCycleOrdinal + 1UL) ||
            string.IsNullOrWhiteSpace(cargoUnitCode) ||
            creditsScaled.Count != Accounts.Count ||
            Accounts.Any(account =>
                !creditsScaled.TryGetValue(account.Civilization, out var credit) ||
                credit.Sign < 0))
            throw new InvalidOperationException(
                "Economic credit must be nonnegative, complete, funded by " +
                "a single consecutive audited closed market cycle.");

        var quotes = nextFreightQuotes.ToArray();
        if (quotes.Length == 0 ||
            quotes.Any(q => q is null || !q.Edge.IsValid ||
                q.FreePhysicalCostMicroPerWholeCargoUnit == 0UL ||
                q.ReferenceCargoMicro == 0UL) ||
            quotes.Select(q => q.Edge).Distinct().Count() != quotes.Length)
            throw new InvalidOperationException(
                "Settled freight must include exact unique real edge quotes.");
        Array.Sort(quotes, (a, b) =>
            a.Edge.FineStrategicEdgeId.Value.CompareTo(
                b.Edge.FineStrategicEdgeId.Value));
        var next = ApplyVerifiedCredits(creditsScaled);
        if (LocalPriceHistory is not null && observedPrices is null)
            throw new InvalidOperationException("Cannot disable a deployed local price history.");
        IReadOnlyList<CivilizationObservedMarketPrice>? history = null;
        if (observedPrices is not null)
        {
            var updates = observedPrices.ToArray();
            if (updates.Any(p => p is null || !p.Node.IsValid || !p.Commodity.IsValid ||
                    p.ObservedCycleOrdinal != economicCycleOrdinal) ||
                updates.Select(p => (p.Node, p.Commodity)).Distinct().Count() != updates.Length)
                throw new InvalidOperationException("Invalid audited local market observations.");
            var merged = (LocalPriceHistory ?? Array.Empty<CivilizationObservedMarketPrice>())
                .ToDictionary(p => (p.Node, p.Commodity));
            foreach (var p in updates) merged[(p.Node, p.Commodity)] = p;
            history = Array.AsReadOnly(merged.Values.OrderBy(p => p.Node.FineGoldbergParameters.M)
                .ThenBy(p => p.Node.FineGoldbergParameters.N)
                .ThenBy(p => p.Node.FineStrategicCellId.Value).ThenBy(p => p.Commodity.Value).ToArray());
        }
        if (LastSettledLogisticsCargo is not null && logisticsCargo is null)
            throw new InvalidOperationException("Cannot disable deployed logistics cargo history.");
        if (logisticsCargo is not null && LastSettledLogisticsCargo is null && economicCycleOrdinal != 1UL)
            throw new InvalidOperationException("Logistics cargo history must begin at the first close.");
        if (logisticsCargo is not null && HasClosedEconomicCycle && LastSettledCargoUnitCode != cargoUnitCode)
            throw new InvalidOperationException("Logistics cargo history cannot change cargo unit.");
        IReadOnlyList<CivilizationSettledLogisticsResourceCargo>? resourceHistory = null;
        if (logisticsCargo is not null)
        {
            var rows = logisticsCargo.ToArray();
            if (rows.Any(r => r is null || r.Kind < 1 || r.Kind > 6 || r.Primary == 0 ||
                    (r.Kind == 5 && r.Primary >= r.Secondary) ||
                    r.CargoMicro == 0 || (r.Kind == 1 ? r.Secondary != 0 : r.Secondary == 0)) ||
                rows.Select(r => (r.Kind, r.Primary, r.Secondary)).Distinct().Count() != rows.Length)
                throw new InvalidOperationException("Invalid or duplicate closed resource cargo.");
            resourceHistory = Array.AsReadOnly(rows.OrderBy(r => r.Kind).ThenBy(r => r.Primary)
                .ThenBy(r => r.Secondary).ToArray());
        }
        if (LogisticsCongestionMemory is not null &&
            (congestionMemory is null || congestionMemory.Policy != LogisticsCongestionMemory.Policy))
            throw new InvalidOperationException("Cannot disable or change deployed congestion research policy.");
        if (congestionMemory is not null)
        {
            if (resourceHistory is null || (LogisticsCongestionMemory is null && economicCycleOrdinal != 1UL))
                throw new InvalidOperationException("Congestion memory requires consecutive cargo history from first close.");
            var p = congestionMemory.Policy;
            var rows = congestionMemory.Rows.ToArray();
            if (p.GroundMicro > 1_000_000 || p.PortMicro > 1_000_000 || p.RiverMicro > 1_000_000 ||
                p.RiverReferenceFlowRaw <= 0 || p.RiverReferenceCargoMicro == 0 ||
                p.RiverReferenceCargoMicro == ulong.MaxValue || p.SmoothingDenominator == 0 ||
                rows.Any(r => r is null || r.Kind < 1 || r.Kind > 6 || r.Primary == 0 ||
                    (r.Kind == 5 && r.Primary >= r.Secondary) ||
                    (r.Kind == 1 ? r.Secondary != 0 : r.Secondary == 0) ||
                    (r.Forward == 0 && r.Reverse == 0) || (r.Kind != 4 && r.Forward != r.Reverse)) ||
                rows.Select(r => (r.Kind, r.Primary, r.Secondary)).Distinct().Count() != rows.Length)
                throw new InvalidOperationException("Invalid canonical candidate congestion memory.");
            if (p.ExcludeLongitudinalRiverCongestion &&
                (rows.Any(r => r.Kind == 4) || resourceHistory.Any(r => r.Kind == 4)))
                throw new InvalidOperationException("Excluded longitudinal river resource in canonical congestion memory.");
            if (p.MaritimeAutonomy is { } autonomy &&
                (!p.ApplyToMarket || autonomy.ReferenceAutonomyHalfEdges == 0UL ||
                    autonomy.Law is not (1 or 2)))
                throw new InvalidOperationException("Invalid canonical maritime autonomy policy.");
            var residuals = congestionMemory.GroundResiduals?.ToArray();
            if ((p.GroundConsolidation is null) != (residuals is null) ||
                (p.GroundConsolidation is { } ground &&
                    (ground.RelaxationDenominator == 0U || ground.RelaxationDenominator > uint.MaxValue / 2U ||
                     residuals!.Any(r => r is null || r.Edge == 0UL || r.ResidualMicro >= 1_000_000U) ||
                     residuals!.Select(r => r.Edge).Distinct().Count() != residuals!.Length)))
                throw new InvalidOperationException("Invalid canonical ground consolidation memory.");
            if (p.ProceduralRiverNavigation && p.UniversalConsolidation is null)
                throw new InvalidOperationException("Procedural navigation requires universal logistics policy.");
            if (p.ProgressiveNaturalCosts && !p.ProceduralRiverNavigation)
                throw new InvalidOperationException("Progressive natural costs require procedural navigation.");
            if (p.ReducedTransferCosts && !p.ProgressiveNaturalCosts)
                throw new InvalidOperationException("Reduced transfer requires progressive natural costs.");
            var universal = congestionMemory.UniversalResiduals?.ToArray();
            if ((p.UniversalConsolidation is null) != (universal is null) ||
                (p.UniversalConsolidation is { } u &&
                    (!p.ApplyToMarket || p.MaritimeAutonomy is null || p.GroundConsolidation is not null ||
                     p.ExcludeLongitudinalRiverCongestion || u.VirginPenaltyMicro == 0U ||
                     u.VirginPenaltyMicro > 1_000_000U || u.RelaxationDenominator == 0U ||
                     u.RelaxationDenominator > uint.MaxValue / 2U || u.SeaLearningCargoMicro == 0UL ||
                     u.SeaLearningCargoMicro == ulong.MaxValue ||
                     universal!.Any(r => r is null || r.Kind < 1 || r.Kind > 6 || r.Primary == 0UL ||
                        (r.Kind == 1 ? r.Secondary != 0UL : r.Secondary == 0UL) ||
                        (r.Kind == 5 && r.Primary >= r.Secondary) || r.ResidualMicro >= 1_000_000U) ||
                     universal!.Select(r => (r.Kind,r.Primary,r.Secondary)).Distinct().Count() != universal!.Length)))
                throw new InvalidOperationException("Invalid canonical universal consolidation memory.");
            congestionMemory = new(p, Array.AsReadOnly(rows.OrderBy(r => r.Kind)
                .ThenBy(r => r.Primary).ThenBy(r => r.Secondary).ToArray()),
                residuals is null ? null : Array.AsReadOnly(residuals.OrderBy(r => r.Edge).ToArray()),
                universal is null ? null : Array.AsReadOnly(universal.OrderBy(r => r.Kind)
                    .ThenBy(r => r.Primary).ThenBy(r => r.Secondary).ToArray()));
        }
        return new CivilizationTreasuryRuntimeState(
            this, next, economicCycleOrdinal, cargoUnitCode, quotes, history,
            logisticsCargo: resourceHistory, congestionMemory: congestionMemory);
    }
}
