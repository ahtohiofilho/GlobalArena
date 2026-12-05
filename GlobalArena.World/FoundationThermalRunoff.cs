namespace GlobalArena.World;

/// <summary>R243P opt-in response to the signed thermal index, not Celsius.
/// A continuous experimental fraction; fixed-point rounding only at output.
/// Retention is an accounting proxy, not simulated snow storage or melting.</summary>
public static class FoundationThermalRunoff
{
    public const long Scale = 1_000_000L;
    public const long CenterRaw = (FoundationLandClimateResponse.SnowStartsRaw +
        FoundationLandClimateResponse.FullSnowRaw) / 2;
    // Half the existing snow-transition span is three logistic units.
    public const double SensitivityPerNormalizedUnit =
        6.0 * Scale / (FoundationLandClimateResponse.SnowStartsRaw -
            FoundationLandClimateResponse.FullSnowRaw);

    public static double LiquidFraction(long temperatureRaw)
    {
        if (temperatureRaw < -Scale || temperatureRaw > Scale)
            throw new ArgumentOutOfRangeException(nameof(temperatureRaw));
        return 1.0 / (1.0 + Math.Exp(-SensitivityPerNormalizedUnit *
            (temperatureRaw - CenterRaw) / Scale));
    }

    public static long LiquidRaw(long moistureRaw, long temperatureRaw)
    {
        if (moistureRaw < 0 || moistureRaw > Scale)
            throw new ArgumentOutOfRangeException(nameof(moistureRaw));
        return checked((long)Math.Round(moistureRaw * LiquidFraction(temperatureRaw),
            MidpointRounding.AwayFromZero));
    }
}
