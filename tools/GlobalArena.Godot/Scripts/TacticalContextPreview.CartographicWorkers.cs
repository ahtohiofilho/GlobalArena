using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Godot;

namespace GlobalArena.Godot;

public partial class TacticalContextPreview
{
    // Cartographic production overlay. Legacy occupation badges and their
    // canonical membership remain unchanged. A single own workforce sprite
    // per physical tile consolidates those groups for map readability, never for orders.
    internal ulong? CartographicWorkerOwner { get; set; }
    internal event Action<ulong, bool>? CartographicWorkerPicked;
    private sealed record CartographicWorkerMark(ulong Tile, ulong[] Members, Vector3 Anchor,
        Vector2[] Contour, Panel Frame, TextureRect Art, Label Count, GaWorkerCommandStamp Stamp);
    private readonly List<CartographicWorkerMark> _cartographicWorkers = new();
    private readonly Dictionary<ulong, ulong> _lastCartographicWorker = new();
    private const float WorkerMapArtSize = 36f;
    private IReadOnlyDictionary<ulong, GaWorkerStampState> _workerStamps = new Dictionary<ulong, GaWorkerStampState>();

    internal void SetCartographicWorkerStamps(IReadOnlyDictionary<ulong, GaWorkerStampState> stamps)
    {
        _workerStamps = stamps;
        foreach (var mark in _cartographicWorkers) RefreshCartographicStamp(mark);
        PositionCartographicWorkers();
    }

    private void RefreshCartographicStamp(CartographicWorkerMark mark)
    {
        var states = mark.Members.Where(_workerStamps.ContainsKey).Select(id => _workerStamps[id]).ToArray();
        GaWorkerStampState? state = states.Length == 0 ? null :
            states.Length == mark.Members.Length && states.All(s => s.Key == states[0].Key)
                ? new GaWorkerStampState(states[0].Key, states.Any(s => s.Pending))
                : new GaWorkerStampState("queue", states.Any(s => s.Pending));
        if (ContextualWorkerArt && mark.Members.Any(IsCartographicMovement))
            state = new GaWorkerStampState("move", states.Any(s => s.Key == "move" && s.Pending));
        mark.Stamp.Present(state);
    }
    // R238 manual homologation profile: resident workers are represented
    // by population dots. Keep historical QA fixtures on their old contract.
    private static bool ContextualWorkerArt => GaExplicitEconomicQaConfiguration.BalancedEconomyPreviewEnabled;

    private bool IsCartographicMovement(ulong id) =>
        _displayWorkers.Any(w => w.Id.Value == id && w.Activity == GlobalArena.Runtime.PhysicalWorkerActivity.Traveling) ||
        (_workerStamps.TryGetValue(id, out var stamp) && stamp.Key == "move");

    private bool ShouldShowCartographicWorker(CartographicWorkerMark mark) =>
        !ContextualWorkerArt || mark.Members.Any(id => _cartographicSelectedWorkers.Contains(id) || IsCartographicMovement(id));

    private const int WorkerMapLayer = 20;
    private readonly HashSet<ulong> _cartographicSelectedWorkers = new();

    internal void ClearCartographicInteractionSelection()
    {
        SelectPhysicalTile(null);
        SetR227Hover(null);
        HoverWorkerBadge(null);
        SetCartographicWorkerSelection(Array.Empty<ulong>());
    }

    // Compare actual inherited canvas order, not just nominal window constants.
    private static int EffectiveCartographicZ(CanvasItem item)
    {
        int z = item.ZIndex;
        while (item.ZAsRelative && item.GetParent() is CanvasItem parent)
        {
            z += parent.ZIndex;
            item = parent;
        }
        return z;
    }

    internal void AssertCartographicWindowLayers(params Control[] windows)
    {
        if (_cartographicWorkers.Count == 0 || !ClipContents)
            throw new InvalidOperationException("Layer test requires a clipped map with actual worker marks.");
        int mapTop = _cartographicWorkers.Max(m => EffectiveCartographicZ(m.Frame));
        foreach (var window in windows)
            if (EffectiveCartographicZ(window) <= mapTop)
                throw new InvalidOperationException($"Window {window.Name} can be overdrawn by tactical units.");
        GD.Print("GA_NEXT_R2372I2_WINDOW_LAYER_PASS real_controls=true map_below_windows=true clipped=true");
    }

