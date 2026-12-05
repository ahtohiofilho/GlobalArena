using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

// Explicit QA filter over actual authorized published ink; never adds cargo or routes.
internal static class GaRiverTradeFrameQa
{
    internal static bool Longitudinal(FoundationMixedTradeGeometrySegment s) =>
        (s.A.Kind == FoundationMixedTradeAnchorKind.RiverMidpoint && s.B.Kind == FoundationMixedTradeAnchorKind.BoundaryVertex) ||
        (s.B.Kind == FoundationMixedTradeAnchorKind.RiverMidpoint && s.A.Kind == FoundationMixedTradeAnchorKind.BoundaryVertex);

    internal static void Require()
    {
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R244L_RIVER_FRAME") != "1")
            throw new InvalidOperationException("Explicit river frame QA required.");
    }
}

public partial class GlobePreview
{
    private bool _riverOnlyQa;
    private IEnumerable<GaTradeRenderBand> RiverBandsQa()
    {
        var rows = _authorizedGlobeTrade?.MixedSegments ?? throw new InvalidOperationException("Missing published river geometry.");
        if (rows.Count != _mixedSphericalTradeBands.Count) throw new InvalidOperationException("Globe band mismatch.");
        return rows.Zip(_mixedSphericalTradeBands).Where(x => GaRiverTradeFrameQa.Longitudinal(x.First)).Select(x => x.Second);
    }
    internal Vector3 FocusPublishedRiverQa()
    {
        GaRiverTradeFrameQa.Require();
        var b = RiverBandsQa().First();
        var focus = (b.A + b.B).Normalized();
        CenterOnGeography(focus);
        return focus;
    }
    internal void SetRiverOnlyQa(bool enabled)
    {
        GaRiverTradeFrameQa.Require();
        _riverOnlyQa = enabled;
        _sphericalTradeInk?.QueueRedraw();
    }
}

public partial class TacticalContextPreview
{
    private bool _riverOnlyQa;
    private IEnumerable<GaTradeRenderBand> RiverBandsQa()
    {
        var rows = _lastAuthorizedTrade?.MixedSegments ?? throw new InvalidOperationException("Missing published tactical geometry.");
        var bands = BuildMixedTacticalTradeBands(rows.Where(GaRiverTradeFrameQa.Longitudinal).ToArray());
        if (bands.Any(b => !_mixedTacticalTradeBands.Contains(b))) throw new InvalidOperationException("Not published tactical ink.");
        return bands;
    }
    internal void SetRiverOnlyQa(bool enabled)
    {
        GaRiverTradeFrameQa.Require();
        if (enabled && !RiverBandsQa().Any()) throw new InvalidOperationException("No resident river half-reach.");
        _riverOnlyQa = enabled;
        _tradeInk?.QueueRedraw();
    }
}

public partial class Main
{
    private async Task AssertPublishedRiverFrame(FoundationTacticalHumanAiTurnHost host,
        IReadOnlyList<FoundationMixedTradeGeometrySegment> reaches, string directory)
    {
        GaRiverTradeFrameQa.Require();
        var globe = _strategicGlobe ?? throw new InvalidOperationException("Missing globe.");
        var map = _tacticalPreview ?? throw new InvalidOperationException("Missing tactical map.");
        var view = host.GetLastClosedEconomicTradeView(_humanCivilization);
        var segments = view.MixedSegments ?? throw new InvalidOperationException("Missing publication.");
        var topology = host.Incidence.FineTopology;
        var cartography = globe.R243WCartography ?? throw new InvalidOperationException("Missing river cartography.");
        var navigable = cartography.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)
            .Select(r => r.Hydraulic.Edge.Flow.Edge.Value).ToHashSet();
        foreach (var row in reaches)
        {
            var river = row.A.Kind == FoundationMixedTradeAnchorKind.RiverMidpoint ? row.A : row.B;
            var vertex = river == row.A ? row.B : row.A;
            if (!segments.Contains(row) || row.TotalCargoMicro == 0UL || !navigable.Contains(river.Ordinal) ||
                !topology.Edges[checked((int)river.Ordinal - 1)].IncidentVertexIds.Any(v => v.Value == vertex.Ordinal))
                throw new InvalidOperationException("River freight does not match signed publication.");
        }
        var hash = host.StateHash;
        var original = map.CenterGeography;
        var zoom = map.TacticalCameraState.Zoom;
        try
        {
            map.CenterOnGeography(globe.FocusPublishedRiverQa());
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            map.AssertMixedTacticalPublication(segments);
            map.SetRiverOnlyQa(true);
            await AssertMixedTacticalPixels(host, directory);
            map.SetRiverOnlyQa(false);
            globe.SetRiverOnlyQa(true);
            await AssertRenderedStrategicTrade(host, directory, riverOnly: true);
        }
        finally
        {
            map.SetRiverOnlyQa(false);
            globe.SetRiverOnlyQa(false);
            map.CenterOnGeography(original);
            globe.CenterOnGeography(original);
        }
        if (host.StateHash != hash || original.Dot(map.CenterGeography) < 0.99999f ||
            Math.Abs(map.TacticalCameraState.Zoom - zoom) > 0.00001f)
            throw new InvalidOperationException("River frame changed world or navigation.");
        GD.Print($"GA_NEXT_R244L_FRAME_PASS cycle={view.EconomicCycleOrdinal} half_reaches={reaches.Count} tactical=true atlas=true published_only=true");
    }
}
