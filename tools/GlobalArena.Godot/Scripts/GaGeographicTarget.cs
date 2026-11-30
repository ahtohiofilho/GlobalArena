using Godot;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

/// <summary>North-Up local projection of actual adjacent polygons. Corridors
/// are presentation hit regions, not physical roads or a second topology.</summary>
public partial class GaGeographicTarget : Control
{
    internal sealed record Corridor(FoundationLocalConnection Link, Vector2 A, Vector2 B,
        Vector2 Neighbor, Vector2[] Polygon, Color Surface);

    private Vector2[] _central = Array.Empty<Vector2>();
    private Corridor[] _corridors = Array.Empty<Corridor>();
    internal readonly record struct InfrastructureState(bool Installed, bool Pending, bool Building,
        ulong CompletedWork = 0, ulong RequiredWork = 0)
    {
        internal float Progress => RequiredWork == 0 ? 0f : (float)((double)CompletedWork / RequiredWork);
        internal string Description => Pending ? "Scheduled funding · E to submit" :
            Building ? FormattableString.Invariant($"Funded · {Math.Min(CompletedWork == RequiredWork ? 100d : 99.9d, 100d * Progress):0.0}% physical work") :
            Installed ? "Active infrastructure" : "Natural connection";
    }
    private IReadOnlyDictionary<ulong, InfrastructureState> _infrastructure = new Dictionary<ulong, InfrastructureState>();
    internal InfrastructureState ReadInfrastructure(ulong id) => _infrastructure.TryGetValue(id, out var state) ? state : default;
    internal void PresentInfrastructure(IReadOnlyDictionary<ulong, InfrastructureState> states)
    {
        _infrastructure = states;
        UpdateReadout();
        QueueRedraw();
    }
    private Vector2 _min, _max;
    private Color _surface;
    private ulong _source;
    private ulong? _selected, _hover, _tileHover;
    internal bool TileTargeting { get; private set; }
    internal ulong? HoveredTile => _tileHover;
    internal event Action? EmptySelected;
    internal event Action<ulong>? TileSelected;
    internal event Action<ulong>? CorridorSelected;
    internal event Action<ulong>? CorridorRightClicked;
    internal event Action<string>? ReadoutChanged;
    internal ulong Source => _source;
    internal ulong? Hovered => _hover;
    internal ulong? Selected => _selected;
    internal int BoundaryCount => _central.Length;
    internal IReadOnlyList<Corridor> Corridors => _corridors;

    public GaGeographicTarget()
    {
        Name = "GANextGeographicTargetMap";
        CustomMinimumSize = new Vector2(0, 216);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Stop;
        MouseExited += () => { SetHover(null); SetTileHover(null); };
        Resized += QueueRedraw;
    }

    internal void Configure(ulong source, Vector2[] central, Color surface, Corridor[] corridors)
    {
        if (central.Length is not (5 or 6) || corridors.Length != central.Length ||
            corridors.Select(c => c.Link.Edge.FineStrategicEdgeId.Value).Distinct().Count() != corridors.Length ||
            corridors.Select(c => c.Link.Neighbor.FineStrategicCellId.Value).Distinct().Count() != corridors.Length ||
            corridors.Any(c => c.Polygon.Length is not (5 or 6) ||
                !central.Any(v => v.DistanceTo(c.A) < 1e-6f) ||
                !central.Any(v => v.DistanceTo(c.B) < 1e-6f) ||
                !c.Polygon.Any(v => v.DistanceTo(c.A) < 1e-6f) ||
                !c.Polygon.Any(v => v.DistanceTo(c.B) < 1e-6f)))
            throw new InvalidOperationException("Geographic target requires exact shared canonical vertices.");
        _source = source;
        _central = central;
        _surface = surface;
        _corridors = corridors;
        var points = central.Concat(corridors.SelectMany(c => c.Polygon)).ToArray();
        _min = new Vector2(points.Min(v => v.X), points.Min(v => v.Y));
        _max = new Vector2(points.Max(v => v.X), points.Max(v => v.Y));
        _hover = _selected = _tileHover = null;
        UpdateReadout();
        QueueRedraw();
    }

