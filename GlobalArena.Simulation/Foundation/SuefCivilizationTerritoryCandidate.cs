using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Experimental seller-scoped shared exploration. Ownership is
/// declared by the caller; there is no authoritative unit registry in this
/// LAB. Knowledge does not convey port eligibility or ship capability.</summary>
public sealed class SuefCivilizationTerritoryCandidate
{
    private readonly SuefRevealedTerritoryCandidate _territory;
    public CivilizationId Civilization { get; }

    public SuefCivilizationTerritoryCandidate(CivilizationId civilization,
        SuefMovementExplorationCandidate initial)
    {
        if (!civilization.IsValid)
            throw new ArgumentException("Valid civilization required.", nameof(civilization));
        Civilization = civilization;
        _territory = new(initial);
    }

    public void Observe(CivilizationId owner, SuefMovementExplorationCandidate scout)
    {
        if (owner != Civilization)
            throw new ArgumentException("Observation owner differs from the territory scope.", nameof(owner));
        _territory.Observe(scout);
    }

    public SuefCivilizationTerritorySnapshot Freeze() => new(Civilization, _territory.Freeze());
}

public sealed class SuefCivilizationTerritorySnapshot
{
    public CivilizationId Civilization { get; }
    public SuefRevealedTerritorySnapshot Territory { get; }

    internal SuefCivilizationTerritorySnapshot(CivilizationId civilization, SuefRevealedTerritorySnapshot territory)
    {
        Civilization = civilization;
        Territory = territory;
    }

    public SuefFrozenLandFreight FreezeLand(SuefPreparedLandFreight freight) =>
        freight.FreezeTerritory(Territory, Civilization);

    public SuefKnownAquaticServices CaptureAquatic(SuefKnownAquaticAdmission admission,
        IEnumerable<FoundationAquaticPortQuote> eligiblePorts) =>
        admission.CaptureTerritory(Territory, eligiblePorts);
}

/**
 * Experimental prior-cycle evidence for natural aquatic terminal service.
 * The caller supplies closed economic intervals and the eligible owner set;
 * neither worker ownership nor diplomacy is attested by this detached LAB.
 * Reuse the existing native coverage projector. No new work formula,
 * constructed-port permission, fare, tariff, autonomy or journal mutation.
 */
public sealed class SuefPriorAquaticWork
{
    private readonly SuefKnownAquaticAdmission _admission;
    private readonly HashSet<CivilizationId> _eligibleOwners;
    private readonly HashSet<CivilizationId> _eligibleBuiltOwners;
    private readonly Dictionary<PhysicalTacticalTileId, FoundationPriorNodeWork[]> _work;
    public CivilizationId Civilization { get; }
    public ulong OpeningTurn { get; }
    public ulong? PriorWorkTurn { get; }

    public SuefPriorAquaticWork(SuefKnownAquaticAdmission admission, CivilizationId civilization,
        ulong openingTurn, ulong? priorWorkTurn, IEnumerable<FoundationPriorNodeWork>? priorWork,
        IEnumerable<CivilizationId> eligibleOwners,IEnumerable<CivilizationId>? eligibleBuiltOwners=null)
    {
        ArgumentNullException.ThrowIfNull(admission);
        ArgumentNullException.ThrowIfNull(eligibleOwners);
        if (!civilization.IsValid || openingTurn == 0UL ||
            priorWorkTurn.HasValue != (priorWork is not null) ||
            priorWorkTurn == 0UL)
            throw new ArgumentException("Invalid opening or prior work evidence.");
        _admission = admission;
        Civilization = civilization;
        OpeningTurn = openingTurn;
        PriorWorkTurn = priorWorkTurn;
        _eligibleOwners = eligibleOwners.ToHashSet();
        if (!_eligibleOwners.Contains(civilization) || _eligibleOwners.Any(c => !c.IsValid))
            throw new ArgumentException("Valid owner scope including requester required.", nameof(eligibleOwners));
        _eligibleBuiltOwners=eligibleBuiltOwners?.ToHashSet() ?? _eligibleOwners;
        if(!_eligibleBuiltOwners.Contains(civilization)||_eligibleBuiltOwners.Any(c=>!c.IsValid))
            throw new ArgumentException("Valid built owner scope including requester required.",nameof(eligibleBuiltOwners));
        var rows = priorWork?.ToArray() ?? Array.Empty<FoundationPriorNodeWork>();
        var parameters=admission.LandTopology.PhysicalParameters;
        if (rows.Any(w => w is null || !w.Owner.IsValid || !w.Node.IsValid ||
            w.Node.FineGoldbergParameters != parameters ||
            w.Node.FineStrategicCellId.Value > parameters.StrategicCellCount ||
            w.DurationMicro == 0U || w.StartMicro >= FoundationClosedNodeWorkEvidence.WholeTurnMicro ||
            w.DurationMicro > FoundationClosedNodeWorkEvidence.WholeTurnMicro - w.StartMicro))
            throw new ArgumentException("Invalid closed physical work interval.", nameof(priorWork));
        _work = rows.Where(w => _eligibleOwners.Contains(w.Owner))
            .GroupBy(w => w.Node).ToDictionary(g => g.Key, g => g.ToArray());
    }

