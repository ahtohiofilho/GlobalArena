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
    // per site consolidates those groups for map readability, never for orders.
    internal ulong? CartographicWorkerOwner { get; set; }
    internal event Action<ulong, bool>? CartographicWorkerPicked;
    private sealed record CartographicWorkerMark(ulong Tile, ulong[] Members,
        Panel Frame, TextureRect Art, Label Count);
    private readonly List<CartographicWorkerMark> _cartographicWorkers = new();
    private readonly Dictionary<ulong, ulong> _lastCartographicWorker = new();
    private const float WorkerMapArtSize = 36f;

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
        foreach (var site in _localSiteMarkers)
        {
            if (!own.TryGetValue(site.TileId, out var members)) continue;
            bool selected = _selectedWorkerGlyphId.HasValue && members.Contains(_selectedWorkerGlyphId.Value);
            var frame = new Panel { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            var style = new StyleBoxFlat { BgColor = Colors.Transparent,
                BorderColor = new Color("#f5f5f5"),
                BorderWidthLeft = selected ? 1 : 0, BorderWidthTop = selected ? 1 : 0,
                BorderWidthRight = selected ? 1 : 0, BorderWidthBottom = selected ? 1 : 0 };
            frame.AddThemeStyleboxOverride("panel", style);
            var art = new TextureRect { MouseFilter = MouseFilterEnum.Ignore,
                Texture = GaEntityArt.WorkerFor(owner), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = new Vector2(WorkerMapArtSize, WorkerMapArtSize) };
            frame.AddChild(art);
            var count = new Label { MouseFilter = MouseFilterEnum.Ignore,
                Text = members.Length.ToString(CultureInfo.InvariantCulture),
                HorizontalAlignment = HorizontalAlignment.Center, Visible = members.Length > 1 };
            count.AddThemeFontSizeOverride("font_size", 12);
            count.AddThemeColorOverride("font_color", Colors.White);
            count.AddThemeColorOverride("font_outline_color", Colors.Black);
            count.AddThemeConstantOverride("outline_size", 4);
            frame.AddChild(count);
            AddChild(frame);
            float width = Math.Max(WorkerMapArtSize, count.GetCombinedMinimumSize().X + 4f);
            frame.Size = new Vector2(width, WorkerMapArtSize + (members.Length > 1 ? 17f : 0f));
            art.Position = new Vector2((width - WorkerMapArtSize) * .5f, 0);
            count.Position = new Vector2(0, WorkerMapArtSize - 1f);
            count.Size = new Vector2(width, 18f);
            _cartographicWorkers.Add(new CartographicWorkerMark(site.TileId, members, frame, art, count));
        }
    }

    private void PositionCartographicWorkers()
    {
        if (_cartographicWorkers.Count == 0) return;
        var sites = _localSiteMarkers.Where(s => s.Dot.Visible).ToDictionary(s => s.TileId);
        // Never cover a city dot, its ten-pixel fallback hit area, a visible
        // city name, or another sprite. At low zoom the city remains usable.
        var occupied = new List<Rect2>();
        foreach (var site in sites.Values)
        {
            var dot = new Rect2(site.Dot.Position, site.Dot.Size);
            float grow = Math.Max(2f, 12f - site.Dot.Size.X * .5f);
            occupied.Add(dot.Grow(grow));
            if (site.Visual.Visible) occupied.Add(new Rect2(site.Visual.Position, site.Visual.Size).Grow(2f));
        }
        var bounds = new Rect2(Vector2.Zero, Size);
        foreach (var mark in _cartographicWorkers.OrderByDescending(m =>
            _selectedWorkerGlyphId.HasValue && m.Members.Contains(_selectedWorkerGlyphId.Value))
            .ThenBy(m => m.Tile))
        {
            mark.Frame.Visible = false;
            if (!sites.TryGetValue(mark.Tile, out var site)) continue;
            var size = mark.Frame.Size;
            var center = site.Dot.Position + site.Dot.Size * .5f;
            float distance = Math.Max(14f, site.Dot.Size.X * .5f + 4f);
            var candidates = new[] {
                center + new Vector2(-size.X * .5f, -distance - size.Y),
                center + new Vector2(distance, -size.Y * .5f),
                center + new Vector2(-size.X * .5f, distance),
                center + new Vector2(-distance - size.X, -size.Y * .5f)
            };
            foreach (var position in candidates)
            {
                var rect = new Rect2(position, size);
                if (!bounds.Encloses(rect) || occupied.Any(r => r.Intersects(rect))) continue;
                mark.Frame.Position = position;
                mark.Frame.Visible = true;
                occupied.Add(rect.Grow(2f));
                break;
            }
        }
    }

    private CartographicWorkerMark? FindCartographicWorker(Vector2 pixel)
    {
        if (!_localSitesEnabled || !CartographicWorkerOwner.HasValue) return null;
        return _cartographicWorkers.FirstOrDefault(m => m.Frame.IsVisibleInTree() &&
            new Rect2(m.Frame.Position, m.Frame.Size).HasPoint(pixel));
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
        var expected = _localSiteMarkers.Where(s => own.ContainsKey(s.TileId)).Select(s => s.TileId).OrderBy(id => id);
        if (!_cartographicWorkers.Select(m => m.Tile).OrderBy(id => id).SequenceEqual(expected))
            throw new InvalidOperationException("Worker map group census differs from own projected sites.");
        foreach (var mark in _cartographicWorkers)
        {
            if (!mark.Members.SequenceEqual(own[mark.Tile]) ||
                mark.Art.Texture != GaEntityArt.WorkerFor(CartographicWorkerOwner.Value) ||
                mark.Count.Text != mark.Members.Length.ToString(CultureInfo.InvariantCulture) ||
                mark.Count.Visible != (mark.Members.Length > 1))
                throw new InvalidOperationException("Worker map census, shared art or count invalid.");
        }
        AssertSitePopulationPresentation();
        AssertSiteLabelLayout();
        var visible = _cartographicWorkers.Where(m => m.Frame.Visible).ToArray();
        for (int i = 0; i < visible.Length; i++)
        {
            var r = new Rect2(visible[i].Frame.Position, visible[i].Frame.Size);
            if (!new Rect2(Vector2.Zero, Size).Encloses(r) ||
                visible.Skip(i+1).Any(m => r.Intersects(new Rect2(m.Frame.Position, m.Frame.Size))) ||
                _localSiteMarkers.Any(s => s.Dot.Visible && (r.Intersects(new Rect2(s.Dot.Position, s.Dot.Size)) ||
                    (s.Visual.Visible && r.Intersects(new Rect2(s.Visual.Position, s.Visual.Size))))))
                throw new InvalidOperationException("Worker map obstructed cartographic objects.");
        }
    }

    internal bool ExerciseCartographicWorkerClick(ulong workerId)
    {
        PositionLocalSiteMarkers();
        var mark = _cartographicWorkers.FirstOrDefault(m => m.Frame.IsVisibleInTree() && m.Members.Contains(workerId));
        if (mark is null) return false;
        int index = Array.IndexOf(mark.Members, workerId);
        _lastCartographicWorker[mark.Tile] = mark.Members[(index + mark.Members.Length - 1) % mark.Members.Length];
        Vector2 pixel = mark.Frame.Position + mark.Frame.Size * .5f;
        using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pixel };
        using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = pixel };
        _GuiInput(press);
        _GuiInput(release);
        return true;
    }
}
