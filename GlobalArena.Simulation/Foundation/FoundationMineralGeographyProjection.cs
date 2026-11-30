using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Stable mineral identities. Stone and wood remain separate basic resources.</summary>
public enum FoundationMineralId : byte
{
    Gold = 1, Silver, Copper, Tin, Iron, Coal, PetroleumGas,
    Aluminum, Phosphate, Lithium, Nickel, Uranium
}

/// <summary>Candidate calibration V1. Frequency counts deposit centers per
/// 10,000 terrestrial fine cells, not occupied cells. Radius is a logical hop
/// limit; edge retention controls patch irregularity.</summary>
public readonly record struct FoundationMineralProfile(
    FoundationMineralId Id, int CentersPerTenThousandLand, int Radius, int RetentionPermille);

/// <summary>Immutable, seed-dependent mineral grades on the existing fine
/// topology. This projection neither generates a new mesh nor changes the
/// economy, state hash or world generation version by itself.</summary>
public sealed class FoundationMineralGeographyProjection
{
    public const int GradeScale = 1_000_000;
    public const int AlgorithmVersion = 1;
    private static readonly FoundationMineralProfile[] Catalog =
    {
        new(FoundationMineralId.Gold, 8, 1, 400),
        new(FoundationMineralId.Silver, 14, 1, 700),
        new(FoundationMineralId.Copper, 22, 2, 750),
        new(FoundationMineralId.Tin, 12, 1, 650),
        new(FoundationMineralId.Iron, 50, 3, 850),
        new(FoundationMineralId.Coal, 18, 4, 850),
        new(FoundationMineralId.PetroleumGas, 13, 4, 850),
        new(FoundationMineralId.Aluminum, 22, 3, 800),
        new(FoundationMineralId.Phosphate, 20, 2, 800),
        new(FoundationMineralId.Lithium, 11, 1, 650),
        new(FoundationMineralId.Nickel, 12, 2, 650),
        new(FoundationMineralId.Uranium, 5, 1, 600)
    };
    public static IReadOnlyList<FoundationMineralProfile> Profiles { get; } =
        Array.AsReadOnly(Catalog);

    private readonly int[] _grades;
    private readonly GoldbergParameters _fine;
    public int NodeCount { get; }
    public ulong Seed { get; }

    private FoundationMineralGeographyProjection(ulong seed, GoldbergParameters fine, int count, int[] grades)
    {
        Seed = seed;
        _fine = fine;
        NodeCount = count;
        _grades = grades;
    }

    public static FoundationMineralGeographyProjection Build(ulong worldSeed,
        FoundationFineFirstPhysicalGeography geography, PhysicalTacticalIncidenceMap incidence)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(incidence);
        if (geography.FineParameters != incidence.Refinement.FineParameters)
            throw new ArgumentException("Incompatible fine geography and incidence.", nameof(incidence));

        int count = geography.FineElevationRaw.Count;
        var land = Enumerable.Range(0, count)
            .Where(i => geography.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land).ToArray();
        var isLand = new bool[count];
        foreach (int i in land) isLand[i] = true;
        var adjacent = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        foreach (var edge in incidence.FineTopology.Edges)
        {
            int a = checked((int)edge.IncidentCellIds[0].Value - 1);
            int b = checked((int)edge.IncidentCellIds[1].Value - 1);
            if (isLand[a] && isLand[b])
            {
                adjacent[a].Add(b);
                adjacent[b].Add(a);
            }
        }

        var grades = new int[checked(count * Catalog.Length)];
        var marks = new int[count];
        var queue = new Queue<(int Node, int Distance)>();
        int stamp = 0;
        for (int column = 0; column < Catalog.Length; column++)
        {
            var p = Catalog[column];
            ulong salt = Mix(worldSeed ^ ((ulong)p.Id * 0x100000001B3UL));
            long scaled = (long)land.Length * p.CentersPerTenThousandLand;
            int centers = checked((int)(scaled / 10_000));
            // Unbiased deterministic rounding; tiny worlds need not have all minerals.
            if (Mix(salt ^ 0x9E3779B97F4A7C15UL) % 10_000UL < (ulong)(scaled % 10_000))
                centers++;
            var candidates = land.OrderBy(i => Mix(salt ^ (ulong)(i + 1))).ThenBy(i => i).Take(centers);
            foreach (int center in candidates)
            {
                stamp = checked(stamp + 1);
                ulong depositSalt = Mix(salt ^ (ulong)(center + 1) ^ 0xD1B54A32D192ED03UL);
                marks[center] = stamp;
                queue.Enqueue((center, 0));
                while (queue.TryDequeue(out var current))
                {
                    ulong noise = Mix(depositSalt ^ (ulong)(current.Node + 1));
                    int peak = 700_000 + (int)(noise % 300_001UL);
                    int grade = peak * (p.Radius + 1 - current.Distance) / (p.Radius + 1);
                    int offset = current.Node * Catalog.Length + column;
                    grades[offset] = Math.Max(grades[offset], grade);
                    if (current.Distance == p.Radius) continue;
                    foreach (int next in adjacent[current.Node])
                    {
                        if (marks[next] == stamp) continue;
                        marks[next] = stamp;
                        // Retention is a per-deposit, per-cell decision, independent
                        // of traversal order. No propagation across rejected cells.
                        if (Mix(depositSalt ^ (ulong)(next + 1) ^ 0x94D049BB133111EBUL) % 1000UL
                            < (ulong)p.RetentionPermille)
                            queue.Enqueue((next, current.Distance + 1));
                    }
                }
            }
        }
        return new FoundationMineralGeographyProjection(worldSeed, geography.FineParameters, count, grades);
    }

    public int GetGrade(int nodeIndex, FoundationMineralId mineral)
    {
        if ((uint)nodeIndex >= (uint)NodeCount)
            throw new ArgumentOutOfRangeException(nameof(nodeIndex));
        int column = (int)mineral - 1;
        if ((uint)column >= (uint)Catalog.Length)
            throw new ArgumentOutOfRangeException(nameof(mineral));
        return _grades[nodeIndex * Catalog.Length + column];
    }

    public int GetGrade(PhysicalTacticalTileId node, FoundationMineralId mineral)
    {
        if (!node.IsValid || node.FineGoldbergParameters != _fine)
            throw new ArgumentException("Foreign mineral node.", nameof(node));
        return GetGrade(checked((int)node.FineStrategicCellId.Value - 1), mineral);
    }

    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }
}