    /// <summary>One opening snapshot; both endpoints of a natural freight
    /// service require their own known, eligible terminal. Missing, stale,
    /// current or future work never authorizes a natural terminal.
    /// This symmetric freight rule does not change native worker boarding.</summary>
    public SuefKnownAquaticServices Capture(SuefCivilizationTerritorySnapshot territory,
        IEnumerable<FoundationAquaticPortQuote> naturalCandidates)
    {
        ArgumentNullException.ThrowIfNull(territory);
        ArgumentNullException.ThrowIfNull(naturalCandidates);
        if (territory.Civilization != Civilization)
            throw new ArgumentException("Foreign civilization territory.", nameof(territory));
        var candidates = naturalCandidates.ToArray();
        if (candidates.Any(p => p is null || p.HypotheticalOwner.HasValue ||
            p.HypotheticalActivatedCapitalMicro != 0UL))
            throw new ArgumentException("Constructed or hypothetical titled terminals require separate authorization.",
                nameof(naturalCandidates));
        // The shared provider validates exact surface provenance and
        // filters unknown geometry before examining local work.
        var known = territory.CaptureAquatic(_admission, candidates);
        var byBank = new Dictionary<StrategicCellId, bool>();
        return known with { Ports = Array.AsReadOnly(known.Ports.Where(p =>
            HasNaturalCoverage(p.Access.Land, byBank)).ToArray()) };
    }

    private bool HasNaturalCoverage(StrategicCellId bank, Dictionary<StrategicCellId, bool> byBank)
    {
        if (PriorWorkTurn != OpeningTurn - 1UL) return false;
        if (byBank.TryGetValue(bank, out bool allowed)) return allowed;
        var node = new PhysicalTacticalTileId(_admission.LandTopology.PhysicalParameters, bank);
        var evidence = FoundationClosedNodeWorkProjector.Read(
            _work.GetValueOrDefault(node) ?? Array.Empty<FoundationPriorNodeWork>(),
            node, Civilization, _eligibleOwners);
        allowed = evidence.HasFullCoverage && evidence.EligibleWorkMicro > 0UL;
        byBank.Add(bank, allowed);
        return allowed;
    }

