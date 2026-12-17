using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A detached access decision, not a new ownership or damage ledger.
// A neutral unclaimed anchor does not close a route. A hostile title
// blocks economic use, independently of the property's historical payer.
internal sealed class SuefOperationalAccess
{
    private readonly IReadOnlyDictionary<PhysicalTacticalTileId,CivilizationId> _titles;
    private readonly BaselineDiplomacyRuntimeState _diplomacy;
    private readonly SuefPreparedWorldGeography _geography;

    internal SuefOperationalAccess(SuefPreparedWorldGeography geography,WorldState opening)
        :this(geography,opening.Warfare.ConquestTitles,opening.Diplomacy){}
    internal SuefOperationalAccess(SuefPreparedWorldGeography geography,
        IEnumerable<SuefConquestTitle> titles,BaselineDiplomacyRuntimeState diplomacy)
    {
        _geography=geography;
        _titles=titles.ToDictionary(t=>t.Tile,t=>t.Owner);
        _diplomacy=diplomacy;
    }

    internal static bool Allows(CivilizationId user,CivilizationId? assetOwner,
        IEnumerable<CivilizationId> anchorOwners,BaselineDiplomacyRuntimeState diplomacy)
    {
        bool Enemy(CivilizationId a,CivilizationId b)=>a!=b &&
            diplomacy.GetRelation(a,b)==BaselineDiplomacyRelationKind.Enemy;
        if(assetOwner is { } owner && Enemy(user,owner))return false;
        return !anchorOwners.Any(a=>Enemy(user,a) || (assetOwner is { } o && Enemy(o,a)));
    }

    internal bool Allows(CivilizationId user,CivilizationId? assetOwner,
        IEnumerable<PhysicalTacticalTileId> anchors)
        =>Allows(user,assetOwner,anchors.Where(_titles.ContainsKey).Select(t=>_titles[t]),_diplomacy);

    internal bool Edge(CivilizationId user,CivilizationId? assetOwner,PhysicalTacticalEdgeId edge,
        StrategicCellId? bank=null)
        =>Allows(user,assetOwner,SuefEdgeConquest.LandAnchors(_geography,edge,bank));

    internal bool Terminal(CivilizationId user,CivilizationId? assetOwner,StrategicCellId land)
        =>Allows(user,assetOwner,new[]{new PhysicalTacticalTileId(
            _geography.Surface.Source.World.PhysicalTopology.Parameters,land)});
}
