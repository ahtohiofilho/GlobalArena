using Godot;

namespace GlobalArena.Godot;

public partial class Main
{
    // Size only presentation controls. The dock remains fixed-width; the
    // scroll is still the safe fallback for expanded details and small screens.
    internal static (float Planet, float Geography) DockVerticalBudget(float height)
    {
        // Footer frame padding consumes about ten logical pixels in addition
        // to the visual slot. Reserve a compact, fixed globe budget so the
        // operational cards retain more vertical room at production resolutions.
        float h = Math.Max(0f, height);
        return (Math.Clamp(Mathf.Round(h * .24f - 10f), 112f, 200f),
            Math.Clamp(Mathf.Round(h * .25f), 120f, 184f));
    }

    private void RefreshDockVerticalBudget(VBoxContainer dock)
    {
        if (_planetVisualSlot is null || _geographicMap is null || dock.Size.Y <= 0f) return;
        if (_stableColumn is not null) return;
        var budget = DockVerticalBudget(dock.Size.Y);
        var planet = new Vector2(0, budget.Planet);
        var geography = new Vector2(0, budget.Geography);
        if (_planetVisualSlot.CustomMinimumSize != planet)
            _planetVisualSlot.CustomMinimumSize = planet;
        if (!UnifiedBuildOpen && !UnifiedWorkOpen && _geographicMap.CustomMinimumSize != geography)
            _geographicMap.CustomMinimumSize = geography;
    }

    private const float CompactWorkerActionWidth = 30f;

    private void ApplyCompactWorkerActionSizes()
    {
        if (_hudUnitActions is null || _workArm is null) return;
        foreach (var button in _hudUnitActions.GetChildren().OfType<Button>())
        {
            var minimum = new Vector2(CompactWorkerActionWidth, 30f);
            if (button.CustomMinimumSize != minimum) button.CustomMinimumSize = minimum;
            button.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            button.SizeFlagsVertical = Control.SizeFlags.Fill;
            // A lowered minimum does not immediately shrink an existing native
            // rect. Normalize stale widths even before the next container pass.
            float width = Math.Max(minimum.X, button.GetCombinedMinimumSize().X);
            if (button.Size.X > width) button.Size = new Vector2(width, button.Size.Y);
        }
    }

    private void AssertDockVerticalBudget()
    {
        var scroll = _worldLayerScroll!;
        var dock = (VBoxContainer)scroll.GetParent();
        var expected = DockVerticalBudget(dock.Size.Y);
        var slot = _planetVisualSlot!;
        var map = _geographicMap!;
        var footer = _worldPlanetCard!;
        var worker = _worldUnitCard!;
        var sr = scroll.GetGlobalRect();
        var mr = map.GetGlobalRect();
        var fr = footer.GetGlobalRect();
        var wr = worker.GetGlobalRect();
        if (DockVerticalBudget(480) != (112f, 120f) ||
            DockVerticalBudget(640) != (144f, 160f) ||
            DockVerticalBudget(960) != (200f, 184f))
            throw new InvalidOperationException("Responsive vertical budget calculation changed.");
        if (Math.Abs(slot.Size.Y - expected.Planet) > 1f ||
            Math.Abs(map.Size.Y - expected.Geography) > 1f ||
            fr.Position.Y < sr.End.Y - 1f ||
            mr.Position.Y < wr.End.Y - 1f || !scroll.IsAncestorOf(map) ||
            scroll.IsAncestorOf(footer))
            throw new InvalidOperationException($"Dock budget or geographic priority failed: expected={expected} planet={slot.Size} map={map.Size}");
        if (_hudUnitObject!.CustomMinimumSize.Y != CompactEntityHeight || _hudTerrainObject!.CustomMinimumSize.Y != CompactEntityHeight ||
            _widgetSections["Terrain"].Header.IsVisibleInTree())
            throw new InvalidOperationException("Entity card baseline or detail header regressed.");
        var buttons = _hudUnitActions!.GetChildren().OfType<Button>().ToArray();
        var ordered = new[] { _localMoveButton!, _infrastructureArm!, _workArm!, _localCancelQueuedButton!, _worldUnitDetails! };
        GD.Print("GA_NEXT_R2372G3_ACTION_GEOMETRY " + string.Join("; ", buttons.Select(b =>
            $"{b.Name} rect={b.GetGlobalRect()} min={b.GetCombinedMinimumSize()} visible={b.IsVisibleInTree()}")));
        if (!buttons.SequenceEqual(ordered) || buttons.Any(b => !b.IsVisibleInTree() ||
            b.GetGlobalRect().Size.X < 29f || b.GetGlobalRect().Size.Y < 29f ||
            Math.Abs(b.GetGlobalRect().GetCenter().Y - buttons[0].GetGlobalRect().GetCenter().Y) > 1f) ||
            buttons.SelectMany((b, i) => buttons.Skip(i + 1).Select(c => (b, c)))
                .Any(pair => pair.b.GetGlobalRect().Intersects(pair.c.GetGlobalRect())))
            throw new InvalidOperationException("Worker commands do not share one readable row.");
        AssertIntegratedActionStrip(_hudUnitObject!, _hudUnitActions);
        // A second refresh used to grow Move and Cancel to 40px again while
        // their siblings retained a 30px layout. Assert the immediate native
        // rectangles too, not only a deferred container sort.
        RefreshWidgetUnitActions();
        if (buttons.Any(b => Math.Abs(b.GetGlobalRect().Size.X - CompactWorkerActionWidth) > 1f) ||
            buttons.SelectMany((b, i) => buttons.Skip(i + 1).Select(c => (b, c)))
                .Any(pair => pair.b.GetGlobalRect().Intersects(pair.c.GetGlobalRect())))
            throw new InvalidOperationException("Worker action refresh invalidated native compact geometry.");
        GD.Print("GA_NEXT_R2372H4_ACTION_REFRESH_PASS native=true no_overlap=true");
        GD.Print($"GA_NEXT_R2372G3_DOCK_BUDGET_DETAIL column={dock.Size.Y:F0} worker={wr.Size.Y:F0} geography={map.Size.Y:F0} planet={slot.Size.Y:F0} scroll={sr.Size.Y:F0}");
        GD.Print("GA_NEXT_R2372G3_DOCK_BUDGET_PASS responsive=true compact_actions=true geography_priority=true fixed_planet=true");
    }
}
