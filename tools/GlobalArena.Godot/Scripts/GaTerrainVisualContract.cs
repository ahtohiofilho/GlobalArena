using GlobalArena.World;

namespace GlobalArena.Godot;

/// <summary>Presentation-only taxonomy for terrain artwork. No new biome,
/// fertility, slope, transport, economy or world-generation classification.</summary>
internal static class GaTerrainVisualContract
{
    internal enum Altitude { Flat, Highland, Mountain }
    internal enum Humidity { Arid, Fertile, Humid }

    // Follow the existing continuous relief palette's relative breakpoints.
    internal const double HighlandStart = .35, MountainStart = .70;
    // Collapse the generator's two middle moisture categories into one
    // presentation category, preserving its existing extreme boundaries.
    internal const long MoistureScale = ExperimentalRandomMoisturePatchGenerator.Scale;
    internal const long AridEnd = 250_000, HumidStart = 750_000;

    internal readonly record struct Key(FoundationFineSurfaceKind Surface,
        Altitude? Relief, Humidity? Moisture);

    internal static Altitude ClassifyAltitude(double relative)
    {
        if (!double.IsFinite(relative) || relative < 0 || relative > 1)
            throw new ArgumentOutOfRangeException(nameof(relative));
        return relative < HighlandStart ? Altitude.Flat :
            relative < MountainStart ? Altitude.Highland : Altitude.Mountain;
    }

    internal static Humidity ClassifyHumidity(long raw)
    {
        if (raw < 0 || raw > MoistureScale)
            throw new ArgumentOutOfRangeException(nameof(raw));
        return raw < AridEnd ? Humidity.Arid : raw < HumidStart ? Humidity.Fertile : Humidity.Humid;
    }

    internal static Key Read(FoundationFineFirstPhysicalGeography physical, int index, long maximumElevation)
    {
        var surface = physical.SurfaceAtIndex(index);
        if (surface != FoundationFineSurfaceKind.Land)
            return new Key(surface, null, null);
        long elevation = physical.FineElevationRaw[index];
        if (maximumElevation < elevation || maximumElevation <= physical.SeaLevelRaw)
            throw new ArgumentOutOfRangeException(nameof(maximumElevation));
        double relative = ((double)elevation - physical.SeaLevelRaw) /
            ((double)maximumElevation - physical.SeaLevelRaw);
        return new Key(surface, ClassifyAltitude(relative), ClassifyHumidity(physical.FineMoistureRaw[index]));
    }

    // F.3 will consume this signed weight only in the tactical color path.
    // A smooth, continuous neutral middle avoids banding at the thresholds.
    internal static double ExtremeWeight(long raw)
    {
        _ = ClassifyHumidity(raw);
        static double Smooth(double t) => t * t * (3 - 2 * t);
        if (raw < AridEnd) return -Smooth((AridEnd - raw) / (double)AridEnd);
        if (raw > HumidStart) return Smooth((raw - HumidStart) / (double)(MoistureScale - HumidStart));
        return 0;
    }

    internal static void AssertContract(FoundationFineFirstPhysicalGeography physical)
    {
        if (ClassifyAltitude(0) != Altitude.Flat ||
            ClassifyAltitude(.349999) != Altitude.Flat ||
            ClassifyAltitude(.35) != Altitude.Highland ||
            ClassifyAltitude(.699999) != Altitude.Highland ||
            ClassifyAltitude(.70) != Altitude.Mountain ||
            ClassifyAltitude(1) != Altitude.Mountain ||
            ClassifyHumidity(0) != Humidity.Arid ||
            ClassifyHumidity(249_999) != Humidity.Arid ||
            ClassifyHumidity(250_000) != Humidity.Fertile ||
            ClassifyHumidity(749_999) != Humidity.Fertile ||
            ClassifyHumidity(750_000) != Humidity.Humid ||
            ClassifyHumidity(MoistureScale) != Humidity.Humid)
            throw new InvalidOperationException("Terrain visual band boundary contract failed.");

        var keys = (from altitude in new[] { 0d, .5, 1d }
                    from moisture in new[] { 0L, 500_000L, MoistureScale }
                    select new Key(FoundationFineSurfaceKind.Land,
                        ClassifyAltitude(altitude), ClassifyHumidity(moisture))).ToHashSet();
        if (keys.Count != 9 || ExtremeWeight(0) != -1 || ExtremeWeight(MoistureScale) != 1 ||
            ExtremeWeight(AridEnd) != 0 || ExtremeWeight(500_000) != 0 ||
            ExtremeWeight(HumidStart) != 0 ||
            ExtremeWeight(125_000) != -.5 || ExtremeWeight(875_000) != .5)
            throw new InvalidOperationException("Terrain visual composition or humidity weight failed.");
        double previous = -1;
        for (long raw = 0; raw <= MoistureScale; raw += 1000)
        {
            double weight = ExtremeWeight(raw);
            if (weight < previous || weight < -1 || weight > 1 ||
                (raw >= AridEnd && raw <= HumidStart && weight != 0))
                throw new InvalidOperationException("Humidity weight is not monotone and neutral in the middle.");
            previous = weight;
        }

        // Read the production fixture's actual signed fields, not new samples.
        long maximum = physical.FineElevationRaw.Max();
        long minimum = physical.FineElevationRaw.Min();
        for (int i = 0; i < physical.FineElevationRaw.Count; i++)
        {
            var key = Read(physical, i, maximum);
            var surface = physical.SurfaceAtIndex(i);
            if (surface == FoundationFineSurfaceKind.Land)
            {
                long thermal = physical.FineTemperatureRaw[i];
                float snow = CanonicalEconomyReliefPalette.ContinuousLandSnowWeight(thermal);
                int factor = FoundationLandClimateResponse.AgricultureFactorMicro(thermal);
                if (Math.Abs(snow + factor / (float)FoundationLandClimateResponse.Scale - 1f) > 0.000001f)
                    throw new InvalidOperationException($"Rendered land snow diverges from agricultural climate factor at {i}.");
                if (factor == 0 &&
                    !CanonicalEconomyReliefPalette.FromSignedFineSurface(physical, i, minimum, maximum).IsEqualApprox(new global::Godot.Color("#edf3ee")))
                    throw new InvalidOperationException($"Frozen land did not render as full snow at {i}.");
            }
            if (key.Surface != surface ||
                (surface == FoundationFineSurfaceKind.Land
                    ? !keys.Contains(key)
                    : key.Relief.HasValue || key.Moisture.HasValue))
                throw new InvalidOperationException($"Terrain visual surface mismatch at {i}.");
        }
        global::Godot.GD.Print("GA_NEXT_R238C_CLIMATE_VISUAL_PASS signed_thermal=true snow_agriculture_complement=true");
        global::Godot.GD.Print("GA_NEXT_R2372F1_TERRAIN_CONTRACT_PASS nine_land_keys=true surface_priority=true signed_fields=true neutral_middle=true boundaries=true");
    }
}
