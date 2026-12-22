using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Opening-only composition. Reuse one prepared ground inventory and
// aquatic provider for the whole roster. Terminal eligibility remains
// explicit; knowledge and natural access alone never grant service.
internal sealed class SuefRecomposedLogisticsOpeningProvider
{
    private readonly SuefPreparedFaultWorld _world;
    private readonly SuefNaturalOpeningPolicy _policy;
    private readonly SuefRecomposedGroundCoastProvider _ground;
    private readonly SuefKnownAquaticAdmission _aquatic;
    private readonly ILookup<StrategicCellId,SuefTierAquaticQuoteLab.Bank> _banks;
    internal RuntimeWorldBinding Binding=>_ground.Binding;

    internal sealed record Capture(SuefAquaticResourceScope.Shared Shared,
        IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> Land);

    internal SuefRecomposedLogisticsOpeningProvider(SuefPreparedFaultConsumers consumers,SuefNaturalOpeningPolicy policy)
    {
        _world=consumers.World;_policy=policy;_ground=consumers.CreateGroundCoast();
        _aquatic=consumers.CreateAquaticAdmission();_banks=consumers.Aquatic.Banks.ToLookup(b=>b.Cell);
    }

    internal Capture CaptureOpening(WorldState state,
        IReadOnlyDictionary<CivilizationId,IReadOnlySet<FoundationAquaticBankAccess>> eligible)
    {
        ArgumentNullException.ThrowIfNull(state);ArgumentNullException.ThrowIfNull(eligible);
        if(state.WorldBinding!=Binding||state.Revision!=0UL||state.SuefExploration is null||
            state.Treasury.IsInitialized||state.Transport.IsInitialized||
            !eligible.Keys.ToHashSet().SetEquals(state.Civilizations.Civilizations))
            throw new ArgumentException("Require exact recomposed opening and explicit complete seller roster.");
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        foreach(var owner in state.Civilizations.Civilizations)
        {
            var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(_world,state.SuefExploration.KnownByOwner(owner));
            var local=_ground.CaptureKnown(territory,owner);
            land.Add(owner,local.Land);
            var candidates=local.Coasts.Select(c=>c.Quote).Concat(local.Land.KnownLand
                .SelectMany(t=>_banks[t.FineStrategicCellId])
                .Select(b=>new FoundationAquaticPortQuote(new(b.Cell,FoundationAquaticLocation.River(b.Edge)),
                    b.Rate,_policy.Construction.CoastBaseCostMoneyMicro,_policy.CoastCargo)));
            var allowed=eligible[owner]??throw new ArgumentException("Explicit terminal set required.");
            var services=_aquatic.CaptureTerritory(territory,candidates.Where(p=>allowed.Contains(p.Access)));
            if(!allowed.SetEquals(services.Ports.Select(p=>p.Access)))
                throw new ArgumentException("Requested terminal outside known natural geography.");
            scopes.Add(owner,new(_aquatic.WaterFreight,services.Ports,services.Links,_policy.Sensitivity,
                _policy.RiverReferenceFlow,_policy.RiverReferenceCargo,_policy.SeaLearningCargo,seller:owner));
        }
        return new(new SuefAquaticResourceScope.Shared(scopes,land,_policy.Sensitivity.GroundMicro),
            new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight>(land));
    }
}
