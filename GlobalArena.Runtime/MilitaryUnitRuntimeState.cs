using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

internal sealed record SuefMilitaryPendingGroundTravel(PhysicalTacticalTileId Target,ulong OriginalDurationMicro,ulong RemainingMicro);
internal sealed record SuefMilitaryEmbarkation(PhysicalTacticalTileId Port,ulong LaunchCapitalMicro,bool Submerged=false);
internal sealed record SuefWaitingTransport(SuefMilitaryPosition Position,SuefMilitaryEmbarkation Launch)
{
    internal SuefWaitingTransport(PhysicalTacticalTileId Water,SuefMilitaryEmbarkation Launch)
        :this(SuefMilitaryPosition.AtTile(Water),Launch){}
    internal PhysicalTacticalTileId Water=>Position.Tile??throw new InvalidOperationException("River transport has no water tile.");
    internal static MilitaryUnitRuntimeState[] Intercept(IReadOnlyList<MilitaryUnitRuntimeState> units,
        IReadOnlySet<MilitaryUnitId> interceptors,BaselineDiplomacyRuntimeState diplomacy)
    {
        var occupied=units.Where(u=>u.IsActiveSuefUnit && u.IsSurfaceWarship && interceptors.Contains(u.Id))
            .ToLookup(u=>u.Position!.Value);
        return units.Select(u=>u.IsActiveSuefUnit && u.WaitingTransport is { } waiting &&
            occupied[waiting.Position].Any(v=>diplomacy.GetRelation(u.Owner,v.Owner)==BaselineDiplomacyRelationKind.Enemy)
                ?u.WithoutWaitingTransport():u).ToArray();
    }
}

public sealed class MilitaryUnitRuntimeState
{
    public MilitaryUnitId Id { get; }

    public CivilizationId Owner { get; }

    public StrategicCellId StrategicCellId { get; }

    // SUEF optional independent unit identity. No physical worker reference.
    internal uint UnitType {get;init;}
    internal SuefIndustrialFamily? Family {get;init;}
    // Single authoritative physical identity. The historical tile initializer
    // is a compatibility adapter, never a surrogate bank for a river unit.
    private SuefMilitaryPosition? _position;
    internal SuefMilitaryPosition? Position {get=>_position;init=>_position=value;}
    internal PhysicalTacticalTileId? TacticalTile
    {
        get=>_position?.Tile;
        init=>_position=value is { } tile?SuefMilitaryPosition.AtTile(tile):null;
    }
    internal ulong AcquisitionMoneyMicro {get;init;}
    internal SuefMilitaryEmbarkation? Embarkation {get;init;}
    internal PhysicalTacticalTileId? AirBase {get;init;}
    internal SuefWaitingTransport? WaitingTransport {get;init;}
    private SuefPendingPositionTravel? _pendingPositionTravel;
    internal SuefPendingPositionTravel? PendingPositionTravel {get=>_pendingPositionTravel;init=>_pendingPositionTravel=value;}
    internal SuefMilitaryPendingGroundTravel? PendingGroundTravel
    {
        get=>_pendingPositionTravel is { } p
            ?new(p.Target.Tile??throw new InvalidOperationException("River journey has no tile target."),
                p.OriginalDurationMicro,p.RemainingMicro):null;
        init=>_pendingPositionTravel=value is { } p
            ?new(SuefMilitaryPosition.AtTile(p.Target),p.OriginalDurationMicro,p.RemainingMicro):null;
    }
    internal MilitaryUnitRuntimeState WithVerifiedPendingGroundTravel(SuefMilitaryPendingGroundTravel? pending)
        =>WithVerifiedPendingPositionTravel(pending is { } p
            ?new(SuefMilitaryPosition.AtTile(p.Target),p.OriginalDurationMicro,p.RemainingMicro):null);

    internal MilitaryUnitRuntimeState WithVerifiedPendingPositionTravel(SuefPendingPositionTravel? pending)
    {
        if(pending==PendingPositionTravel)return this;
        if(!IsActiveSuefUnit||IsAir||Position is not { } at||!at.IsValid)
            throw new InvalidOperationException("Invalid carried military journey.");
        bool nautical=at.River.HasValue||(pending??PendingPositionTravel)?.Target.River.HasValue==true;
        // A ground passenger can carry an unfinished launch to a river
        // while still occupying land. Actual bank/port admission is
        // verified by the movement publisher, not this value transition.
        if((nautical?(!IsAtSea&&!WarfareRuntimeState.IsGroundFamily(Family)):!WarfareRuntimeState.IsGroundFamily(Family))||
            (pending is not null && (!pending.Target.IsValid||pending.Target==at||
                pending.Target.Parameters!=at.Parameters||
                pending.RemainingMicro==0UL||pending.RemainingMicro>=pending.OriginalDurationMicro)))
            throw new InvalidOperationException("Invalid carried military journey.");
        return new MilitaryUnitRuntimeState(Id,Owner,StrategicCellId)
        {UnitType=UnitType,Family=Family,Position=Position,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=IntegrityMicro,IntegrityResidual=IntegrityResidual,Embarkation=Embarkation,AirBase=AirBase,
            WaitingTransport=WaitingTransport,PendingPositionTravel=pending};
    }
    internal bool IsAir=>AirBase.HasValue;
    internal bool IsAtSea=>Embarkation is not null;
    internal bool IsEmbarked=>IsAtSea && WarfareRuntimeState.IsGroundFamily(Family);
    internal bool IsPermanentNaval=>IsAtSea && Family==SuefIndustrialFamily.Naval;
    internal bool IsSubmerged=>Embarkation?.Submerged==true;
    internal bool IsSurfaceWarship=>IsPermanentNaval && !IsSubmerged;
    internal PhysicalTacticalTileId SupplyTile=>AirBase??Embarkation?.Port??TacticalTile!.Value;
    internal const ulong FullIntegrityMicro=1_000_000UL;
    internal ulong IntegrityMicro {get;init;}=FullIntegrityMicro;
    internal BigInteger IntegrityResidual {get;init;}
    internal bool IsActiveSuefUnit=>UnitType!=0U && IntegrityMicro>0UL;