    /// <summary>Detached opening stock declaration, not authoritative title.
    /// Own built terminals bypass natural work coverage. Eligible foreign
    /// built terminals have a right of use but are withheld from executable
    /// freight until foreign remuneration and resource accounting are bound.
    /// Unowned built or excluded foreign infrastructure cannot fall back to
    /// natural work. Discovery and exact geography remain mandatory.</summary>
    public SuefAquaticTerminalOpening CaptureTerminalRights(
        SuefCivilizationTerritorySnapshot territory, IEnumerable<SuefAquaticTerminalStock> stock)
    {
        ArgumentNullException.ThrowIfNull(territory);
        ArgumentNullException.ThrowIfNull(stock);
        if (territory.Civilization != Civilization)
            throw new ArgumentException("Foreign civilization territory.", nameof(territory));
        var byAccess = new Dictionary<FoundationAquaticBankAccess, SuefAquaticTerminalStock>();
        foreach (var row in stock)
        {
            if (row is null || row.NaturalQuote is null ||
                row.NaturalQuote.HypotheticalOwner.HasValue ||
                row.NaturalQuote.HypotheticalActivatedCapitalMicro != 0UL ||
                !Enum.IsDefined(row.Ownership) ||
                (row.Ownership == PhysicalTransportOwnershipKind.Owned
                    ? row.Owner is not { IsValid: true }
                    : row.Owner.HasValue) ||
                (row.Ownership == PhysicalTransportOwnershipKind.NoInfrastructure &&
                    row.ActivatedCapitalMicro != 0UL) ||
                !byAccess.TryAdd(row.NaturalQuote.Access, row))
                throw new ArgumentException("Invalid or duplicate opening terminal stock.", nameof(stock));
        }
        var known = territory.CaptureAquatic(_admission, byAccess.Values.Select(r => r.NaturalQuote));
        var byBank = new Dictionary<StrategicCellId, bool>();
        var rights = new List<SuefAquaticTerminalPermission>();
        var executable = new List<FoundationAquaticPortQuote>();
        foreach (var natural in known.Ports)
        {
            var row = byAccess[natural.Access];
            var right = row.Ownership switch
            {
                PhysicalTransportOwnershipKind.NoInfrastructure =>
                    HasNaturalCoverage(natural.Access.Land, byBank)
                        ? SuefAquaticTerminalRight.NaturalAllowed : SuefAquaticTerminalRight.NoNaturalCoverage,
                PhysicalTransportOwnershipKind.UnownedInfrastructure => SuefAquaticTerminalRight.UnownedBuilt,
                PhysicalTransportOwnershipKind.Owned when row.Owner == Civilization => SuefAquaticTerminalRight.OwnBuiltAllowed,
                PhysicalTransportOwnershipKind.Owned when _eligibleBuiltOwners.Contains(row.Owner!.Value) =>
                    SuefAquaticTerminalRight.ForeignBuiltRequiresSettlement,
                _ => SuefAquaticTerminalRight.ForeignBuiltExcluded
            };
            rights.Add(new(natural.Access, right));
            if (right == SuefAquaticTerminalRight.NaturalAllowed) executable.Add(natural);
            if (right == SuefAquaticTerminalRight.OwnBuiltAllowed)
                executable.Add(natural with { HypotheticalOwner = row.Owner,
                    HypotheticalActivatedCapitalMicro = row.ActivatedCapitalMicro });
        }
        return new(known with { Ports = Array.AsReadOnly(executable.ToArray()) },
            Array.AsReadOnly(rights.ToArray()));
    }

    /// <summary>Known coastal stop services, independent of full embarkation.
    /// Natural beaches need no prior work; built services obey the existing
    /// title rules. Exact inventory and activated capital evidence are
    /// required. A stop is not a port license and never changes position.</summary>
    internal IReadOnlyList<SuefCoastalScaleQuote> CaptureCoastalScales(
        SuefCivilizationTerritorySnapshot territory,IEnumerable<SuefAquaticTerminalStock> coastalStock,
        PhysicalTransportInfrastructureRuntimeState inventory)
    {
        ArgumentNullException.ThrowIfNull(coastalStock);
        ArgumentNullException.ThrowIfNull(inventory);
        if (!inventory.IsInitialized)
            throw new ArgumentException("Opening coastal inventory required.",nameof(inventory));
        var rows=coastalStock.ToArray();
        if (rows.Any(r=>r?.NaturalQuote is null ||
            r.NaturalQuote.Access.Water.Kind!=FoundationAquaticLocationKind.SeaTile))
            throw new ArgumentException("Coastal stop requires a sea-land access.",nameof(coastalStock));
        var rights=CaptureTerminalRights(territory,rows);
        return QuoteCoastalScales(rights,rows.ToDictionary(r=>r.NaturalQuote.Access),
            inventory.Edges.ToDictionary(r=>r.Edge));
    }

