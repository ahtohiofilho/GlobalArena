using Godot;
using GlobalArena.Simulation.Foundation;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Godot;

/// <summary>Contextual presentation over the existing local widget controls.
/// Only the active entity is visible; its detailed controls remain reusable.</summary>
public partial class Main
{
    private readonly Dictionary<string, (Button Header, VBoxContainer Content)> _widgetSections = new();

    private void AddWidgetSection(VBoxContainer root, string name, string icon, bool expanded)
    {
        // The previous first child was a plain heading. Keep all other
        // controls and their original signals, with only one new container.
        var old = root.GetChildren().OfType<Control>().ToArray();
        var heading = old.FirstOrDefault() as Label
            ?? throw new InvalidOperationException("Layer heading missing.");
        root.RemoveChild(heading);
        heading.QueueFree();
        var header = new Button { Name = $"GANextWidget{name}Header", Text = name.ToUpperInvariant(),
            Icon = GaHudWidgets.Icon("right"), Alignment = HorizontalAlignment.Left,
            IconAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(0, 24),
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        GaVisualFoundation.StyleHudSectionHeader(header);
        root.AddThemeConstantOverride("separation", 2);
        root.AddChild(header);
        root.MoveChild(header, 0);
        var content = new VBoxContainer { Name = $"GANextWidget{name}Content",
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 2);
        root.AddChild(content);
        foreach (var control in old.Skip(1)) control.Reparent(content);
        _widgetSections.Add(name, (header, content));
        header.Pressed += () => SetWidgetSectionExpanded(name, !content.Visible);
        SetWidgetSectionExpanded(name, expanded);
    }

    private void SetWidgetSectionExpanded(string name, bool expanded)
    {
        if (!_widgetSections.TryGetValue(name, out var section)) return;
        bool changed = section.Content.Visible != expanded;
        section.Content.Visible = expanded;
        if (changed) GaHudMotion.SetDisclosure(section.Content, expanded);
        section.Header.Text = expanded ? "Hide details" : "Details";
        section.Header.Icon = GaHudWidgets.Icon(expanded ? "down" : "right");
        section.Header.TooltipText = expanded ? $"Collapse {name} details" : $"Expand {name} details";
    }

    private static void WidgetActionRow(Button first, Button second)
    {
        var parent = first.GetParent() ?? throw new InvalidOperationException("Action parent missing.");
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        int index = first.GetIndex();
        parent.AddChild(row);
        parent.MoveChild(row, index);
        first.Reparent(row);
        second.Reparent(row);
    }

    private void ConfigureWidgetDock(VBoxContainer infrastructure, VBoxContainer terrain,
        Button city, Button civilization)
    {
        var unit = _selectedUnitSlot!;
        // Actual buttons retain their original signal handlers, shortcuts
        // and disabled state. Refresh routines must not restore long captions.
        GaHudWidgets.IconButton(_localMoveButton!, "move", "Move (G): arm, then right-click destination on map; Esc cancels", CompactWorkerActionWidth);
        GaHudWidgets.IconButton(_localCancelQueuedButton!, "cancel", "Remove or interrupt first order (X)", CompactWorkerActionWidth);
        WidgetActionRow(_localMoveButton!, _localCancelQueuedButton!);
        _worldUnitDetails = new Button { Name = "GANextUnitDetails", Disabled = true };
        GaHudWidgets.IconButton(_worldUnitDetails, "details", "Selected worker: detailed planning", CompactWorkerActionWidth);
        _worldUnitDetails.Pressed += () =>
        {
            if (_tacticalHost?.Snapshot.Workers.Workers.Any(w =>
                w.Owner == _humanCivilization && w.Id.Value == _selectedLocalWorkerId) == true)
                OpenR224WorkerWindow();
        };
        _localMoveButton!.GetParent().AddChild(_worldUnitDetails);
        GaHudWidgets.IconButton(_worldInfrastructureManage!, "connection", "Manage selected connection");
        GaHudWidgets.IconButton(city, "city", "Open selected city (Y)");
        GaHudWidgets.IconButton(_worldPlanetAtlas!, "globe", "Planet map (M)");
        GaHudWidgets.IconButton(civilization, "civilization", "Civilization (C)");
        WidgetActionRow(_worldPlanetAtlas!, civilization);
        // Integrate the existing navigation actions in the Planet header,
        // rather than paying for an additional full-width row in the footer.
        var planetActions = (HBoxContainer)_worldPlanetAtlas!.GetParent();
        var planetBody = (VBoxContainer)planetActions.GetParent();
        var planetHeading = (Label)planetBody.GetChild(0);
        GaVisualFoundation.StyleHudSectionTitle(planetHeading);
        planetHeading.Reparent(planetActions);
        planetActions.MoveChild(planetHeading, 0);
        planetHeading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _worldPlanetAtlas.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        civilization.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        planetBody.MoveChild(planetActions, 0);
        ComposePlanetFirst(planetActions);

        // Compact only the widget-mode cards, not the shared windows/theme.
        foreach (var card in new[] { _worldUnitCard, _worldInfrastructureCard, _worldTerrainCard })
            card!.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudOperationalCardSurface());
        _worldPlanetCard!.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudCardSurface());
        GaHudEffects.AttachSurface(_worldPlanetCard, GaHudPlane.Footer);
        _worldLayerStack!.AddThemeConstantOverride("separation", GraphiteSectionGap);
        if (_worldUnitActivity is not null) _worldUnitActivity.Visible = false; // same activity in identity
        if (_localPendingLabel is not null) _localPendingLabel.Visible = false; // same queue in Unit
        if (_fineMovementDecision is not null) _fineMovementDecision.Visible = false; // move tooltip
        if (_localOrderStatus is not null && _localOrderStatus.Text.StartsWith("Select a worker and tile", StringComparison.Ordinal))
            _localOrderStatus.Text = ""; // retain subsequent command/rejection feedback
        if (_worldUnitProgress is not null) GaHudWidgets.CompactProgress(_worldUnitProgress);
        if (_worldInfrastructureProgress is not null) GaHudWidgets.CompactProgress(_worldInfrastructureProgress);
        ComposeOperationalCards(unit, infrastructure, terrain, city);
        AddWidgetSection(unit, "Unit", "unit", true);
        AddWidgetSection(infrastructure, "Infrastructure", "connection", false);
        AddWidgetSection(terrain, "Terrain", "terrain", false);
        // Worker already has a canonical planning action; do not add a
        // redundant disclosure row. Keep its controls permanently available.
        _widgetSections["Unit"].Header.Hide();
        _widgetSections["Terrain"].Header.Hide();
        _widgetSections["Infrastructure"].Header.Hide();
        // Other summaries lead their optional details.
        PinOperationalSummary("Infrastructure", _hudInfrastructureSummary!);
        PinOperationalSummary("Terrain", _hudTerrainSummary!);
        ComposeContextualDock();
        RefreshOperationalFeedback();
    }

    private void RefreshWidgetUnitActions()
    {
        if (!_widgetSections.ContainsKey("Unit")) return;
        GaHudWidgets.IconButton(_localMoveButton!, "move", "Move (G): arm, then right-click destination on map; Esc cancels", CompactWorkerActionWidth);
        GaHudWidgets.IconButton(_localCancelQueuedButton!, "cancel", "Remove or interrupt first order (X)", CompactWorkerActionWidth);
        ApplyCompactWorkerActionSizes();
        RefreshOperationalFeedback();
        RefreshHudMoveVisual();
        RefreshWorkerCommandModes();
    }

    private async Task ExerciseWidgetDock(FoundationTacticalHumanAiTurnHost host)
    {
        var hash = host.StateHash;
        var camera = _tacticalPreview!.TacticalCameraState;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var layout = _stableColumn ?? throw new InvalidOperationException("Missing production column.");
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_widgetSections.Count != 3 || !_widgetSections["Unit"].Content.Visible ||
            _widgetSections["Infrastructure"].Content.Visible || _widgetSections["Terrain"].Content.Visible)
            throw new InvalidOperationException("Widget defaults invalid.");
        AssertContextualSelection(ContextualEntity.None);
        var bounds = layout.GetGlobalRect();
        AssertOperationalCardLayout(bounds);
        AssertGraphiteHud();
        GaHudEffects.ExerciseContract(_hudPortraitFrames, new[] { _hudUnitObject!, _hudInfrastructureObject!, _hudTerrainObject! },
            _worldPlanetCard!, new[] { _localMoveButton!, _localCancelQueuedButton!, _worldUnitDetails!, _worldInfrastructureManage! });
        var footer = _worldPlanetCard!.GetGlobalRect();
        AssertPlanetFirst();
        var planetTitle = (Label)_planetLegacyHeader!.GetChild(0);

        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization && w.TacticalTileId.HasValue);
        var retained = worker.Id.Value;
        _tacticalPreview.AssertCartographicWorkerPresentation();
        _tacticalPreview.ExerciseCartographicUnitLod(retained);
        if (!_tacticalPreview.ExerciseCartographicWorkerClick(retained) || _selectedLocalWorkerId != retained)
            throw new InvalidOperationException("Actual tactical Worker click did not select the canonical actor.");
        _tacticalPreview.AssertCartographicWorkerPresentation();
        GD.Print("GA_NEXT_R2372H1_ANCHOR_PASS physical=true label_independent=true layer=true");
        GD.Print("GA_NEXT_R2372G1B_WORKER_MAP_PASS grouped=true own_only=true site_preserved=true actual_click=true read_only=true");
        AssertContextualSelection(ContextualEntity.Worker);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GaEntityArt.AssertCatalog();
        GaTerrainArt.AssertCatalog();
        AssertWorkerArt();
        AssertContextComposition(ContextualEntity.Worker);
        AssertOperationalCardLayout(bounds);
        AssertGraphiteHud();

        // Exercise real land categories through the same tile callback as the map.
        // A fixture need not contain all nine categories; synthetic catalog tests
        // above exercise every combination independently of world distribution.
        var geography = _r123FineGeography!;
        var representatives = host.Incidence.FineTopology.Cells
            .Where(c => geography.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                !_tacticalPreview.LocalSiteMarkerTileIds.Contains(c.Id.Value))
            .GroupBy(c => ReadTerrainArtKey(geography, (int)c.Id.Value - 1))
            .Select(group => group.First()).ToArray();
        if (representatives.Length == 0)
            throw new InvalidOperationException("Terrain art smoke requires a non-city land tile.");
        foreach (var tile in representatives)
        {
            OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, tile.Id));
            AssertContextualSelection(ContextualEntity.Terrain);
            AssertRetainedActor(retained);
            var key = ReadTerrainArtKey(geography, (int)tile.Id.Value - 1);
            if (_terrainSurfaceIcon?.Texture != GaTerrainArt.Read(key) ||
                !_terrainSurfaceIcon.TooltipText.StartsWith($"{key.Relief} · {key.Moisture}", StringComparison.Ordinal) ||
                host.StateHash != hash || !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
                throw new InvalidOperationException("Signed terrain selection chose incorrect artwork or changed plans.");
        }
        GD.Print("GA_NEXT_R2372F2_SELECTION_PASS signed_key=true retained_actor=true read_only=true");
        var water = host.Incidence.FineTopology.Cells.First(c =>
            _r123FineGeography!.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.OpenWater &&
            !_tacticalPreview.LocalSiteMarkerTileIds.Contains(c.Id.Value));
        OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, water.Id));
        AssertContextualSelection(ContextualEntity.Terrain);
        AssertRetainedActor(retained);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertEntityArt(_terrainSurfaceIcon!, GaEntityArt.Read("water"));
        AssertGeographicTarget(host, water.Id.Value, retained);
        AssertDockVerticalBudget();
        AssertContextComposition(ContextualEntity.Terrain);
        AssertOperationalCardLayout(bounds);
        var site = _tacticalPreview.LocalSiteMarkerTileIds.First();
        OnCartographicLocalSiteSelected(site);
        AssertContextualSelection(ContextualEntity.City);
        AssertRetainedActor(retained);
        if (_cityWindowLayer?.Visible != true || _contextCityIdentity?.Text != LocalityName(site) || _selectedCartographicSite != site)
            throw new InvalidOperationException("City selection did not expose the canonical city.");
        _cityWindowLayer.Hide();
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (LocalityName(site) == "City") AssertEntityArt(_terrainSurfaceIcon!, GaEntityArt.Read("city"));
        else AssertEntityArt(_terrainSurfaceIcon!, GaTerrainArt.Read(ReadTerrainArtKey(_r123FineGeography!, checked((int)site - 1))));
        AssertGeographicTarget(host, site, retained);
        AssertContextComposition(ContextualEntity.City);
        AssertOperationalCardLayout(bounds);
        if (_contextConnectionsAction?.IsVisibleInTree() != false || _worldInfrastructureLinks.Count == 0)
            throw new InvalidOperationException("Removed terrain picker leaked or incident links missing.");
        var link = _worldInfrastructureLinks.First();
        OnR227MapConnectionRequested(link.Edge);
        AssertContextualSelection(ContextualEntity.Connection);
        AssertRetainedActor(retained);
        if (_cityLinkDetail?.IsVisibleInTree() != true || _selectedLocalWorkerId != retained)
            throw new InvalidOperationException("Connection selection lost its retained worker or canonical dialog.");
        _tacticalPreview.AssertCartographicWindowLayers(_cityLinkDetail, _cityWindowPanel!, _civilizationWindowLayer!, _planetWindow!, _r218Hud!);
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        SetWidgetSectionExpanded("Infrastructure", false);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertOperationalCardLayout(bounds);
        AssertGraphiteHud();
        var kind = _worldInfrastructureDetail!.Text.Split('|')[0].Trim();
        AssertEntityArt(_hudInfrastructurePicture!, GaEntityArt.Connection(kind));
        AssertGeographicTarget(host, _hudMapEdgeSource!.Value, retained);
        AssertContextComposition(ContextualEntity.Connection);
        await ExerciseGeographicCorridors(host, retained, water.Id.Value, link.Edge);
        await ExerciseWorkerCommandModes(host, retained);

        // Replaced hidden disclosure headers with actual visible detail actions.
        OnR227MapConnectionRequested(link.Edge);
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        if (_worldInfrastructureManage?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Connection manage action missing from fixed context.");
        _worldInfrastructureManage.EmitSignal(Button.SignalName.Pressed);
        if (_cityLinkDetail?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Connection detail action failed.");
        _r227CloseConnection.EmitSignal(Button.SignalName.Pressed);
        OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, water.Id));
        if (_terrainDetailsAction?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Terrain detail action missing from fixed context.");
        _terrainDetailsAction.EmitSignal(Button.SignalName.Pressed);
        if (_terrainDetailDialog?.Visible != true)
            throw new InvalidOperationException("Terrain detail action failed.");
        _terrainDetailDialog.Hide();
        if (_selectedLocalWorkerId != retained)
            throw new InvalidOperationException("Entity navigation erased retained worker.");
        OnOperationalWorkerSelected(retained);
        AssertContextualSelection(ContextualEntity.Terrain);
        AssertRetainedActor(retained);
        if (_operationalSelectedTile != water.Id.Value)
            throw new InvalidOperationException("Actor re-selection erased geographic target.");
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AssertContextComposition(ContextualEntity.Worker);
        AssertOperationalCardLayout(bounds);
        // Tile-first and actor-first use the same target identity.
        _selectedLocalWorkerId = null;
        RefreshFineTacticalWorkerControls();
        AssertContextualSelection(ContextualEntity.Terrain);
        if (_worldUnitCard!.Visible || _operationalSelectedTile != water.Id.Value)
            throw new InvalidOperationException("Geographic selection depends on actor.");
        OnCanonicalWorkerBadgeClicked(retained);
        AssertContextualSelection(ContextualEntity.Terrain);
        AssertRetainedActor(retained);
        if (_operationalSelectedTile != water.Id.Value)
            throw new InvalidOperationException("Tile-first selection lost its target.");
        // Use the production Escape path with an actor, tile and corridor
        // selected. The independent actor and geography must both clear.
        SelectGeographicCorridor(_geographicMap!.Corridors.First().Link.Edge.FineStrategicEdgeId.Value);
        if (!_hudMapEdge.HasValue) throw new InvalidOperationException("Clear-selection fixture lacks corridor.");
        _cityWindowLayer!.Hide();
        using (var escape = new InputEventKey { Keycode = Key.Escape, Pressed = true })
            _Input(escape);
        AssertContextualSelection(ContextualEntity.None);
        _tacticalPreview.AssertCartographicWorkerSelection(Array.Empty<ulong>());
        if (HasOperationalSelection || _geographicMap.Selected.HasValue ||
            _workspaceWindow?.Visible != true || _worldUnitCard!.Visible || _worldTerrainCard!.Visible ||
            _worldInfrastructureCard!.Visible || host.StateHash != hash ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Escape failed to restore neutral operational context.");
        RefreshFineTacticalWorkerControls();
        AssertContextualSelection(ContextualEntity.None);
        if (HasOperationalSelection) throw new InvalidOperationException("Refresh resurrected selection.");
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _stableColumn!.Unit.AssertNeutralSelectionShell();
        _stableColumn.Context.AssertNeutralSelectionShell();
        GD.Print("GA_NEXT_R238H2_NEUTRAL_SHELL_PASS unit=true context=true portrait=true disabled_actions=true");
        GD.Print("GA_NEXT_R2372I2_DESELECTION_PASS escape=true actor=true geography=true neutral_refresh=true read_only=true");
        GD.Print("GA_NEXT_R2372D3_ENTITY_ART_PASS terrain=true city=true connection=true passive=true");
        GD.Print("GA_NEXT_R2372E2_DUAL_CONTEXT_PASS actor_first=true tile_first=true retained_actor=true retained_target=true one_geographic_slot=true");
        GD.Print("GA_NEXT_R2372C_CONTEXT_PASS empty=true worker=true terrain=true city=true connection=true retained_worker=true one_geographic_slot=true");

        foreach (var button in new[] { _localMoveButton, _localCancelQueuedButton, _worldUnitDetails, _worldInfrastructureManage })
            if (button?.Icon is null || !string.IsNullOrEmpty(button.Text) || string.IsNullOrEmpty(button.TooltipText))
                throw new InvalidOperationException("Icon action contract failed.");
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_worldPlanetCard.GetGlobalRect().Position.DistanceTo(footer.Position) > 1f ||
            host.StateHash != hash || _tacticalPreview.TacticalCameraState != camera ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Widget layout mutated world or displaced Planet.");
        AssertOperationalFeedback();
        // Verify actual live controls, not only constants in the palette.
        foreach (Control identity in new Control[] { _contextWorkerTitle!, _hudInfrastructureKind!, _terrainSurface!, _contextCityIdentity! })
            if (identity.GetThemeFontSize("font_size") != ContextTitleSize ||
                identity.GetThemeColor("font_color") != GaVisualFoundation.HudIdentityText)
                throw new InvalidOperationException("HUD identity hierarchy missing.");
        foreach (var section in _widgetSections.Values)
            if (section.Header.GetThemeFontSize("font_size") != GaVisualFoundation.HudSectionFontSize ||
                section.Header.GetThemeColor("font_color") != GaVisualFoundation.Muted)
                throw new InvalidOperationException("HUD section hierarchy missing.");
        if (planetTitle.GetThemeFontSize("font_size") != GaVisualFoundation.HudSectionFontSize ||
            planetTitle.GetThemeColor("font_color") != GaVisualFoundation.Muted ||
            _hudFeedback!.GetThemeFontSize("font_size") != GaVisualFoundation.HudFeedbackFontSize ||
            _hudFeedback.GetThemeColor("font_color") != GaVisualFoundation.Warm)
            throw new InvalidOperationException("HUD title/feedback hierarchy missing.");
        var metricRow = GaHudWidgets.MetricRow("capital", "$12.34", "Metric typography fixture", out var metric);
        try
        {
            if (metric.GetThemeFontSize("font_size") != GaVisualFoundation.HudMetricFontSize ||
                metric.GetThemeColor("font_color") != GaVisualFoundation.HudMetricText ||
                GaVisualFoundation.HudIdentityFontSize <= GaVisualFoundation.HudMetricFontSize ||
                GaVisualFoundation.HudMetricFontSize <= GaVisualFoundation.HudSectionFontSize)
                throw new InvalidOperationException("HUD metric hierarchy missing.");
        }
        finally { metricRow.Free(); }
        GD.Print("GA_NEXT_R2372D4_COMPOSITION_PASS identity_first=true worker_roles=true details_below=true no_redundant_unit_header=true");
        GD.Print("GA_NEXT_R2372H4_DOCK_PASS details_headers_hidden=true elastic_planet=true modal_geography=true");
        GD.Print("GA_NEXT_VISUAL02D_TYPE_PASS identities=4 sections=3 planet=true metric=true feedback=true");
        GD.Print("GA_NEXT_VISUAL01_MATERIAL_PASS neutral_planes=true cached_light=true independent_action_states=true motion_attached=true");
        GD.Print("GA_NEXT_R2371A_GRAPHITE_HUD_PASS palette_roles=true framed_portraits=true compact_actions=true contextual_slot=true");
        GD.Print("GA_NEXT_R2372A_DOCK_PASS integrated_actions=true compact_gap=true active_card_visible=true fixed_planet=true");
        GD.Print("GA_NEXT_R23062_OPERATIONAL_CARD_PASS visual_summaries=true action_strips=true instruction_hidden=true feedback_preserved=true");
        GD.Print("GA_NEXT_R23061A_WIDGET_SHELL_PASS icon_actions=true fixed_slots=true detail_windows=true elastic_planet=true read_only=true");
    }
    private static void AssertEntityArt(TextureRect picture, Texture2D expected)
    {
        if (picture.Texture != expected || !picture.IsVisibleInTree() ||
            picture.MouseFilter != MouseFilterEnum.Ignore ||
            picture.GetGlobalRect().Size.X < 71f || picture.GetGlobalRect().Size.Y < 71f)
            throw new InvalidOperationException($"Contextual entity illustration mismatch: {picture.Name}");
    }

    private void AssertContextComposition(ContextualEntity entity)
    {
        if (_widgetSections["Unit"].Header.Visible || !_widgetSections["Unit"].Content.Visible)
            throw new InvalidOperationException("Worker controls must remain available without redundant heading.");
        if (entity == ContextualEntity.Worker)
        {
            var title = _contextWorkerTitle!;
            var activity = _contextWorkerActivity!;
            var source = _selectedUnitIdentity!.Text.Split('\n', 2);
            var activityRow = _contextWorkerActivityRow!;
            if (!title.IsVisibleInTree() || !activityRow.IsVisibleInTree() ||
                activity.IsVisibleInTree() == _contextWorkerProduct!.IsVisibleInTree() ||
                _selectedUnitIdentity.IsVisibleInTree() ||
                title.Text != source[0] || source.Length != 2 || activity.Text != source[1] ||
                title.GetThemeFontSize("font_size") <= activity.GetThemeFontSize("font_size") ||
                title.GetGlobalRect().End.Y > activityRow.GetGlobalRect().Position.Y + 1f ||
                activityRow.GetGlobalRect().End.Y > _hudUnitActions!.GetGlobalRect().Position.Y + 1f ||
                !_worldUnitDetails!.IsVisibleInTree())
                throw new InvalidOperationException("Worker title/activity/action hierarchy regressed.");
            return;
        }
        string key = entity == ContextualEntity.Connection ? "Infrastructure" : "Terrain";
        var section = _widgetSections[key];
        var summary = entity == ContextualEntity.Connection ? _hudInfrastructureSummary! : _hudTerrainSummary!;
        if (!summary.IsVisibleInTree() || section.Header.IsVisibleInTree() ||
            summary.GetIndex() >= section.Header.GetIndex() ||
            section.Header.Text != (section.Content.Visible ? "Hide details" : "Details"))
            throw new InvalidOperationException($"Entity summary/disclosure hierarchy regressed: {entity}.");
    }
}
