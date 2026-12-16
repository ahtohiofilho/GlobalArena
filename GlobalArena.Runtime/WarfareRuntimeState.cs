using GlobalArena.World;

namespace GlobalArena.Runtime;

public sealed class WarfareRuntimeState
{
    private static readonly WarfareRuntimeState EmptyInstance =
        new(
            Array.Empty<MilitaryUnitRuntimeState>());

    public static WarfareRuntimeState Empty =>
        EmptyInstance;

    public IReadOnlyList<MilitaryUnitRuntimeState> Units { get; }

    // Current native placement implements only the ground part of the
    // surface band. Other domains still require verified placement rules.
    internal const int MaxExperimentalGroundCapacity=3;
    internal static bool IsGroundFamily(SuefIndustrialFamily? family)
        =>family is SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand;

    internal static bool ValidTacticalSlot(IEnumerable<MilitaryUnitRuntimeState> occupants,int capacity)
    {
        var active=occupants.Where(u=>u.IsActiveSuefUnit).ToArray();
        if(capacity is <1 or >MaxExperimentalGroundCapacity)return false;
        var surface=active.Where(u=>!u.IsSubmerged && !u.IsAir).ToArray();
        var air=active.Where(u=>u.IsAir).ToArray();
        var submerged=active.Where(u=>u.IsSubmerged).ToArray();
        return surface.Length<=capacity &&
            (surface.Length<=1 || (surface.All(u=>IsGroundFamily(u.Family) || u.IsSurfaceWarship) &&
                surface.All(u=>u.Owner==surface[0].Owner))) &&
            submerged.Length<=1 && submerged.All(u=>u.IsPermanentNaval) &&
            air.Length<=1 && air.All(u=>u.Family==SuefIndustrialFamily.Aeronautics && !u.IsAtSea);
    }

    internal static bool CanAdmitTacticalSlot(IEnumerable<MilitaryUnitRuntimeState> occupants,
        CivilizationId owner,SuefIndustrialFamily? family,int capacity)
    {
        var active=occupants.Where(u=>u.IsActiveSuefUnit && !u.IsAir && !u.IsSubmerged).ToArray();
        return capacity is >=1 and <=MaxExperimentalGroundCapacity && active.Length<capacity &&
            (active.Length==0 || (IsGroundFamily(family) &&
                active.All(u=>u.Owner==owner && IsGroundFamily(u.Family))));
    }

    public WarfareRuntimeState(
        IEnumerable<MilitaryUnitRuntimeState> units)
    {
        ArgumentNullException.ThrowIfNull(
            units);

        var canonical =
            units
                .ToArray();

        if (canonical.Any(
            unit =>
                unit is null))
        {
            throw new ArgumentException(
                "Military unit collection cannot contain null.",
                nameof(units));
        }

        canonical =
            canonical
                .OrderBy(
                    unit =>
                        unit.Id.Value)
                .ToArray();

        for (var index = 1;
             index < canonical.Length;
             index++)
        {
            if (canonical[index - 1].Id
                == canonical[index].Id)
            {
                throw new ArgumentException(
                    "Military unit collection cannot contain duplicate unit identities.",
                    nameof(units));
            }
        }

        Units =
            Array.AsReadOnly(
                canonical);
    }
}