    internal void SetCartographicWorkerSelection(IEnumerable<ulong> ids)
    {
        _cartographicSelectedWorkers.Clear();
        _cartographicSelectedWorkers.UnionWith(ids);
        foreach (var mark in _cartographicWorkers) RefreshCartographicWorkerSelection(mark);
        PositionCartographicWorkers();
    }

    private void RefreshCartographicWorkerSelection(CartographicWorkerMark mark)
    {
        bool selected = mark.Members.Any(_cartographicSelectedWorkers.Contains);
        var style = (StyleBoxFlat)mark.Frame.GetThemeStylebox("panel");
        int width = selected ? 1 : 0;
        style.BorderWidthLeft = style.BorderWidthTop = style.BorderWidthRight = style.BorderWidthBottom = width;
        mark.Frame.ZIndex = WorkerMapLayer + (selected ? 1 : 0);
    }

    private void ClearCartographicWorkers()
    {
        foreach (var mark in _cartographicWorkers)
        {
            RemoveChild(mark.Frame);
            mark.Frame.QueueFree();
        }
        _cartographicWorkers.Clear();
    }

    private void RebuildCartographicWorkers()
    {
        if (!_localSitesEnabled || !CartographicWorkerOwner.HasValue) return;
        ulong owner = CartographicWorkerOwner.Value;
        var own = _displayWorkers.Where(w => w.Owner.Value == owner && w.TacticalTileId.HasValue)
            .GroupBy(w => w.TacticalTileId!.Value.FineStrategicCellId.Value)
            .ToDictionary(g => g.Key, g => g.Select(w => w.Id.Value).OrderBy(id => id).ToArray());
        foreach (var tile in _lastCartographicWorker.Keys.Where(k => !own.ContainsKey(k)).ToArray())
            _lastCartographicWorker.Remove(tile);
        foreach (var group in own.OrderBy(p => p.Key))
        {
            if (!TryGetSitePolygonContour(group.Key, out var contour)) continue;
            var centroid = SitePolygonAreaCentroid(contour);
            var anchor = new Vector3(centroid.X, 0f, centroid.Y);
            var members = group.Value;
            var frame = new Panel { MouseFilter = MouseFilterEnum.Ignore, Visible = false, ZIndex = WorkerMapLayer };
            var style = new StyleBoxFlat { BgColor = Colors.Transparent,
                BorderColor = new Color("#f5f5f5"),
                BorderWidthLeft = 0, BorderWidthTop = 0,
                BorderWidthRight = 0, BorderWidthBottom = 0 };
            frame.AddThemeStyleboxOverride("panel", style);
            var art = new TextureRect { MouseFilter = MouseFilterEnum.Ignore,
                Texture = GaEntityArt.WorkerFor(owner), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = new Vector2(WorkerMapArtSize, WorkerMapArtSize) };
            frame.AddChild(art);
            var count = new Label { MouseFilter = MouseFilterEnum.Ignore,
                Text = members.Length.ToString(CultureInfo.InvariantCulture),
                HorizontalAlignment = HorizontalAlignment.Center, Visible = !ContextualWorkerArt && members.Length > 1 };
            count.AddThemeFontSizeOverride("font_size", 12);
            count.AddThemeColorOverride("font_color", Colors.White);
            count.AddThemeColorOverride("font_outline_color", Colors.Black);
            count.AddThemeConstantOverride("outline_size", 4);
            frame.AddChild(count);
            AddChild(frame);
            float width = Math.Max(WorkerMapArtSize, count.GetCombinedMinimumSize().X + 4f);
            // Count is an overlay, not an additional vertical footprint.
            frame.Size = new Vector2(width, WorkerMapArtSize);
            art.Position = new Vector2((width - WorkerMapArtSize) * .5f, 0);
            count.Position = new Vector2(0, WorkerMapArtSize - 18f);
            count.Size = new Vector2(width, 18f);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            var stamp = new GaWorkerCommandStamp(15f) { Position = new Vector2(width - 15f, 0) };
            frame.AddChild(stamp);
            var mark = new CartographicWorkerMark(group.Key, members, anchor, contour, frame, art, count, stamp);
            RefreshCartographicStamp(mark);
            _cartographicWorkers.Add(mark);
            RefreshCartographicWorkerSelection(mark);
        }
    }

