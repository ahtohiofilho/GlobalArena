namespace GlobalArena.Godot;

/// <summary>Presentation-only cartographic calibration. No economic units
/// or population state are modified. Cargo is the audited common unit.</summary>
internal static class GaCartographicStyle
{
    // Common unit presentation policy, independent of occupation and ownership.
    // The artwork height is a fixed fraction of the projected physical tile width.
    // At the outer tactical zoom band or below the readable pixel budget, only
    // locality markers remain. These are initial visual calibration parameters.
    internal const float UnitTileWidthFraction = 0.46f;
    internal const float UnitMinimumReadablePixels = 20f;
    internal const float UnitFarZoomRatio = 0.995f;

    internal static float UnitArtScale(float projectedTileWidth, float zoomRatio, float referenceArtPixels)
    {
        if (!float.IsFinite(projectedTileWidth) || !float.IsFinite(zoomRatio) ||
            !float.IsFinite(referenceArtPixels) || referenceArtPixels <= 0f ||
            zoomRatio >= UnitFarZoomRatio) return 0f;
        float artPixels = projectedTileWidth * UnitTileWidthFraction;
        return artPixels < UnitMinimumReadablePixels ? 0f : artPixels / referenceArtPixels;
    }

    internal const float TradeOutlinePixels = 1f;
    internal const double CargoReferenceMicro = 1_000_000d;
    internal const float TradeLogGain = 2f;
    internal const float MaximumTradeCorePixels = 12f;
    internal const float StrategicTradeOutlinePixels = 0.75f;
    internal const float MaximumStrategicTradeCorePixels = 6.5f;

    internal static int SiteBand(int population)
    {
        if (population < 0) throw new ArgumentOutOfRangeException(nameof(population));
        if (population == 0) return 0;
        int band = 1;
        long threshold = 1;
        while (threshold < population) { threshold *= 2; band++; }
        return band;
    }

    internal static int SiteDiameter(int population)
    {
        int band = SiteBand(population);
        // Keep the former 8px single-worker marker for the 3–4 band.
        // Two smaller bands distinguish one and two workers.
        return band == 0 ? 0 : 2 + 2 * band;
    }

    internal static float TradeWidth(ulong cargoMicro) => cargoMicro == 0UL ? 0f :
        Math.Min(MaximumTradeCorePixels, 1f + TradeLogGain *
            (float)Math.Log2(1d + cargoMicro / CargoReferenceMicro));

    // Same cargo calibration and ordering; reduce only the atlas ink weight.
    // Fixed screen-space mapping, independent of the current market maximum.
    internal static float StrategicTradeWidth(ulong cargoMicro) => cargoMicro == 0UL ? 0f :
        0.5f + 0.5f * TradeWidth(cargoMicro);

    internal static void ExerciseContract()
    {
        if (UnitArtScale(200f, 0.5f, 36f) != 2f * UnitArtScale(100f, 0.8f, 36f) ||
            UnitArtScale(30f, 0.8f, 36f) != 0f ||
            UnitArtScale(200f, 1f, 36f) != 0f ||
            UnitArtScale(float.NaN, 0.5f, 36f) != 0f)
            throw new InvalidOperationException("Unit scale and LOD calibration failed.");
        int[] population = { 0, 1, 2, 3, 4, 5, 8, 9, 16, 17 };
        int[] expected = { 0, 1, 2, 3, 3, 4, 4, 5, 5, 6 };
        int[] expectedDiameters = { 0, 4, 6, 8, 8, 10, 10, 12, 12, 14 };
        for (int i = 0; i < population.Length; i++)
            if (SiteBand(population[i]) != expected[i] || SiteDiameter(population[i]) != expectedDiameters[i])
                throw new InvalidOperationException("Population band or diameter differs from user contract.");
        if (SiteDiameter(int.MaxValue) <= SiteDiameter(17))
            throw new InvalidOperationException("Large populations must retain monotonic marker growth.");
        if (TradeWidth(0) != 0f || TradeWidth(1_000_000) >= TradeWidth(2_000_000) ||
            TradeWidth(2_000_000) >= TradeWidth(4_000_000) ||
            TradeWidth(ulong.MaxValue) > MaximumTradeCorePixels || TradeOutlinePixels != 1f)
            throw new InvalidOperationException("Cartographic trade calibration failed.");
        ulong[] cargo = { 0UL, 1UL, 1_000_000UL, 2_000_000UL, 4_000_000UL, 16_000_000UL, ulong.MaxValue };
        for (int i = 0; i < cargo.Length; i++)
        {
            float width = StrategicTradeWidth(cargo[i]);
            if (width > MaximumStrategicTradeCorePixels || width > TradeWidth(cargo[i]) ||
                (cargo[i] == 0UL ? width != 0f : width < 1f) ||
                (i > 0 && width < StrategicTradeWidth(cargo[i - 1])))
                throw new InvalidOperationException("Strategic trade hierarchy failed.");
        }
        if (StrategicTradeWidth(1_000_000UL) >= StrategicTradeWidth(2_000_000UL) ||
            StrategicTradeWidth(2_000_000UL) >= StrategicTradeWidth(4_000_000UL) ||
            StrategicTradeWidth(ulong.MaxValue) != MaximumStrategicTradeCorePixels ||
            StrategicTradeOutlinePixels >= TradeOutlinePixels)
            throw new InvalidOperationException("Strategic trade compression must preserve visible hierarchy.");
    }
}
