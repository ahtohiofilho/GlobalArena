using Godot;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

/// <summary>R237.1B: production top chrome, read-only committed metrics and
/// existing navigation/turn controls. No separate market or command owner.</summary>
public partial class Main
{
    private PanelContainer? _graphiteTopBar;
    private Label? _graphiteTreasury, _graphitePopulation, _graphiteIdentity;
    private Button? _graphiteEndTurn;

    private void ComposeGraphiteTopBar(VBoxContainer root, HBoxContainer row, Button status)
    {
        // Retain the current logical viewport and margins. 36 logical pixels
        // correspond to 54 display pixels at the 1920x1080 reference scale.
        var panel = new PanelContainer
        {
            Name = "GANextGraphiteTopBar",
            CustomMinimumSize = new Vector2(0, 36),
            MouseFilter = MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudFlat(
            GaGraphiteTokens.Panel, GaGraphiteTokens.Border, 3, 0, 1));
        GaHudEffects.AttachSurface(panel, GaHudPlane.Object);
        int index = row.GetIndex();
        root.AddChild(panel);
        root.MoveChild(panel, index);
        row.Reparent(panel);
        _graphiteTopBar = panel;
        row.AddThemeConstantOverride("separation", 6);

        // Reuse named controls, their original callbacks and keyboard paths.
        // The old decorative identity strip becomes a real civ-color marker.
        if (row.GetChild(0) is ColorRect strip)
        {
            strip.Color = GaCivilizationVisualIdentity.ColorFor(_humanCivilization.Value);
            strip.CustomMinimumSize = new Vector2(4, 30);
        }
        _graphiteIdentity = NewTopMetric("GANextGraphiteCivilization");
        _graphiteTreasury = NewTopMetric("GANextGraphiteTreasury");
        _graphitePopulation = NewTopMetric("GANextGraphitePopulation");
        foreach (var label in new[] { _graphiteIdentity, _graphiteTreasury, _graphitePopulation })
            row.AddChild(label);
        row.MoveChild(_graphiteIdentity, 2);
        row.MoveChild(_graphiteTreasury, 3);
        row.MoveChild(_graphitePopulation, 4);
        if (_compactTurnPulse is null)
            throw new InvalidOperationException("Existing turn indicator missing.");
        row.MoveChild(_compactTurnPulse, 5);
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(spacer);
        row.MoveChild(spacer, 6);

        status.Text = "Status";
        status.TooltipText = "System status / diagnostics";
        foreach (var (name, text, tooltip) in new[]
        {
            ("GANextPlanetButton", "Map", "Planetary atlas (M)"),
            ("GANextCityButton", "City", "Open selected city (Y)"),
            ("GANextCivilizationButton", "Civ", "Civilization (C)"),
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
        _graphiteEndTurn.CustomMinimumSize = new Vector2(76, 28);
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

    private void RefreshGraphiteTopBar(FoundationTacticalHumanAiTurnHost host)
    {
        if (_graphiteTopBar is null) return;
        var snapshot = host.Snapshot;
        _graphiteIdentity!.Text = GaCivilizationVisualIdentity.EnglishNameFor(_humanCivilization.Value);
        _graphiteIdentity.TooltipText = $"Civilization {_humanCivilization.Value} (existing visual identity)";
        _graphiteTreasury!.Text = snapshot.Treasury.IsInitialized
            ? "Treasury " + FormatTemporalMoney(snapshot.Treasury.Get(_humanCivilization).CashScaled)
            : "Treasury —";
        _graphitePopulation!.Text = "Population " +
            snapshot.Workers.Workers.Count(worker => worker.Owner == _humanCivilization);
        _compactTurnPulse!.Text = $"Turn {host.NextTurn.Value}";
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
            _graphiteIdentity?.Text != GaCivilizationVisualIdentity.EnglishNameFor(_humanCivilization.Value) ||
            _graphitePopulation?.Text != "Population " + snapshot.Workers.Workers.Count(worker => worker.Owner == _humanCivilization) ||
            _graphiteTreasury?.Text != (snapshot.Treasury.IsInitialized
                ? "Treasury " + FormatTemporalMoney(snapshot.Treasury.Get(_humanCivilization).CashScaled) : "Treasury —") ||
            _compactTurnPulse?.Text != $"Turn {host.NextTurn.Value}" ||
            host.StateHash != hash)
            throw new InvalidOperationException("Graphite top bar authoritative readout or visibility failed.");
        foreach (var child in new Control[] { _graphiteIdentity!, _graphiteTreasury!,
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
            MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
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
        return worker is not null
            ? $"Worker #{worker.Id.Value}" + (location.Length == 0 ? "" : " · " + location)
            : location.Length == 0 ? "Select a worker or tile" : location;
    }

    private void RefreshGraphiteFooter()
    {
        if (_graphiteFooter is null) return;
        _graphiteContext!.Text = ReadGraphiteContext();
        _graphiteContext.TooltipText = _graphiteContext.Text;
        var message = _localOrderStatus?.Text ?? "";
        bool rejected = message.Contains("rejected", StringComparison.OrdinalIgnoreCase);
        bool closed = message.StartsWith("Turn ", StringComparison.Ordinal);
        _graphiteNotice!.Text = rejected ? "Order rejected" :
            closed ? message : "M · Map   /   Tab · Panels";
        _graphiteNotice.TooltipText = rejected || closed ? message : _graphiteNotice.Text;
        _graphiteNotice.AddThemeColorOverride("font_color", rejected
            ? GaGraphiteTokens.Negative : GaGraphiteTokens.SecondaryText);
        _graphiteNotice.Visible = !_graphiteDiagnosticsVisible;
        _status!.Visible = _graphiteDiagnosticsVisible;
        _status.TooltipText = _status.Text;
        _graphiteQaNotice!.Visible = _interactiveEconomicPreviewActive;
        _graphitePanelsAction!.TooltipText = _workspaceWindow?.Visible == true
            ? "Hide operational panel (Tab)" : "Show operational panel (Tab)";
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
        GD.Print("GA_NEXT_R2371C_SHELL_PASS footer=true existing_actions=true dock_width=true map_separate=true hash_unchanged=true");
    }
}
