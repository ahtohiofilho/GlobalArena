namespace GlobalArena.World;

/// <summary>Read-only center reference for the detached regional routing comparison.
/// Kept separate from general incidence auditing and production topology.</summary>
public static class SuefRegionalCenterProbe
{
    /// <summary>Diagnostic center-to-center control. Select the nearest
    /// fine-cell center among each supplied board's physical references.
    /// Does not inspect terrain, move aquatic centers or assign ownership.</summary>
    public static IReadOnlyDictionary<StrategicCellId, StrategicCellId> BoardCenterTiles(
        StrategicTopology physical, StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards)
    {
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(boards);
        var fine = StrategicSphericalGeometryGenerator.Generate(physical);
        var coarse = StrategicSphericalGeometryGenerator.Generate(regions);
        var centers = boards.OrderBy(p => p.Key.Value).ToDictionary(p => p.Key, p =>
        {
            var center = coarse.GetCell(p.Key).Center;
            return p.Value.OrderBy(tile => SquaredDistance(center, fine.GetCell(tile).Center))
                .ThenBy(tile => tile.Value).First();
        });
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId, StrategicCellId>(centers);
    }

    private static double SquaredDistance(SphericalPoint3 a, SphericalPoint3 b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }
}