    internal void SelectEdge(ulong? edge)
    {
        _selected = !TileTargeting && _corridors.Any(c => Id(c) == edge) ? edge : null;
        UpdateReadout();
        QueueRedraw();
    }

    private static ulong Id(Corridor c) => c.Link.Edge.FineStrategicEdgeId.Value;
    private Vector2 Map(Vector2 v)
    {
        var span = _max - _min;
        var scale = Math.Min(Math.Max(1f, Size.X - 18f) / Math.Max(span.X, 1e-6f),
            Math.Max(1f, Size.Y - 18f) / Math.Max(span.Y, 1e-6f));
        return Size * 0.5f + (v - (_min + _max) * 0.5f) * scale;
    }

    private Vector2[] Path(Corridor c) => new[] { Map(Vector2.Zero), Map((c.A + c.B) * 0.5f), Map(c.Neighbor) };
    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a;
        return p.DistanceTo(a + d * Math.Clamp((p - a).Dot(d) / Math.Max(d.LengthSquared(), 1e-6f), 0f, 1f));
    }

    // The center is not a connection. At an ambiguous intersection choose
    // neither edge; away from the center use the unique nearest corridor.
    internal ulong? Hit(Vector2 p)
    {
        if (TileTargeting || _central.Length == 0) return null;
        var candidates = new List<(ulong Id, float Distance)>();
        foreach (var c in _corridors)
        {
            var path = Path(c);
            var inner = path[0].Lerp(path[1], 0.35f);
            if (p.DistanceTo(path[0]) < inner.DistanceTo(path[0])) continue;
            float distance = Math.Min(DistanceToSegment(p, inner, path[1]), DistanceToSegment(p, path[1], path[2]));
            if (distance <= 8f) candidates.Add((Id(c), distance));
        }
        var ordered = candidates.OrderBy(c => c.Distance).ToArray();
        return ordered.Length == 0 || (ordered.Length > 1 && ordered[1].Distance - ordered[0].Distance < 1.5f)
            ? null : ordered[0].Id;
    }

    internal Vector2 TargetPoint(ulong edge) => Path(_corridors.Single(c => Id(c) == edge))[1];
    internal Vector2 InteriorPoint(ulong edge, bool neighbor) =>
        neighbor ? Path(_corridors.Single(c => Id(c) == edge))[1].Lerp(Path(_corridors.Single(c => Id(c) == edge))[2], .65f)
            : Path(_corridors.Single(c => Id(c) == edge))[0].Lerp(Path(_corridors.Single(c => Id(c) == edge))[1], .75f);
    internal Vector2 CenterPoint => Map(Vector2.Zero);

    internal void SetTileTargeting(bool active)
    {
        if (TileTargeting == active) return;
        TileTargeting = active;
        _hover = _selected = _tileHover = null;
        UpdateReadout();
        QueueRedraw();
    }

    internal ulong? HitTile(Vector2 pixel)
    {
        if (_central.Length == 0) return null;
        if (Geometry2D.IsPointInPolygon(pixel, _central.Select(Map).ToArray())) return _source;
        foreach (var c in _corridors)
            if (Geometry2D.IsPointInPolygon(pixel, c.Polygon.Select(Map).ToArray()))
                return c.Link.Neighbor.FineStrategicCellId.Value;
        return null;
    }

    private void SetTileHover(ulong? tile)
    {
        if (_tileHover == tile) return;
        _tileHover = tile;
        UpdateReadout();
        QueueRedraw();
    }

    private void SetHover(ulong? id)
    {
        if (_hover == id) return;
        _hover = id;
        UpdateReadout();
        QueueRedraw();
    }

    private void UpdateReadout()
    {
        if (TileTargeting)
        {
            ReadoutChanged?.Invoke(_tileHover.HasValue ? "Move · Tile target" : "Move · Select tile");
            return;
        }
        var id = _hover ?? _selected;
        var c = _corridors.FirstOrDefault(c => Id(c) == id);
        ReadoutChanged?.Invoke(c is null ? "" : ReadInfrastructure(Id(c)).Description);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseMotion motion)
        {
            if (TileTargeting) SetTileHover(HitTile(motion.Position));
            else SetHover(Hit(motion.Position));
        }
        else if (input is InputEventMouseButton button &&
            button.ButtonIndex is (MouseButton.Left or MouseButton.Right) && button.Pressed)
        {
            if (TileTargeting)
            {
                if (button.ButtonIndex == MouseButton.Left)
                {
                    if (HitTile(button.Position) is { } tile) TileSelected?.Invoke(tile);
                    else EmptySelected?.Invoke();
                }
                AcceptEvent();
                return;
            }
            var edge = Hit(button.Position);
            if (edge.HasValue)
            {
                if (button.ButtonIndex == MouseButton.Left) CorridorSelected?.Invoke(edge.Value);
                else CorridorRightClicked?.Invoke(edge.Value);
            }
            else if (button.ButtonIndex == MouseButton.Left) EmptySelected?.Invoke();
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#151b1e"));
        if (_central.Length == 0) return;
        void Tile(Vector2[] polygon, Color color, bool central, bool highlighted)
        {
            var points = polygon.Select(Map).ToArray();
            DrawColoredPolygon(points, color);
            DrawPolyline(points.Append(points[0]).ToArray(),
                highlighted ? new Color("#e6c68c") : central ? new Color("#dce4d8") : new Color("#303b39"),
                highlighted || central ? 1.8f : 1f, true);
        }
        var active = _hover ?? _selected;
        foreach (var c in _corridors) Tile(c.Polygon, c.Surface.Darkened(.12f), false,
            TileTargeting ? _tileHover == c.Link.Neighbor.FineStrategicCellId.Value : Id(c) == _selected);
        Tile(_central, _surface, true, TileTargeting && _tileHover == _source);
        if (!TileTargeting)
        foreach (var c in _corridors)
        {
            var path = Path(c);
            var state = ReadInfrastructure(Id(c));
            if (Id(c) == _selected)
                DrawPolyline(path, new Color("#c6b178"), 8f, true);
            else if (Id(c) == _hover)
                DrawPolyline(path, new Color(0.9f, .93f, .88f, .55f), 4f, true);
            if (state.Installed)
            {
                // Schematic installed corridor, not a road/rail technology claim.
                DrawPolyline(path, new Color("#302f2b"), 5f, true);
                DrawPolyline(path, new Color("#e0d4b3"), 2f, true);
            }
            else DrawPolyline(path, new Color(0.78f, .82f, .75f, .48f), 1.4f, true);
            if (state.Pending || state.Building)
            {
                var color = state.Pending ? new Color("#f2c36b") : new Color("#f3e1ac");
                // Keep the installed base visible during upgrades. Dashed
                // construction overlay plus a passive hammer at the midpoint.
                for (int i = 0; i < path.Length - 1; i++)
                {
                    var a = path[i]; var b = path[i + 1];
                    var offset = (b - a).Normalized().Orthogonal() * (state.Installed ? 3f : 0f);
                    DrawDashedLine(a + offset, b + offset, color, 2.5f, 4f);
                }
                var rect = new Rect2(path[1] - new Vector2(7, 7), new Vector2(14, 14));
                DrawRect(rect, new Color("#282a29"));
                DrawRect(rect, color, false, 1f);
                DrawTextureRect(GaHudWidgets.Icon(state.Pending ? "pending" : "build"), rect.Grow(-2f), false, color);
                if (state.Building && state.RequiredWork > 0)
                {
                    var track = new Rect2(rect.Position + new Vector2(0, rect.Size.Y + 1), new Vector2(rect.Size.X, 3));
                    DrawRect(track, new Color("#202426"));
                    if (state.CompletedWork > 0)
                        DrawRect(new Rect2(track.Position, new Vector2(track.Size.X * state.Progress, track.Size.Y)), color);
                }
            }
        }
        foreach (var c in _corridors)
        {
            var pos = Map(c.Neighbor);
            DrawCircle(pos, 3f, Id(c) == active ? new Color("#f0ce88") : new Color("#dce4d8"));
        }
        DrawCircle(Map(Vector2.Zero), 4f, Colors.White);
        DrawString(ThemeDB.FallbackFont, new Vector2(Size.X - 17, 14), "N", fontSize: 10);
        DrawLine(new Vector2(Size.X - 12, 29), new Vector2(Size.X - 12, 18), new Color("#b8c4c4"), 1.3f);
    }
}
