using Godot;

namespace GlobalArena.Godot;

/// <summary>R237.2A: compact entity cards with integrated action strips.
/// Keep the existing authoritative controls and optional detailed widgets.
/// The map/City/planner remain the other entry surfaces for commands.</summary>
public partial class Main
{
    private VBoxContainer? _hudInfrastructureSummary, _hudTerrainSummary;
    private TextureRect? _hudInfrastructurePicture;
    private Label? _hudInfrastructureKind, _hudFeedback;
    private PanelContainer? _hudUnitObject, _hudInfrastructureObject, _hudTerrainObject;
    private HBoxContainer? _hudUnitActions, _hudInfrastructureActions;
    private const int GraphiteSectionGap = 8;
    private readonly List<PanelContainer> _hudPortraitFrames = new();

    // Distinct left visual compartment; stable geometry even without selection.
    private void FrameHudPortrait(HBoxContainer row, Control picture, string tooltip)
    {
        var frame = new PanelContainer { Name = "Portrait", CustomMinimumSize = new Vector2(80, 48),
            SizeFlagsVertical = SizeFlags.ExpandFill, TooltipText = tooltip,
            MouseFilter = MouseFilterEnum.Pass };
        frame.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudPortraitSurface());
        GaHudEffects.AttachSurface(frame, GaHudPlane.Portrait);
        row.AddChild(frame);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(center);
        if (picture.GetParent() is null) center.AddChild(picture); else picture.Reparent(center);
        picture.CustomMinimumSize = new Vector2(44, 44);
        picture.MouseFilter = MouseFilterEnum.Ignore;
        _hudPortraitFrames.Add(frame);
    }

    // R237.1A.2: the approved Graphite palette supersedes exact RGB neutrality.
    // Keep R230.6.4 palette, visibility and compact-action invariants;
    // R237.2A deliberately reduces the gap between entity compartments.
    private void AssertGraphiteHud()
    {
        static bool Matches(Color a, Color b) =>
            Math.Abs(a.R - b.R) < 0.0001f && Math.Abs(a.G - b.G) < 0.0001f &&
            Math.Abs(a.B - b.B) < 0.0001f && Math.Abs(a.A - b.A) < 0.0001f;
        var roles = new (string Name, Color Actual, Color Expected)[]
        {
            ("background", GaVisualFoundation.Background, GaGraphiteTokens.Base),
            ("surface", GaVisualFoundation.Surface, GaGraphiteTokens.Panel),
            ("raised", GaVisualFoundation.Raised, GaGraphiteTokens.Raised),
            ("border", GaVisualFoundation.Border, GaGraphiteTokens.Border),
            ("text", GaVisualFoundation.Text, GaGraphiteTokens.PrimaryText),
            ("accent", GaVisualFoundation.Accent, GaGraphiteTokens.Focus)
        };
        foreach (var role in roles)
            if (!Matches(role.Actual, role.Expected))
                throw new InvalidOperationException($"Graphite HUD {role.Name}: actual={role.Actual} expected={role.Expected}");
        if (_hudPortraitFrames.Count != 3 ||
            _worldLayerStack!.GetThemeConstant("separation") != GraphiteSectionGap)
            throw new InvalidOperationException("Operational card count or separation regressed.");
        foreach (var portrait in _hudPortraitFrames)
        {
            if (portrait.GetThemeStylebox("panel") is not StyleBoxFlat style ||
                !Matches(style.BgColor, GaGraphiteTokens.Recess) ||
                !Matches(style.BorderColor, GaGraphiteTokens.SubtleBorder) ||
                portrait.GetGlobalRect().Size.X < 79f || !portrait.IsVisibleInTree())
                throw new InvalidOperationException($"Graphite portrait material or geometry regressed: {portrait.Name} {portrait.GetGlobalRect()}");
        }
        foreach (var action in new[] { _localMoveButton!, _localCancelQueuedButton!, _worldUnitDetails!, _worldInfrastructureManage! })
            if (action.GetThemeStylebox("normal") is not StyleBoxFlat style ||
                !Matches(style.BgColor, GaGraphiteTokens.Raised) ||
                !Matches(style.BorderColor, GaGraphiteTokens.Border) ||
                action.GetGlobalRect().Size.X > 52f || action.Text.Length != 0)
                throw new InvalidOperationException($"Graphite action material or compact geometry regressed: {action.Name} {action.GetGlobalRect()}");
    }

    private static PanelContainer HudObject(VBoxContainer parent, string name, out HBoxContainer row)
    {
        var panel = new PanelContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudObjectSurface());
        GaHudEffects.AttachSurface(panel, GaHudPlane.Object);
        parent.AddChild(panel);
        row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        panel.AddChild(row);
        return panel;
    }

    private static VBoxContainer HudObjectFacts(HBoxContainer row)
    {
        var facts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter };
        facts.AddThemeConstantOverride("separation", 2);
        row.AddChild(facts);
        return facts;
    }

    private void ComposeOperationalCards(VBoxContainer unit, VBoxContainer infrastructure, VBoxContainer terrain, Button city)
    {
        // Unit: existing silhouette + identity/selector/status inside one
        // object; the three real actions sit inside the facts compartment.
        var oldUnitRow = (HBoxContainer)_selectedUnitIdentity!.GetParent();
        _hudUnitActions = (HBoxContainer)_localMoveButton!.GetParent();
        var orderPanel = _hudUnitActions.GetParent();
        while (orderPanel.GetParent() != unit) orderPanel = orderPanel.GetParent();
        _hudUnitObject = HudObject(unit, "GANextHudUnitObject", out var unitRow);
        var portrait = (Control)oldUnitRow.GetChild(0);
        FrameHudPortrait(unitRow, portrait, "Selected unit");
        var unitFacts = HudObjectFacts(unitRow);
        _localWorkerSelector!.Reparent(unitFacts);
        _localWorkerSelector.CustomMinimumSize = new Vector2(0, 26);
        _localWorkerSelector.Visible = false; // no selection control in the dock
        _selectedUnitIdentity.Reparent(unitFacts);
        GaVisualFoundation.StyleHudIdentity(_selectedUnitIdentity);
        _worldUnitReadout!.Reparent(unitFacts);
        oldUnitRow.Visible = false;
        _hudUnitActions.Reparent(unitFacts);
        _hudUnitActions.Alignment = BoxContainer.AlignmentMode.Begin;
        _hudUnitActions.AddThemeConstantOverride("separation", 4);
        if (orderPanel is Control legacyOrders) legacyOrders.Visible = false;
        // The existing full status string remains available to the original
        // logic. Never show the QA tutorial or per-turn journal prose here.
        _localOrderStatus!.Visible = false;
        _hudFeedback = new Label { Name = "GANextHudOrderFeedback", Visible = false,
            MouseFilter = MouseFilterEnum.Pass };
        GaVisualFoundation.StyleHudFeedback(_hudFeedback);
        unit.AddChild(_hudFeedback);

        // Infrastructure: actual selected connection type, capital/freight
        // and conditional work status. Detailed geographic picker is optional.
        _hudInfrastructureSummary = new VBoxContainer { Name = "GANextHudInfrastructureSummary" };
        _hudInfrastructureSummary.AddThemeConstantOverride("separation", 2);
        infrastructure.AddChild(_hudInfrastructureSummary);
        _hudInfrastructureObject = HudObject(_hudInfrastructureSummary, "GANextHudInfrastructureObject", out var infraRow);
        _hudInfrastructurePicture = GaHudWidgets.MetricIcon("connection");
        FrameHudPortrait(infraRow, _hudInfrastructurePicture, "Selected physical connection");
        var infraFacts = HudObjectFacts(infraRow);
        _hudInfrastructureKind = new Label { Text = "Connection" };
        GaVisualFoundation.StyleHudIdentity(_hudInfrastructureKind);
        infraFacts.AddChild(_hudInfrastructureKind);
        _worldInfrastructureMetrics!.Reparent(infraFacts);
        _worldInfrastructureMetrics.AddThemeConstantOverride("separation", 1);
        _hudInfrastructureActions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin,
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        infraFacts.AddChild(_hudInfrastructureActions);
        _worldInfrastructureManage!.Reparent(_hudInfrastructureActions);
        RefreshWorldInfrastructureDetail();

        // Terrain: surface and traversal are immediate context. The index
        // grid and crop potentials remain in the existing expandable details.
        _hudTerrainSummary = new VBoxContainer { Name = "GANextHudTerrainSummary" };
        terrain.AddChild(_hudTerrainSummary);
        _hudTerrainObject = HudObject(_hudTerrainSummary, "GANextHudTerrainObject", out var terrainRow);
        var oldSurface = (Control)_terrainSurface!.GetParent();
        FrameHudPortrait(terrainRow, _terrainSurfaceIcon!, "Selected signed terrain");
        var terrainFacts = HudObjectFacts(terrainRow);
        _terrainSurface.Reparent(terrainFacts);
        GaVisualFoundation.StyleHudIdentity(_terrainSurface);
        oldSurface.Visible = false;
        var access = (HBoxContainer)_terrainFootState!.GetParent().GetParent();
        access.Reparent(terrainFacts);
        city.Reparent(access);
        _hudTerrainCity = city;
        city.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _operationalContext!.Visible = false;
        RefreshWorldTerrain();
    }

    private void PinOperationalSummary(string name, VBoxContainer summary)
    {
        var section = _widgetSections[name];
        var parent = section.Header.GetParent();
        summary.Reparent(parent);
        parent.MoveChild(summary, section.Header.GetIndex() + 1);
    }

    private void RefreshOperationalFeedback()
    {
        if (_hudFeedback is null || _localOrderStatus is null) return;
        _localOrderStatus.Visible = false;
        var message = _localOrderStatus.Text;
        // Only exceptions require a persistent warning. Positive order
        // state is already represented by the queue/pending widgets.
        bool rejected = message.Contains("rejected", StringComparison.OrdinalIgnoreCase);
        _hudFeedback.Text = rejected ? "Order rejected" : "";
        _hudFeedback.TooltipText = rejected ? message : "";
        _hudFeedback.Visible = rejected;
    }

    private void AssertOperationalCardLayout(Rect2 bounds)
    {
        var objects = new[] { _hudUnitObject, _hudInfrastructureObject, _hudTerrainObject };
        // Record full geometry before asserting so any remaining overflow
        // can be diagnosed in one run. Require the complete local cards,
        // not just their headings or the upper edge of the last object.
        GD.Print($"GA_NEXT_R23062A_LAYOUT viewport={bounds} unit={_worldUnitCard!.GetGlobalRect()} infrastructure={_worldInfrastructureCard!.GetGlobalRect()} terrain={_worldTerrainCard!.GetGlobalRect()} planet={_worldPlanetCard!.GetGlobalRect()}");
        foreach (var panel in objects)
        {
            if (panel?.IsVisibleInTree() != true)
                throw new InvalidOperationException("Operational object summary missing at startup.");
            var rect = panel.GetGlobalRect();
            if (rect.Position.Y < bounds.Position.Y - 1f || rect.End.Y > bounds.End.Y + 1f)
                throw new InvalidOperationException($"Operational object clipped: {panel.Name} {rect} in {bounds}");
        }
        foreach (var card in new[] { _worldUnitCard!, _worldInfrastructureCard!, _worldTerrainCard! })
        {
            var rect = card.GetGlobalRect();
            if (rect.Position.Y < bounds.Position.Y - 1f || rect.End.Y > bounds.End.Y + 1f)
                throw new InvalidOperationException($"Complete operational card clipped: {card.Name} {rect} in {bounds}");
        }
        if (_hudUnitActions?.IsVisibleInTree() != true ||
            !_hudUnitObject!.IsAncestorOf(_hudUnitActions) ||
            _hudInfrastructureObject?.IsAncestorOf(_worldInfrastructureManage!) != true ||
            !_hudUnitObject.IsAncestorOf(_localWorkerSelector!) ||
            _hudInfrastructureSummary?.IsAncestorOf(_worldInfrastructureManage!) != true ||
            _worldInfrastructureDiagram?.IsVisibleInTree() == true ||
            _terrainWidgets?.IsVisibleInTree() == true ||
            _localOrderStatus?.IsVisibleInTree() != false ||
            _hudFeedback?.IsVisibleInTree() != false)
            throw new InvalidOperationException("Operational card hierarchy or instruction suppression failed.");
        var actions = _hudUnitActions.GetGlobalRect();
        if (actions.End.Y > bounds.End.Y + 1f ||
            _worldInfrastructureManage!.GetGlobalRect().End.Y > bounds.End.Y + 1f)
            throw new InvalidOperationException("Default operational actions clipped.");
        AssertIntegratedActionStrip(_hudUnitObject!, _hudUnitActions);
        AssertIntegratedActionStrip(_hudInfrastructureObject!, _hudInfrastructureActions!);
        if (_worldUnitCard!.GetGlobalRect().End.Y + GraphiteSectionGap > _worldInfrastructureCard!.GetGlobalRect().Position.Y + 1f ||
            _worldInfrastructureCard.GetGlobalRect().End.Y + GraphiteSectionGap > _worldTerrainCard!.GetGlobalRect().Position.Y + 1f)
            throw new InvalidOperationException("Compact entity sections overlap.");
        GD.Print("GA_NEXT_R2372A_DOCK_PASS integrated_actions=true compact_gap=true cards_visible=true fixed_planet=true");
    }

    private static void AssertIntegratedActionStrip(PanelContainer panel, HBoxContainer strip)
    {
        var bounds = panel.GetGlobalRect();
        if (!panel.IsAncestorOf(strip) || !strip.IsVisibleInTree())
            throw new InvalidOperationException($"Entity action strip is missing: {panel.Name}");
        var portrait = panel.GetChildren().OfType<HBoxContainer>().Single()
            .GetChildren().OfType<PanelContainer>().Single();
        var portraitBounds = portrait.GetGlobalRect();
        foreach (var action in strip.GetChildren().OfType<Button>())
        {
            var rect = action.GetGlobalRect();
            if (rect.Position.X < portraitBounds.End.X - 1f ||
                rect.Position.X < bounds.Position.X - 1f ||
                rect.Position.Y < bounds.Position.Y - 1f ||
                rect.End.X > bounds.End.X + 1f ||
                rect.End.Y > bounds.End.Y + 1f)
                throw new InvalidOperationException($"Integrated action escapes its entity: {action.Name} {rect} in {bounds}");
        }
    }

    private void AssertOperationalFeedback()
    {
        var original = _localOrderStatus!.Text;
        _localOrderStatus.Text = "Move rejected: test presentation";
        RefreshOperationalFeedback();
        if (_hudFeedback?.Visible != true || _hudFeedback.Text != "Order rejected" ||
            _hudFeedback.TooltipText != _localOrderStatus.Text || _localOrderStatus.Visible)
            throw new InvalidOperationException("Operational error feedback was lost.");
        _localOrderStatus.Text = original;
        RefreshOperationalFeedback();
        if (_hudFeedback.Visible)
            throw new InvalidOperationException("Instruction text leaked into compact feedback.");
    }
}