    // Project the physical polygon independently of city dots and text.
    // The bottom center of the scaled artwork box is the foot reference.
    private bool TryProjectCartographicWorker(Vector3 anchor, out Vector2 screen)
    {
        screen = Vector2.Zero;
        if (_camera is null || _innerViewport is null || Size.X <= 0f || Size.Y <= 0f ||
            _innerViewport.Size.X <= 0 || _innerViewport.Size.Y <= 0 ||
            _camera.IsPositionBehind(anchor)) return false;
        var pixel = _camera.UnprojectPosition(anchor);
        screen = new Vector2(pixel.X * Size.X / _innerViewport.Size.X,
            pixel.Y * Size.Y / _innerViewport.Size.Y);
        return screen.IsFinite() && new Rect2(Vector2.Zero, Size).HasPoint(screen);
    }

    private float ProjectedUnitScale(CartographicWorkerMark mark)
    {
        if (_camera is null || _innerViewport is null || _innerViewport.Size.X <= 0) return 0f;
        float far = _coverViewport ? _coverSize : _originalSize * 2f;
        if (far <= 0f) return 0f;
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        foreach (var vertex in mark.Contour)
        {
            float x = _camera.UnprojectPosition(new Vector3(vertex.X, 0f, vertex.Y)).X;
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
        }
        float tileWidth = (maxX - minX) * Size.X / _innerViewport.Size.X;
        return GaCartographicStyle.UnitArtScale(tileWidth, _camera.Size / far, WorkerMapArtSize);
    }

    private void PositionCartographicWorkers()
    {
        foreach (var mark in _cartographicWorkers)
        {
            bool projected = TryProjectCartographicWorker(mark.Anchor, out var screen);
            float scale = projected ? ProjectedUnitScale(mark) : 0f;
            mark.Frame.Visible = scale > 0f && ShouldShowCartographicWorker(mark);
            if (!mark.Frame.Visible) continue;
            // Apply a single transform to art, count, frame and stamp.
            mark.Frame.Scale = new Vector2(scale, scale);
            mark.Frame.Position = screen - new Vector2(mark.Frame.Size.X * .5f,
                ContextualWorkerArt ? WorkerMapArtSize * .5f : WorkerMapArtSize) * scale;
        }
    }

    private static Rect2 CartographicWorkerBounds(CartographicWorkerMark mark) =>
        new(mark.Frame.Position, mark.Frame.Size * mark.Frame.Scale);

    private CartographicWorkerMark? FindCartographicWorker(Vector2 pixel)
    {
        if (!_localSitesEnabled || !CartographicWorkerOwner.HasValue) return null;
        PositionCartographicWorkers(); // a wheel event may precede the next process frame
        // Match draw priority: selected groups are above other groups, and
        // later siblings are above earlier siblings within the same layer.
        return _cartographicWorkers.Where(m => m.Frame.IsVisibleInTree() &&
            CartographicWorkerBounds(m).HasPoint(pixel))
            .OrderByDescending(m => m.Frame.ZIndex).ThenByDescending(m => m.Frame.GetIndex()).FirstOrDefault();
    }

    private bool PickCartographicWorker(Vector2 pixel, bool extend)
    {
        var mark = FindCartographicWorker(pixel);
        if (mark is null) return false;
        int index = _lastCartographicWorker.TryGetValue(mark.Tile, out var prior)
            ? (Array.IndexOf(mark.Members, prior) + 1) % mark.Members.Length : 0;
        var id = mark.Members[index];
        _lastCartographicWorker[mark.Tile] = id;
        CartographicWorkerPicked?.Invoke(id, extend);
        return true;
    }

