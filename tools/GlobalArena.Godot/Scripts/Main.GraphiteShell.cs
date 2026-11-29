using Godot;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

/// <summary>R237.1B: production top chrome, read-only committed metrics and
/// existing navigation/turn controls. No separate market or command owner.</summary>
public partial class Main
{
    private PanelContainer? _graphiteTopBar;
    private Label? _graphiteTreasury, _graphitePopulation;
    private Button? _graphiteIdentity, _graphiteCivilizationName, _graphiteLegacyCityAction;
    private const int GraphiteFlagWidth = 60, GraphiteFlagHeight = 36;
    private Button? _graphiteEndTurn;
    private readonly List<(HBoxContainer Slot, ColorRect Divider, Label Caption, Label Value)> _graphiteMetricSlots = new();

    private void ComposeGraphiteTopBar(VBoxContainer root, HBoxContainer row, Button status)
    {
        // R237.1E: spend part of the reclaimed QA-banner height on genuine
        // two-line metrics; keep the existing viewport and outer margins.
        var panel = new PanelContainer
        {
            Name = "GANextGraphiteTopBar",
            CustomMinimumSize = new Vector2(0, 44),
            MouseFilter = MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Panel, GaGraphiteTokens.Border, 3, 4, 1));
        GaHudEffects.AttachSurface(panel, GaHudPlane.Object);
        int index = row.GetIndex();
        root.AddChild(panel);
        root.MoveChild(panel, index);
        row.Reparent(panel);
        _graphiteTopBar = panel;
        row.AddThemeConstantOverride("separation", 14);

        // R237.2E.1: the flag is the primary slot itself, not an icon
        // inset in a framed identity button. Its normal surface IS the flag.
        // The separate civilization name is a proper name, not a color legend.
        if (row.GetChild(0) is ColorRect strip) strip.Hide();
        if (row.GetChild(1) is Label wordmark) wordmark.Hide();
        _graphiteIdentity = row.GetNode<Button>("GANextCivilizationButton");
        _graphiteIdentity.Text = "";
        _graphiteIdentity.Icon = null;
        _graphiteIdentity.CustomMinimumSize = new Vector2(GraphiteFlagWidth, GraphiteFlagHeight);
        _graphiteIdentity.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var color = GaCivilizationVisualIdentity.ColorFor(_humanCivilization.Value);
        _graphiteIdentity.AddThemeStyleboxOverride("normal", GaVisualFoundation.HudFlat(
            color, color, 0, 0));
        _graphiteIdentity.AddThemeStyleboxOverride("hover", GaVisualFoundation.HudFlat(
            color, GaGraphiteTokens.Focus, 0, 0, 1));
        _graphiteIdentity.AddThemeStyleboxOverride("pressed", GaVisualFoundation.HudFlat(
            color, GaGraphiteTokens.PrimaryText, 0, 0, 1));
        _graphiteIdentity.AddThemeStyleboxOverride("hover_pressed", GaVisualFoundation.HudFlat(
            color, GaGraphiteTokens.PrimaryText, 0, 0, 1));
        _graphiteIdentity.AddThemeStyleboxOverride("disabled", GaVisualFoundation.HudFlat(
            color, color, 0, 0));
        _graphiteIdentity.AddThemeStyleboxOverride("focus", GaVisualFoundation.HudFlat(
            Colors.Transparent, GaGraphiteTokens.Focus, 0, 0, 1));

