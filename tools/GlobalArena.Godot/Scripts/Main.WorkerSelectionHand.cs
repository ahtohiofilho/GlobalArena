using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    // Ordered canonical IDs; last member is the legacy focused actor.
    // Keep the existing singular reference for existing windows and readouts.
    private readonly List<ulong> _workerSelection = new();
    private PanelContainer? _workerHandPanel;
    private GaWorkerSelectionHand? _workerHand;
    private Label? _workerHandTitle, _workerHandPage;
    private Button? _workerHandPrevious, _workerHandNext;
    private int _workerPage;

    private bool HasMultipleWorkerSelection => LayeredWorldDock && _workerSelection.Count > 1 &&
        _selectedLocalWorkerId == _workerSelection[^1];

    private void SynchronizeWorkerSelection(IEnumerable<ulong> ownIds)
    {
        if (!LayeredWorldDock) return;
        var own = ownIds.ToHashSet();
        if (!_selectedLocalWorkerId.HasValue)
            _workerSelection.Clear();
        else if (_workerSelection.Count == 0 || _workerSelection[^1] != _selectedLocalWorkerId.Value)
        {
            _workerSelection.Clear();
            if (own.Contains(_selectedLocalWorkerId.Value)) _workerSelection.Add(_selectedLocalWorkerId.Value);
        }
        _workerSelection.RemoveAll(id => !own.Contains(id));
    }

    private void ReplaceWorkerSelection(ulong id)
    {
        SetWorkArmed(false);
        SetHudMoveArmed(false);
        SetInfrastructureArmed(false);
        _workerSelection.Clear();
        _workerSelection.Add(id);
        _selectedLocalWorkerId = id;
        _workerPage = 0;
    }

    private void SelectWorkerForOperations(ulong id, bool extend)
    {
        var host = _tacticalHost;
        if (!LayeredWorldDock || host is null || !host.Snapshot.Workers.Workers.Any(w =>
            w.Owner == _humanCivilization && w.Id.Value == id))
            return;
        SynchronizeWorkerSelection(host.Snapshot.Workers.Workers.Where(w => w.Owner == _humanCivilization).Select(w => w.Id.Value));
        SetWorkArmed(false);
        SetHudMoveArmed(false);
        SetInfrastructureArmed(false);
        if (!extend) ReplaceWorkerSelection(id);
        else
        {
            if (!_workerSelection.Remove(id)) _workerSelection.Add(id);
            _selectedLocalWorkerId = _workerSelection.Count == 0 ? null : _workerSelection[^1];
            _workerPage = Math.Max(0, (_workerSelection.Count - 1) / GaWorkerSelectionHand.PageSize);
        }
        RefreshOperationalContext();
        RefreshFineTacticalWorkerControls();
    }

    private void ComposeWorkerHand(VBoxContainer parent)
    {
        _workerHandPanel = new PanelContainer { Name = "GANextWorkerHandPanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _workerHandPanel.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudObjectSurface());
        parent.AddChild(_workerHandPanel);
        parent.MoveChild(_workerHandPanel, _hudUnitObject!.GetIndex() + 1);
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _workerHandPanel.AddChild(body);
        _workerHandTitle = NewContextTitle("GANextWorkerHandTitle");
        body.AddChild(_workerHandTitle);
        _workerHand = new GaWorkerSelectionHand();
        _workerHand.WorkerPicked += SelectWorkerForOperations;
        body.AddChild(_workerHand);
        var row = new HBoxContainer();
        body.AddChild(row);
        _workerHandPrevious = new Button { Text = "‹", CustomMinimumSize = new Vector2(26, 24) };
        _workerHandNext = new Button { Text = "›", CustomMinimumSize = new Vector2(26, 24) };
        _workerHandPage = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Center };
        GaVisualFoundation.StyleHudMetric(_workerHandPage);
        row.AddChild(_workerHandPrevious);
        row.AddChild(_workerHandPage);
        row.AddChild(_workerHandNext);
        _workerHandPrevious.Pressed += () => { _workerPage--; RefreshWorkerHand(); };
        _workerHandNext.Pressed += () => { _workerPage++; RefreshWorkerHand(); };
        _groupInfrastructureArm = new Button { Name = "GANextGroupBuild", Text = "Build",
            ToggleMode = true, Disabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _groupInfrastructureArm.Pressed += OpenUnifiedBuild;
        body.AddChild(_groupInfrastructureArm);
    }

    private void RefreshWorkerHand()
    {
        _tacticalPreview?.SetCartographicWorkerSelection(_workerSelection);
        RefreshWorkerCommandStamps();
        if (_workerHandPanel is null || _workerHand is null) return;
        bool group = HasMultipleWorkerSelection;
        _workerHandPanel.Visible = group;
        _hudUnitObject!.Visible = !group;
        if (!group)
        {
            _workerHand.Configure(Array.Empty<ulong>(), GaEntityArt.WorkerFor(_humanCivilization.Value));
            return;
        }
        // Only the explicit group Build command is enabled. Old individual
        // movement, production and cancellation paths remain guarded.
        SetWorkArmed(false);
        SetHudMoveArmed(false);
        RefreshInfrastructureArming();
        foreach (var button in new[] { _localMoveButton, _localProduceButton, _localCancelQueuedButton,
            _localAgricultureButton, _localForestryButton, _localMiningButton, _r149LandWorkButton, _r149PortWorkButton,
            _worldUnitDetails, _infrastructureArm })
            if (button is not null) button.Disabled = true;
        if (_tacticalPreview is not null) _tacticalPreview.ExplicitMapMoveEnabled = false;

        int last = (_workerSelection.Count - 1) / GaWorkerSelectionHand.PageSize;
        _workerPage = Math.Clamp(_workerPage, 0, last);
        var ids = _workerSelection.Skip(_workerPage * GaWorkerSelectionHand.PageSize)
            .Take(GaWorkerSelectionHand.PageSize).ToArray();
        _workerHand.Configure(ids, GaEntityArt.WorkerFor(_humanCivilization.Value), _ownCommandStamps);
        _workerHandTitle!.Text = $"{_workerSelection.Count} workers selected";
        _workerHandPage!.Text = last == 0 ? "Click a card to isolate" : $"{_workerPage + 1} / {last + 1}";
        _workerHandPrevious!.Visible = last > 0;
        _workerHandNext!.Visible = last > 0;
        _workerHandPrevious.Disabled = _workerPage == 0;
        _workerHandNext.Disabled = _workerPage == last;
    }

    private async Task ExerciseWorkerHand(FoundationTacticalHumanAiTurnHost host)
    {
        var own = host.Snapshot.Workers.Workers.Where(w => w.Owner == _humanCivilization &&
            w.TacticalTileId.HasValue).OrderBy(w => w.Id.Value).ToArray();
        if (own.Length < 2) throw new InvalidOperationException("Worker hand smoke requires two actual own workers.");
        var first = own[0];
        var second = own[1];
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        OnOperationalWorkerSelected(first.Id.Value);
        FocusCityProductionSmokeSite(host, second.TacticalTileId!.Value);
        _cityWorkersTabs!.CurrentTab = 3;
        var source = second.TacticalTileId.Value.FineStrategicCellId.Value;
        OpenCityWorker(source, second.Id, true);
        if (!_workerSelection.SequenceEqual(new[] { first.Id.Value, second.Id.Value }) ||
            _cityWindowLayer?.Visible != true || _r224Window?.Visible == true ||
            _selectedLocalWorkerId != second.Id.Value || _operationalSelectedTile != source)
            throw new InvalidOperationException("Ctrl city selection did not retain both actual workers.");
        _tacticalPreview!.AssertCartographicWorkerSelection(new[] { first.Id.Value, second.Id.Value });
        OpenCityWorker(source, second.Id, true);
        _tacticalPreview.AssertCartographicWorkerSelection(new[] { first.Id.Value });
        if (!_workerSelection.SequenceEqual(new[] { first.Id.Value }))
            throw new InvalidOperationException("Ctrl repeat did not remove exactly one actor.");
        OpenCityWorker(source, second.Id, true);
        var foreign = host.Snapshot.Workers.Workers.First(w => w.Owner != _humanCivilization);
        SelectWorkerForOperations(foreign.Id.Value, true);
        if (_workerSelection.Count != 2 || _workerSelection.Contains(foreign.Id.Value))
            throw new InvalidOperationException("Foreign worker entered private hand.");
        _cityWindowLayer!.Hide();
        var water = host.Incidence.FineTopology.Cells.First(cell =>
            _r123FineGeography!.SurfaceAtIndex((int)cell.Id.Value - 1) == FoundationFineSurfaceKind.OpenWater &&
            !_tacticalPreview!.LocalSiteMarkerTileIds.Contains(cell.Id.Value));
        OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, water.Id));
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!HasMultipleWorkerSelection || _workerHandPanel?.IsVisibleInTree() != true ||
            _hudUnitObject?.IsVisibleInTree() != false ||
            !_workerHand!.VisibleIds.SequenceEqual(new[] { first.Id.Value, second.Id.Value }) ||
            _workerHand.Card(0).Intersects(_workerHand.Card(1)) ||
            _operationalSelectedTile != water.Id.Value || _worldTerrainCard?.IsVisibleInTree() != true ||
            _stableColumn is not { } layout || !layout.Unit.ClipContents ||
            !layout.Unit.IsAncestorOf(_workerHandPanel) ||
            layout.Unit.GetGlobalRect().End.Y > layout.Context.GetGlobalRect().Position.Y ||
            _localMoveButton?.Disabled != true || _infrastructureArm?.Disabled != true ||
            _worldUnitDetails?.Disabled != true)
            throw new InvalidOperationException("Worker hand layout, independent target or command guard failed.");
        SetHudMoveArmed(true);
        SetInfrastructureArmed(true);
        QueueFineWorkerProduction();
        CancelFineWorkerOrder();
        OpenR224WorkerWindow();
        if (HudMoveArmed || InfrastructureArmed || _r224Window?.Visible == true ||
            host.StateHash != hash || !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Multi-selection invoked a single-worker command.");
        // First card's exposed left edge; actual GUI handler isolates it.
        using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
            Position = _workerHand.Card(0).Position + new Vector2(4, 8) };
        _workerHand._GuiInput(click);
        if (!_workerSelection.SequenceEqual(new[] { first.Id.Value }) ||
            _workerHandPanel.Visible || _selectedLocalWorkerId != first.Id.Value ||
            _operationalSelectedTile != water.Id.Value || _infrastructureArm?.Disabled != false)
            throw new InvalidOperationException("Card isolation did not restore single actor controls.");
        if (host.StateHash != hash || !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Worker selection changed authoritative or private plans.");
        _tacticalPreview!.AssertCartographicWorkerSelection(new[] { first.Id.Value });
        GD.Print("GA_NEXT_R2372H1_SELECTION_PASS full_hand=true toggle=true isolation=true");
        GD.Print("GA_NEXT_R2372E5A_HAND_PASS own_only=true city_ctrl=true toggle=true card_hit=true target_retained=true single_commands_blocked=true read_only=true");
    }
}
