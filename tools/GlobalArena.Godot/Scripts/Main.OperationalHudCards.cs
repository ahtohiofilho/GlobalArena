using Godot;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

/// <summary>R237.2A: compact entity cards with integrated action strips.
/// Keep the existing authoritative controls and optional detailed widgets.
/// The map/City/planner remain the other entry surfaces for commands.</summary>
public partial class Main
{
    private VBoxContainer? _hudInfrastructureSummary, _hudTerrainSummary;
    private TextureRect? _hudInfrastructurePicture, _hudWorkerArt;
    private Label? _hudInfrastructureKind, _hudFeedback;
    private Label? _contextWorkerTitle, _contextWorkerActivity;
    private TextureRect? _contextWorkerProduct;
    private HBoxContainer? _contextWorkerActivityRow;
    private const int ContextTitleSize = 15;
    private PanelContainer? _hudUnitObject, _hudInfrastructureObject, _hudTerrainObject;
    private HBoxContainer? _hudUnitActions, _hudInfrastructureActions;
    private const int GraphiteSectionGap = 6;
    private const float CompactEntityHeight = GaOperationalColumnLayout.EntityCardHeight;
    private Label? _contextTerrainTitle, _terrainBestCrop, _terrainMinerals;
    private Button? _terrainDetailsAction;
    private AcceptDialog? _terrainDetailDialog;
    private GaWorkerCommandStamp? _dockCommandStamp;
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
                (portrait.IsVisibleInTree() && portrait.GetGlobalRect().Size.X < 79f))
                throw new InvalidOperationException($"Graphite portrait material or geometry regressed: {portrait.Name} {portrait.GetGlobalRect()}");
        }
        foreach (var action in new[] { _localMoveButton!, _localCancelQueuedButton!, _worldUnitDetails!, _worldInfrastructureManage!, _workArm! })
            if (action.GetThemeStylebox("normal") is not StyleBoxFlat style ||
                !Matches(style.BgColor, GaGraphiteTokens.Raised) ||
                !Matches(style.BorderColor, GaGraphiteTokens.Border) ||
                (action.IsVisibleInTree() && action.GetGlobalRect().Size.X > 52f) || action.Text.Length != 0)
                throw new InvalidOperationException($"Graphite action material or compact geometry regressed: {action.Name} {action.GetGlobalRect()}");
    }

    private static PanelContainer HudObject(VBoxContainer parent, string name, out HBoxContainer row)
    {
        var panel = new PanelContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudObjectSurface());
        GaHudEffects.AttachSurface(panel, GaHudPlane.Object);
        parent.AddChild(panel);
        row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 10);
        panel.AddChild(row);
        return panel;
    }

    private static VBoxContainer HudObjectFacts(HBoxContainer row)
    {
        var facts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter };
        facts.AddThemeConstantOverride("separation", 3);
        row.AddChild(facts);
        return facts;
    }

    private void ComposeOperationalCards(VBoxContainer unit, VBoxContainer infrastructure, VBoxContainer terrain, Button city)
    {
        // R237.2D.1: original Worker type art, not a generated individual.
        // The existing identity, authoritative facts and actions remain unchanged.
        var oldUnitRow = (HBoxContainer)_selectedUnitIdentity!.GetParent();
        _hudUnitActions = (HBoxContainer)_localMoveButton!.GetParent();
        var orderPanel = _hudUnitActions.GetParent();
        while (orderPanel.GetParent() != unit) orderPanel = orderPanel.GetParent();
        _hudUnitObject = HudObject(unit, "GANextHudUnitObject", out var unitRow);
        var art = GaEntityArt.WorkerFor(_humanCivilization.Value);
        _hudWorkerArt = new TextureRect
        {
            Name = "GANextWorkerArt",
            Texture = art,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        FrameHudPortrait(unitRow, _hudWorkerArt, "Worker · unit type illustration");
        _hudWorkerArt.CustomMinimumSize = new Vector2(72, 72);
        _hudUnitObject.CustomMinimumSize = new Vector2(0, CompactEntityHeight);
        _dockCommandStamp = new GaWorkerCommandStamp(22f);
        _hudWorkerArt.AddChild(_dockCommandStamp);
        _dockCommandStamp.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _dockCommandStamp.Position = new Vector2(49, 1);
        // Keep the old silhouette only inside the hidden legacy row;
        // it is not the visible portrait in the Graphite contextual dock.
        var unitFacts = HudObjectFacts(unitRow);
        unitRow.AddThemeConstantOverride("separation", 6);
        unitFacts.AddThemeConstantOverride("separation", 2);
        _localWorkerSelector!.Reparent(unitFacts);
        _localWorkerSelector.CustomMinimumSize = new Vector2(0, 26);
        _localWorkerSelector.Visible = false; // no selection control in the dock
        _selectedUnitIdentity.Reparent(unitFacts);
        GaVisualFoundation.StyleHudIdentity(_selectedUnitIdentity);
        // Retain the original identity string as the legacy readout/test
        // contract; render its two roles independently in the production dock.
        _selectedUnitIdentity.Hide();
        _contextWorkerTitle = NewContextTitle("GANextWorkerTitle");
        _contextWorkerActivity = new Label
        {
            Name = "GANextWorkerActivity", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore
        };
        GaVisualFoundation.StyleHudMetric(_contextWorkerActivity);
        unitFacts.AddChild(_contextWorkerTitle);
        _contextWorkerActivityRow = new HBoxContainer { Name = "GANextWorkerActivityRow" };
        _contextWorkerProduct = GaHudWidgets.MetricIcon("crop");
        _contextWorkerProduct.Name = "GANextWorkerActualProduct";
        _contextWorkerProduct.MouseFilter = MouseFilterEnum.Pass;
        _contextWorkerProduct.Hide();
        _contextWorkerActivityRow.AddChild(_contextWorkerProduct);
        _contextWorkerActivityRow.AddChild(_contextWorkerActivity);
        unitFacts.AddChild(_contextWorkerActivityRow);
        RefreshWorkerIdentityPresentation();
        _worldUnitReadout!.Reparent(unitFacts);
        oldUnitRow.Visible = false;
        _hudUnitActions.Reparent(unitFacts);
        _hudUnitActions.Alignment = BoxContainer.AlignmentMode.Begin;
        _hudUnitActions.AddThemeConstantOverride("separation", 4);
        ComposeBuildAction(_hudUnitActions);
        ComposeWorkerCommandModes(unitFacts, _hudUnitActions);
        ComposeWorkerHand(unit);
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
        _hudInfrastructureObject.CustomMinimumSize = new Vector2(0, CompactEntityHeight);
        _hudInfrastructurePicture = GaHudWidgets.MetricIcon("connection");
        FrameHudPortrait(infraRow, _hudInfrastructurePicture, "Connection type illustration · not installed infrastructure");
        _hudInfrastructurePicture.CustomMinimumSize = new Vector2(72, 72);
        var infraFacts = HudObjectFacts(infraRow);
        _hudInfrastructureKind = NewContextTitle("GANextConnectionTitle");
        _hudInfrastructureKind.Text = "Connection";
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
        FrameHudPortrait(terrainRow, _terrainSurfaceIcon!, "Selected entity type illustration · not a geographic rendering");
        _terrainSurfaceIcon!.CustomMinimumSize = new Vector2(72, 72);
        var terrainFacts = HudObjectFacts(terrainRow);
        _terrainSurface.Reparent(terrainFacts);
        StyleContextTitle(_terrainSurface);
        _contextCityIdentity = NewContextTitle("GANextCityTitle");
        _contextCityIdentity.Visible = false;
        terrainFacts.AddChild(_contextCityIdentity);
        oldSurface.Visible = false;
        // Keep access and all detailed signed facts outside the strategic card.
        _hudTerrainObject.CustomMinimumSize = new Vector2(0, CompactEntityHeight);
        _terrainSurface.Hide();
        _contextTerrainTitle = NewContextTitle("GANextTerrainTitle");
        _contextTerrainTitle.Text = "Terrain";
        terrainFacts.AddChild(_contextTerrainTitle);
        _terrainBestCrop = new Label { Name = "GANextTerrainBestCrop", Text = "—" };
        _terrainMinerals = new Label { Name = "GANextTerrainMinerals", Text = "Minerals: —" };
        foreach (var metric in new[] { _terrainBestCrop, _terrainMinerals })
        {
            GaVisualFoundation.StyleHudMetric(metric);
            terrainFacts.AddChild(metric);
        }
        _terrainMinerals.TooltipText = "Mineral geography is not deployed yet.";
        var actions = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        actions.AddThemeConstantOverride("separation", 3);
        terrainFacts.AddChild(actions);
        city.Reparent(actions);
        _hudTerrainCity = city;
        city.CustomMinimumSize = new Vector2(30, 26);
        _terrainDetailsAction = new Button { Name = "GANextTerrainDetails" };
        GaHudWidgets.IconButton(_terrainDetailsAction, "details", "Terrain: detailed geography and productivity");
        _terrainDetailsAction.CustomMinimumSize = new Vector2(30, 26);
        _terrainDetailsAction.Pressed += OpenTerrainDetailDialog;
        actions.AddChild(_terrainDetailsAction);
        _contextConnectionsAction = new Button { Name = "GANextContextConnections" };
        GaHudWidgets.IconButton(_contextConnectionsAction, "connection", "Inspect incident connections");
        _contextConnectionsAction.CustomMinimumSize = new Vector2(30, 26);
        _contextConnectionsAction.Pressed += OpenContextConnections;
        actions.AddChild(_contextConnectionsAction);
        _operationalContext!.Visible = false;
        RefreshWorldTerrain();
    }

    private static void StyleContextTitle(Label label)
    {
        GaVisualFoundation.StyleHudIdentity(label);
        label.AddThemeFontSizeOverride("font_size", ContextTitleSize);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    private static Label NewContextTitle(string name)
    {
        var label = new Label { Name = name, MouseFilter = MouseFilterEnum.Ignore };
        StyleContextTitle(label);
        return label;
    }

    private void RefreshWorkerIdentityPresentation()
    {
        if (_contextWorkerTitle is null || _contextWorkerActivity is null || _selectedUnitIdentity is null) return;
        var lines = _selectedUnitIdentity.Text.Split('\n', 2);
        if (_hudWorkerArt is not null)
            _hudWorkerArt.Texture = GaEntityArt.WorkerFor(_humanCivilization.Value);
        _contextWorkerTitle.Text = lines[0];
        _contextWorkerActivity.Text = lines.Length > 1 ? lines[1] : "";
        RefreshWorkerProductionPresentation();
    }

    private static string? WorkerProductKey(FoundationPersistentWorkerSlice? slice) => slice?.Occupation switch
    {
        PhysicalWorkerOccupation.Forestry => "wood",
        PhysicalWorkerOccupation.Mining => "stone",
        PhysicalWorkerOccupation.Agriculture when slice.Crop is { } crop &&
            Enum.IsDefined((CropId)crop) => ((CropId)crop).ToString().ToLowerInvariant(),
        _ => null
    };

    private void RefreshWorkerProductionPresentation()
    {
        if (_contextWorkerProduct is null || _contextWorkerActivity is null) return;
        var host = _tacticalHost;
        var worker = host?.Snapshot.Workers.Workers.FirstOrDefault(w =>
            w.Owner == _humanCivilization && w.Id.Value == _selectedLocalWorkerId);
        var slice = host is not null && worker?.Activity == PhysicalWorkerActivity.Producing
            ? host.ReadLastClosedWorkerProduction(_humanCivilization, worker.Id) : null;
        string? key = WorkerProductKey(slice);
        _contextWorkerProduct.Visible = key is not null;
        _contextWorkerProduct.TooltipText = key is null ? "" :
            $"Last closed turn: produced {char.ToUpperInvariant(key[0]) + key[1..]}";
        if (key is not null) _contextWorkerProduct.Texture = GaHudWidgets.Icon(key);
        _contextWorkerActivity.Visible = key is null && _contextWorkerActivity.Text.Length > 0;
    }

    private void AssertWorkerProductPresentation(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId id)
    {
        if (_contextWorkerProduct is null || _contextWorkerActivity is null) return;
        var worker = host.Snapshot.Workers.Workers.Single(w => w.Id == id);
        string? key = worker.Activity == PhysicalWorkerActivity.Producing
            ? WorkerProductKey(host.ReadLastClosedWorkerProduction(_humanCivilization, id)) : null;
        if (_contextWorkerProduct.Visible != (key is not null) ||
            (key is not null && (_contextWorkerProduct.Texture != GaHudWidgets.Icon(key) ||
                string.IsNullOrEmpty(_contextWorkerProduct.TooltipText) || _contextWorkerActivity.Visible)))
            throw new InvalidOperationException("Worker product icon did not match committed own production.");
    }

    private void PinOperationalSummary(string name, VBoxContainer summary)
    {
        var section = _widgetSections[name];
        var parent = section.Header.GetParent();
        summary.Reparent(parent);
        // The artwork and identity lead; disclosure follows the entity.
        parent.MoveChild(summary, section.Header.GetIndex());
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
        var active = ReadContextualEntity();
        AssertContextualSelection(active);
        var card = ActiveContextualCard(active);
        var layout = _stableColumn ?? throw new InvalidOperationException("Missing fixed slots.");
        if (card is not null)
        {
            var slot = card == _worldUnitCard ? layout.Unit : layout.Context;
            if (slot.ActiveContent is not ScrollContainer view || !view.IsAncestorOf(card) ||
                !view.IsVisibleInTree() || !slot.ClipContents ||
                view.GetGlobalRect().Position.DistanceTo(slot.GetGlobalRect().Position) > 1f ||
                view.GetGlobalRect().Size.DistanceTo(slot.GetGlobalRect().Size) > 1f ||
                slot.GetGlobalRect().Position.Y < bounds.Position.Y - 1f ||
                slot.GetGlobalRect().End.Y > bounds.End.Y + 1f)
                throw new InvalidOperationException("Active card escaped fixed viewport or lost its scroll fallback.");
        }
        if (!_hudUnitObject!.IsAncestorOf(_hudUnitActions!) ||
            !_hudInfrastructureObject!.IsAncestorOf(_worldInfrastructureManage!) ||
            !_hudUnitObject.IsAncestorOf(_localWorkerSelector!) ||
            _hudInfrastructureSummary?.IsAncestorOf(_worldInfrastructureManage!) != true ||
            _localOrderStatus?.IsVisibleInTree() != false ||
            _hudFeedback?.IsVisibleInTree() != false)
            throw new InvalidOperationException("Operational hierarchy or instruction suppression failed.");
        if (HasContextActor)
        {
            if (HasMultipleWorkerSelection)
            {
                if (_workerHandPanel?.IsVisibleInTree() != true || _hudUnitObject.IsVisibleInTree())
                    throw new InvalidOperationException("Group actor presentation is not exclusive.");
            }
            else
            {
                AssertIntegratedActionStrip(_hudUnitObject, _hudUnitActions!);
            }
            var actor = layout.Unit.GetGlobalRect();
            if (card is not null && card != _worldUnitCard &&
                actor.End.Y + GaOperationalColumnLayout.SlotGap > layout.Context.GetGlobalRect().Position.Y + 1f)
                throw new InvalidOperationException("Actor and geographic target overlap.");
        }
        if (active == ContextualEntity.Connection)
            AssertIntegratedActionStrip(_hudInfrastructureObject, _hudInfrastructureActions!);
        if (active != ContextualEntity.Connection && _worldInfrastructureDiagram?.IsVisibleInTree() == true ||
            active is not (ContextualEntity.City or ContextualEntity.Terrain) && _terrainWidgets?.IsVisibleInTree() == true)
            throw new InvalidOperationException("Inactive details consume the contextual slot.");
    }

    private void AssertWorkerArt()
    {
        var art = _hudWorkerArt ?? throw new InvalidOperationException("Worker art control missing.");
        var texture = art.Texture ?? throw new InvalidOperationException("Worker art texture missing.");
        if (!art.IsVisibleInTree() || _hudUnitObject?.IsAncestorOf(art) != true ||
            art.MouseFilter != MouseFilterEnum.Ignore ||
            !ReferenceEquals(texture, GaEntityArt.WorkerFor(_humanCivilization.Value)) ||
            texture.GetWidth() != 144 || texture.GetHeight() != 144 ||
            art.GetGlobalRect().Size.X < 71f || art.GetGlobalRect().Size.Y < 71f ||
            _hudUnitObject.GetGlobalRect().Size.X > _stableColumn!.Unit.GetGlobalRect().Size.X + 1f ||
            _hudUnitObject.FindChildren("*", "R218WorkerSilhouette", true, false)
                .OfType<Control>().Any(c => c.IsVisibleInTree()))
            throw new InvalidOperationException("Original Worker art did not fit its contextual slot.");
        using var pixels = texture.GetImage();
        if (pixels.IsEmpty() || pixels.GetWidth() != 144 || pixels.GetHeight() != 144)
            throw new InvalidOperationException("Worker miniature did not import at canonical resolution.");
        // Inspect the actual reduced sprite's hat, vest and boot coverage.
        // Transparency, rather than a painted backdrop, defines the silhouette.
        pixels.Resize(72, 72, Image.Interpolation.Lanczos);
        foreach (var point in new[] { new Vector2I(36, 15), new Vector2I(36, 29), new Vector2I(19, 62) })
        {
            var foreground = pixels.GetPixel(point.X, point.Y);
            if (foreground.A < .70f || pixels.GetPixel(3, point.Y).A > .01f)
                throw new InvalidOperationException($"Worker sprite silhouette lost at dock scale: {point}");
        }
        GD.Print("GA_NEXT_R2372D1_WORKER_ART_PASS imported_texture=true original_miniature=true passive_art=true fits_slot=true");
        GD.Print("GA_NEXT_R2372F4_WORKER_PASS shared_catalog=true sprite=true cached=true reduced_scale=true");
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