        _graphiteCivilizationName = new Button
        {
            Name = "GANextGraphiteCivilizationName",
            CustomMinimumSize = new Vector2(66, GraphiteFlagHeight),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            Alignment = HorizontalAlignment.Center
        };
        _graphiteCivilizationName.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        _graphiteCivilizationName.AddThemeStyleboxOverride("hover", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Hover, GaGraphiteTokens.Hover, 2, 2));
        _graphiteCivilizationName.AddThemeStyleboxOverride("pressed", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Pressed, GaGraphiteTokens.Pressed, 2, 2));
        _graphiteCivilizationName.AddThemeStyleboxOverride("focus", GaVisualFoundation.HudFlat(
            Colors.Transparent, GaGraphiteTokens.Focus, 2, 0, 1));
        _graphiteCivilizationName.AddThemeColorOverride("font_color", GaGraphiteTokens.PrimaryText);
        _graphiteCivilizationName.AddThemeFontSizeOverride("font_size", 15);
        _graphiteCivilizationName.Pressed += OpenCivilizationWindow;
        row.AddChild(_graphiteCivilizationName);

        // City remains accessible from the existing map, dock and Y shortcut.
        _graphiteLegacyCityAction = row.GetNode<Button>("GANextCityButton");
        _graphiteLegacyCityAction.Hide();
        _graphiteTreasury = NewTopMetric("GANextGraphiteTreasury");
        _graphitePopulation = NewTopMetric("GANextGraphitePopulation");
        row.MoveChild(_graphiteIdentity, 0);
        row.MoveChild(_graphiteCivilizationName, 1);
        if (_compactTurnPulse is null)
            throw new InvalidOperationException("Existing turn indicator missing.");
        AddGraphiteMetric(row, "Treasury", _graphiteTreasury, 136, 2);
        AddGraphiteMetric(row, "Population", _graphitePopulation, 112, 3);
        AddGraphiteMetric(row, "Turn", _compactTurnPulse, 88, 4);
        // The original QA label remains the read-only diagnostic source,
        // but it no longer participates in the production shell layout.
        _interactiveEconomicPreviewBanner?.Hide();
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(spacer);
        row.MoveChild(spacer, 5);

        status.Text = "Status";
        status.TooltipText = "System status / diagnostics";
        foreach (var (name, text, tooltip) in new[]
        {
            ("GANextPlanetButton", "Map", "Planetary atlas (M)"),
            ("GANextPanelsButton", "Panels", "Toggle operational panel (Tab)")
        })
        {
            var action = row.GetNode<Button>(name);
            action.Text = text;
            action.TooltipText = tooltip;
            action.CustomMinimumSize = new Vector2(0, 26);
        }
        _graphiteEndTurn = row.GetNode<Button>("GANextEndTurnButton");
        _graphiteEndTurn.Text = "End Turn";
        _graphiteEndTurn.TooltipText = "Close the collective turn (E)";
        _graphiteEndTurn.CustomMinimumSize = new Vector2(100, 34);
        _graphiteEndTurn.AddThemeStyleboxOverride("normal", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.SelectedSurface, GaGraphiteTokens.Attention, 3, 4, 1));
        _graphiteEndTurn.AddThemeStyleboxOverride("hover", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Hover, GaGraphiteTokens.Attention, 3, 4, 1));
        _graphiteEndTurn.AddThemeStyleboxOverride("pressed", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Pressed, GaGraphiteTokens.Attention, 3, 4, 1));
        _graphiteEndTurn.AddThemeColorOverride("font_color", GaGraphiteTokens.Attention);
        _graphiteEndTurn.AddThemeColorOverride("font_hover_color", GaGraphiteTokens.PrimaryText);
        row.MoveChild(_graphiteEndTurn, row.GetChildCount() - 1);
        RefreshGraphiteTopBar(_tacticalHost!);
    }

    private static Label NewTopMetric(string name) => new()
    {
        Name = name, VerticalAlignment = VerticalAlignment.Center,
        MouseFilter = MouseFilterEnum.Ignore
    };

    private void AddGraphiteMetric(HBoxContainer row, string title, Label value, int width, int index)
    {
        var slot = new HBoxContainer
        {
            Name = "GANextMetric" + title,
            CustomMinimumSize = new Vector2(width, 0),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        slot.AddThemeConstantOverride("separation", 12);
        var divider = new ColorRect
        {
            Color = GaGraphiteTokens.Border,
            CustomMinimumSize = new Vector2(1, 28),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        var column = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        column.AddThemeConstantOverride("separation", 0);
        var caption = NewTopMetric("Caption" + title);
        caption.Text = title;
        caption.AddThemeFontSizeOverride("font_size", 11);
        caption.AddThemeColorOverride("font_color", GaGraphiteTokens.SecondaryText);
        value.AddThemeFontSizeOverride("font_size", 18);
        value.AddThemeColorOverride("font_color", GaGraphiteTokens.PrimaryText);
        slot.AddChild(divider);
        slot.AddChild(column);
        column.AddChild(caption);
        if (value.GetParent() is null) column.AddChild(value);
        else value.Reparent(column);
        row.AddChild(slot);
        row.MoveChild(slot, index);
        _graphiteMetricSlots.Add((slot, divider, caption, value));
    }

    private void RefreshGraphiteTopBar(FoundationTacticalHumanAiTurnHost host)
    {
        if (_graphiteTopBar is null) return;
        var snapshot = host.Snapshot;
        _graphiteCivilizationName!.Text = GaCivilizationVisualIdentity.EnglishNameFor(_humanCivilization.Value);
        _graphiteIdentity!.TooltipText = $"Open Civilization (C) · {_graphiteCivilizationName.Text}";
        _graphiteCivilizationName.TooltipText = _graphiteIdentity.TooltipText;
        _graphiteTreasury!.Text = snapshot.Treasury.IsInitialized
            ? FormatTemporalMoney(snapshot.Treasury.Get(_humanCivilization).CashScaled)
            : "—";
        _graphitePopulation!.Text = snapshot.Workers.Workers.Count(worker => worker.Owner == _humanCivilization).ToString();
        _compactTurnPulse!.Text = host.NextTurn.Value.ToString();
        _compactTurnPulse.TooltipText = $"Committed revision {snapshot.Revision}";
        _graphiteEndTurn!.Disabled = _localEndTurnButton?.Disabled == true;
    }

    private void AssertGraphiteTopBar(FoundationTacticalHumanAiTurnHost host)
    {
        var hash = host.StateHash;
        var panel = _graphiteTopBar ?? throw new InvalidOperationException("Missing production top bar.");
        var bounds = panel.GetGlobalRect();
        var snapshot = host.Snapshot;
        if (!panel.IsVisibleInTree() || bounds.Size.Y < 36 ||
            _graphiteEndTurn?.IsVisibleInTree() != true ||
            _graphiteCivilizationName?.Text != GaCivilizationVisualIdentity.EnglishNameFor(_humanCivilization.Value) ||
            _graphitePopulation?.Text != snapshot.Workers.Workers.Count(worker => worker.Owner == _humanCivilization).ToString() ||
            _graphiteTreasury?.Text != (snapshot.Treasury.IsInitialized
                ? FormatTemporalMoney(snapshot.Treasury.Get(_humanCivilization).CashScaled) : "—") ||
            _compactTurnPulse?.Text != host.NextTurn.Value.ToString() ||
            host.StateHash != hash)
            throw new InvalidOperationException("Graphite top bar authoritative readout or visibility failed.");
        AssertGraphiteIdentity(host);
        AssertGraphiteMetricLayout(host, bounds);
        foreach (var child in new Control[] { _graphiteIdentity!, _graphiteCivilizationName!, _graphiteTreasury!,
            _graphitePopulation!, _compactTurnPulse!, _graphiteEndTurn! })
        {
            var rect = child.GetGlobalRect();
            if (rect.Position.X < bounds.Position.X - 1 || rect.End.X > bounds.End.X + 1 ||
                rect.Position.Y < bounds.Position.Y - 1 || rect.End.Y > bounds.End.Y + 1 ||
                rect.End.X > GetViewportRect().End.X + 1)
                throw new InvalidOperationException($"Graphite top bar clipped: {child.Name} {rect} in {bounds}");
        }
        GD.Print("GA_NEXT_R2371B_TOP_BAR_PASS own_metrics=true existing_commands=true hash_unchanged=true");
    }

    private void AssertGraphiteMetricLayout(FoundationTacticalHumanAiTurnHost host, Rect2 bounds)
    {
        var hash = host.StateHash;
        if (_graphiteMetricSlots.Count != 3 ||
            _interactiveEconomicPreviewBanner?.IsVisibleInTree() != false ||
            bounds.Size.Y > 50f ||
            _graphiteMetricSlots.Select(m => m.Caption.Text).SequenceEqual(
                new[] { "Treasury", "Population", "Turn" }) != true)
            throw new InvalidOperationException($"Graphite metric/header budget failed: height={bounds.Size.Y}");
        float previousRight = _graphiteCivilizationName!.GetGlobalRect().End.X;
        foreach (var metric in _graphiteMetricSlots)
        {
            var slot = metric.Slot.GetGlobalRect();
            var caption = metric.Caption.GetGlobalRect();
            var value = metric.Value.GetGlobalRect();
            var divider = metric.Divider.GetGlobalRect();
            if (slot.Position.X < previousRight + 4f ||
                caption.End.Y > value.Position.Y + 1f ||
                Math.Abs(caption.Position.X - value.Position.X) > 1f ||
                divider.End.X >= caption.Position.X ||
                caption.Position.Y < bounds.Position.Y - 1f ||
                value.End.Y > bounds.End.Y + 1f ||
                slot.End.X > _graphiteEndTurn!.GetGlobalRect().Position.X ||
                metric.Caption.GetThemeFontSize("font_size") != 11 ||
                metric.Value.GetThemeFontSize("font_size") != 18 ||
                metric.Caption.GetThemeColor("font_color") != GaGraphiteTokens.SecondaryText ||
                metric.Value.GetThemeColor("font_color") != GaGraphiteTokens.PrimaryText)
                throw new InvalidOperationException($"Graphite two-line metric clipped or misaligned: {metric.Caption.Text} slot={slot} caption={caption} value={value}");
            previousRight = slot.End.X;
        }
        if (host.StateHash != hash)
            throw new InvalidOperationException("Graphite metric layout mutated simulation.");
        GD.Print("GA_NEXT_R2371E_HEADER_PASS two_line_metrics=true dividers=true banner_hidden=true height_budget=true hash_unchanged=true");
    }

    private void AssertGraphiteIdentity(FoundationTacticalHumanAiTurnHost host)
    {
        var identity = _graphiteIdentity ?? throw new InvalidOperationException("Missing civilization identity.");
        var hash = host.StateHash;
        var row = identity.GetParent();
        var name = _graphiteCivilizationName ?? throw new InvalidOperationException("Missing civilization name slot.");
        var expected = GaCivilizationVisualIdentity.ColorFor(_humanCivilization.Value);
        var flagRect = identity.GetGlobalRect();
        var nameRect = name.GetGlobalRect();
        if (identity.GetThemeStylebox("normal") is not StyleBoxFlat flag ||
            flag.BgColor != expected ||
            flag.BorderWidthLeft != 0 || flag.BorderWidthRight != 0 ||
            flag.BorderWidthTop != 0 || flag.BorderWidthBottom != 0 ||
            flag.ContentMarginLeft != 0 || flag.ContentMarginRight != 0 ||
            flag.ContentMarginTop != 0 || flag.ContentMarginBottom != 0 ||
            identity.Icon is not null || identity.Text.Length != 0 ||
            Math.Abs(flagRect.Size.X - GraphiteFlagWidth) > 1f ||
            Math.Abs(flagRect.Size.Y - GraphiteFlagHeight) > 1f ||
            name.GetParent() != row || name.GetIndex() != 1 ||
            nameRect.Position.X < flagRect.End.X + 4f ||
            Math.Abs(nameRect.GetCenter().Y - flagRect.GetCenter().Y) > 1f ||
            name.Text != GaCivilizationVisualIdentity.EnglishNameFor(_humanCivilization.Value) ||
            name.GetThemeStylebox("normal") is not StyleBoxEmpty ||
            identity.GetIndex() != 0 || !identity.IsVisibleInTree() || !name.IsVisibleInTree() ||
            _graphiteLegacyCityAction?.IsVisibleInTree() != false ||
            row.GetChildren().OfType<Button>().Any(b => b.IsVisibleInTree() &&
                b != identity && b != name && b != _graphiteEndTurn))
            throw new InvalidOperationException($"Graphite direct flag or separate civilization name regressed: flag={flagRect} name={nameRect}.");
        var civ = _civilizationWindowLayer ?? throw new InvalidOperationException("Missing Civilization window.");
        bool civVisible = civ.Visible;
        bool cityVisible = _cityWindowLayer?.Visible == true;
        try
        {
            foreach (var action in new[] { identity, name })
            {
                civ.Hide();
                action.EmitSignal(Button.SignalName.Pressed);
                if (!civ.Visible || host.StateHash != hash)
                    throw new InvalidOperationException("Civilization identity did not open the canonical window read-only.");
            }
        }
        finally
        {
            civ.Visible = civVisible;
            if (_cityWindowLayer is not null) _cityWindowLayer.Visible = cityVisible;
        }
        GD.Print("GA_NEXT_R2371D_IDENTITY_PASS flag_color=true canonical_window=true clean_header=true hash_unchanged=true");
        GD.Print("GA_NEXT_R2372E1_IDENTITY_PASS direct_flag=true separate_name=true both_actions=true height_budget=true");
    }

    // R237.1C: keep the existing single map/dock layout and command handlers.
    // The footer owns context and navigation, never a new simulation read model.
    private PanelContainer? _graphiteFooter;
    private Label? _graphiteContext, _graphiteNotice, _graphiteQaNotice;
    private Button? _graphiteMapAction, _graphitePanelsAction;
    private bool _graphiteDiagnosticsVisible;

    private void ComposeGraphiteFooter(VBoxContainer root, HBoxContainer header, Button status)
    {
        var diagnostic = _status ?? throw new InvalidOperationException("Existing status label missing.");
        int index = diagnostic.GetIndex();
        var panel = new PanelContainer
        {
            Name = "GANextGraphiteFooter",
            CustomMinimumSize = new Vector2(0, 24),
            MouseFilter = MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Panel, GaGraphiteTokens.Border, 3, 0, 1));
        GaHudEffects.AttachSurface(panel, GaHudPlane.Footer);
        root.AddChild(panel);
        root.MoveChild(panel, index);
        var row = new HBoxContainer { Name = "GANextFooterContent" };
        row.AddThemeConstantOverride("separation", 8);
        panel.AddChild(row);
        _graphiteFooter = panel;

        _graphiteContext = NewFooterReadout("GANextFooterContext");
        _graphiteNotice = NewFooterReadout("GANextFooterNotice");
        _graphiteNotice.AddThemeColorOverride("font_color", GaGraphiteTokens.SecondaryText);
        _graphiteQaNotice = new Label { Name = "GANextFooterQaNotice", Text = "QA • Not final balance",
            MouseFilter = MouseFilterEnum.Pass, VerticalAlignment = VerticalAlignment.Center };
        _graphiteQaNotice.AddThemeColorOverride("font_color", GaGraphiteTokens.Attention);
        _graphiteQaNotice.AddThemeFontSizeOverride("font_size", 11);
        row.AddChild(_graphiteContext);
        row.AddChild(_graphiteNotice);
        diagnostic.Reparent(row);
        diagnostic.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        diagnostic.ClipText = true;
        diagnostic.MouseFilter = MouseFilterEnum.Pass;
        row.AddChild(_graphiteQaNotice);

        // Move actual buttons, retaining names, signals and shortcuts.
        _graphiteMapAction = header.GetNode<Button>("GANextPlanetButton");
        _graphitePanelsAction = header.GetNode<Button>("GANextPanelsButton");
        foreach (var action in new[] { _graphiteMapAction, _graphitePanelsAction, status })
        {
            action.Reparent(row);
            action.CustomMinimumSize = new Vector2(0, 22);
        }
        status.TooltipText = "Toggle system diagnostics";
        RefreshGraphiteFooter();
    }

    private static Label NewFooterReadout(string name) => new()
    {
        Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        VerticalAlignment = VerticalAlignment.Center,
        ClipText = true, MouseFilter = MouseFilterEnum.Pass
    };

    private string ReadGraphiteContext()
    {
        var worker = _tacticalHost?.Snapshot.Workers.Workers.FirstOrDefault(w =>
            w.Owner == _humanCivilization && w.Id.Value == _selectedLocalWorkerId);
        var location = _operationalCitySelected && _selectedCartographicSite.HasValue
            ? $"City · Node {_selectedCartographicSite.Value}"
            : _operationalSelectedTile.HasValue ? $"Node {_operationalSelectedTile.Value}" : "";
        if (_contextEmpty is not null && ReadContextualEntity() == ContextualEntity.Connection)
            location = _hudMapEdge is { } edge
                ? $"Connection #{edge.FineStrategicEdgeId.Value}" : $"Connections · Node {ReadWorldContextNode()}";
        return worker is not null
            ? (HasMultipleWorkerSelection ? $"{_workerSelection.Count} workers selected" : $"Worker #{worker.Id.Value}") +
                (location.Length == 0 ? "" : " · " + location)
            : location.Length == 0 ? "Select a worker or tile" : location;
    }

    private void RefreshGraphiteFooter()
    {
        if (_graphiteFooter is null) return;
        _graphiteContext!.Text = ReadGraphiteContext();
        _graphiteContext.TooltipText = _graphiteContext.Text +
            (_tacticalPreview?.CanToggleHumidity == true
                ? $"\nHumidity colors: {(_tacticalPreview.HumidityExperimentEnabled ? "On" : "Off")} (H)"
                : "");
        var message = _localOrderStatus?.Text ?? "";
        bool rejected = message.Contains("rejected", StringComparison.OrdinalIgnoreCase);
        bool closed = message.StartsWith("Turn ", StringComparison.Ordinal);
        _graphiteNotice!.Text = rejected ? "Order rejected" :
            closed ? message : "";
        _graphiteNotice.TooltipText = rejected || closed ? message : _graphiteNotice.Text;
        _graphiteNotice.AddThemeColorOverride("font_color", rejected
            ? GaGraphiteTokens.Negative : GaGraphiteTokens.SecondaryText);
        _graphiteNotice.Visible = !_graphiteDiagnosticsVisible;
        _status!.Visible = _graphiteDiagnosticsVisible;
        RefreshGraphiteQaDiagnostics();
        _graphiteQaNotice!.Visible = _interactiveEconomicPreviewActive;
        _graphitePanelsAction!.TooltipText = _workspaceWindow?.Visible == true
            ? "Hide operational panel (Tab)" : "Show operational panel (Tab)";
    }

    // Keep the complete original diagnostic evidence available on hover
    // and in the Status readout. No extra market computation or polling.
    private void RefreshGraphiteQaDiagnostics()
    {
        if (_graphiteFooter is null || _status is null || _graphiteQaNotice is null) return;
        var details = _interactiveEconomicPreviewActive
            ? _interactiveEconomicPreviewBanner?.Text ?? "" : "";
        _graphiteQaNotice.TooltipText = details;
        if (_graphiteDiagnosticsVisible && details.Length > 0)
            _status.Text = details;
        var engine = $"Godot {Engine.GetVersionInfo()["string"]} | .NET production shell";
        _status.TooltipText = details.Length > 0 ? engine + "\n" + details : _status.Text;
    }

    private void AssertGraphiteFooter(FoundationTacticalHumanAiTurnHost host)
    {
        var hash = host.StateHash;
        var camera = _tacticalPreview!.TacticalCameraState;
        var panel = _graphiteFooter ?? throw new InvalidOperationException("Missing Graphite footer.");
        var dock = _workspaceWindow ?? throw new InvalidOperationException("Missing operational dock.");
        var rect = panel.GetGlobalRect();
        var map = _tacticalPreview.GetGlobalRect();
        if (!panel.IsVisibleInTree() || rect.Size.Y < 24 ||
            _graphiteContext?.Text != ReadGraphiteContext() ||
            _graphiteQaNotice?.Visible != _interactiveEconomicPreviewActive ||
            _graphiteNotice?.IsVisibleInTree() != true || _status?.IsVisibleInTree() != false ||
            _graphiteMapAction?.IsVisibleInTree() != true || _graphitePanelsAction?.IsVisibleInTree() != true ||
            dock.CustomMinimumSize.X != R2212DockWidth || rect.Position.Y < map.End.Y - 1f ||
            rect.End.Y > GetViewportRect().End.Y + 1f ||
            (dock.Visible && (dock.GetGlobalRect().End.Y > rect.Position.Y + 1f ||
                dock.GetGlobalRect().Position.X < map.End.X - 1f)) ||
            host.StateHash != hash || _tacticalPreview.TacticalCameraState != camera)
            throw new InvalidOperationException($"Graphite footer/dock contract failed: footer={rect} map={map} dock={dock.GetGlobalRect()}");
        foreach (var action in new[] { _graphiteMapAction!, _graphitePanelsAction! })
        {
            var bounds = action.GetGlobalRect();
            if (!panel.IsAncestorOf(action) || bounds.Position.X < rect.Position.X - 1f ||
                bounds.End.X > rect.End.X + 1f || bounds.End.X > GetViewportRect().End.X + 1f)
                throw new InvalidOperationException($"Footer action clipped: {action.Name} {bounds}");
        }
        if (_interactiveEconomicPreviewActive)
        {
            var source = _interactiveEconomicPreviewBanner?.Text ?? "";
            if (source.Length == 0 || _graphiteQaNotice!.TooltipText != source)
                throw new InvalidOperationException("QA diagnostics no longer accessible from the footer.");
            var previousText = _status!.Text;
            try
            {
                ShowStatus();
                if (!_status.Visible || _status.Text != source ||
                    !_status.TooltipText.Contains(source, StringComparison.Ordinal) ||
                    host.StateHash != hash)
                    throw new InvalidOperationException("Status did not retain full QA diagnostics.");
            }
            finally
            {
                if (_graphiteDiagnosticsVisible) ShowStatus();
                _status.Text = previousText;
                RefreshGraphiteFooter();
            }
        }
        GD.Print("GA_NEXT_R2371E_DIAGNOSTICS_PASS footer_notice=true full_status=true hash_unchanged=true");
        GD.Print("GA_NEXT_R2371C_SHELL_PASS footer=true existing_actions=true dock_width=true map_separate=true hash_unchanged=true");
    }
}