    private IReadOnlyList<SuefCoastalScaleQuote> QuoteCoastalScales(SuefAquaticTerminalOpening rights,
        IReadOnlyDictionary<FoundationAquaticBankAccess,SuefAquaticTerminalStock> byAccess,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord> assets)
    {
        var result=new List<SuefCoastalScaleQuote>();
        foreach(var permission in rights.Rights.Where(p=>p.Access.Water.Kind==FoundationAquaticLocationKind.SeaTile))
        {
            if (permission.Right is SuefAquaticTerminalRight.UnownedBuilt or
                SuefAquaticTerminalRight.ForeignBuiltExcluded) continue;
            var row=byAccess[permission.Access];
            if (_admission.CoastalInventoryEdge(permission.Access) is not { } edge ||
                !assets.TryGetValue(edge,out var asset)) continue;
            var natural=row.NaturalQuote;
            if (asset.OwnershipKind!=row.Ownership || asset.InfrastructureOwner!=row.Owner ||
                asset.FreePhysicalCostMicroPerWholeCargoUnit!=natural.NaturalUnitCostMicro ||
                asset.CargoMicroAtReferenceLoad!=natural.ReferenceCargoMicro ||
                asset.NaturalConstructionCostMoneyMicro!=natural.ReferenceConstructionMoneyMicro ||
                row.ActivatedCapitalMicro>asset.CommittedInvestmentMoneyMicro.GetValueOrDefault())
                throw new ArgumentException("Coastal stop stock does not match opening inventory.",nameof(assets));
            ulong tariff=0;
            if (permission.Right==SuefAquaticTerminalRight.ForeignBuiltRequiresSettlement)
            {
                tariff=asset.ExternalTariffMicroPerWholeCargoUnit;
                if (tariff==0UL) continue;
            }
            var quote=natural with { HypotheticalOwner=row.Owner,
                HypotheticalActivatedCapitalMicro=row.ActivatedCapitalMicro };
            var crossing=_admission.WaterFreight.QuotePortAccess(quote)
                ?? throw new InvalidOperationException("Known coastal stop has no physical quote.");
            // Initial calibration: one full directional port access price,
            // half of a complete unload/reload pair. Half-money coordinates
            // are retained; charge once, not two fictitious traversals.
            result.Add(new(permission.Access,edge,
                new(FoundationLogisticsResourceKind.MaritimeAccess,permission.Access.Land.Value,
                    permission.Access.Water.Ordinal),
                crossing.AtoBHalfMicro,checked(2UL*tariff),
                tariff==0UL?null:row.Owner,quote.ReferenceCargoMicro,quote.ReferenceConstructionMoneyMicro,
                row.ActivatedCapitalMicro) { Seller=Civilization,
                    Geography=_admission.LandTopology.RecomposedBinding is null?_admission.LandTopology.Identity:null,
                    RecomposedBinding=_admission.LandTopology.RecomposedBinding });
        }
        return Array.AsReadOnly(result.ToArray());
    }

    /// <summary>Complete known coastal roster from real opening inventory.
    /// Missing known rows are an error, not an inferred natural beach.
    /// Funded edges require explicit activated capital (including zero).
    /// Unknown inventory rows are never converted to discovered services.</summary>
    internal IReadOnlyList<SuefAquaticTerminalStock> CaptureKnownCoastalStock(
        SuefCivilizationTerritorySnapshot territory,PhysicalTransportInfrastructureRuntimeState inventory,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> activatedCapital)
    {
        ArgumentNullException.ThrowIfNull(territory);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(activatedCapital);
        if (territory.Civilization!=Civilization || !inventory.IsInitialized)
            throw new ArgumentException("Matching seller and opening inventory required.");
        var assets=inventory.Edges.ToDictionary(r=>r.Edge);
        var result=new List<SuefAquaticTerminalStock>();
        foreach(var access in _admission.KnownCoastalAccesses(territory.Territory))
        {
            if (_admission.CoastalInventoryEdge(access) is not { } edge ||
                !assets.TryGetValue(edge,out var asset))
                throw new ArgumentException("Missing known coastal inventory.",nameof(inventory));
            if (asset.NaturalConstructionCostMoneyMicro is not >0UL ||
                asset.CargoMicroAtReferenceLoad==ulong.MaxValue)
                throw new ArgumentException("Coastal inventory requires positive finite construction and cargo references.",nameof(inventory));
            ulong committed=asset.CommittedInvestmentMoneyMicro.GetValueOrDefault();
            bool hasActivated=activatedCapital.TryGetValue(edge,out ulong active);
            if ((committed>0UL && !hasActivated) || active>committed ||
                (asset.OwnershipKind==PhysicalTransportOwnershipKind.NoInfrastructure && active!=0UL))
                throw new ArgumentException("Explicit activated capital must not exceed funding.",nameof(activatedCapital));
            var natural=new FoundationAquaticPortQuote(access,asset.FreePhysicalCostMicroPerWholeCargoUnit,
                asset.NaturalConstructionCostMoneyMicro.Value,asset.CargoMicroAtReferenceLoad);
            result.Add(new(natural,asset.OwnershipKind,asset.InfrastructureOwner,active));
        }
        return Array.AsReadOnly(result.ToArray());
    }

