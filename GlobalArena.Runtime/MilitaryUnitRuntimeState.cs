using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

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
    internal const ulong FullIntegrityMicro=1_000_000UL;
    internal ulong IntegrityMicro {get;init;}=FullIntegrityMicro;
    internal BigInteger IntegrityResidual {get;init;}
    internal bool IsActiveSuefUnit=>UnitType!=0U && IntegrityMicro>0UL;

    internal MilitaryUnitRuntimeState WithVerifiedIntegrity(ulong integrity,BigInteger residual)
    {
        var next=new MilitaryUnitRuntimeState(Id,Owner,StrategicCellId)
        {UnitType=UnitType,Family=Family,TacticalTile=TacticalTile,AcquisitionMoneyMicro=AcquisitionMoneyMicro,
            IntegrityMicro=integrity,IntegrityResidual=residual};
        if(!MatchesVerifiedLoss(this,next))throw new InvalidOperationException("Invalid military integrity transition.");
        return next;
    }

    internal static bool MatchesVerifiedLoss(MilitaryUnitRuntimeState before,MilitaryUnitRuntimeState after)
        =>ReferenceEquals(before,after) || (before.IsActiveSuefUnit && before.Id==after.Id &&
            before.Owner==after.Owner && before.StrategicCellId==after.StrategicCellId &&
            before.UnitType==after.UnitType && before.Family==after.Family && before.TacticalTile==after.TacticalTile &&
            before.AcquisitionMoneyMicro==after.AcquisitionMoneyMicro && after.IntegrityMicro<=before.IntegrityMicro &&
            after.IntegrityResidual.Sign>=0 && (after.IntegrityMicro!=0UL || after.IntegrityResidual.IsZero));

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