    internal void AssertCartographicWorkerPresentation()
    {
        PositionLocalSiteMarkers();
        if (!_localSitesEnabled || !CartographicWorkerOwner.HasValue)
            throw new InvalidOperationException("Production Worker map not enabled.");
        var own = _displayWorkers.Where(w => w.Owner.Value == CartographicWorkerOwner.Value && w.TacticalTileId.HasValue)
            .GroupBy(w => w.TacticalTileId!.Value.FineStrategicCellId.Value)
            .ToDictionary(g => g.Key, g => g.Select(w => w.Id.Value).OrderBy(id => id).ToArray());
        var expected = own.Keys.Where(id => TryGetSitePolygonCentroid(id, out _)).OrderBy(id => id);
        if (!_cartographicWorkers.Select(m => m.Tile).OrderBy(id => id).SequenceEqual(expected))
            throw new InvalidOperationException("Worker map group census differs from own projected sites.");
        foreach (var mark in _cartographicWorkers)
        {
            if (!mark.Members.SequenceEqual(own[mark.Tile]) ||
                mark.Art.Texture != GaEntityArt.WorkerFor(CartographicWorkerOwner.Value) ||
                mark.Count.Text != mark.Members.Length.ToString(CultureInfo.InvariantCulture) ||
                mark.Count.Visible != (!ContextualWorkerArt && mark.Members.Length > 1))
                throw new InvalidOperationException("Worker map census, shared art or count invalid.");
        }
        AssertSitePopulationPresentation();
        AssertSiteLabelLayout();
        foreach (var mark in _cartographicWorkers)
        {
            bool projected = TryProjectCartographicWorker(mark.Anchor, out var screen);
            float scale = projected ? ProjectedUnitScale(mark) : 0f;
            bool visible = scale > 0f && ShouldShowCartographicWorker(mark);
            var foot = mark.Frame.Position + new Vector2(mark.Frame.Size.X * .5f,
                ContextualWorkerArt ? WorkerMapArtSize * .5f : WorkerMapArtSize) * mark.Frame.Scale;
            if (!TryGetSitePolygonCentroid(mark.Tile, out var canonical) || canonical.DistanceTo(mark.Anchor) > 0.00001f ||
                mark.Frame.Visible != visible || (visible && (foot.DistanceTo(screen) > 0.01f ||
                    Math.Abs(mark.Frame.Scale.X - scale) > 0.0001f || mark.Frame.Scale.X != mark.Frame.Scale.Y)) ||
                _localSiteMarkers.Any(site => site.Visual.ZIndex >= mark.Frame.ZIndex || site.Dot.ZIndex >= mark.Frame.ZIndex))
                throw new InvalidOperationException($"Worker physical anchor, visibility or layer invalid: tile={mark.Tile} visible={visible} foot={foot} expected={screen}");
        }
        AssertCartographicWorkerSelection(_cartographicSelectedWorkers.ToArray());
    }

    internal void AssertCartographicWorkerSelection(IEnumerable<ulong> selected)
    {
        var ids = selected.ToHashSet();
        if (!_cartographicSelectedWorkers.SetEquals(ids))
            throw new InvalidOperationException("Map selection differs from the canonical hand.");
        foreach (var mark in _cartographicWorkers)
        {
            int expected = mark.Members.Any(ids.Contains) ? 1 : 0;
            if (mark.Frame.GetThemeStylebox("panel") is not StyleBoxFlat style ||
                style.BorderWidthLeft != expected || style.BorderWidthRight != expected ||
                style.BorderWidthTop != expected || style.BorderWidthBottom != expected ||
                mark.Frame.ZIndex != WorkerMapLayer + expected)
                throw new InvalidOperationException("Map Worker selection highlight differs from the canonical hand.");
        }
    }