    internal SuefAquaticResourceScope CaptureCompleteCoastalScope(
        SuefCivilizationTerritorySnapshot territory,PhysicalTransportInfrastructureRuntimeState inventory,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> activatedCapital,SuefRiverBankInventory? riverBanks,
        FoundationLogisticsSensitivityReferences sensitivity,long referenceFlow,ulong referenceCargo,ulong seaLearningCargo)
        => CapturePaidAquaticScope(territory,CaptureKnownCoastalStock(territory,inventory,activatedCapital),
            inventory,riverBanks,sensitivity,referenceFlow,referenceCargo,seaLearningCargo,includeCoastalScales:true);

    /// <summary>Shared transport opening for both land and coast. Native
    /// committed transport investment is activated stock, not escrowed
    /// funding. River-bank capital remains a separate physical asset.</summary>
    internal SuefAquaticResourceScope CaptureCompleteCoastalScope(
        SuefCivilizationTerritorySnapshot territory,SuefTransportCapitalOpening capital,
        SuefRiverBankInventory? riverBanks,FoundationLogisticsSensitivityReferences sensitivity,
        long referenceFlow,ulong referenceCargo,ulong seaLearningCargo)
    {
        ArgumentNullException.ThrowIfNull(capital);
        return CaptureCompleteCoastalScope(territory,capital.Inventory,capital.ActivatedCapital,
            riverBanks,sensitivity,referenceFlow,referenceCargo,seaLearningCargo);
    }

    /// <summary>Opening river-bank rights are derived from the frozen bank
    /// inventory. No substitution of terrestrial or coastal inventory IDs.
    /// This rights-only projection does not execute foreign tariffs; use
    /// CapturePaidAquaticScope with the independent stock roster.</summary>
    internal SuefAquaticTerminalOpening CaptureRiverBankRights(
        SuefCivilizationTerritorySnapshot territory,SuefRiverBankInventory banks)
    {
        ArgumentNullException.ThrowIfNull(banks);
        if (!banks.BelongsTo(_admission))
            throw new ArgumentException("River-bank inventory belongs to another physical preparation.",nameof(banks));
        return CaptureTerminalRights(territory,banks.Rows.Select(r=>r.Stock));
    }

