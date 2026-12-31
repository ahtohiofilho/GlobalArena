using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMilitaryUnitNeed(CommodityId Item,ulong PerTurnMicro,ulong LossWeight=1UL)
{
    // Audit metadata only. Not a transition or policy identity input.
    // Historical/custom catalogues remain unclassified until explicitly reviewed.
    internal SuefMilitaryNeedUse CausalUse {get;init;}
}
internal sealed record SuefMilitaryUnitDefinition(uint Id,SuefIndustrialFamily Family,ulong PriceMoneyMicro,
    ulong RequiredIndustryMoneyMicro,IReadOnlyList<SuefMilitaryUnitNeed> Needs,SuefMilitaryTacticalProfile? TacticalProfile=null,ulong TransportLoadMicro=1_000_000UL);
internal sealed record SuefMilitaryPurchaseOrder(CivilizationId Owner,PhysicalTacticalTileId Node,StrategicCellId Province,uint Type);
internal sealed record SuefMilitaryGroundTraversal(MilitaryUnitId Unit,CivilizationId Owner,PhysicalTacticalEdgeId Edge,ulong CargoMicro);
internal sealed record SuefMilitaryCoastalTraversal(MilitaryUnitId Unit,CivilizationId Owner,FoundationAquaticBankAccess Access,ulong CargoMicro,bool Embarking);
internal sealed record SuefMilitaryNauticalTraversal(MilitaryUnitId Unit,CivilizationId Owner,
    FoundationAquaticLocation From,FoundationAquaticLocation To,FoundationLogisticsResourceKey Resource,bool Downstream,ulong CargoMicro);
internal sealed record SuefMilitaryMoveOrder
{
    internal CivilizationId Owner {get;init;}
    internal MilitaryUnitId Unit {get;init;}
    internal SuefMilitaryPosition OriginPosition {get;init;}
    internal SuefMilitaryPosition TargetPosition {get;init;}
    // Legacy callers retain the same constructor and init adapters.
    internal PhysicalTacticalTileId Origin
    {
        get=>OriginPosition.Tile??throw new InvalidOperationException("River order has no tile origin.");
        init=>OriginPosition=SuefMilitaryPosition.AtTile(value);
    }
    internal PhysicalTacticalTileId Target
    {
        get=>TargetPosition.Tile??throw new InvalidOperationException("River order has no tile target.");
        init=>TargetPosition=SuefMilitaryPosition.AtTile(value);
    }
    internal bool IsQualified=>OriginPosition.River.HasValue||TargetPosition.River.HasValue;
    internal SuefMilitaryMoveOrder(CivilizationId Owner,MilitaryUnitId Unit,PhysicalTacticalTileId Origin,PhysicalTacticalTileId Target)
    {
        this.Owner=Owner;this.Unit=Unit;this.Origin=Origin;this.Target=Target;
    }
    // Factory avoids ambiguous target-typed tile constructors at old call sites.
    internal static SuefMilitaryMoveOrder AtPositions(CivilizationId owner,MilitaryUnitId unit,
        SuefMilitaryPosition origin,SuefMilitaryPosition target)
    {
        if(!origin.IsValid||!target.IsValid||origin.Parameters!=target.Parameters)
            throw new ArgumentException("Require same-topology qualified military endpoints.");
        return new SuefMilitaryMoveOrder(owner,unit,origin,target);
    }
    private SuefMilitaryMoveOrder(CivilizationId owner,MilitaryUnitId unit,SuefMilitaryPosition origin,SuefMilitaryPosition target)
    {Owner=owner;Unit=unit;OriginPosition=origin;TargetPosition=target;}
    internal void Deconstruct(out CivilizationId owner,out MilitaryUnitId unit,out PhysicalTacticalTileId origin,out PhysicalTacticalTileId target)
    {owner=Owner;unit=Unit;origin=Origin;target=Target;}
}
internal sealed record SuefMilitaryUnitDemand(MilitaryUnitId Unit,CivilizationId Owner,PhysicalTacticalTileId Node,
    StrategicCellId Province,CommodityId Item,ulong DemandMicro,SuefMilitaryRemotePosition? Remote=null);

