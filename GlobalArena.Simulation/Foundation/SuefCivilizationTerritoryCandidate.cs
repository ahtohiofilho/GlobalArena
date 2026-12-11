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
    private readonly Dictionary<PhysicalTacticalTileId, FoundationPriorNodeWork[]> _work;
    public CivilizationId Civilization { get; }
    public ulong OpeningTurn { get; }
    public ulong? PriorWorkTurn { get; }

    public SuefPriorAquaticWork(SuefKnownAquaticAdmission admission, CivilizationId civilization,
        ulong openingTurn, ulong? priorWorkTurn, IEnumerable<FoundationPriorNodeWork>? priorWork,
        IEnumerable<CivilizationId> eligibleOwners)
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
        var rows = priorWork?.ToArray() ?? Array.Empty<FoundationPriorNodeWork>();
        var identity = admission.LandTopology.Identity;
        if (rows.Any(w => w is null || !w.Owner.IsValid || !w.Node.IsValid ||
            w.Node.FineGoldbergParameters != identity.PhysicalParameters ||
            w.Node.FineStrategicCellId.Value > (ulong)identity.TileCount ||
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
        if (PriorWorkTurn != OpeningTurn - 1UL)
            return known with { Ports = Array.Empty<FoundationAquaticPortQuote>() };
        var eligible = new List<FoundationAquaticPortQuote>();
        var byBank = new Dictionary<StrategicCellId, bool>();
        foreach (var port in known.Ports)
        {
            if (!byBank.TryGetValue(port.Access.Land, out bool allowed))
            {
                var node = new PhysicalTacticalTileId(_admission.LandTopology.Identity.PhysicalParameters,
                    port.Access.Land);
                var evidence = FoundationClosedNodeWorkProjector.Read(
                    _work.GetValueOrDefault(node) ?? Array.Empty<FoundationPriorNodeWork>(),
                    node, Civilization, _eligibleOwners);
                allowed = evidence.HasFullCoverage && evidence.EligibleWorkMicro > 0UL;
                byBank.Add(port.Access.Land, allowed);
            }
            if (allowed) eligible.Add(port);
        }
        return known with { Ports = Array.AsReadOnly(eligible.ToArray()) };
    }
}
