using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private Control? _unifiedWorkLayer;
    private VBoxContainer? _unifiedWorkMapHost, _unifiedWorkLocalList;
    private Label? _unifiedWorkTitle, _unifiedWorkStatus, _unifiedWorkLogistics;
    private Button? _unifiedWorkApply;
    private Node? _unifiedWorkMapHome;
    private readonly Dictionary<int, Button> _unifiedLocalButtons = new();
    private int? _unifiedWorkChoice;
    private bool _unifiedWorkLocal = true;
    private bool UnifiedWorkOpen => _unifiedWorkLayer?.Visible == true;

    private void EnsureUnifiedWork()
    {
        if (_unifiedWorkLayer is not null) return;
        var layer = _unifiedWorkLayer = new Control { Name = "GANextUnifiedWorkLayer",
            ZIndex = FloatingUiLayer + 1, Visible = false, MouseFilter = MouseFilterEnum.Stop };
        AddChild(layer);
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        layer.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { Name = "GANextUnifiedWork",
            CustomMinimumSize = new Vector2(700, 460), MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.WindowSurface());
        center.AddChild(panel);
        var body = new VBoxContainer();
        panel.AddChild(body);
        var header = new HBoxContainer();
        body.AddChild(header);
        _unifiedWorkTitle = NewContextTitle("GANextUnifiedWorkTitle");
        header.AddChild(_unifiedWorkTitle);
        var close = new Button { Text = "Close" };
        close.Pressed += CloseUnifiedWork;
        header.AddChild(close);
        body.AddChild(new HSeparator());
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 12);
        body.AddChild(columns);
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(270, 0) };
        columns.AddChild(left);
        left.AddChild(new Label { Text = "LOGISTICS" });
        _unifiedWorkMapHost = new VBoxContainer();
        left.AddChild(_unifiedWorkMapHost);
        _unifiedWorkLogistics = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        left.AddChild(_unifiedWorkLogistics);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        columns.AddChild(right);
        right.AddChild(new Label { Text = "LOCAL PRODUCTION" });
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        right.AddChild(scroll);
        _unifiedWorkLocalList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_unifiedWorkLocalList);
        _unifiedWorkStatus = WorldLayerPlaceholder("");
        body.AddChild(_unifiedWorkStatus);
        _unifiedWorkApply = new Button { Text = "Confirm work", Disabled = true };
        _unifiedWorkApply.Pressed += ConfirmUnifiedWork;
        body.AddChild(_unifiedWorkApply);
    }

    private void OpenUnifiedWork()
    {
        if (UnifiedWorkOpen) { CloseUnifiedWork(); return; }
        if (UnifiedBuildOpen || !CanArmWork() || _tacticalHost is not { } host ||
            _geographicMap is null) return;
        var worker = host.Snapshot.Workers.Workers.SingleOrDefault(w =>
            w.Owner == _humanCivilization && w.Id.Value == _selectedLocalWorkerId);
        if (worker?.TacticalTileId is not { } node) return;
        SetWorkArmed(true);
        // Work is a local base activity, not a movement order. Always begin
        // at the actor's actual node; unrelated terrain/edge selection cannot
        // hide the local production catalogue.
        OnTacticalPhysicalTileClicked(node);
        _cityWindowLayer?.Hide();
        _civilizationWindowLayer?.Hide();
        if (!WorkArmed || _geographicSource != node.FineStrategicCellId.Value) { SetWorkArmed(false); return; }
        EnsureUnifiedWork();
        _unifiedWorkChoice = null;
        _unifiedWorkLocal = true;
        _unifiedWorkTitle!.Text = $"WORK | Worker #{worker.Id.Value}";
        _unifiedWorkMapHome = _geographicMap.GetParent();
        _geographicMap.Reparent(_unifiedWorkMapHost!, false);
        _geographicMap.CustomMinimumSize = new Vector2(0, 230);
        _geographicMap.SetTileTargeting(false);
        _unifiedWorkLayer!.Show();
        _geographicTarget!.Hide();
        // Publish a neutral corridor state even when the preceding tile
        // selection did not trigger a new geometry configuration.
        _geographicMap.SelectEdge(null);
        RefreshGeographicWork();
    }

    private void RefreshUnifiedWorkChoices()
    {
        if (!UnifiedWorkOpen || _unifiedWorkLocalList is null || _unifiedWorkApply is null ||
            _unifiedWorkStatus is null || _unifiedWorkLogistics is null) return;
        var localStatus = ReadGeographicWorkChoices(true);
        var local = _geographicWorkChoices.ToArray();
        var edgeStatus = _hudMapEdge.HasValue ? ReadGeographicWorkChoices() : "Select a local connection.";
        var edge = _hudMapEdge.HasValue ? _geographicWorkChoices.ToArray() : Array.Empty<(int Id, string Label, PhysicalWorkerOccupation Occupation, byte? Crop)>();
        // Maintain native buttons rather than a hidden selection-dependent
        // OptionButton. Rebuild only when the authorized catalogue changes.
        if (!_unifiedLocalButtons.Keys.SequenceEqual(local.Select(c => c.Id)) ||
            local.Any(c => _unifiedLocalButtons.TryGetValue(c.Id, out var b) && b.Text != c.Label))
        {
            foreach (Node old in _unifiedWorkLocalList.GetChildren())
            { _unifiedWorkLocalList.RemoveChild(old); old.QueueFree(); }
            _unifiedLocalButtons.Clear();
            foreach (var item in local)
            {
                int id = item.Id;
                var button = new Button { Text = item.Label, ToggleMode = true, Alignment = HorizontalAlignment.Left };
                button.Pressed += () => ChooseUnifiedLocalWork(id);
                _unifiedLocalButtons.Add(id, button);
                _unifiedWorkLocalList.AddChild(button);
            }
        }
        var choices = _unifiedWorkLocal ? local : edge;
        if (_unifiedWorkChoice.HasValue && !choices.Any(c => c.Id == _unifiedWorkChoice))
            _unifiedWorkChoice = null;
        foreach (var pair in _unifiedLocalButtons)
            pair.Value.SetPressedNoSignal(_unifiedWorkLocal && _unifiedWorkChoice == pair.Key);
        _unifiedWorkLogistics.Text = edge.Length == 1 ? edge[0].Label + "\n" + edgeStatus : edgeStatus;
        _unifiedWorkStatus.Text = _unifiedWorkChoice is { } chosen
            ? "Selected: " + choices.Single(c => c.Id == chosen).Label
            : _unifiedWorkLocal ? localStatus : edgeStatus;
        _unifiedWorkApply.Disabled = !_unifiedWorkChoice.HasValue || !WorkArmed;
        // Keep the legacy read model aligned with the geographic context.
        ReadGeographicWorkChoices();
    }

    private void ChooseUnifiedLocalWork(int id)
    {
        if (!UnifiedWorkOpen || !_unifiedLocalButtons.ContainsKey(id)) return;
        _unifiedWorkLocal = true;
        _unifiedWorkChoice = id;
        ClearGeographicCorridor();
        RefreshUnifiedWorkChoices();
    }

    private void ChooseUnifiedWorkCorridor(ulong edge)
    {
        if (!UnifiedWorkOpen || !WorkArmed) return;
        _unifiedWorkLocal = false;
        _unifiedWorkChoice = null;
        SelectGeographicCorridor(edge);
        if (_hudMapEdge?.FineStrategicEdgeId.Value == edge)
        {
            ReadGeographicWorkChoices();
            if (_geographicWorkChoices.Count == 1) _unifiedWorkChoice = _geographicWorkChoices[0].Id;
        }
        RefreshUnifiedWorkChoices();
    }

    private void ConfirmUnifiedWork()
    {
        if (!UnifiedWorkOpen || !WorkArmed || _unifiedWorkApply?.Disabled != false ||
            _unifiedWorkChoice is not { } id || _workActor is not { } actor ||
            _tacticalHost is not { } host) return;
        StageGeographicWork(host, actor, id, _unifiedWorkLocal);
    }

    private void CloseUnifiedWork()
    {
        if (!UnifiedWorkOpen) return;
        _unifiedWorkLayer!.Hide();
        if (_unifiedWorkMapHome is not null)
        {
            _geographicMap!.Reparent(_unifiedWorkMapHome, false);
            _unifiedWorkMapHome = null;
        }
        _unifiedWorkChoice = null;
        _unifiedWorkLocal = true;
        SetWorkArmed(false);
        RefreshDockVerticalBudget((VBoxContainer)_worldLayerScroll!.GetParent());
        RefreshFineTacticalWorkerControls();
    }
}