// Trusted parameterized catalogue. No default game unit, balance, or worker conversion.
internal sealed class SuefMilitaryUnitPolicy
{
    internal IReadOnlyList<SuefMilitaryUnitDefinition> Definitions {get;}
    private readonly IReadOnlyDictionary<uint,SuefMilitaryUnitDefinition> _types;
    internal SuefCapitalDegradationResponse.Inertia? LossInertia {get;}
    internal uint? GroundEffortUnitsPerTurn {get;}
    internal bool HasTacticalProfiles {get;}
    internal int GroundCapacity {get;}
    internal bool SimultaneousGroundMovement {get;}
    internal bool SimultaneousCombat {get;}
    internal bool GroundRangeEnabled {get;}
    internal SuefMilitaryEnvironmentPolicy? Environment {get;}
    internal bool AdvanceAfterVictory {get;}
    internal SuefMilitaryCoastalTransportPolicy? CoastalTransport {get;}
    internal bool PersistentEmbarkation {get;}
    internal bool SurfaceNavalEnabled {get;}
    internal bool SubmarineEnabled {get;}
    internal bool AirEnabled {get;}
    internal SuefMilitaryDetectionPolicy? Detection {get;}
    internal bool MilitaryExploration {get;}
    internal SuefMilitarySupplyPolicy? Supply {get;}
    internal bool RetainTemporaryTransport {get;}
    internal bool MultiStepGround {get;}
    internal bool TemporalGroundContacts {get;}
    internal bool TemporalFixedDomains {get;}
    internal bool UnifiedTemporalMovement {get;}
    internal bool SingleCombatTarget {get;}
    internal bool PersistentConquest {get;}
    internal bool CaptureWorkers {get;}
    internal bool CaptureIndustry {get;}
    internal bool CaptureProductive {get;}
    internal bool CaptureGenerators {get;}
    internal bool CaptureEdges {get;}
    internal bool TerritorialTitles {get;}
    internal bool HostileBorderAccess {get;}
    internal bool SharedIndustrialThroughput {get;}
    internal bool GroundOperatingClock {get;}
    internal SuefMilitaryCombatPolicy? Combat {get;}
    internal SuefMilitaryUnitPolicy(IEnumerable<SuefMilitaryUnitDefinition> definitions,
        SuefCapitalDegradationResponse.Inertia? lossInertia=null,uint? groundEffortUnitsPerTurn=null,SuefMilitaryCombatPolicy? combat=null,int groundCapacity=1,bool simultaneousGroundMovement=false,bool simultaneousCombat=false,bool groundRangeEnabled=false,SuefMilitaryEnvironmentPolicy? environment=null,bool advanceAfterVictory=false,SuefMilitaryCoastalTransportPolicy? coastalTransport=null,bool persistentEmbarkation=false,bool surfaceNavalEnabled=false,bool submarineEnabled=false,bool airEnabled=false,SuefMilitaryDetectionPolicy? detection=null,bool militaryExploration=false,SuefMilitarySupplyPolicy? supply=null,bool retainTemporaryTransport=false,bool multiStepGround=false,bool temporalGroundContacts=false,bool temporalFixedDomains=false,bool unifiedTemporalMovement=false,bool singleCombatTarget=false,bool persistentConquest=false,bool captureWorkers=false,bool captureIndustry=false,bool captureProductive=false,bool captureGenerators=false,bool captureEdges=false,bool territorialTitles=false,bool hostileBorderAccess=false,bool sharedIndustrialThroughput=false,bool groundOperatingClock=false)
    {
        if(lossInertia is { } i && (i.Numerator==0UL || i.Denominator==0UL || i.Numerator>i.Denominator))
            throw new ArgumentException("Military loss inertia must be explicit, positive and bounded.");
        if(groundEffortUnitsPerTurn==0U)throw new ArgumentException("Explicit military movement speed must be positive.");
        GroundEffortUnitsPerTurn=groundEffortUnitsPerTurn;
        Combat=combat;
        LossInertia=lossInertia;
        ArgumentNullException.ThrowIfNull(definitions);
        var rows=definitions.ToArray();
        if(rows.Length==0 || rows.Any(d=>d is null || d.Id==0U || !SuefIndustrialFamilies.IsMilitary(d.Family) ||
            d.PriceMoneyMicro==0UL || d.RequiredIndustryMoneyMicro==0UL || d.TransportLoadMicro==0UL || d.Needs is null ||
            d.Needs.Count==0 || d.Needs.Any(n=>n is null || n.Item.Value is <1U or >21U || n.PerTurnMicro==0UL || n.LossWeight==0UL || (lossInertia is null && n.LossWeight!=1UL)) ||
            d.Needs.Select(n=>n.Item).Distinct().Count()!=d.Needs.Count) ||
            rows.Select(d=>d.Id).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique military definitions and explicit positive acquisition and maintenance parameters.");
        if(groundOperatingClock&&(!unifiedTemporalMovement||environment?.PhysicalGroundEffort!=true||lossInertia is null||
            rows.Any(d=>d.Needs.Any(n=>n.CausalUse is not (SuefMilitaryNeedUse.HumanNutrition or SuefMilitaryNeedUse.OperationalInput or SuefMilitaryNeedUse.PhysicalMaintenance))||
                d.Needs.Count(n=>n.CausalUse==SuefMilitaryNeedUse.OperationalInput)>1)))
            throw new ArgumentException("Ground operating clock requires explicit classified single-input physical itineraries.");
        GroundOperatingClock=groundOperatingClock;
        HasTacticalProfiles=rows.Any(d=>d.TacticalProfile is not null);
        if(HasTacticalProfiles && rows.Any(d=>d.TacticalProfile is null))
            throw new ArgumentException("An explicit tactical catalogue requires a profile for every type.");
        if(groundCapacity is <0 or >WarfareRuntimeState.MaxExperimentalGroundCapacity ||
            (groundCapacity!=1 && !HasTacticalProfiles) ||
            (groundCapacity==WarfareRuntimeState.UnboundedFriendlyCapacity && !unifiedTemporalMovement))
            throw new ArgumentException("Require explicit tactical catalogue for expanded capacity and unified movement for unbounded friendly concentration.");
        if(simultaneousGroundMovement && (!HasTacticalProfiles || !groundEffortUnitsPerTurn.HasValue))
            throw new ArgumentException("Simultaneous ground movement requires an explicit mobile catalogue.");
        if(simultaneousCombat && (!simultaneousGroundMovement || combat?.UseRuntimeDiplomacy!=true))
            throw new ArgumentException("Simultaneous combat requires simultaneous movement and canonical diplomacy.");
        if(groundRangeEnabled && !simultaneousCombat)
            throw new ArgumentException("Ground range requires simultaneous combat.");
        if(environment is not null && !groundRangeEnabled)
            throw new ArgumentException("Military environment requires verified ground range and simultaneous combat.");
        if(advanceAfterVictory && !simultaneousCombat)
            throw new ArgumentException("Post-combat advance requires simultaneous combat.");
        if(coastalTransport is not null && !simultaneousGroundMovement)
            throw new ArgumentException("Coastal transport requires simultaneous movement.");
        if(persistentEmbarkation && coastalTransport is null)
            throw new ArgumentException("Persistent embarkation requires coastal transport.");
        if(surfaceNavalEnabled && (!persistentEmbarkation || !groundRangeEnabled))
            throw new ArgumentException("Surface naval operations require persistent embarkation and simultaneous ranged combat.");
        if(submarineEnabled && !surfaceNavalEnabled)
            throw new ArgumentException("Submarines require surface naval operations.");
        if(airEnabled && !groundRangeEnabled)
            throw new ArgumentException("Air operations require simultaneous ranged combat.");
        if(detection is not null && (!groundRangeEnabled || detection.SubmergedDetectorTypes.Any(id=>
            !rows.Any(d=>d.Id==id && d.TacticalProfile is {Domain:SuefMilitaryDomain.SurfaceNaval or SuefMilitaryDomain.Submarine or SuefMilitaryDomain.Air}))))
            throw new ArgumentException("Detection requires ranged combat and explicit naval or air detector types.");
        if(militaryExploration && detection is null)
            throw new ArgumentException("Military exploration requires current military observation.");
        if(supply is not null && (lossInertia is null || !militaryExploration || (!persistentEmbarkation && !airEnabled)))
            throw new ArgumentException("Remote supply requires military maintenance, exploration and maritime or air operations.");
        if(retainTemporaryTransport && !surfaceNavalEnabled)
            throw new ArgumentException("Waiting transport requires persistent naval operations.");
        if(multiStepGround && (!simultaneousGroundMovement || environment?.ContinuousGroundCapital!=true))
            throw new ArgumentException("Multi-step ground itineraries require continuous travel and simultaneous movement.");
        if(temporalGroundContacts && !multiStepGround)
            throw new ArgumentException("Temporal contacts require multi-step ground movement.");
        if(temporalFixedDomains && (!temporalGroundContacts || (!surfaceNavalEnabled && !airEnabled)))
            throw new ArgumentException("Fixed-domain temporal routes require temporal contacts and naval or air operations.");
        if(unifiedTemporalMovement && !temporalGroundContacts)
            throw new ArgumentException("Unified temporal movement requires temporal route resolution.");
        if(singleCombatTarget && !simultaneousCombat)
            throw new ArgumentException("Single-target combat requires simultaneous combat.");
        if(persistentConquest && (!unifiedTemporalMovement || !militaryExploration || !simultaneousCombat))
            throw new ArgumentException("Persistent conquest requires verified temporal combat and discovery.");
        if(captureWorkers && !persistentConquest)throw new ArgumentException("Worker capture requires persistent conquest.");
        if(captureIndustry && !captureWorkers)throw new ArgumentException("Industrial capture requires worker conquest.");
        if(captureProductive && !captureIndustry)throw new ArgumentException("Productive capture requires industrial conquest.");
        if(captureGenerators && !captureProductive)throw new ArgumentException("Generator capture requires productive conquest.");
        if(captureEdges && !captureGenerators)throw new ArgumentException("Edge capture requires generator conquest.");
        if(territorialTitles && !captureEdges)throw new ArgumentException("Territorial titles require integrated conquest.");
        if(hostileBorderAccess && !territorialTitles)throw new ArgumentException("Hostile access requires territorial titles.");
        HostileBorderAccess=hostileBorderAccess;
        SharedIndustrialThroughput=sharedIndustrialThroughput;
        TerritorialTitles=territorialTitles;
        CaptureEdges=captureEdges;
        CaptureGenerators=captureGenerators;
        CaptureProductive=captureProductive;
        CaptureIndustry=captureIndustry;
        CaptureWorkers=captureWorkers;
        PersistentConquest=persistentConquest;
        SingleCombatTarget=singleCombatTarget;
        UnifiedTemporalMovement=unifiedTemporalMovement;
        TemporalFixedDomains=temporalFixedDomains;
        TemporalGroundContacts=temporalGroundContacts;
        MultiStepGround=multiStepGround;
        RetainTemporaryTransport=retainTemporaryTransport;
        Supply=supply;
        MilitaryExploration=militaryExploration;
        Detection=detection;
        AirEnabled=airEnabled;
        SubmarineEnabled=submarineEnabled;
        SurfaceNavalEnabled=surfaceNavalEnabled;
        PersistentEmbarkation=persistentEmbarkation;
        CoastalTransport=coastalTransport;
        AdvanceAfterVictory=advanceAfterVictory;
        Environment=environment;
        GroundRangeEnabled=groundRangeEnabled;
        SimultaneousCombat=simultaneousCombat;
        GroundCapacity=groundCapacity;
        SimultaneousGroundMovement=simultaneousGroundMovement;
        Definitions=Array.AsReadOnly(rows.OrderBy(d=>d.Id).Select(d=>d with {
            Needs=Array.AsReadOnly(d.Needs.OrderBy(n=>n.Item.Value).ToArray())}).ToArray());
        _types=Definitions.ToDictionary(d=>d.Id);
    }

    private SuefMilitaryUnitDefinition DefinitionFor(MilitaryUnitRuntimeState unit)
    {
        if(!_types.TryGetValue(unit.UnitType,out var type) || type.Family!=unit.Family)
            throw new InvalidOperationException("Military unit differs from configured catalogue.");
        return type;
    }

    internal SuefMilitaryTacticalProfile? ProfileFor(MilitaryUnitRuntimeState unit)=>DefinitionFor(unit).TacticalProfile;

    // Whole-unit payload, independent of propulsion, combat strength,
    // condition and per-turn consumable demand. Do not charge it again
    // for a self-propelled journey; capacity/admission consumers follow.
    internal ulong TransportLoadFor(MilitaryUnitRuntimeState unit)=>DefinitionFor(unit).TransportLoadMicro;

    internal uint GroundSpeedFor(MilitaryUnitRuntimeState unit)
    {
        if(GroundEffortUnitsPerTurn is not { } legacySpeed)
            throw new InvalidOperationException("Military ground movement disabled.");
        var profile=ProfileFor(unit);
        if(profile is null)return legacySpeed;
        if(profile.Domain!=SuefMilitaryDomain.Land || profile.Mobility==0U)
            throw new InvalidOperationException("Require mobile land profile for current ground movement.");
        return profile.Mobility;
    }

    internal bool CanEngage(MilitaryUnitRuntimeState attacker,MilitaryUnitRuntimeState target)
    {
        if(attacker.IsAir || target.IsAir)
        {
            if(!AirEnabled || attacker.IsEmbarked || attacker.IsSubmerged || target.IsSubmerged)return false;
            if((attacker.IsAtSea || target.IsAtSea) && !SurfaceNavalEnabled)return false;
            var targetDomain=target.IsAir?SuefMilitaryDomain.Air:target.IsAtSea?SuefMilitaryDomain.SurfaceNaval:SuefMilitaryDomain.Land;
            return (ProfileFor(attacker)!.EngageableDomains & targetDomain)!=0;
        }
        if(!SurfaceNavalEnabled)return !HasTacticalProfiles || ProfileFor(attacker)!.CanTargetDomain(ProfileFor(target)!);
        // A temporary transport is an unarmed surface target, not a land
        // combatant firing its passenger's weapon at sea.
        if(attacker.IsEmbarked || attacker.IsAtSea!=target.IsAtSea)return false;
        if(attacker.IsAtSea)
        {
            if(!attacker.IsPermanentNaval || (!target.IsEmbarked && !target.IsPermanentNaval) ||
                (!SubmarineEnabled && (attacker.IsSubmerged || target.IsSubmerged)))return false;
            var domain=target.IsSubmerged?SuefMilitaryDomain.Submarine:SuefMilitaryDomain.SurfaceNaval;
            return (ProfileFor(attacker)!.EngageableDomains & domain)!=0;
        }
        return ProfileFor(attacker)!.CanTargetDomain(ProfileFor(target)!);
    }

    internal bool CanParticipateInCombat(MilitaryUnitRuntimeState unit)
        =>unit.IsActiveSuefUnit && unit.Position is {IsValid:true} position &&
            (!position.River.HasValue||unit.IsAtSea&&!unit.IsAir) &&
            ((!unit.IsAtSea && WarfareRuntimeState.IsGroundFamily(unit.Family)) ||
                (SurfaceNavalEnabled && (unit.IsSurfaceWarship || unit.IsEmbarked || (SubmarineEnabled && unit.IsSubmerged))) ||
                (AirEnabled && unit.IsAir));

    internal bool CanAttackGroundAsset(MilitaryUnitRuntimeState unit)
        =>!HasTacticalProfiles || (ProfileFor(unit)!.EngageableDomains & SuefMilitaryDomain.Land)!=0;

    internal void Purchase(Session fork,WorldState opening,IReadOnlyList<SuefMilitaryPurchaseOrder> orders)
    {
        var capacities=orders.Select(o=>o.Owner).Distinct().ToDictionary(o=>o,o=>SuefMilitaryIndustry.Read(opening.Treasury,o));
        // Preflight the complete batch before reserving any cash or spawn slot.
        if(SharedIndustrialThroughput)SuefMilitaryIndustry.PlanOpeningThroughput(opening,_types,orders);
        foreach(var o in orders)
        {
            if(!_types.TryGetValue(o.Type,out var type) || !capacities[o.Owner].Any(c=>c.Node==o.Node &&
                c.Family==type.Family && c.SurvivingMoneyMicro>=type.RequiredIndustryMoneyMicro))
                throw new InvalidOperationException("Require matching commissioned opening military industrial capacity.");
            bool submerged=SubmarineEnabled && type.Family==SuefIndustrialFamily.Naval &&
                type.TacticalProfile?.Domain==SuefMilitaryDomain.Submarine;
            bool naval=submerged || (SurfaceNavalEnabled && type.Family==SuefIndustrialFamily.Naval &&
                type.TacticalProfile?.Domain==SuefMilitaryDomain.SurfaceNaval);
            bool air=AirEnabled && type.Family==SuefIndustrialFamily.Aeronautics && type.TacticalProfile?.Domain==SuefMilitaryDomain.Air;
            if(!naval && !air && type.TacticalProfile is { } profile && (profile.Domain!=SuefMilitaryDomain.Land ||
                type.Family is not (SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand)))
                throw new InvalidOperationException("Explicit non-ground deployment awaits verified domain placement.");
            fork.ApplyVerifiedMilitaryPurchase(o.Owner,o.Node,o.Province,type.Id,type.Family,type.PriceMoneyMicro,GroundCapacity,naval,submerged,air);
        }
    }

    // Opening unit demand retains one physical destination and exactly one
    // administrative province even when the tile belongs to multiple boards.
    // The same immutable opening rows drive native demand and receipt attribution.
    private SuefMilitaryTimedPosition TimedPosition(MilitaryUnitRuntimeState u)=>new(u.SupplyTile,u.StrategicCellId,
        Supply?.TemporalSupply==true && (u.IsAir || u.IsAtSea)?new SuefMilitaryRemotePosition(u.Position!.Value,u.IsAir):null);

    internal IReadOnlyList<SuefMilitaryUnitDemand> Project(WorldState opening)
    {
        var active=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToArray();
        if(active.GroupBy(u=>u.Position).Any(g=>!WarfareRuntimeState.ValidTacticalSlot(g,GroundCapacity)))
            throw new InvalidOperationException("Opening military occupancy differs from configured capacity.");
        if((!PersistentEmbarkation && active.Any(u=>u.IsEmbarked)) ||
            (!SurfaceNavalEnabled && active.Any(u=>u.IsSurfaceWarship)) ||
            (!SubmarineEnabled && active.Any(u=>u.IsSubmerged)) || (!AirEnabled && active.Any(u=>u.IsAir)))
            throw new InvalidOperationException("Embarked units require the persistent maritime policy.");
        return Array.AsReadOnly(active.SelectMany(u=>
        {
            var type=DefinitionFor(u);
            return type.Needs.Select(n=>new SuefMilitaryUnitDemand(u.Id,u.Owner,u.SupplyTile,
                u.StrategicCellId,n.Item,n.PerTurnMicro,TimedPosition(u).Remote));
        }).ToArray());
    }

    // Same timing law for all physical terrestrial movement paths.
    // Load increases channel effort through the existing quartic law.
    internal ulong GroundDurationForUnit(MilitaryUnitRuntimeState unit,PhysicalTacticalEdgeId edge,int legacyEffort,
        uint speed,ulong capital,SuefBoundNaturalLogistics? provider,ulong laggedSurchargeHalfMicro=0UL)
    {
        if(provider?.Policy.RiverLoadCongestion==true)
        {
            if(Environment?.PhysicalGroundEffort!=true||!ReferenceEquals(provider.MilitaryUnits,this))
                throw new InvalidOperationException("Loaded movement requires its bound physical provider.");
            return Environment.PhysicalDurationMicro(
                provider.MilitaryLoadedGroundEffortMicro(edge,TransportLoadFor(unit),capital,laggedSurchargeHalfMicro),speed,capital);
        }
        return GroundDurationMicro(edge,legacyEffort,speed,capital,provider);
    }

    internal ulong GroundDurationMicro(PhysicalTacticalEdgeId edge,int legacyEffort,uint speed,ulong capital,
        SuefBoundNaturalLogistics? provider)
    {
        if(Environment?.PhysicalGroundEffort==true)
        {
            if(provider is null||!ReferenceEquals(provider.MilitaryUnits,this))
                throw new InvalidOperationException("Physical movement requires its bound natural provider.");
            return Environment.PhysicalDurationMicro(provider.MilitaryPhysicalEffortMicro(edge),speed,capital);
        }
        return Environment?.DurationMicro(legacyEffort,speed,capital)??new SuefPhysicalCalendarPolicy(speed).DurationMicro(legacyEffort);
    }

    // Each order is one completed crossing during the opening cycle.
    // Transit stays attributed to the origin, as in the civilian calendar;
    // integer remainder goes to the arrival tile, conserving every basket.
    internal IReadOnlyList<SuefMilitaryUnitDemand> Move(Session fork,WorldState opening,
        IReadOnlyList<SuefMilitaryMoveOrder> orders,out IReadOnlyList<SuefMilitaryMovementContact> contacts,
        out IReadOnlyList<MilitaryUnitRuntimeState> deferredAdvances,SuefBoundNaturalLogistics? provider=null,List<SuefMilitaryGroundTraversal>? groundTraversals=null,
        SuefAquaticResourceScope.Shared.Checkpoint? priorHistory=null,List<SuefMilitaryCoastalTraversal>? coastalTraversals=null,
        List<SuefMilitaryNauticalTraversal>? nauticalTraversals=null,SuefFirstEconomicPublication? previous=null)
    {
        bool qualified=orders.Any(o=>o?.IsQualified==true)||opening.Warfare.Units.Any(SuefMilitaryPositionEncoding.RequiresQualifiedFormat);
        if(qualified&&(provider?.Policy.RiverLoadCongestion!=true||Supply?.TemporalSupply!=true||
            !UnifiedTemporalMovement||!TemporalFixedDomains||!SurfaceNavalEnabled||!PersistentEmbarkation))
            throw new InvalidOperationException("Qualified river movement requires the integrated publication contract.");
        var groundHistory=provider?.Policy.RiverLoadCongestion==true?priorHistory?.ReadSurcharges():null;
        contacts=Array.Empty<SuefMilitaryMovementContact>();
        deferredAdvances=Array.Empty<MilitaryUnitRuntimeState>();
        bool carry=provider?.Policy.RiverLoadCongestion==true&&UnifiedTemporalMovement;
        if(GroundOperatingClock&&!carry)
            throw new InvalidOperationException("Ground operating clock requires native continuous physical movement.");
        bool coastalCarry=carry&&PersistentEmbarkation&&TemporalFixedDomains;
        var pending=opening.Warfare.Units.Where(u=>u.PendingPositionTravel is not null).ToArray();
        if(pending.Length!=0&&!carry)throw new InvalidOperationException("Carried military journey requires its continuous temporal policy.");
        if(pending.Length!=0)
        {
            if(orders.Any(o=>o is null||pending.Any(u=>u.Id==o.Unit)))
                throw new InvalidOperationException("Unit already has a carried ground journey.");
            if(!coastalCarry&&HasAmphibiousTransition(fork,opening,orders))
                throw new InvalidOperationException("Amphibious transition batches cannot yet mix with carried ground journeys.");
            orders=orders.Concat(pending.Select(u=>SuefMilitaryMoveOrder.AtPositions(u.Owner,u.Id,
                u.Position!.Value,u.PendingPositionTravel!.Target))).ToArray();
        }
        if(orders.Count==0)return Project(opening);
        if(!GroundEffortUnitsPerTurn.HasValue)
            throw new InvalidOperationException("Military ground movement disabled.");
        if(orders.Any(o=>o is null))throw new ArgumentException("Null military move.");
        bool multi=orders.Select(o=>o.Unit).Distinct().Count()!=orders.Count;
        // Domain-preserving orders use the same clock whether there are one
        // or many legs. The physical policy also schedules single-hop coastal
        // transitions on this clock; legacy transition batches are unchanged.
        if(qualified||UnifiedTemporalMovement && (coastalCarry || multi || !HasAmphibiousTransition(fork,opening,orders)))
            return MoveTemporalGroundItineraries(fork,opening,orders,out contacts,out deferredAdvances,provider,groundTraversals,groundHistory,coastalTraversals,nauticalTraversals,previous);
        if(MultiStepGround && multi)
            return TemporalGroundContacts?MoveTemporalGroundItineraries(fork,opening,orders,out contacts,out deferredAdvances,provider,groundTraversals,groundHistory,coastalTraversals,nauticalTraversals,previous):
                MoveUnopposedGroundItinerary(fork,opening,orders,provider,groundTraversals,groundHistory);
        if(orders.Select(o=>o.Unit).Distinct().Count()!=orders.Count ||
            (!SimultaneousGroundMovement && GroundCapacity==1 && orders.Select(o=>o.Target).Distinct().Count()!=orders.Count))
            throw new ArgumentException("Require one move per unit and distinct targets.");
        var units=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToDictionary(u=>u.Id);
        if(SimultaneousGroundMovement)
        {
            var previews=new Dictionary<MilitaryUnitId,(MilitaryUnitRuntimeState Unit,ulong Duration)>();
            var capital=Environment is null?null:SuefMilitaryEnvironmentPolicy.OwnGroundCapital(opening);
            var coastal=new HashSet<MilitaryUnitId>();
            var maritime=new HashSet<MilitaryUnitId>();
            var airborne=new HashSet<MilitaryUnitId>();
            var arrivals=orders.ToLookup(o=>o.Target);
            var occupied=fork.Current.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToLookup(u=>u.TacticalTile!.Value);
            var knownEdges=new Dictionary<CivilizationId,Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),PhysicalTacticalEdgeId>>();
            foreach(var o in orders)
            {
                if(!units.TryGetValue(o.Unit,out var unit) || unit.Owner!=o.Owner || unit.TacticalTile!=o.Origin)
                    throw new InvalidOperationException("Require an opening military unit.");
                uint speed=(unit.IsPermanentNaval && SurfaceNavalEnabled) || (unit.IsAir && AirEnabled)
                    ?ProfileFor(unit)!.Mobility:GroundSpeedFor(unit);
                if(speed==0U)throw new InvalidOperationException("Require mobile military unit.");
                if(unit.IsAir && AirEnabled)
                {
                    var flight=fork.PreviewVerifiedMilitaryAirStep(o.Owner,o.Unit,o.Origin,o.Target);
                    previews.Add(o.Unit,(flight,new SuefPhysicalCalendarPolicy(speed).DurationMicro(1)));
                    airborne.Add(o.Unit);
                    continue;
                }
                if(CoastalTransport is { } sea)
                {
                    if(PersistentEmbarkation && (unit.IsAtSea || fork.IsKnownMilitaryOcean(o.Owner,o.Target)))
                    {
                        bool openSea=SurfaceNavalEnabled && unit.IsAtSea && fork.IsKnownMilitaryOcean(o.Owner,o.Target);
                        if(!openSea && (occupied[o.Target].Any(u=>!u.IsSubmerged && !u.IsAir && u.Owner!=o.Owner) ||
                            arrivals[o.Target].Any(a=>a.Owner!=o.Owner && (!units.TryGetValue(a.Unit,out var arriving) || (!arriving.IsSubmerged && !arriving.IsAir)))))
                            throw new InvalidOperationException("Opposed embarkation or landing awaits amphibious assault rules.");
                        var stepAtSea=fork.PreviewVerifiedMilitaryMaritimeStep(o.Owner,o.Unit,o.Origin,o.Target,RetainTemporaryTransport);
                        previews.Add(o.Unit,(stepAtSea.Moved,unit.IsPermanentNaval
                            ?new SuefPhysicalCalendarPolicy(speed).DurationMicro(1):sea.DurationMicro(stepAtSea.PortCapital)));
                        maritime.Add(o.Unit);
                        continue;
                    }
                    if(!knownEdges.TryGetValue(o.Owner,out var known))
                    {
                        known=fork.KnownLand(o.Owner).Crossings.SelectMany(c=>new[]{(From:c.A,To:c.B,c.Edge),(From:c.B,To:c.A,c.Edge)})
                            .ToDictionary(c=>(c.From,c.To),c=>c.Edge);
                        knownEdges.Add(o.Owner,known);
                    }
                    if(!known.ContainsKey((o.Origin,o.Target)))
                    {
                        if(SurfaceNavalEnabled)throw new InvalidOperationException("Naval mode requires physical embarkation and landing steps.");
                        // No opposed landing or enemy convergence through
                        // this initial completed-hop abstraction.
                        if(occupied[o.Target].Any(u=>u.Owner!=o.Owner) || arrivals[o.Target].Any(a=>a.Owner!=o.Owner))
                            throw new InvalidOperationException("Opposed coastal landing awaits naval interception and assault rules.");
                        var crossing=fork.PreviewVerifiedMilitaryCoastalMove(o.Owner,o.Unit,o.Origin,o.Target);
                        previews.Add(o.Unit,(crossing.Moved,sea.DurationMicro(crossing.PortCapital)));
                        coastal.Add(o.Unit);
                        continue;
                    }
                }
                var step=fork.PreviewVerifiedMilitaryMove(o.Owner,o.Unit,o.Origin,o.Target,includeLegacyEffort:Environment?.PhysicalGroundEffort!=true);
                ulong duration;
                if(Environment is { } environment && capital is not null)
                {
                    if(!knownEdges.TryGetValue(o.Owner,out var crossings))
                    {
                        crossings=fork.KnownLand(o.Owner).Crossings.SelectMany(c=>new[]{(From:c.A,To:c.B,c.Edge),(From:c.B,To:c.A,c.Edge)})
                            .ToDictionary(c=>(c.From,c.To),c=>c.Edge);
                        knownEdges.Add(o.Owner,crossings);
                    }
                    var edge=crossings[(o.Origin,o.Target)];
                    duration=GroundDurationForUnit(unit,edge,step.Effort,speed,capital.GetValueOrDefault(new(o.Owner,null,edge,null)),provider,GroundSurcharge(groundHistory,edge));
                }
                else duration=new SuefPhysicalCalendarPolicy(speed).DurationMicro(step.Effort);
                if(duration>1_000_000UL)throw new InvalidOperationException("Cross-cycle military travel not yet admitted.");
                previews.Add(o.Unit,(step.Moved,duration));
            }
            var result=SuefSimultaneousGroundMovement.Resolve(fork.Current.Warfare.Units,orders,GroundCapacity,opening.Diplomacy);
            contacts=maritime.Count==0?result.Contacts:Array.AsReadOnly(result.Contacts
                .Where(c=>(!maritime.Contains(c.First) && !maritime.Contains(c.Second)) ||
                    (SurfaceNavalEnabled && units.TryGetValue(c.First,out var a) && units.TryGetValue(c.Second,out var b) &&
                        a.IsAtSea && b.IsAtSea)).ToArray());
            if(AdvanceAfterVictory && contacts.Count!=0)
            {
                var accepted=result.Accepted.ToHashSet();
                var engaged=contacts.SelectMany(c=>new[]{c.First,c.Second}).ToHashSet();
                deferredAdvances=Array.AsReadOnly(previews.Where(p=>!accepted.Contains(p.Key) && engaged.Contains(p.Key) && !coastal.Contains(p.Key) && !maritime.Contains(p.Key) && !airborne.Contains(p.Key))
                    .OrderBy(p=>p.Key.Value).Select(p=>p.Value.Unit).ToArray());
            }
            fork.PublishVerifiedMilitaryMoves(result.Accepted.Select(id=>previews[id].Unit).ToArray(),GroundCapacity,coastal,maritime,airborne,RetainTemporaryTransport);
            if(groundTraversals is not null)
                foreach(var o in orders.Where(o=>result.Accepted.Contains(o.Unit)&&!coastal.Contains(o.Unit)&&!maritime.Contains(o.Unit)&&!airborne.Contains(o.Unit)).OrderBy(o=>o.Unit.Value))
                    groundTraversals.Add(new(o.Unit,o.Owner,knownEdges[o.Owner][(o.Origin,o.Target)],TransportLoadFor(units[o.Unit])));
            if(coastalTraversals is not null)
                foreach(var o in orders.Where(o=>result.Accepted.Contains(o.Unit)&&maritime.Contains(o.Unit)).OrderBy(o=>o.Unit.Value))
                {
                    var before=units[o.Unit];var after=previews[o.Unit].Unit;
                    if(before.IsAtSea==after.IsAtSea)continue;
                    bool embarking=after.IsAtSea;
                    var land=embarking?o.Origin:o.Target;
                    var water=embarking?o.Target:o.Origin;
                    coastalTraversals.Add(new(o.Unit,o.Owner,new(land.FineStrategicCellId,
                        FoundationAquaticLocation.Sea(water.FineStrategicCellId)),TransportLoadFor(before),embarking));
                }
            return AttributeMoves(opening,result.Accepted.ToDictionary(id=>id,id=>previews[id]));
        }
        // Reserve all arrivals against the post-purchase opening positions.
        // No departure frees a slot until next cycle. This preserves the
        // conservative movement contract and removes order-dependent admission.
        var reserved=fork.Current.Warfare.Units.Where(u=>u.IsActiveSuefUnit)
            .GroupBy(u=>u.TacticalTile!.Value).ToDictionary(g=>g.Key,g=>g.ToList());
        var moved=new Dictionary<MilitaryUnitId,(MilitaryUnitRuntimeState Unit,ulong Duration)>();
        foreach(var o in orders)
        {
            if(!units.TryGetValue(o.Unit,out var unit) || unit.Owner!=o.Owner || unit.TacticalTile!=o.Origin ||
                o.Target==o.Origin)
                throw new InvalidOperationException("Require an opening unit and distinct destination.");
            if(!reserved.TryGetValue(o.Target,out var slot))reserved.Add(o.Target,slot=new());
            if(!WarfareRuntimeState.CanAdmitTacticalSlot(slot,o.Owner,unit.Family,GroundCapacity))
                throw new InvalidOperationException("Opening destination lacks compatible capacity.");
            slot.Add(unit);
        }
        foreach(var o in orders)
        {
            var unit=units[o.Unit];
            uint speed=GroundSpeedFor(unit);
            var step=fork.ApplyVerifiedMilitaryMove(o.Owner,o.Unit,o.Origin,o.Target,GroundCapacity);
            ulong duration=new SuefPhysicalCalendarPolicy(speed).DurationMicro(step.Effort);
            if(duration>1_000_000UL)throw new InvalidOperationException("Cross-cycle military travel not yet admitted.");
            moved.Add(o.Unit,(step.Moved,duration));
        }
        return AttributeMoves(opening,moved);
    }

