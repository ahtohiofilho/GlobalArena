using Godot;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class TacticalContextPreview
{
    private bool _humidityExperiment;
    internal bool HumidityExperimentEnabled => _humidityExperiment;
    // The production cartographic chart does not use legacy additive buffers.
    internal bool CanToggleHumidity => _localSitesEnabled && _showExperimentalTerrain &&
        _authoritativeFineEconomy is not null && _surface?.Mesh is ArrayMesh &&
        _extendedPhysicalTiles.Count == 0 && _polygons.Count != 0 && !_pressed;

    internal void ToggleHumidityExperiment()
    {
        if (!CanToggleHumidity) return;
        bool next = !_humidityExperiment;
        var old = (ArrayMesh)_surface!.Mesh!;
        var arrays = old.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        // Open() emits an unindexed triangle fan for each polygon, in this
        // exact order. Verify the mapping before swapping any render resource.
        if (old.GetSurfaceCount() != 1 || indices.Length != 0 ||
            vertices.Length != _polygons.Sum(p => p.Degree * 3))
            throw new InvalidOperationException("Unexpected tactical surface layout for humidity comparison.");
        var colors = new Color[vertices.Length];
        int cursor = 0;
        var fine = _authoritativeFineEconomy!;
        foreach (var tile in _polygons)
        {
            var center = _tileCenters[tile.Id];
            var tint = CanonicalEconomyReliefPalette.FromSignedFineSurface(fine,
                checked((int)tile.Id - 1), _economyReliefMinimum, _economyReliefMaximum, next);
            for (int j = 0; j < tile.Degree; j++)
            {
                if (vertices[cursor] != center)
                    throw new InvalidOperationException("Tactical tile order changed during humidity comparison.");
                colors[cursor++] = tint;
                colors[cursor++] = tint;
                colors[cursor++] = tint;
            }
        }
        arrays[(int)Mesh.ArrayType.Color] = colors;
        var replacement = new ArrayMesh();
        replacement.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (replacement.GetSurfaceCount() != 1)
        {
            replacement.Dispose();
            throw new InvalidOperationException("Humidity surface replacement failed.");
        }
        _surface.Mesh = replacement;
        _humidityExperiment = next;
        old.Dispose();
        GD.Print($"GA_NEXT_R2372F3_HUMIDITY_TOGGLE enabled={next} color_only=true");
    }

    internal void AssertHumidityExperiment()
    {
        if (!CanToggleHumidity || !_humidityExperiment)
            throw new InvalidOperationException("Production humidity experiment not enabled.");
        var fine = _authoritativeFineEconomy!;
        var baseColor = new Color("#819e61");
        var dry = CanonicalEconomyReliefPalette.WithHumidity(baseColor, 0);
        var wet = CanonicalEconomyReliefPalette.WithHumidity(baseColor, GaTerrainVisualContract.MoistureScale);
        if (dry == baseColor || wet == baseColor || dry.R <= baseColor.R ||
            wet.R >= baseColor.R || dry == wet)
            throw new InvalidOperationException("Humidity extreme accent direction failed.");
        // Explicit synthetic endpoints in addition to every signed real tile.
        // Preserve the exact pre-experiment result, rather than allowing an
        // epsilon for protected colors or changing the baseline snow palette.
        foreach (var relief in new[] { baseColor, new Color("#5fa079"), new Color("#aa8159"), new Color("#e4e6e3") })
        {
            var originalSnow = relief.Lerp(new Color("#edf3ee"), 1f);
            foreach (long raw in new[] { 0L, 250_000L, 500_000L, 750_000L, GaTerrainVisualContract.MoistureScale })
            {
                if (CanonicalEconomyReliefPalette.ComposeLand(relief, raw, 1f, true) != originalSnow ||
                    CanonicalEconomyReliefPalette.ComposeLand(relief, raw, 1f, false) != originalSnow)
                    throw new InvalidOperationException($"Full snow failed exact legacy color: moisture={raw}, relief={relief}.");
                if (raw >= 250_000L && raw <= 750_000L)
                    foreach (float snowWeight in new[] { 0f, .25f, .5f, .75f, 1f })
                        if (CanonicalEconomyReliefPalette.ComposeLand(relief, raw, snowWeight, true) !=
                            relief.Lerp(new Color("#edf3ee"), snowWeight))
                            throw new InvalidOperationException($"Neutral moisture changed legacy color: moisture={raw}, snow={snowWeight}.");
            }
        }
        static float Delta(Color a, Color b) => Math.Max(Math.Max(Math.Abs(a.R-b.R), Math.Abs(a.G-b.G)), Math.Abs(a.B-b.B));
        for (int i = 0; i < fine.FineElevationRaw.Count; i++)
        {
            var baseline = CanonicalEconomyReliefPalette.FromSignedFineSurface(fine, i, _economyReliefMinimum, _economyReliefMaximum);
            var experiment = CanonicalEconomyReliefPalette.FromSignedFineSurface(fine, i, _economyReliefMinimum, _economyReliefMaximum, true);
            float snow = CanonicalEconomyReliefPalette.ContinuousLandSnowWeight(fine.FineTemperatureRaw[i]);
            if (fine.SurfaceAtIndex(i) != FoundationFineSurfaceKind.Land ||
                GaTerrainVisualContract.ExtremeWeight(fine.FineMoistureRaw[i]) == 0 || snow == 1)
            {
                if (baseline != experiment)
                    throw new InvalidOperationException(
                        $"Humidity changed protected color: tile={i + 1}, surface={fine.SurfaceAtIndex(i)}, " +
                        $"moisture={fine.FineMoistureRaw[i]}, snow={snow:R}, baseline={baseline}, experiment={experiment}, delta={Delta(baseline, experiment):R}.");
            }
            else if (Delta(baseline, experiment) > CanonicalEconomyReliefPalette.HumidityBlendCap * (1-snow) + .00001f)
                throw new InvalidOperationException("Humidity exceeded the bounded accent budget.");
        }
        var camera = TacticalCameraState;
        var selected = SelectedCanonicalPhysicalTileId;
        var edgeMesh = _edges!.Mesh;
        var overlay = _territoryBoundaries!.Mesh;
        var initial = ((ArrayMesh)_surface!.Mesh!).SurfaceGetArrays(0);
        var positions = initial[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var colors = initial[(int)Mesh.ArrayType.Color].AsColorArray();
        ToggleHumidityExperiment();
        if (_humidityExperiment) throw new InvalidOperationException("Humidity did not switch off.");
        var off = ((ArrayMesh)_surface.Mesh!).SurfaceGetArrays(0);
        int cursor = 0;
        var offColors = off[(int)Mesh.ArrayType.Color].AsColorArray();
        foreach (var tile in _polygons)
        {
            var expected = CanonicalEconomyReliefPalette.FromSignedFineSurface(fine,
                checked((int)tile.Id - 1), _economyReliefMinimum, _economyReliefMaximum);
            for (int j = 0; j < tile.Degree * 3; j++)
                if (Delta(offColors[cursor++], expected) > .005f)
                    throw new InvalidOperationException("Actual baseline mesh color differs from canonical palette.");
        }
        ToggleHumidityExperiment();
        var restored = ((ArrayMesh)_surface.Mesh!).SurfaceGetArrays(0);
        if (!_humidityExperiment ||
            !positions.SequenceEqual(off[(int)Mesh.ArrayType.Vertex].AsVector3Array()) ||
            !positions.SequenceEqual(restored[(int)Mesh.ArrayType.Vertex].AsVector3Array()) ||
            !colors.SequenceEqual(restored[(int)Mesh.ArrayType.Color].AsColorArray()) ||
            _edges.Mesh != edgeMesh || _territoryBoundaries.Mesh != overlay ||
            TacticalCameraState != camera || SelectedCanonicalPhysicalTileId != selected ||
            !HasSurfaceAlignedTacticalGrid())
            throw new InvalidOperationException("Humidity comparison altered camera, geometry, overlays or selection.");
    }
}
