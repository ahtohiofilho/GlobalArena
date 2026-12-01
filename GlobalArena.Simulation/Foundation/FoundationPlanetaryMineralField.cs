namespace GlobalArena.Simulation.Foundation;

/// <summary>Candidate resolution-independent mineral parameters.
/// Area is expressed in millionths of the whole unit sphere, not tiles.
/// Spatial fill is a future projection parameter, not extractive grade.</summary>
public readonly record struct FoundationPlanetaryMineralProfile(
    FoundationMineralId Id, int FocusCount, int NominalAreaMicro, int SpatialFillPermille);

/// <summary>Seed-stable geological focus. Coordinates are fixed-point unit
/// sphere directions. Area defines the spherical cap envelope; a dot-product
/// threshold of 1 - 2 * areaFraction defines its angular boundary.
/// The center, extent and grade exist independently of land or water.</summary>
public readonly record struct FoundationPlanetaryMineralFocus(
    FoundationMineralId Mineral, int Ordinal, int X, int Y, int Z,
    int EnvelopeAreaMicro, int PeakGradeMicro, ulong ShapeSeed);

/// <summary>V2 focus foundation only. No surface masking, economy, UI,
/// tile projection or world identity activation occurs in this class.
/// Legacy V1 projection remains available for historical audit.</summary>
public sealed class FoundationPlanetaryMineralField
{
    public const int AlgorithmVersion = 2;
    public const int Scale = 1_000_000;
    public const int PlanetaryFocusCount = 119;
    private static readonly FoundationPlanetaryMineralProfile[] Catalog =
    {
        new(FoundationMineralId.Gold,          6,   500, 400),
        new(FoundationMineralId.Silver,        8,  1000, 700),
        new(FoundationMineralId.Copper,       12,  2500, 750),
        new(FoundationMineralId.Tin,           7,  1000, 650),
        new(FoundationMineralId.Iron,         18,  5000, 850),
        new(FoundationMineralId.Coal,         12, 10000, 850),
        new(FoundationMineralId.PetroleumGas, 10, 10000, 850),
        new(FoundationMineralId.Aluminum,     14,  5000, 800),
        new(FoundationMineralId.Phosphate,    12,  2500, 800),
        new(FoundationMineralId.Lithium,       7,  1000, 650),
        new(FoundationMineralId.Nickel,        8,  1750, 650),
        new(FoundationMineralId.Uranium,       5,   500, 600)
    };
    public static IReadOnlyList<FoundationPlanetaryMineralProfile> Profiles { get; } =
        Array.AsReadOnly(Catalog);

    public ulong Seed { get; }
    public IReadOnlyList<FoundationPlanetaryMineralFocus> Foci { get; }

    private FoundationPlanetaryMineralField(ulong seed, FoundationPlanetaryMineralFocus[] foci)
    {
        Seed = seed;
        Foci = Array.AsReadOnly(foci);
    }

    public static FoundationPlanetaryMineralField Generate(ulong seed)
    {
        var output = new List<FoundationPlanetaryMineralFocus>(PlanetaryFocusCount);
        foreach (var profile in Catalog)
        for (int ordinal = 1; ordinal <= profile.FocusCount; ordinal++)
        {
            // Independent streams per focus and property. No mesh size,
            // land count, civilization or temperature enters the generator.
            ulong salt = Mix(seed ^ 0xD3B35F43E03C9A17UL ^
                ((ulong)profile.Id << 32) ^ (uint)ordinal);
            ulong stream = salt;
            long x, y, z, norm2;
            do
            {
                x = SignedCoordinate(ref stream);
                y = SignedCoordinate(ref stream);
                z = SignedCoordinate(ref stream);
                norm2 = x*x + y*y + z*z;
            } while (norm2 == 0 || norm2 > (long)Scale * Scale);
            // Uniform volumetric rejection in a ball gives an isotropic
            // direction, with only the explicit fixed-point quantization.
            ulong normScaled = IntegerSqrt((UInt128)(ulong)norm2 * (uint)Scale * (uint)Scale);
            int Normalize(long v) => checked((int)((Int128)v * Scale * Scale / (long)normScaled));
            int variation = 750 + (int)(Mix(salt ^ 0xA24BAED4963EE407UL) % 501UL);
            int area = checked(profile.NominalAreaMicro * variation / 1000);
            // Common peak distribution, not conditioned on rarity.
            int grade = 700_000 + (int)(Mix(salt ^ 0x9FB21C651E98DF25UL) % 300_001UL);
            output.Add(new(profile.Id, ordinal, Normalize(x), Normalize(y), Normalize(z),
                area, grade, Mix(salt ^ 0xDB4F0B9175AE2165UL)));
        }
        if (output.Count != PlanetaryFocusCount)
            throw new InvalidOperationException("Planetary mineral focus catalog changed.");
        return new FoundationPlanetaryMineralField(seed, output.ToArray());
    }

    private static long SignedCoordinate(ref ulong stream)
    {
        unchecked { stream += 0x9E3779B97F4A7C15UL; }
        return (long)(Mix(stream) % (2UL * Scale + 1UL)) - Scale;
    }

    private static ulong IntegerSqrt(UInt128 value)
    {
        ulong lo = 0, hi = (ulong)Scale * Scale + 1;
        while (hi - lo > 1)
        {
            ulong mid = lo + (hi - lo) / 2;
            if ((UInt128)mid * mid <= value) lo = mid;
            else hi = mid;
        }
        return lo;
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
