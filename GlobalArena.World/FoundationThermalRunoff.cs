namespace GlobalArena.World;

public enum FoundationThermalRunoffProfile : byte
{
    R243P = 0,
    R243Q = 1,
    // Detached WORLDGEN-09D3 comparisons only.
    SnowTransitionAudit = 2,
    SnowOnsetAudit = 3
}

/// <summary>R243P opt-in response to the signed thermal index, not Celsius.
/// A continuous experimental fraction; fixed-point rounding only at output.
/// Retention is an accounting proxy, not simulated snow storage or melting.</summary>
public static class FoundationThermalRunoff
{
    public const long Scale = 1_000_000L;
    public const long CenterRaw = (FoundationLandClimateResponse.SnowStartsRaw +
        FoundationLandClimateResponse.FullSnowRaw) / 2;
    // R243Q shifts the center colder by one third of the existing snow span.
    // Keep the slope identical so the response never decreases at any temperature.
    public const long R243QCenterRaw = CenterRaw -
        (FoundationLandClimateResponse.SnowStartsRaw - FoundationLandClimateResponse.FullSnowRaw) / 3;
    // Half the existing snow-transition span is three logistic units.
    public const double SensitivityPerNormalizedUnit =
        6.0 * Scale / (FoundationLandClimateResponse.SnowStartsRaw -
            FoundationLandClimateResponse.FullSnowRaw);

    public static double LiquidFraction(long temperatureRaw,
        FoundationThermalRunoffProfile profile = FoundationThermalRunoffProfile.R243P)
    {
        if (temperatureRaw < -Scale || temperatureRaw > Scale)
            throw new ArgumentOutOfRangeException(nameof(temperatureRaw));
        long center = profile switch
        {
            FoundationThermalRunoffProfile.R243P => CenterRaw,
            FoundationThermalRunoffProfile.R243Q => R243QCenterRaw,
            FoundationThermalRunoffProfile.SnowTransitionAudit => FoundationLandClimateResponse.SnowStartsRaw,
            FoundationThermalRunoffProfile.SnowOnsetAudit => FoundationLandClimateResponse.SnowStartsRaw +
                (FoundationLandClimateResponse.SnowStartsRaw-FoundationLandClimateResponse.FullSnowRaw)/2,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        return 1.0 / (1.0 + Math.Exp(-SensitivityPerNormalizedUnit *
            (temperatureRaw - center) / Scale));
    }

    public static long LiquidRaw(long moistureRaw, long temperatureRaw,
        FoundationThermalRunoffProfile profile = FoundationThermalRunoffProfile.R243P)
    {
        if (moistureRaw < 0 || moistureRaw > Scale)
            throw new ArgumentOutOfRangeException(nameof(moistureRaw));
        return checked((long)Math.Round(moistureRaw * LiquidFraction(temperatureRaw, profile),
            MidpointRounding.AwayFromZero));
    }
}