    private static FoundationAquaticBankAccess CoastalAccess(SuefMilitaryMoveOrder order,bool embarking)
        =>new((embarking?order.Origin:order.Target).FineStrategicCellId,
            FoundationAquaticLocation.Sea((embarking?order.Target:order.Origin).FineStrategicCellId));

    private static ulong GroundSurcharge(IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? history,
        PhysicalTacticalEdgeId edge)=>history?.GetValueOrDefault(new(FoundationLogisticsResourceKind.GroundCrossing,edge.FineStrategicEdgeId.Value)).Forward??0UL;

    private bool HasAmphibiousTransition(Session fork,WorldState opening,IReadOnlyList<SuefMilitaryMoveOrder> orders)
    {
        if(!PersistentEmbarkation)return false;
        var units=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToDictionary(u=>u.Id);
        return orders.Any(o=>units.TryGetValue(o.Unit,out var u) && u.Owner==o.Owner &&
            WarfareRuntimeState.IsGroundFamily(u.Family) &&
            u.IsAtSea!=fork.IsKnownMilitaryOcean(o.Owner,o.Target));
    }

    private IReadOnlyList<SuefMilitaryUnitDemand> MoveTemporalGroundItineraries(Session fork,WorldState opening,
        IReadOnlyList<SuefMilitaryMoveOrder> orders,out IReadOnlyList<SuefMilitaryMovementContact> contacts,
        out IReadOnlyList<MilitaryUnitRuntimeState> deferredAdvances,SuefBoundNaturalLogistics? provider,List<SuefMilitaryGroundTraversal>? groundTraversals,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? groundHistory,
        List<SuefMilitaryCoastalTraversal>? coastalTraversals,List<SuefMilitaryNauticalTraversal>? nauticalTraversals,
        SuefFirstEconomicPublication? previous)
    {
        deferredAdvances=Array.Empty<MilitaryUnitRuntimeState>();
        var units=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToDictionary(u=>u.Id);
        var capital=SuefMilitaryEnvironmentPolicy.OwnGroundCapital(opening);
        var edges=new Dictionary<CivilizationId,Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),PhysicalTacticalEdgeId>>();
        bool carry=provider?.Policy.RiverLoadCongestion==true&&UnifiedTemporalMovement;
        var legs=new List<SuefTimedPositionLeg>();
        var operatingLimits=GroundOperatingClock?new Dictionary<MilitaryUnitId,ulong>():null;
        void Add(SuefMilitaryMoveOrder o,ulong duration,MilitaryUnitRuntimeState? arrival=null)
            =>legs.Add(new(new(o.Owner,o.Unit,o.OriginPosition,o.TargetPosition),duration,arrival));
        bool coastalCarry=carry&&PersistentEmbarkation&&TemporalFixedDomains;
        bool hasCoastal=coastalCarry&&HasAmphibiousTransition(fork,opening,orders.Where(o=>!o.IsQualified).ToArray());
        var coastCapital=hasCoastal?capital.GroupBy(p=>p.Key.Edge!.Value)
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,p)=>checked(sum+p.Value))):null;
        var occupied=fork.Current.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToLookup(u=>u.Position!.Value);
        var incoming=orders.ToLookup(o=>o.TargetPosition);
        bool Opposed(SuefMilitaryMoveOrder first,MilitaryUnitRuntimeState unit)=>
            occupied[first.TargetPosition].Any(u=>!u.IsSubmerged&&!u.IsAir&&u.Owner!=unit.Owner)||
            incoming[first.TargetPosition].Any(o=>o.Owner!=unit.Owner&&
                (!units.TryGetValue(o.Unit,out var v)||(!v.IsSubmerged&&!v.IsAir)));
        SuefMilitaryRiverBankTransfer RiverBank(SuefMilitaryMoveOrder o)
            =>provider!.PreviewMilitaryRiverBank(fork,o,groundHistory);
        bool Navigating(SuefMilitaryMoveOrder o,MilitaryUnitRuntimeState unit)=>unit.IsAtSea&&
            (o.TargetPosition.River.HasValue||
             o.TargetPosition.Tile is { } target&&fork.IsKnownMilitaryOcean(unit.Owner,target));
        var nauticalQuotes=new Dictionary<MilitaryUnitId,SuefNauticalLeg>();
        MilitaryUnitRuntimeState QualifiedArrival(SuefMilitaryMoveOrder o,MilitaryUnitRuntimeState unit)
            =>Navigating(o,unit)?provider!.PreviewMilitaryNauticalStep(fork,o,groundHistory).Arrival:RiverBank(o).Arrival;
        foreach(var route in orders.GroupBy(o=>o.Unit).OrderBy(g=>g.Key.Value))
        {
            if(!units.TryGetValue(route.Key,out var unit))
                throw new InvalidOperationException("Temporal itineraries require opening units.");
            var first=route.First();
            if(operatingLimits is not null&&!unit.IsAir&&!unit.IsAtSea&&WarfareRuntimeState.IsGroundFamily(unit.Family)&&
                !route.Any(o=>o.IsQualified)&&!fork.IsKnownMilitaryOcean(unit.Owner,first.Target)&&
                DefinitionFor(unit).Needs.Any(n=>n.CausalUse==SuefMilitaryNeedUse.OperationalInput))
            {
                // Only opening accepted receipts, never the current market.
                if(previous is null||previous.State.Revision!=opening.Revision)
                    throw new InvalidOperationException("Require preceding accepted operating receipt.");
                var reading=previous.ReadMilitaryOperatingReceipts(unit.Owner,unit.Id)??
                    throw new InvalidOperationException("Missing classified opening operating receipt.");
                operatingLimits.Add(unit.Id,reading.Inputs.Single().Limit(SuefMilitaryPresenceCalendar.Whole));
            }
            if(route.Any(o=>o.IsQualified))
            {
                // Bank and longitudinal navigation share the same temporal
                // scheduler. This first native navigation scope is one leg
                // per unit; simultaneous independent routes remain enabled.
                if(route.Count()!=1||!first.IsQualified||first.Owner!=unit.Owner||first.OriginPosition!=unit.Position)
                    throw new InvalidOperationException("Require one verified qualified movement leg.");
                bool continuing=unit.PendingPositionTravel is not null;
                if(Navigating(first,unit))
                {
                    if(nauticalTraversals is null)throw new InvalidOperationException("Missing actual nautical traversal ledger.");
                    try
                    {
                        var preview=provider!.PreviewMilitaryNauticalStep(fork,first,groundHistory);
                        nauticalQuotes.Add(unit.Id,preview.Leg);
                        Add(first,unit.PendingPositionTravel?.RemainingMicro??preview.Leg.DurationMicro);
                    }
                    catch(InvalidOperationException) when(continuing){continue;}
                    continue;
                }
                if(Opposed(first,unit))
                {
                    if(continuing)continue;
                    throw new InvalidOperationException("Opposed river transfer awaits amphibious assault rules.");
                }
                SuefMilitaryRiverBankTransfer bank;
                try{bank=RiverBank(first);}
                catch(InvalidOperationException) when(continuing){continue;}
                Add(first,unit.PendingPositionTravel?.RemainingMicro??bank.DurationMicro,bank.Arrival);
                continue;
            }
            if(hasCoastal&&WarfareRuntimeState.IsGroundFamily(unit.Family)&&
                unit.IsAtSea!=fork.IsKnownMilitaryOcean(unit.Owner,first.Target))
            {
                if(route.Count()!=1||first.Owner!=unit.Owner||first.Origin!=unit.TacticalTile)
                    throw new InvalidOperationException("Coastal transitions remain single-hop orders.");
                bool continuing=unit.PendingGroundTravel is not null;
                if(Opposed(first,unit))
                {
                    if(continuing)continue;
                    throw new InvalidOperationException("Opposed embarkation or landing awaits amphibious assault rules.");
                }
                (ulong PortCapital,MilitaryUnitRuntimeState Moved) preview;
                try
                {
                    preview=fork.PreviewVerifiedMilitaryMaritimeStep(first.Owner,first.Unit,first.Origin,first.Target,RetainTemporaryTransport);
                    _=CoastalTransport!.DurationMicro(preview.PortCapital);
                }
                catch(InvalidOperationException) when(continuing)
                {
                    // A destroyed launch port or intercepted waiting vessel
                    // cannot create an arrival. Cancel invalid carried access.
                    continue;
                }
                var access=CoastalAccess(first,preview.Moved.IsAtSea);
                var profile=provider!.MilitaryCoastalProfile(access,coastCapital!);
                ulong surcharge=groundHistory?.GetValueOrDefault(profile.Resource).Forward??0UL;
                ulong duration=unit.PendingGroundTravel?.RemainingMicro??
                    CoastalTransport!.LoadedDurationMicro(preview.PortCapital,profile,TransportLoadFor(unit),surcharge);
                Add(first,duration,preview.Moved);
                continue;
            }
            bool air=TemporalFixedDomains && AirEnabled && unit.IsAir;
            bool sea=TemporalFixedDomains && SurfaceNavalEnabled && unit.IsAtSea;
            if(!air && !sea && (unit.IsAtSea || unit.IsAir || !WarfareRuntimeState.IsGroundFamily(unit.Family)))
                throw new InvalidOperationException("Require enabled fixed-domain itinerary.");
            Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),PhysicalTacticalEdgeId>? known=null;
            if(!air && !sea && !edges.TryGetValue(unit.Owner,out known))
            {
                known=fork.KnownLand(unit.Owner).Crossings.SelectMany(c=>new[]{(From:c.A,To:c.B,c.Edge),(From:c.B,To:c.A,c.Edge)})
                    .ToDictionary(c=>(c.From,c.To),c=>c.Edge);
                edges.Add(unit.Owner,known);
            }
            var at=unit.TacticalTile!.Value;
            uint speed=air || (sea && unit.IsPermanentNaval)?ProfileFor(unit)!.Mobility:GroundSpeedFor(unit);
            if(speed==0U)throw new InvalidOperationException("Require mobile unit.");
            ulong elapsed=0;
            foreach(var order in route)
            {
                if(order.Owner!=unit.Owner || order.Origin!=at || order.Target==at)
                    throw new InvalidOperationException("Require continuous opening-known itinerary.");
                ulong duration;
                if(air || sea)
                {
                    if(!(air?fork.IsKnownMilitaryAirCrossing(unit.Owner,at,order.Target):
                        fork.IsKnownMilitarySeaCrossing(unit.Owner,at,order.Target)))
                        throw new InvalidOperationException("Require known adjacent crossing within the fixed domain.");
                    duration=unit.IsEmbarked?CoastalTransport!.DurationMicro(unit.Embarkation!.LaunchCapitalMicro):
                        new SuefPhysicalCalendarPolicy(speed).DurationMicro(1);
                }
                else
                {
                    if(!known!.TryGetValue((at,order.Target),out var edge))
                        throw new InvalidOperationException("Require known land crossing; domain transitions remain separate.");
                    int effort=Environment!.PhysicalGroundEffort?0:fork.KnownMilitaryGroundEffort(unit.Owner,at,order.Target);
                    duration=unit.PendingGroundTravel is { } pending?pending.RemainingMicro:
                        GroundDurationForUnit(unit,edge,effort,speed,capital.GetValueOrDefault(new(unit.Owner,null,edge,null)),provider,GroundSurcharge(groundHistory,edge));
                }
                if(elapsed>=SuefMilitaryPresenceCalendar.Whole||
                    (duration>SuefMilitaryPresenceCalendar.Whole-elapsed&&(!carry||air||sea)))
                    throw new InvalidOperationException("Military itinerary exceeds the turn; only the last ground leg may carry.");
                Add(order,duration);elapsed=checked(elapsed+duration);at=order.Target;
            }
        }
        var positioned=fork.Current.Warfare.Units.Where(u=>u.IsActiveSuefUnit)
            .Select(u=>new SuefPositionedMilitaryUnit(u,u.Position!.Value)).ToArray();
        var carried=positioned.Where(u=>u.Unit.PendingPositionTravel is not null)
            .ToDictionary(u=>u.Unit.Id,u=>u.Unit.PendingPositionTravel!);
        var resolved=SuefTemporalGroundMovement.ResolvePositions(positioned,legs,GroundCapacity,opening.Diplomacy,
            TemporalFixedDomains,carry,carryNautical:coastalCarry,carried:carried,operatingTimeLimits:operatingLimits);
        contacts=resolved.Contacts;
        var arrivals=new Dictionary<MilitaryUnitId,List<SuefMilitaryTimedArrival>>();
        foreach(var batch in resolved.Arrivals)
        {
            var airIds=new HashSet<MilitaryUnitId>();var seaIds=new HashSet<MilitaryUnitId>();
            var moved=batch.Legs.Select(l=>
            {
                var o=l.Order;var u=units[o.Unit];
                if(o.Origin.River.HasValue||o.Target.River.HasValue)
                    return QualifiedArrival(SuefMilitaryMoveOrder.AtPositions(o.Owner,o.Unit,o.Origin,o.Target),u);
                var origin=o.Origin.Tile!.Value;var target=o.Target.Tile!.Value;
                if(u.IsAir){airIds.Add(o.Unit);return fork.PreviewVerifiedMilitaryAirStep(o.Owner,o.Unit,origin,target);}
                if(u.IsAtSea||l.CoastalArrival is not null){seaIds.Add(o.Unit);return fork.PreviewVerifiedMilitaryMaritimeStep(o.Owner,o.Unit,origin,target,RetainTemporaryTransport).Moved;}
                return fork.PreviewVerifiedMilitaryMove(o.Owner,o.Unit,origin,target,includeLegacyEffort:Environment?.PhysicalGroundEffort!=true).Moved;
            }).ToArray();
            fork.PublishVerifiedMilitaryMoves(moved,GroundCapacity,maritimeMoves:seaIds,airMoves:airIds,retainTransport:RetainTemporaryTransport,
                qualifiedPreview:(before,after)=>QualifiedArrival(SuefMilitaryMoveOrder.AtPositions(before.Owner,before.Id,before.Position!.Value,after.Position!.Value),before));
            if(groundTraversals is not null)
                foreach(var leg in batch.Legs.Where(l=>l.CoastalArrival is null&&!units[l.Order.Unit].IsAtSea&&!units[l.Order.Unit].IsAir))
                {
                    var o=leg.Order;
                    groundTraversals.Add(new(o.Unit,o.Owner,edges[o.Owner][(o.Origin.Tile!.Value,o.Target.Tile!.Value)],TransportLoadFor(units[o.Unit])));
                }
            if(nauticalTraversals is not null)
                foreach(var leg in batch.Legs.Where(l=>nauticalQuotes.ContainsKey(l.Order.Unit)))
                {
                    var o=leg.Order;var quote=nauticalQuotes[o.Unit];
                    foreach(var half in quote.RiverHalves)
                        nauticalTraversals.Add(new(o.Unit,o.Owner,quote.From,quote.To,half.Profile.Resource,
                            half.Downstream,TransportLoadFor(units[o.Unit])));
                }
            if(coastalTraversals is not null)
                foreach(var leg in batch.Legs.Where(l=>l.CoastalArrival is not null))
                {
                    var o=leg.Order;bool embarking=leg.CoastalArrival!.IsAtSea;
                    var access=o.Origin.River.HasValue||o.Target.River.HasValue
                        ?new FoundationAquaticBankAccess((embarking?o.Origin.Tile:o.Target.Tile)!.Value.FineStrategicCellId,
                            FoundationAquaticLocation.River((embarking?o.Target.River:o.Origin.River)!.Value.FineStrategicEdgeId))
                        :CoastalAccess(new SuefMilitaryMoveOrder(o.Owner,o.Unit,o.Origin.Tile!.Value,o.Target.Tile!.Value),embarking);
                    coastalTraversals.Add(new(o.Unit,o.Owner,access,TransportLoadFor(units[o.Unit]),embarking));
                }
            for(int i=0;i<moved.Length;i++)
            {
                var u=moved[i];
                if(!arrivals.TryGetValue(u.Id,out var history))arrivals.Add(u.Id,history=new());
                history.Add(new(TimedPosition(u),batch.Legs[i].DurationMicro));
            }
        }
        if(carry)fork.PublishVerifiedMilitaryPositionTravel(resolved.Pending,allowCoastal:coastalCarry,retainTransport:RetainTemporaryTransport,
            verifyQualified:(u,p)=>{_=QualifiedArrival(SuefMilitaryMoveOrder.AtPositions(u.Owner,u.Id,u.Position!.Value,p.Target),u);});
        // Only a leg whose arrival was actually reached and contested can
        // be resumed at close after victory. Reverse crossings interrupted
        // in flight cannot gain a free completed crossing.
        if(UnifiedTemporalMovement && AdvanceAfterVictory)
            deferredAdvances=Array.AsReadOnly(resolved.ContestedArrivals
                .Where(o=>!units[o.Unit].IsAtSea && !units[o.Unit].IsAir && o.Origin.Tile.HasValue && o.Target.Tile.HasValue)
                .Select(o=>fork.PreviewVerifiedMilitaryMove(o.Owner,o.Unit,o.Origin.Tile!.Value,o.Target.Tile!.Value,includeLegacyEffort:Environment?.PhysicalGroundEffort!=true).Moved).ToArray());
        var timelines=arrivals.ToDictionary(p=>p.Key,p=>SuefMilitaryPresenceCalendar.Build(
            TimedPosition(units[p.Key]),p.Value));
        return Array.AsReadOnly(Project(opening).SelectMany(d=>timelines.TryGetValue(d.Unit,out var timeline)
            ?SuefMilitaryPresenceCalendar.Attribute(d,timeline):new[]{d}).ToArray());
    }

    // First native multi-hop scope: one opening ground mover, no opposed
    // crossings or concurrent military routes. All steps are verified on
    // the existing private turn fork; the accepted opening is never edited.
    // The future contact scheduler will replace this conservative admission.
    private IReadOnlyList<SuefMilitaryUnitDemand> MoveUnopposedGroundItinerary(Session fork,WorldState opening,
        IReadOnlyList<SuefMilitaryMoveOrder> orders,SuefBoundNaturalLogistics? provider,List<SuefMilitaryGroundTraversal>? groundTraversals,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? groundHistory)
    {
        if(orders.Select(o=>o.Unit).Distinct().Count()!=1)
            throw new InvalidOperationException("Interacting multi-unit itineraries await temporal contact resolution.");
        var first=orders[0];
        var unit=opening.Warfare.Units.SingleOrDefault(u=>u.Id==first.Unit);
        if(unit is null || !unit.IsActiveSuefUnit || unit.Owner!=first.Owner || unit.IsAtSea || unit.IsAir ||
            !WarfareRuntimeState.IsGroundFamily(unit.Family) || unit.TacticalTile!=first.Origin)
            throw new InvalidOperationException("Require an opening terrestrial unit.");
        var crossings=fork.KnownLand(unit.Owner).Crossings.SelectMany(c=>new[]{(From:c.A,To:c.B,c.Edge),(From:c.B,To:c.A,c.Edge)})
            .ToDictionary(c=>(c.From,c.To),c=>c.Edge);
        var capital=SuefMilitaryEnvironmentPolicy.OwnGroundCapital(opening);
        uint speed=GroundSpeedFor(unit);
        var initial=TimedPosition(unit);
        var arrivals=new List<SuefMilitaryTimedArrival>();
        ulong elapsed=0;
        foreach(var order in orders)
        {
            if(order.Owner!=unit.Owner || order.Origin!=unit.TacticalTile ||
                !crossings.TryGetValue((order.Origin,order.Target),out var edge))
                throw new InvalidOperationException("Require continuous itinerary along opening known land crossings.");
            if(!WarfareRuntimeState.CanAdmitTacticalSlot(fork.Current.Warfare.Units.Where(u=>u.TacticalTile==order.Target),
                unit.Owner,unit.Family,GroundCapacity))
                throw new InvalidOperationException("Contested or saturated itinerary awaits temporal contact resolution.");
            var step=fork.PreviewVerifiedMilitaryMove(unit.Owner,unit.Id,order.Origin,order.Target,includeLegacyEffort:Environment?.PhysicalGroundEffort!=true);
            ulong duration=GroundDurationForUnit(unit,edge,step.Effort,speed,capital.GetValueOrDefault(new(unit.Owner,null,edge,null)),provider,GroundSurcharge(groundHistory,edge));
            if(duration>SuefMilitaryPresenceCalendar.Whole-elapsed)
                throw new InvalidOperationException("Military itinerary exceeds the turn; partial crossings are not yet admitted.");
            elapsed+=duration;
            fork.PublishVerifiedMilitaryMoves(new[]{step.Moved},GroundCapacity);
            groundTraversals?.Add(new(unit.Id,unit.Owner,edge,TransportLoadFor(unit)));
            unit=step.Moved;
            arrivals.Add(new(TimedPosition(unit),duration));
        }
        var timeline=SuefMilitaryPresenceCalendar.Build(initial,arrivals);
        return Array.AsReadOnly(Project(opening).SelectMany(d=>d.Unit==unit.Id
            ?SuefMilitaryPresenceCalendar.Attribute(d,timeline):new[]{d}).ToArray());
    }

    private IReadOnlyList<SuefMilitaryUnitDemand> AttributeMoves(WorldState opening,
        IReadOnlyDictionary<MilitaryUnitId,(MilitaryUnitRuntimeState Unit,ulong Duration)> moved)
    {
        var rows=new List<SuefMilitaryUnitDemand>();
        foreach(var d in Project(opening))
        {
            if(!moved.TryGetValue(d.Unit,out var step)){rows.Add(d);continue;}
            var initial=new SuefMilitaryTimedPosition(d.Node,d.Province,d.Remote);
            var arrival=TimedPosition(step.Unit);
            if(arrival==initial){rows.Add(d);continue;}
            var timeline=SuefMilitaryPresenceCalendar.Build(initial,new[]{
                new SuefMilitaryTimedArrival(arrival,step.Duration)});
            rows.AddRange(SuefMilitaryPresenceCalendar.Attribute(d,timeline));
        }
        return rows.AsReadOnly();
    }

    internal static void WriteMoves(BinaryWriter w,IReadOnlyList<SuefMilitaryMoveOrder> orders,bool qualified=false)
    {
        if(!qualified&&orders.Any(o=>o.IsQualified))
            throw new InvalidOperationException("River orders require qualified encoding.");
        w.Write(orders.Count);
        foreach(var o in orders)
        {
            w.Write(o.Owner.Value);w.Write(o.Unit.Value);
            if(qualified)
            {
                SuefMilitaryPositionEncoding.Write(w,o.OriginPosition);
                SuefMilitaryPositionEncoding.Write(w,o.TargetPosition);
            }
            else
            {w.Write(o.Origin.FineStrategicCellId.Value);w.Write(o.Target.FineStrategicCellId.Value);}
        }
    }

    internal static SuefMilitaryMoveOrder[] ReadQualifiedMoves(BinaryReader r,StrategicTopology topology,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var rows=new SuefMilitaryMoveOrder[count];
        for(int i=0;i<count;i++)
        {
            var owner=new CivilizationId(r.ReadUInt64());var unit=new MilitaryUnitId(r.ReadUInt64());
            var origin=SuefMilitaryPositionEncoding.Read(r,topology);
            var target=SuefMilitaryPositionEncoding.Read(r,topology);
            rows[i]=SuefMilitaryMoveOrder.AtPositions(owner,unit,origin,target);
        }
        return rows;
    }

    internal static SuefMilitaryMoveOrder[] ReadMoves(BinaryReader r,GoldbergParameters physical,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var rows=new SuefMilitaryMoveOrder[count];
        for(int i=0;i<count;i++)rows[i]=new(new CivilizationId(r.ReadUInt64()),new MilitaryUnitId(r.ReadUInt64()),
            new PhysicalTacticalTileId(physical,new StrategicCellId(r.ReadUInt64())),
            new PhysicalTacticalTileId(physical,new StrategicCellId(r.ReadUInt64())));
        return rows;
    }

    internal static IReadOnlyList<FoundationPhysicalPresenceDemand> MergeCargo(
        IReadOnlyList<FoundationPhysicalPresenceDemand> existing,IReadOnlyList<SuefMilitaryUnitDemand> military)
    {
        if(!military.Any(d=>d.Item!=FoundationElectricityCommodity.Item))return existing;
        return Array.AsReadOnly(existing.Concat(military.Where(d=>d.Item!=FoundationElectricityCommodity.Item)
                .Select(d=>new FoundationPhysicalPresenceDemand(d.Owner,d.Node,d.Item,d.DemandMicro)))
            .GroupBy(d=>(d.Owner,d.Node,d.Commodity))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.Commodity.Value)
            .Select(g=>new FoundationPhysicalPresenceDemand(g.Key.Owner,g.Key.Node,g.Key.Commodity,
                g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)))).ToArray());
    }

    // Food delivery includes any excess under the all-output-sold law.
    // Divide raw crop receipts between the two consumer classes by actual
    // demand at the same owner/node/item. Keep exact integer conservation,
    // then apply the historical within-civilian presence attribution.
    // Fractional remainder belongs to the civilian class unless absent.
    internal static FoundationWorkerFoodIntake[] AttributeCivilianFood(
        IReadOnlyList<PhysicalWorkerRuntimeRecord> census,
        IEnumerable<(PhysicalWorkerId Worker,PhysicalTacticalTileId Node,ulong PresenceMicro)> slices,
        IEnumerable<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro)> deliveries,
        IReadOnlyCollection<CommodityId> foods,Func<CommodityId,ulong> produced,
        IReadOnlyList<FoundationPhysicalCommodityDemandLine> marketDemand,IReadOnlyList<SuefMilitaryUnitDemand> military)
    {
        if(!military.Any(d=>foods.Contains(d.Item)))
            return FoundationSettledFoodIntake.AttributeByPresence(census,slices,deliveries,foods,produced);
        var claims=military.Where(d=>foods.Contains(d.Item)).GroupBy(d=>(d.Owner,d.Node,d.Item))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        var totals=marketDemand.Where(d=>foods.Contains(d.Commodity)).ToDictionary(d=>(d.Owner,d.Tile,d.Commodity),d=>d.DemandMicro);
        if(claims.Any(p=>!totals.TryGetValue(p.Key,out var total) || p.Value>total))
            throw new InvalidOperationException("Military food claim exceeds admitted demand.");
        var civilian=new List<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro)>();
        var militaryFood=new Dictionary<CommodityId,ulong>();
        foreach(var g in deliveries.Where(d=>foods.Contains(d.Commodity)).GroupBy(d=>(d.Buyer,d.BuyerTile,d.Commodity)))
        {
            ulong q=g.Aggregate(0UL,(sum,d)=>checked(sum+d.GoodsMicro));
            ulong m=claims.GetValueOrDefault(g.Key);
            if(!totals.TryGetValue(g.Key,out var total) || total==0UL)
                throw new InvalidOperationException("Food receipt without admitted demand.");
            ulong used=checked((ulong)((UInt128)q*m/total));
            militaryFood[g.Key.Commodity]=checked(militaryFood.GetValueOrDefault(g.Key.Commodity)+used);
            if(q>used)civilian.Add((g.Key.Buyer,g.Key.BuyerTile,g.Key.Commodity,q-used));
        }
        return FoundationSettledFoodIntake.AttributeByPresence(census,slices,civilian,foods,
            food=>checked(produced(food)-militaryFood.GetValueOrDefault(food)));
    }

    // Use actual normalized per-unit maintenance receipts, including grid
    // receipts, with dimensionless explicit weights. Never add unlike goods.
    // Acquisitions are not opening units and cannot degrade this cycle.
    internal IReadOnlyList<MilitaryUnitRuntimeState> Close(WorldState opening,WorldState ending,
        IEnumerable<SuefSustainabilityPressure.Material> materials)
    {
        if(LossInertia is not { } inertia)return ending.Warfare.Units;
        var previous=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit).ToDictionary(u=>u.Id);
        var rows=materials.Where(m=>m.Asset.MilitaryUnit.HasValue).ToLookup(m=>m.Asset.MilitaryUnit!.Value);
        if(rows.Any(g=>!previous.ContainsKey(g.Key)))
            throw new InvalidOperationException("Military maintenance outside opening units.");
        return Array.AsReadOnly(ending.Warfare.Units.Select(u=>
        {
            if(!previous.TryGetValue(u.Id,out var before))return u;
            if((!ReferenceEquals(before,u) && !MilitaryUnitRuntimeState.MatchesVerifiedRelocation(before,u)) || !_types.TryGetValue(u.UnitType,out var type) || type.Family!=u.Family)
                throw new InvalidOperationException("Require unchanged opening unit and matching type.");
            var evidence=rows[u.Id].ToArray();
            if(evidence.Length!=type.Needs.Count || evidence.Any(m=>m.Asset.Owner!=u.Owner ||
                !type.Needs.Any(n=>n.Item==m.Item && m.DemandMicro==n.PerTurnMicro)))
                throw new InvalidOperationException("Military loss requires exact complete opening basket.");
            var response=SuefCapitalDegradationResponse.Evaluate(evidence,
                type.Needs.Select(n=>new SuefCapitalDegradationResponse.Weight(n.Item,n.LossWeight)));
            var denominator=SuefCapitalDegradationResponse.Scale*inertia.Denominator;
            var step=SuefCapitalDegradationResponse.Advance(before.IntegrityMicro,response,inertia,
                new SuefCapitalDegradationResponse.Carry(before.IntegrityResidual,denominator));
            if(step.SurvivingCapitalMicro==before.IntegrityMicro && step.Residual.Numerator==before.IntegrityResidual)return u;
            return u.WithVerifiedIntegrity(step.SurvivingCapitalMicro,step.Residual.Numerator);
        }).ToArray());
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        if(GroundOperatingClock)
        {
            w.Write("GA-SUEF-MILITARY-GROUND-OPERATING-CLOCK-V1");
            w.Write(Definitions.Count);
            foreach(var d in Definitions)
            {
                w.Write(d.Id);w.Write(d.Needs.Count);
                foreach(var n in d.Needs){w.Write(n.Item.Value);w.Write((byte)n.CausalUse);}
            }
        }
        // Preserve byte-for-byte historical policy identity at the neutral
        // reference. A differentiated payload catalogue is replay-bound.
        if(Definitions.Any(d=>d.TransportLoadMicro!=1_000_000UL))
        {
            w.Write("GA-SUEF-MILITARY-TRANSPORT-LOAD-V1");
            w.Write(Definitions.Count);
            foreach(var d in Definitions){w.Write(d.Id);w.Write(d.TransportLoadMicro);}
        }
        if(SharedIndustrialThroughput)w.Write("GA-SUEF-MILITARY-SHARED-INDUSTRIAL-THROUGHPUT-V1");
        if(HostileBorderAccess)w.Write("GA-SUEF-HOSTILE-BORDER-ACCESS-V1");
        if(TerritorialTitles)w.Write("GA-SUEF-TERRITORIAL-TITLES-V1");
        if(CaptureEdges)w.Write("GA-SUEF-CONQUEST-EDGES-V1");
        if(CaptureGenerators)w.Write("GA-SUEF-CONQUEST-GENERATORS-V1");
        if(CaptureProductive)w.Write("GA-SUEF-CONQUEST-PRODUCTIVE-V1");
        if(CaptureIndustry)w.Write("GA-SUEF-CONQUEST-INDUSTRY-V1");
        if(CaptureWorkers)w.Write("GA-SUEF-CONQUEST-WORKERS-V1");
        if(PersistentConquest)w.Write("GA-SUEF-PERSISTENT-CONQUEST-V1");
        if(SingleCombatTarget)w.Write("GA-SUEF-SINGLE-COMBAT-TARGET-V1");
        if(UnifiedTemporalMovement)w.Write("GA-SUEF-UNIFIED-TEMPORAL-MOVEMENT-V1");
        if(TemporalFixedDomains)w.Write("GA-SUEF-TEMPORAL-FIXED-DOMAINS-V1");
        if(TemporalGroundContacts)w.Write("GA-SUEF-TEMPORAL-GROUND-CONTACTS-V1");
        if(MultiStepGround)w.Write("GA-SUEF-MULTI-STEP-GROUND-V1");
        if(RetainTemporaryTransport)w.Write("GA-SUEF-WAITING-TRANSPORT-V1");
        if(Supply is { } supply){w.Write("GA-SUEF-MILITARY-SUPPLY-V1");supply.WriteIdentity(w);}
        if(MilitaryExploration)w.Write("GA-SUEF-MILITARY-EXPLORATION-V1");
        if(Detection is { } detection){w.Write("GA-SUEF-MILITARY-DETECTION-V1");detection.WriteIdentity(w);}
        if(AirEnabled)w.Write("GA-SUEF-AIR-V1");
        if(SubmarineEnabled)w.Write("GA-SUEF-SUBMARINE-V1");
        if(SurfaceNavalEnabled)w.Write("GA-SUEF-SURFACE-NAVAL-V1");
        if(PersistentEmbarkation)w.Write("GA-SUEF-PERSISTENT-EMBARKATION-V1");
        if(CoastalTransport is { } sea){w.Write("GA-SUEF-COASTAL-TRANSPORT-V1");sea.WriteIdentity(w);}
        if(AdvanceAfterVictory)w.Write("GA-SUEF-POST-COMBAT-ADVANCE-V1");
        if(Environment is { } environment){w.Write("GA-SUEF-MILITARY-ENVIRONMENT-V1");environment.WriteIdentity(w);}
        if(GroundRangeEnabled)w.Write("GA-SUEF-GROUND-RANGE-V1");
        if(SimultaneousCombat)w.Write("GA-SUEF-SIMULTANEOUS-COMBAT-V1");
        if(SimultaneousGroundMovement)w.Write("GA-SUEF-SIMULTANEOUS-GROUND-V1");
        if(GroundCapacity==WarfareRuntimeState.UnboundedFriendlyCapacity)w.Write("GA-SUEF-UNBOUNDED-FRIENDLY-CONCENTRATION-V1");
        if(GroundCapacity>1){w.Write("GA-SUEF-GROUND-CAPACITY-V1");w.Write(GroundCapacity);}
        if(HasTacticalProfiles)w.Write("GA-SUEF-TACTICAL-CATALOGUE-V1");
        w.Write(Combat?.InfrastructureDamageMicro.HasValue==true?"GA-SUEF-INDEPENDENT-MILITARY-V7":
            Combat?.UseRuntimeDiplomacy==true?"GA-SUEF-INDEPENDENT-MILITARY-V6":
            Combat is not null?"GA-SUEF-INDEPENDENT-MILITARY-V5":
            GroundEffortUnitsPerTurn.HasValue?"GA-SUEF-INDEPENDENT-MILITARY-V4":
            LossInertia is null?"GA-SUEF-INDEPENDENT-MILITARY-V2":"GA-SUEF-INDEPENDENT-MILITARY-V3");
        if(Combat is not null){w.Write(GroundEffortUnitsPerTurn.HasValue);w.Write(LossInertia is not null);Combat.WriteIdentity(w);}
        if(GroundEffortUnitsPerTurn is { } speed){w.Write(speed);if(Combat is null)w.Write(LossInertia is not null);}
        if(LossInertia is { } inertia){w.Write(inertia.Numerator);w.Write(inertia.Denominator);}
        w.Write(Definitions.Count);
        foreach(var d in Definitions)
        {
            w.Write(d.Id);w.Write((uint)d.Family);w.Write(d.PriceMoneyMicro);w.Write(d.RequiredIndustryMoneyMicro);
            w.Write(d.Needs.Count);
            foreach(var n in d.Needs){w.Write(n.Item.Value);w.Write(n.PerTurnMicro);if(LossInertia is not null)w.Write(n.LossWeight);}
            if(d.TacticalProfile is { } p)
            {w.Write((byte)p.Domain);w.Write((byte)p.EngageableDomains);w.Write(p.Attack);w.Write(p.Protection);w.Write(p.Range);w.Write(p.Mobility);}
        }
    }

    internal static void WriteOrders(BinaryWriter w,IReadOnlyList<SuefMilitaryPurchaseOrder> orders)
    {
        w.Write(orders.Count);
        foreach(var o in orders)
        {w.Write(o.Owner.Value);w.Write(o.Node.FineStrategicCellId.Value);w.Write(o.Province.Value);w.Write(o.Type);}
    }
    internal static SuefMilitaryPurchaseOrder[] ReadOrders(BinaryReader r,GoldbergParameters physical,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var rows=new SuefMilitaryPurchaseOrder[count];
        for(int i=0;i<count;i++)rows[i]=new(new CivilizationId(r.ReadUInt64()),
            new PhysicalTacticalTileId(physical,new StrategicCellId(r.ReadUInt64())),new StrategicCellId(r.ReadUInt64()),r.ReadUInt32());
        return rows;
    }
}