    /// <summary>Bind eligible foreign coastal terminals to actual geometric
    /// inventory rows and an explicit positive tariff. Caller-supplied stock,
    /// activated capital and inventory provenance remain detached evidence.
    /// River-bank title is not aliased to the transverse ground crossing.
    /// Missing inventory or zero tariff leaves a foreign terminal deferred.</summary>
    internal SuefAquaticResourceScope CapturePaidCoastalScope(
        SuefCivilizationTerritorySnapshot territory, IEnumerable<SuefAquaticTerminalStock> stock,
        PhysicalTransportInfrastructureRuntimeState inventory,
        FoundationLogisticsSensitivityReferences sensitivity, long referenceFlow, ulong referenceCargo,
        ulong seaLearningCargo)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return CapturePaidAquaticScope(territory,stock,inventory,null,sensitivity,referenceFlow,referenceCargo,seaLearningCargo);
    }

    /// <summary>Both types of terminal may participate in the same opening.
    /// River stock is an independent, geography-bound asset roster. Coastal
    /// inventory remains an exact physical crossing. Neither is a journal.</summary>
    internal SuefAquaticResourceScope CapturePaidAquaticScope(
        SuefCivilizationTerritorySnapshot territory, IEnumerable<SuefAquaticTerminalStock> stock,
        PhysicalTransportInfrastructureRuntimeState? inventory, SuefRiverBankInventory? riverBanks,
        FoundationLogisticsSensitivityReferences sensitivity, long referenceFlow, ulong referenceCargo,
        ulong seaLearningCargo,bool includeCoastalScales=false,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord>? boundCoastalAssets=null)
    {
        ArgumentNullException.ThrowIfNull(stock);
        if (inventory is not null && !inventory.IsInitialized)
            throw new ArgumentException("Opening inventory required.", nameof(inventory));
        if (riverBanks is not null && !riverBanks.BelongsTo(_admission))
            throw new ArgumentException("Foreign river-bank preparation.",nameof(riverBanks));
        var rows = stock.Concat(riverBanks?.Rows.Select(r=>r.Stock) ??
            Enumerable.Empty<SuefAquaticTerminalStock>()).ToArray();
        var opening = CaptureTerminalRights(territory,rows);
        var byAccess = rows.ToDictionary(r=>r.NaturalQuote.Access);
        if (boundCoastalAssets is not null && inventory is not null)
            throw new ArgumentException("Choose a single coastal stock source.");
        var assets = boundCoastalAssets ?? inventory?.Edges.ToDictionary(r=>r.Edge) ??
            new Dictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord>();
        var ports = opening.Services.Ports.ToList();
        var paid = new Dictionary<FoundationAquaticBankAccess,FoundationSpillMixedLink>();
        foreach (var permission in opening.Rights.Where(p=>p.Right==SuefAquaticTerminalRight.ForeignBuiltRequiresSettlement))
        {
            var row = byAccess[permission.Access];
            if (permission.Access.Water.Kind==FoundationAquaticLocationKind.RiverEdge)
            {
                if (riverBanks?.Read(permission.Access) is not { } bank ||
                    bank.Stock!=row || bank.ExternalTariffMicroPerWholeCargoUnit==0UL) continue;
                var bankQuote=row.NaturalQuote with { HypotheticalOwner=row.Owner,
                    HypotheticalActivatedCapitalMicro=row.ActivatedCapitalMicro };
                var bankLink=_admission.WaterFreight.QuotePortAccess(bankQuote)
                    ?? throw new InvalidOperationException("Known river terminal has no physical quote.");
                paid.Add(permission.Access,bankLink with { InfrastructureOwner=row.Owner,
                    SellerTariffHalfMicro=checked(2UL*bank.ExternalTariffMicroPerWholeCargoUnit) });
                ports.Add(bankQuote);
                continue;
            }
            if (_admission.CoastalInventoryEdge(permission.Access) is not { } edge ||
                !assets.TryGetValue(edge,out var asset)) continue;
            var natural = row.NaturalQuote;
            if (asset.OwnershipKind!=PhysicalTransportOwnershipKind.Owned ||
                asset.InfrastructureOwner!=row.Owner ||
                asset.FreePhysicalCostMicroPerWholeCargoUnit!=natural.NaturalUnitCostMicro ||
                asset.CargoMicroAtReferenceLoad!=natural.ReferenceCargoMicro ||
                asset.NaturalConstructionCostMoneyMicro!=natural.ReferenceConstructionMoneyMicro ||
                row.ActivatedCapitalMicro>asset.CommittedInvestmentMoneyMicro.GetValueOrDefault())
                throw new ArgumentException("Foreign coastal stock does not match opening inventory.",nameof(inventory));
            if (asset.ExternalTariffMicroPerWholeCargoUnit==0UL) continue;
            var quote = natural with { HypotheticalOwner=row.Owner,
                HypotheticalActivatedCapitalMicro=row.ActivatedCapitalMicro };
            var link = _admission.WaterFreight.QuotePortAccess(quote)
                ?? throw new InvalidOperationException("Known coastal terminal has no physical quote.");
            paid.Add(permission.Access,link with { InventoryEdge=edge, InfrastructureOwner=row.Owner,
                SellerTariffHalfMicro=checked(2UL*asset.ExternalTariffMicroPerWholeCargoUnit) });
            ports.Add(quote);
        }
        var scales=includeCoastalScales?QuoteCoastalScales(opening,byAccess,assets):null;
        return new SuefAquaticResourceScope(_admission.WaterFreight,ports,opening.Services.Links,
            sensitivity,referenceFlow,referenceCargo,seaLearningCargo,paid,Civilization,riverBanks,scales);
    }
}

/// <summary>Explicit opening evidence. Capital is already activated, not
/// funding or an in-progress project. No claim of authoritative ownership.</summary>
public sealed record SuefAquaticTerminalStock(FoundationAquaticPortQuote NaturalQuote,
    PhysicalTransportOwnershipKind Ownership, CivilizationId? Owner = null,
    ulong ActivatedCapitalMicro = 0UL);

public enum SuefAquaticTerminalRight
{
    NaturalAllowed, NoNaturalCoverage, OwnBuiltAllowed, UnownedBuilt,
    ForeignBuiltRequiresSettlement, ForeignBuiltExcluded
}

public sealed record SuefAquaticTerminalPermission(FoundationAquaticBankAccess Access,
    SuefAquaticTerminalRight Right);

