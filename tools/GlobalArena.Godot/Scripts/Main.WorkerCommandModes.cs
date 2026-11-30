using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private Button? _workArm;
    private ulong? _workActor;
    private bool WorkArmed => _workActor.HasValue && _workActor == _selectedLocalWorkerId && !HasMultipleWorkerSelection;

    private bool CanArmWork() => LayeredWorldDock && !HasMultipleWorkerSelection &&
        !_quickFundingEdge.HasValue && _selectedLocalWorkerId.HasValue &&
        _tacticalHost?.PersistentOrdersEnabled == true &&
        !_tacticalHost.ReadyCivilizations.Contains(_humanCivilization) &&
        _tacticalHost.Snapshot.Workers.Workers.Any(w => w.Id.Value == _selectedLocalWorkerId && w.Owner == _humanCivilization);

    private void ComposeWorkerCommandModes(VBoxContainer facts, HBoxContainer primary)
    {
        _workArm = new Button { Name = "GANextWorkArm", ToggleMode = true, Disabled = true };
        GaHudWidgets.IconButton(_workArm, "work", "Work: select existing infrastructure");
        _workArm.CustomMinimumSize = new Vector2(34, 30);
        primary.AddChild(_workArm);
        primary.MoveChild(_workArm, 2);
        _workArm.Pressed += OpenUnifiedWork;
        // Five direct siblings share one native layout pass. Keep secondary
        // commands at the end, rather than nesting a second HBox.
        primary.AddThemeConstantOverride("separation", 2);
        primary.MoveChild(_localCancelQueuedButton!, 3);
        primary.MoveChild(_worldUnitDetails!, 4);
        ApplyCompactWorkerActionSizes();
    }

    private void SetWorkArmed(bool armed)
    {
        if (armed && CanArmWork())
        {
            SetHudMoveArmed(false);
            SetInfrastructureArmed(false);
            _workActor = _selectedLocalWorkerId;
            if (_cityWindowLayer?.Visible == true) CloseConnectionDetail();
            if (_cityWindowLayer is not null) _cityWindowLayer.Hide();
        }
        else _workActor = null;
        RefreshWorkerCommandModes();
    }

    private void RefreshWorkerCommandModes()
    {
        if (_workArm is null) return;
        bool eligible = CanArmWork();
        if (!eligible || !WorkArmed) _workActor = null;
        _workArm.Disabled = !eligible;
        _workArm.SetPressedNoSignal(WorkArmed);
        _workArm.TooltipText = WorkArmed
            ? "Work: select local tile or corridor, then confirm activity. Esc cancels."
            : "Work: open activity planner";
        _geographicMap?.SetTileTargeting(HudMoveArmed);
        if (_geographicProject is not null)
            _geographicProject.Visible = _hudMapEdge.HasValue && !WorkArmed && !HudMoveArmed &&
                _tacticalHost?.PersistentOrdersEnabled == true;
        RefreshGeographicAssignment();
        RefreshGeographicProductiveBuild();
        RefreshGeographicWork();
    }

    private void ClearGeographicCorridor()
    {
        if (UnifiedBuildOpen && !_buildSwitching) ResetUnifiedBuildChoice();
        if (UnifiedWorkOpen && !_unifiedWorkLocal)
        {
            _unifiedWorkChoice = null;
            _unifiedWorkLocal = true;
        }
        if (!_hudMapEdge.HasValue && !_contextConnectionPicker)
        {
            if (UnifiedWorkOpen) RefreshUnifiedWorkChoices();
            return;
        }
        _hudMapEdge = null;
        _hudMapEdgeSource = null;
        _contextConnectionPicker = false;
        RefreshWorldInfrastructure();
        RefreshWorldTerrain();
        RefreshContextualDock();
        RefreshGraphiteFooter();
    }

    private void SelectGeographicModeTile(ulong tile)
    {
        var host = _tacticalHost;
        if (!HudMoveArmed || host is null) return;
        OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters,
            new StrategicCellId(tile)));
    }

    private async Task ExerciseWorkerCommandModes(FoundationTacticalHumanAiTurnHost host, ulong worker)
    {
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        var map = _geographicMap!;
        var previousEdge = _hudMapEdge;
        var previousSource = _hudMapEdgeSource;
        _localMoveButton!.EmitSignal(Button.SignalName.Pressed);
        if (!HudMoveArmed || InfrastructureArmed || WorkArmed || _hudMapEdge.HasValue ||
            !map.TileTargeting || map.IsVisibleInTree())
            throw new InvalidOperationException("Move must arm the tactical map, not a dock corridor.");
        _infrastructureArm!.EmitSignal(Button.SignalName.Pressed);
        if (!UnifiedBuildOpen || InfrastructureArmed || HudMoveArmed || WorkArmed || map.TileTargeting)
            throw new InvalidOperationException("Build planner is not exclusive.");
        CloseUnifiedBuild();
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!UnifiedWorkOpen || !WorkArmed || InfrastructureArmed || HudMoveArmed || _workArm.ButtonPressed != true)
            throw new InvalidOperationException("Work planner is not exclusive.");
        var edge = map.Corridors.First().Link.Edge.FineStrategicEdgeId.Value;
        using var right = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true,
            Position = map.TargetPoint(edge) };
        map._GuiInput(right);
        if (!WorkArmed || _hudMapEdge?.FineStrategicEdgeId.Value != edge || _quickFundingEdge.HasValue)
            throw new InvalidOperationException("Work target opened construction or lost selection.");
        using var empty = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
            Position = map.CenterPoint };
        map._GuiInput(empty);
        if (_hudMapEdge.HasValue || map.Selected.HasValue || !WorkArmed || _unifiedWorkChoice.HasValue)
            throw new InvalidOperationException("Empty geography must clear corridor only.");
        CloseUnifiedWork();
        if (_workArm?.ButtonPressed == true || host.StateHash != hash ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Command modes changed authoritative state.");
        AssertRetainedActor(worker);
        if (previousEdge.HasValue && previousSource.HasValue)
        {
            OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(previousSource.Value)));
            _cityWindowLayer?.Hide();
            SelectGeographicCorridor(previousEdge.Value.FineStrategicEdgeId.Value);
        }
        GD.Print("GA_NEXT_R2372G2_COMMAND_MODES_PASS exclusive=true move_tiles=true clear_corridor=true work_read_only=true");
    }
}
