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
    internal IReadOnlyList<SuefConquestTitle> ConquestTitles {get;}

    internal WarfareRuntimeState WithUnits(IEnumerable<MilitaryUnitRuntimeState> units)
        =>new(units,ConquestTitles);
    internal WarfareRuntimeState WithConquestTitles(IEnumerable<SuefConquestTitle> titles)
        =>new(Units,titles);

    // Current native placement implements only the ground part of the
    // surface band. Other domains still require verified placement rules.
    internal const int MaxExperimentalGroundCapacity=3;
    // Zero means no numerical limit, not an empty slot. Ownership and
    // domain compatibility remain authoritative in every occupancy band.
    internal const int UnboundedFriendlyCapacity=0;
    internal static bool IsGroundFamily(SuefIndustrialFamily? family)
        =>family is SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand;

    internal static bool ValidTacticalSlot(IEnumerable<MilitaryUnitRuntimeState> occupants,int capacity)
    {
        var active=occupants.Where(u=>u.IsActiveSuefUnit).ToArray();
        if(capacity is <0 or >MaxExperimentalGroundCapacity)return false;
        var surface=active.Where(u=>!u.IsSubmerged && !u.IsAir).ToArray();
        var air=active.Where(u=>u.IsAir).ToArray();
        var submerged=active.Where(u=>u.IsSubmerged).ToArray();
        if(capacity==UnboundedFriendlyCapacity)
            return (surface.Length<=1 || (surface.All(u=>IsGroundFamily(u.Family) || u.IsSurfaceWarship) && SameOwner(surface))) &&
                SameOwner(submerged) && submerged.All(u=>u.IsPermanentNaval) &&
                SameOwner(air) && air.All(u=>u.Family==SuefIndustrialFamily.Aeronautics && !u.IsAtSea);
        return surface.Length<=capacity &&
            (surface.Length<=1 || (surface.All(u=>IsGroundFamily(u.Family) || u.IsSurfaceWarship) &&
                surface.All(u=>u.Owner==surface[0].Owner))) &&
            submerged.Length<=1 && submerged.All(u=>u.IsPermanentNaval) &&
            air.Length<=1 && air.All(u=>u.Family==SuefIndustrialFamily.Aeronautics && !u.IsAtSea);
    }

    private static bool SameOwner(MilitaryUnitRuntimeState[] band)
        =>band.Length<=1 || band.All(u=>u.Owner==band[0].Owner);

    internal static bool CanAdmitTacticalSlot(IEnumerable<MilitaryUnitRuntimeState> occupants,
        CivilizationId owner,SuefIndustrialFamily? family,int capacity)
    {
        var active=occupants.Where(u=>u.IsActiveSuefUnit && !u.IsAir && !u.IsSubmerged).ToArray();
        return capacity is >=0 and <=MaxExperimentalGroundCapacity &&
            (capacity==UnboundedFriendlyCapacity || active.Length<capacity) &&
            (active.Length==0 || (IsGroundFamily(family) &&
                active.All(u=>u.Owner==owner && IsGroundFamily(u.Family))));
    }

    public WarfareRuntimeState(
        IEnumerable<MilitaryUnitRuntimeState> units):this(units,Array.Empty<SuefConquestTitle>()) {}

    internal WarfareRuntimeState(IEnumerable<MilitaryUnitRuntimeState> units,IEnumerable<SuefConquestTitle> titles)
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
        var claims=titles.OrderBy(t=>t.Tile.FineStrategicCellId.Value).ToArray();
        if(claims.Any(t=>!t.Tile.IsValid || !t.Owner.IsValid) || claims.Select(t=>t.Tile).Distinct().Count()!=claims.Length)
            throw new ArgumentException("Require unique valid physical conquest titles.");
        ConquestTitles=Array.AsReadOnly(claims);
    }
}