public sealed record SuefAquaticTerminalOpening(SuefKnownAquaticServices Services,
    IReadOnlyList<SuefAquaticTerminalPermission> Rights);

/// <summary>Independent opening stock for ONE physical river bank.
/// The tariff is an explicit candidate price, not settled revenue.
/// Stock capital must already be activated by the supplying caller.</summary>
internal sealed record SuefRiverBankStock(SuefAquaticTerminalStock Stock,
    ulong ExternalTariffMicroPerWholeCargoUnit=0UL);

/// <summary>Immutable, detached bank asset roster. Reuse the exact
/// RiverBankAccess resource key for identity; bind it to one prepared
/// physical geography. No funding, title transfer or authoritative ledger.</summary>
internal sealed class SuefRiverBankInventory
{
    private readonly SuefKnownAquaticAdmission _admission;
    private readonly Dictionary<FoundationLogisticsResourceKey,SuefRiverBankStock> _stock;
    internal SuefPhysicalGeographyIdentity Identity => _admission.LandTopology.Identity;
    internal SuefRecomposedGeographyBinding? RecomposedBinding=>_admission.LandTopology.RecomposedBinding;
    internal IReadOnlyList<SuefRiverBankStock> Rows { get; }

    internal SuefRiverBankInventory(SuefKnownAquaticAdmission admission,
        IEnumerable<SuefRiverBankStock> rows)
    {
        ArgumentNullException.ThrowIfNull(admission);
        ArgumentNullException.ThrowIfNull(rows);
        _admission=admission;
        _stock=new();
        foreach (var row in rows)
        {
            if (row is null || row.Stock is not { } stock ||
                stock.NaturalQuote is not { } quote ||
                quote.HypotheticalOwner.HasValue || quote.HypotheticalActivatedCapitalMicro!=0UL ||
                quote.NaturalUnitCostMicro==0UL || quote.ReferenceConstructionMoneyMicro==0UL ||
                quote.ReferenceCargoMicro==0UL || quote.ReferenceCargoMicro==ulong.MaxValue ||
                !Enum.IsDefined(stock.Ownership) ||
                (stock.Ownership==PhysicalTransportOwnershipKind.Owned
                    ? stock.Owner is not { IsValid:true }
                    : stock.Owner.HasValue || row.ExternalTariffMicroPerWholeCargoUnit!=0UL) ||
                (stock.Ownership==PhysicalTransportOwnershipKind.NoInfrastructure && stock.ActivatedCapitalMicro!=0UL) ||
                admission.RiverBankResource(quote.Access) is not { } key ||
                !_stock.TryAdd(key,row))
                throw new ArgumentException("Invalid or duplicate river-bank opening stock.",nameof(rows));
        }
        Rows=Array.AsReadOnly(_stock.Values.OrderBy(r=>r.Stock.NaturalQuote.Access.Land.Value)
            .ThenBy(r=>r.Stock.NaturalQuote.Access.Water.Ordinal).ToArray());
    }

    internal bool BelongsTo(SuefKnownAquaticAdmission admission) => ReferenceEquals(_admission,admission);
    internal SuefRiverBankStock? Read(FoundationAquaticBankAccess access) =>
        _admission.RiverBankResource(access) is { } key ? _stock.GetValueOrDefault(key) : null;
}

/// <summary>One stationary coastal operation, not a graph traversal or a
/// terminal license. Shared maritime access identity and one-crossing initial
/// price reference. No vessel quality field: a stop cannot upgrade a vessel.
/// Lagged surcharge, nonlinear reset search and audited cargo still pending.</summary>
internal sealed record SuefCoastalScaleQuote(FoundationAquaticBankAccess Access,
    PhysicalTacticalEdgeId InventoryEdge,FoundationLogisticsResourceKey Resource,
    ulong PhysicalHalfMicro,ulong TariffHalfMicro,CivilizationId? InfrastructureOwner,
    ulong ReferenceCargoMicro,ulong ReferenceConstructionMoneyMicro,ulong ActivatedCapitalMicro)
{
    internal CivilizationId Seller { get; init; }
    internal SuefPhysicalGeographyIdentity? Geography { get; init; }
    internal SuefRecomposedGeographyBinding? RecomposedBinding {get;init;}
    internal FoundationMixedLocation At=>FoundationMixedLocation.Water(Access.Water);
    internal ulong TotalHalfMicro=>checked(PhysicalHalfMicro+TariffHalfMicro);
}
