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
