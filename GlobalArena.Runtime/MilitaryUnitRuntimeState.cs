using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

internal sealed record SuefMilitaryPendingGroundTravel(PhysicalTacticalTileId Target,ulong OriginalDurationMicro,ulong RemainingMicro);
internal sealed record SuefMilitaryEmbarkation(PhysicalTacticalTileId Port,ulong LaunchCapitalMicro,bool Submerged=false);
internal sealed record SuefWaitingTransport(PhysicalTacticalTileId Water,SuefMilitaryEmbarkation Launch)
{
    internal static MilitaryUnitRuntimeState[] Intercept(IReadOnlyList<MilitaryUnitRuntimeState> units,
        IReadOnlySet<MilitaryUnitId> interceptors,BaselineDiplomacyRuntimeState diplomacy)
    {
        var occupied=units.Where(u=>u.IsActiveSuefUnit && u.IsSurfaceWarship && interceptors.Contains(u.Id))
            .ToLookup(u=>u.TacticalTile!.Value);
        return units.Select(u=>u.IsActiveSuefUnit && u.WaitingTransport is { } waiting &&
            occupied[waiting.Water].Any(v=>diplomacy.GetRelation(u.Owner,v.Owner)==BaselineDiplomacyRelationKind.Enemy)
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
    internal PhysicalTacticalTileId? TacticalTile {get;init;}
    internal ulong AcquisitionMoneyMicro {get;init;}
    internal SuefMilitaryEmbarkation? Embarkation {get;init;}
    internal PhysicalTacticalTileId? AirBase {get;init;}
    internal SuefWaitingTransport? WaitingTransport {get;init;}
    internal SuefMilitaryPendingGroundTravel? PendingGroundTravel {get;init;}
    internal MilitaryUnitRuntimeState WithVerifiedPendingGroundTravel(SuefMilitaryPendingGroundTravel? pending)
    {
        if(pending==PendingGroundTravel)return this;
        if(!IsActiveSuefUnit||IsAtSea||IsAir||!WarfareRuntimeState.IsGroundFamily(Family)||
            (pending is not null && (!pending.Target.IsValid||pending.Target==TacticalTile||
                pending.Target.FineGoldbergParameters!=TacticalTile!.Value.FineGoldbergParameters||
                pending.RemainingMicro==0UL||pending.RemainingMicro>=pending.OriginalDurationMicro)))
            throw new InvalidOperationException("Invalid carried ground journey.");
        return new MilitaryUnitRuntimeState(Id,Owner,StrategicCellId)
        {UnitType=UnitType,Family=Family,TacticalTile=TacticalTile,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=IntegrityMicro,IntegrityResidual=IntegrityResidual,Embarkation=Embarkation,AirBase=AirBase,
            WaitingTransport=WaitingTransport,PendingGroundTravel=pending};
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
    {
        if(!IsActiveSuefUnit || !target.IsValid || !province.IsValid || target==TacticalTile)
            throw new InvalidOperationException("Require active unit and a distinct valid target.");
        return new MilitaryUnitRuntimeState(Id,Owner,province)
        {UnitType=UnitType,Family=Family,TacticalTile=target,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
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
        {UnitType=UnitType,Family=Family,TacticalTile=TacticalTile,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=integrity,IntegrityResidual=residual,Embarkation=Embarkation,AirBase=AirBase,WaitingTransport=WaitingTransport,
            PendingGroundTravel=integrity==0UL?null:PendingGroundTravel};
        if(!MatchesVerifiedLoss(this,next))throw new InvalidOperationException("Invalid military integrity transition.");
        return next;
    }

    internal static bool MatchesVerifiedLoss(MilitaryUnitRuntimeState before,MilitaryUnitRuntimeState after)
        =>ReferenceEquals(before,after) || (before.IsActiveSuefUnit && before.Id==after.Id &&
            before.Owner==after.Owner && before.StrategicCellId==after.StrategicCellId &&
            before.UnitType==after.UnitType && before.Family==after.Family && before.TacticalTile==after.TacticalTile && before.Embarkation==after.Embarkation && before.AirBase==after.AirBase && before.WaitingTransport==after.WaitingTransport &&
            after.PendingGroundTravel==(after.IntegrityMicro==0UL?null:before.PendingGroundTravel) &&
            before.AcquisitionMoneyMicro==after.AcquisitionMoneyMicro && after.IntegrityMicro<=before.IntegrityMicro &&
            after.IntegrityResidual.Sign>=0 && (after.IntegrityMicro!=0UL || after.IntegrityResidual.IsZero));

    internal MilitaryUnitRuntimeState WithoutWaitingTransport()
        =>WaitingTransport is null?this:new MilitaryUnitRuntimeState(Id,Owner,StrategicCellId)
        {UnitType=UnitType,Family=Family,TacticalTile=TacticalTile,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=IntegrityMicro,IntegrityResidual=IntegrityResidual,Embarkation=Embarkation,AirBase=AirBase,PendingGroundTravel=PendingGroundTravel};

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
