using System;
using System.Collections.Generic;

namespace GlobalArena.World;

/// <summary>
/// Experimental 01C temperature field on the SAME spherical cells and elevations
/// as the 01B tactical candidate. Does not alter canonical climate generators.
/// North axis is positive Z in canonical geometry, independent of the camera.
/// </summary>
public static class ExperimentalGeographicTemperatureGenerator
{
    public const long Scale = 1_000_000L;

    public static IReadOnlyList<long> Generate(
        StrategicSphericalGeometry geometry,
        IReadOnlyList<long> elevations)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(elevations);
        if (geometry.Cells.Count != elevations.Count)
            throw new ArgumentException("The temperature field must share every terrain cell.", nameof(elevations));

        var result = new long[elevations.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var center = geometry.Cells[i].Center;
            var length = Math.Sqrt(center.X * center.X + center.Y * center.Y + center.Z * center.Z);
            if (!double.IsFinite(length) || length <= 0.0)
                throw new ArgumentException("Invalid spherical cell center.", nameof(geometry));
            var sineLatitude = Math.Clamp(center.Z / length, -1.0, 1.0);
            result[i] = ComputeRaw(sineLatitude, elevations[i]);
        }
        return Array.AsReadOnly(result);
    }

    /// <summary>
    /// A deterministic, season-neutral baseline. Latitude argument is sin(latitude)
    /// derived from the canonical Z axis; normalized elevation is from 01B.
    /// This is a prototype thermal index, not calibrated Celsius.
    /// </summary>
    // One fixed thermal response scale for the calibrated positive
    // sea-relative relief. This is a climate coefficient, not a second
    // physical field; both altitude and depth terms use this same datum.
    internal static double ThermalElevationRaw(long elevationRaw,long? calibratedSeaLevelRaw)
        => calibratedSeaLevelRaw is long sea && elevationRaw > sea
            // Round the response coordinate once in the same fixed-point
            // units as the source. For F(h)=round(9h/5), round(5F(h)/9)=h
            // for every nonnegative integer h. Avoid double rounding in
            // the base thermal index and moisture composition.
            ? checked(sea+(long)(((Int128)(elevationRaw-sea)*5+4)/9))
            : elevationRaw;

    public static long ComputeRaw(double sineLatitude, long elevationRaw, bool extendedElevation = false, long? calibratedSeaLevelRaw = null)
    {
        if (!double.IsFinite(sineLatitude) || sineLatitude < -1.0 || sineLatitude > 1.0)
            throw new ArgumentOutOfRangeException(nameof(sineLatitude));
        // Calibrated physical relief includes volcanic subsidence below
        // the old normalized parent range. Keep the legacy bounds for
        // all other callers; temperature still saturates normally.
        if ((elevationRaw < -Scale && !(extendedElevation && calibratedSeaLevelRaw.HasValue)) ||
            (!extendedElevation && elevationRaw > Scale))
            throw new ArgumentOutOfRangeException(nameof(elevationRaw));

        // Equator ~0.75, poles ~-0.75. Elevation cooling applies above sea level.
        var latitudinal = 0.75 - 1.50 * Math.Abs(sineLatitude);
        // Calibrated land geometry uses a larger height unit response scale.
        // Keep temperature at the actual sea datum continuous, then apply
        // the fixed 5/9 lapse response above it. No change to physical heights.
        double altitudeCooling = 0.35 * Math.Max(0.0,ThermalElevationRaw(elevationRaw,calibratedSeaLevelRaw)/Scale);
        var normalized = Math.Clamp(latitudinal - altitudeCooling, -1.0, 1.0);
        return checked((long)Math.Round(normalized * Scale, MidpointRounding.AwayFromZero));
    }
}