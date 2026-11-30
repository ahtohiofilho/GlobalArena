namespace GlobalArena.World;

/// <summary>
/// Shared physical land snow and agricultural thermal limitation, derived
/// exclusively from the signed fine temperature. Neither a new biome nor a
/// movement-surface classification. The existing land-snow endpoints are
/// preserved. Fixed-point arithmetic is deterministic across platforms.
/// </summary>
public static class FoundationLandClimateResponse
{
    public const int Scale = 1_000_000;
    public const long SnowStartsRaw = -550_000;
    public const long FullSnowRaw = -700_000;

    public static int SnowCoverageMicro(long temperatureRaw)
    {
        if (temperatureRaw >= SnowStartsRaw) return 0;
        if (temperatureRaw <= FullSnowRaw) return Scale;
        long width = SnowStartsRaw - FullSnowRaw;
        long depth = SnowStartsRaw - temperatureRaw;
        // Smoothstep t²(3-2t), exact fixed-point floor.
        return checked((int)((Int128)depth * depth * (3 * width - 2 * depth) * Scale /
            ((Int128)width * width * width)));
    }

    public static int AgricultureFactorMicro(long temperatureRaw) =>
        Scale - SnowCoverageMicro(temperatureRaw);

    public static ulong LimitAgriculturalOutput(ulong unconstrainedOutput, long temperatureRaw) =>
        checked((ulong)((UInt128)unconstrainedOutput * (uint)AgricultureFactorMicro(temperatureRaw) / Scale));
}