    internal MilitaryUnitRuntimeState WithVerifiedPosition(PhysicalTacticalTileId target,StrategicCellId province,SuefMilitaryEmbarkation? embarkation=null,SuefWaitingTransport? waiting=null,bool replaceWaiting=false)
        =>WithVerifiedPhysicalPosition(SuefMilitaryPosition.AtTile(target),province,embarkation,waiting,replaceWaiting);

    // Caller must verify actual adjacency, rights, navigability and province.
    // WorldState publication remains gated to tiles until river consumers migrate.
    internal MilitaryUnitRuntimeState WithVerifiedPhysicalPosition(SuefMilitaryPosition target,StrategicCellId province,
        SuefMilitaryEmbarkation? embarkation=null,SuefWaitingTransport? waiting=null,bool replaceWaiting=false)
    {
        if(!IsActiveSuefUnit || !target.IsValid || !province.IsValid || target==Position ||
            (Position is { } origin && target.Parameters!=origin.Parameters) ||
            (target.River.HasValue && (embarkation is null||IsAir||
                (!WarfareRuntimeState.IsGroundFamily(Family)&&Family!=SuefIndustrialFamily.Naval))))
            throw new InvalidOperationException("Require active unit and a distinct valid physical target.");
        return new MilitaryUnitRuntimeState(Id,Owner,province)
        {UnitType=UnitType,Family=Family,Position=target,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=IntegrityMicro,IntegrityResidual=IntegrityResidual,Embarkation=embarkation,AirBase=AirBase,WaitingTransport=replaceWaiting?waiting:WaitingTransport};
    }

    internal static bool MatchesVerifiedRelocation(MilitaryUnitRuntimeState before,MilitaryUnitRuntimeState after)
        => before.IsActiveSuefUnit && after.IsActiveSuefUnit && before.Id==after.Id && before.Owner==after.Owner &&
            before.UnitType==after.UnitType && before.Family==after.Family &&
            before.AcquisitionMoneyMicro==after.AcquisitionMoneyMicro && before.IntegrityMicro==after.IntegrityMicro &&
            before.IntegrityResidual==after.IntegrityResidual;

    internal MilitaryUnitRuntimeState WithVerifiedIntegrity(ulong integrity,BigInteger residual)
    {
        var next=new MilitaryUnitRuntimeState(Id,Owner,StrategicCellId)
        {UnitType=UnitType,Family=Family,Position=Position,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=integrity,IntegrityResidual=residual,Embarkation=Embarkation,AirBase=AirBase,WaitingTransport=WaitingTransport,
            PendingPositionTravel=integrity==0UL?null:PendingPositionTravel};
        if(!MatchesVerifiedLoss(this,next))throw new InvalidOperationException("Invalid military integrity transition.");
        return next;
    }

    internal static bool MatchesVerifiedLoss(MilitaryUnitRuntimeState before,MilitaryUnitRuntimeState after)
        =>ReferenceEquals(before,after) || (before.IsActiveSuefUnit && before.Id==after.Id &&
            before.Owner==after.Owner && before.StrategicCellId==after.StrategicCellId &&
            before.UnitType==after.UnitType && before.Family==after.Family && before.Position==after.Position && before.Embarkation==after.Embarkation && before.AirBase==after.AirBase && before.WaitingTransport==after.WaitingTransport &&
            after.PendingPositionTravel==(after.IntegrityMicro==0UL?null:before.PendingPositionTravel) &&
            before.AcquisitionMoneyMicro==after.AcquisitionMoneyMicro && after.IntegrityMicro<=before.IntegrityMicro &&
            after.IntegrityResidual.Sign>=0 && (after.IntegrityMicro!=0UL || after.IntegrityResidual.IsZero));

    internal MilitaryUnitRuntimeState WithoutWaitingTransport()
        =>WaitingTransport is null?this:new MilitaryUnitRuntimeState(Id,Owner,StrategicCellId)
        {UnitType=UnitType,Family=Family,Position=Position,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=IntegrityMicro,IntegrityResidual=IntegrityResidual,Embarkation=Embarkation,AirBase=AirBase,PendingPositionTravel=PendingPositionTravel};

    public MilitaryUnitRuntimeState(
        MilitaryUnitId id,
        CivilizationId owner,
        StrategicCellId strategicCellId)
    {
        if (!id.IsValid)
        {
            throw new ArgumentException(
                "Military unit ID must be valid.",
                nameof(id));
        }

        if (!owner.IsValid)
        {
            throw new ArgumentException(
                "Military unit owner must be a valid civilization identity.",
                nameof(owner));
        }

        if (!strategicCellId.IsValid)
        {
            throw new ArgumentException(
                "Military unit strategic cell must be valid.",
                nameof(strategicCellId));
        }

        Id = id;
        Owner = owner;
        StrategicCellId = strategicCellId;
    }
}