    // Real camera projection and actual controls, with camera state restored.
    internal void ExerciseCartographicUnitLod(ulong workerId)
    {
        if (_camera is null) throw new InvalidOperationException("Missing tactical camera.");
        var mark = _cartographicWorkers.Single(m => m.Members.Contains(workerId));
        var selected = _cartographicSelectedWorkers.ToArray();
        float original = _camera.Size;
        float far = _coverViewport ? _coverSize : _originalSize * 2f;
        try
        {
            _camera.Size = original * 0.70f;
            PositionLocalSiteMarkers();
            if (!mark.Frame.Visible) throw new InvalidOperationException("Near unit is missing.");
            float near = mark.Frame.Scale.X;
            var nearBounds = CartographicWorkerBounds(mark);
            if (FindCartographicWorker(nearBounds.GetCenter()) is null)
                throw new InvalidOperationException("Scaled visible unit lacks a hit target.");
            _camera.Size = original * 0.90f;
            PositionLocalSiteMarkers();
            if (!mark.Frame.Visible || mark.Frame.Scale.X >= near ||
                Math.Abs(mark.Frame.Scale.X / near - 0.70f / 0.90f) > 0.005f)
                throw new InvalidOperationException("Unit size is not proportional to the orthographic zoom.");
            AssertCartographicWorkerPresentation();

            _camera.Size = far;
            PositionLocalSiteMarkers();
            if (_cartographicWorkers.Any(m => m.Frame.Visible) ||
                !_localSiteMarkers.Any(m => m.TileId == mark.Tile && m.Dot.Visible) ||
                FindCartographicWorker(CartographicWorkerBounds(mark).GetCenter()) is not null)
                throw new InvalidOperationException("LOD must suppress unit drawing and picking, not locality markers.");
            AssertCartographicWorkerSelection(selected);

            _camera.Size = original * 0.70f;
            PositionLocalSiteMarkers();
            if (!mark.Frame.Visible || Math.Abs(mark.Frame.Scale.X - near) > 0.0001f ||
                !mark.Members.Contains(workerId))
                throw new InvalidOperationException("LOD did not restore the same physical unit.");
            AssertCartographicWorkerPresentation();
        }
        finally
        {
            _camera.Size = original;
            PositionLocalSiteMarkers();
        }
        GD.Print("GA_NEXT_R2372I3_UNIT_LOD_PASS proportional=true anchor=true hidden_hit=false sites_retained=true restored=true");
    }

    internal void ExerciseContextualResidentArt(ulong workerId)
    {
        if (!ContextualWorkerArt) throw new InvalidOperationException("Contextual art is disabled.");
        var mark = _cartographicWorkers.Single(m => m.Members.Contains(workerId));
        var saved = _cartographicSelectedWorkers.ToArray();
        if (mark.Members.Any(IsCartographicMovement))
            throw new InvalidOperationException("Resident fixture has movement.");
        try
        {
            SetCartographicWorkerSelection(Array.Empty<ulong>());
            PositionLocalSiteMarkers();
            if (mark.Frame.Visible || !_localSiteMarkers.Any(s => s.TileId == mark.Tile && s.Dot.Visible))
                throw new InvalidOperationException("Unselected resident art must yield to the population dot.");
            SetCartographicWorkerSelection(new[] { workerId });
            PositionLocalSiteMarkers();
            if (!mark.Frame.Visible) throw new InvalidOperationException("Selected resident art missing.");
            AssertCartographicWorkerPresentation();
            SetCartographicWorkerSelection(Array.Empty<ulong>());
            if (mark.Frame.Visible) throw new InvalidOperationException("Deselected resident art remains visible.");
        }
        finally { SetCartographicWorkerSelection(saved); }
    }

    internal bool ExerciseCartographicWorkerClick(ulong workerId)
    {
        PositionLocalSiteMarkers();
        var mark = _cartographicWorkers.FirstOrDefault(m => m.Frame.IsVisibleInTree() && m.Members.Contains(workerId));
        if (mark is null) return false;
        int index = Array.IndexOf(mark.Members, workerId);
        _lastCartographicWorker[mark.Tile] = mark.Members[(index + mark.Members.Length - 1) % mark.Members.Length];
        Vector2 pixel = CartographicWorkerBounds(mark).GetCenter();
        using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pixel };
        using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = pixel };
        _GuiInput(press);
        _GuiInput(release);
        return true;
    }
}
