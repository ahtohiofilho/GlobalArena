using Godot;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private VBoxContainer? _geographicWork;
    private OptionButton? _geographicWorkRole;
    private Button? _geographicWorkApply;
    private Label? _geographicWorkStatus;
    private readonly List<(int Id, string Label, PhysicalWorkerOccupation Occupation, byte? Crop)> _geographicWorkChoices = new();

    private void ComposeGeographicWork()
    {
        _geographicWork = new VBoxContainer { Name = "GANextGeographicWork", Visible = false };
        _geographicWork.AddThemeConstantOverride("separation", 3);
        _geographicWorkStatus = WorldLayerPlaceholder("");
        _geographicWork.AddChild(_geographicWorkStatus);
        _geographicWorkRole = new OptionButton { Name = "GANextGeographicWorkRole", FitToLongestItem = false };
        _geographicWork.AddChild(_geographicWorkRole);
        _geographicWorkApply = new Button { Name = "GANextGeographicWorkApply", Text = "Confirm work" };
        _geographicWorkApply.Pressed += ConfirmGeographicWork;
        _geographicWork.AddChild(_geographicWorkApply);
        _geographicTarget!.AddChild(_geographicWork);
    }

    // This is an admission hint, not a new economy. The host still validates
    // the canonical private base-activity edit. No edge-specific occupation exists.
    private string ReadGeographicWorkChoices(bool localOnly = false)
    {
        _geographicWorkChoices.Clear();
        var host = _tacticalHost;
        var fine = _r123FineGeography;
        if (!WorkArmed || !CanArmWork() || host is null || fine is null ||
            _geographicSource is not { } source || _workActor is not { } actor)
            return "Select a local work target.";
        var node = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(source));
        var worker = host.Snapshot.Workers.Workers.SingleOrDefault(w => w.Id.Value == actor && w.Owner == _humanCivilization);
        if (worker?.TacticalTileId != node)
            return "Move the worker to this tile first.";
        var queue = ReadPersistentQueue(new PhysicalWorkerId(actor));
        if ((!SilentProduction && queue.Orders.Count != 0) || host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == worker.Id) ||
            host.Snapshot.EdgeTravels.NavalVoyages?.Any(v => v.Worker == worker.Id) == true ||
            worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            return "Finish or cancel the current orders first.";
        int index = checked((int)source - 1);
        if (!localOnly && _hudMapEdge is { } edge)
        {
            if (host.OperationalFreight is null) return "Logistics operations unavailable.";
            var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node)
                .SingleOrDefault(l => l.Edge == edge);
            if (link is null || (link.Ownership != PhysicalTransportOwnershipKind.NoInfrastructure &&
                link.InfrastructureOwner != _humanCivilization))
                return "No authorized local operation.";
            var crossing = fine.CrossingAtIndices(index, checked((int)link.Neighbor.FineStrategicCellId.Value - 1));
            if (crossing == FoundationFineTransportCrossingKind.Ground)
                _geographicWorkChoices.Add((103, "Land transport", PhysicalWorkerOccupation.LandTransport, null));
            else if (crossing == FoundationFineTransportCrossingKind.Port &&
                fine.FineElevationRaw[index] > fine.SeaLevelRaw)
                _geographicWorkChoices.Add((104, "Port operations", PhysicalWorkerOccupation.PortOperations, null));
            else return "No land-terminal or ground operation here.";
            return link.InvestedMoneyMicro > 0UL
                ? "Operate eligible local connections."
                : "Natural corridor: local service, not construction.";
        }
        if (SilentProduction)
        {
            if (fine.SurfaceAtIndex(index) != FoundationFineSurfaceKind.Land || !fine.CanTraverseOnFoot(index))
                return "No local land production.";
            if (host.AgriculturalProduction is not null)
                foreach (var crop in CropCatalog.All)
                    _geographicWorkChoices.Add(((int)crop.Id, CropWorkLabel(host, node, crop.Id), PhysicalWorkerOccupation.Agriculture, (byte)crop.Id));
            _geographicWorkChoices.Add((101, "Wood", PhysicalWorkerOccupation.Forestry, null));
            _geographicWorkChoices.Add((102, "Stone", PhysicalWorkerOccupation.Mining, null));
            if (queue.BaseActivity?.Mode == FoundationWorkerBaseMode.Manual || queue.Orders.Any(o => o.Kind == FoundationWorkerOrderKind.Occupation))
                _geographicWorkChoices.Add((105, "Clear work assignment", PhysicalWorkerOccupation.Unassigned, null));
            return "Select local activity.";
        }
        if (!host.ProductiveInfrastructureEnabled) return "Productive infrastructure unavailable.";
        IReadOnlyList<FoundationProductiveCapitalReading> capital;
        try { capital = host.GetHumanProductiveCapital(_humanCivilization, node); }
        catch (InvalidOperationException) { return "No authorized productive infrastructure."; }
        foreach (var row in capital.Where(r => r.ActivatedCapitalMoneyMicro > 0UL))
        {
            switch (row.Target.Activity)
            {
                case FoundationProductiveActivity.Agriculture:
                    if (host.AgriculturalProduction is not null)
                        foreach (var crop in CropCatalog.All)
                            _geographicWorkChoices.Add(((int)crop.Id, CropWorkLabel(host, node, crop.Id), PhysicalWorkerOccupation.Agriculture, (byte)crop.Id));
                    else _geographicWorkChoices.Add((100, "Agriculture", PhysicalWorkerOccupation.Agriculture, null));
                    break;
                case FoundationProductiveActivity.Forestry:
                    _geographicWorkChoices.Add((101, "Forestry", PhysicalWorkerOccupation.Forestry, null));
                    break;
                case FoundationProductiveActivity.Mining:
                    _geographicWorkChoices.Add((102, "Mining (general)", PhysicalWorkerOccupation.Mining, null));
                    break;
            }
        }
        return _geographicWorkChoices.Count == 0
            ? "No active productive infrastructure. Use Build or Worker details."
            : _geographicWorkChoices.Any(c => c.Crop.HasValue)
                ? "Natural output / worker-turn. Before infrastructure."
                : "Select activity in active infrastructure.";
    }

    private void RefreshGeographicWork()
    {
        if (_geographicWork is null || _geographicWorkRole is null || _geographicWorkApply is null) return;
        if (UnifiedWorkOpen)
        {
            _geographicWork.Hide();
            RefreshUnifiedWorkChoices();
            return;
        }
        bool visible = WorkArmed && _geographicSource.HasValue;
        _geographicWork.Visible = visible;
        if (!visible) { _geographicWorkChoices.Clear(); return; }
        int previous = _geographicWorkRole.Selected >= 0 ? _geographicWorkRole.GetSelectedId() : -1;
        _geographicWorkStatus!.Text = ReadGeographicWorkChoices();
        _geographicWorkRole.Clear();
        foreach (var choice in _geographicWorkChoices)
            _geographicWorkRole.AddItem(choice.Label, choice.Id);
        if (_geographicWorkChoices.Count > 0)
        {
            int index = _geographicWorkChoices.FindIndex(c => c.Id == previous);
            _geographicWorkRole.Select(Math.Max(0, index));
        }
        _geographicWorkRole.Visible = _geographicWorkChoices.Count != 0;
        _geographicWorkApply.Disabled = _geographicWorkChoices.Count == 0;
    }

    private void ConfirmGeographicWork()
    {
        if (_geographicWorkApply?.Disabled != false || _geographicWork?.IsVisibleInTree() != true ||
            _geographicWorkRole?.Selected < 0 || _workActor is not { } actor || _tacticalHost is not { } host) return;
        StageGeographicWork(host, actor, _geographicWorkRole!.GetSelectedId(), false);
    }

    private void StageGeographicWork(FoundationTacticalHumanAiTurnHost host, ulong actor, int id, bool localOnly)
    {
        ReadGeographicWorkChoices(localOnly);
        var index = _geographicWorkChoices.FindIndex(c => c.Id == id);
        if (index < 0) { RefreshGeographicWork(); return; }
        var choice = _geographicWorkChoices[index];
        try
        {
            host.QueueHumanBaseActivity(_humanCivilization, new PhysicalWorkerId(actor),
                choice.Id == 105 ? new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic) :
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, choice.Occupation, choice.Crop));
            _localOrderStatus!.Text = "Work activity queued. E to submit.";
            if (UnifiedWorkOpen) CloseUnifiedWork();
            else
            {
                SetWorkArmed(false);
                RefreshFineTacticalWorkerControls();
            }
        }
        catch (Exception ex)
        {
            _localOrderStatus!.Text = "Work rejected: " + ex.Message;
            if (UnifiedWorkOpen && _unifiedWorkStatus is not null)
                _unifiedWorkStatus.Text = _localOrderStatus.Text;
            RefreshOperationalFeedback();
        }
    }

    private void ExerciseSilentWorkChoice(PhysicalWorkerId worker, PhysicalTacticalTileId node, int id)
    {
        _cityWindowLayer?.Hide();
        OnOperationalWorkerSelected(worker.Value);
        var host = _tacticalHost ?? throw new InvalidOperationException("Missing Work host.");
        // Enter with a stale corridor, as in the Windows usability report.
        OnTacticalPhysicalTileClicked(node);
        SelectGeographicCorridor(_geographicMap!.Corridors.First().Link.Edge.FineStrategicEdgeId.Value);
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        int count = host.PendingOrderCount;
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        if (!UnifiedWorkOpen || _hudMapEdge.HasValue || _unifiedWorkApply?.Disabled != true ||
            !_unifiedLocalButtons.TryGetValue(id, out var button) || button.Disabled ||
            _unifiedLocalButtons.Count < 8 || host.StateHash != hash)
            throw new InvalidOperationException("Unified Work did not expose local products independently of stale corridor.");
        button.EmitSignal(Button.SignalName.Pressed);
        if (_unifiedWorkApply?.Disabled != false || host.PendingOrderCount != count ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues))
            throw new InvalidOperationException("Selecting Work staged an edit before confirmation.");
        _unifiedWorkApply!.EmitSignal(Button.SignalName.Pressed);
        if (WorkArmed || UnifiedWorkOpen || host.StateHash != hash)
            throw new InvalidOperationException("Unified Work confirmation did not close targeting privately.");
        GD.Print("GA_NEXT_R2372J3_LOCAL_PASS direct_products=true stale_edge_cleared=true explicit_confirm=true private=true");
    }

    private void ExerciseProductiveGeographicWork(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker, PhysicalTacticalTileId node)
    {
        var hash = host.StateHash;
        var funding = host.GetHumanPendingProductiveFunding(_humanCivilization).ToArray();
        _cityWindowLayer!.Hide();
        OnOperationalWorkerSelected(worker.Value);
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        // Crop completeness is not total catalogue size: natural production
        // and other activated activities may be available at the same node.
        // Derive the expected IDs independently from canonical eligibility.
        var expected = CropCatalog.All.Select(c => (int)c.Id).ToHashSet();
        var capital = host.GetHumanProductiveCapital(_humanCivilization, node);
        if (!capital.Any(c => c.Target.Activity == FoundationProductiveActivity.Agriculture &&
            c.ActivatedCapitalMoneyMicro > 0UL))
            throw new InvalidOperationException("Productive Work fixture lost activated agriculture.");
        if (SilentProduction || capital.Any(c => c.Target.Activity == FoundationProductiveActivity.Forestry &&
            c.ActivatedCapitalMoneyMicro > 0UL)) expected.Add(101);
        if (SilentProduction || capital.Any(c => c.Target.Activity == FoundationProductiveActivity.Mining &&
            c.ActivatedCapitalMoneyMicro > 0UL)) expected.Add(102);
        var queueBefore = ReadPersistentQueue(worker);
        if (SilentProduction && (queueBefore.BaseActivity?.Mode == FoundationWorkerBaseMode.Manual ||
            queueBefore.Orders.Any(o => o.Kind == FoundationWorkerOrderKind.Occupation))) expected.Add(105);
        if (!WorkArmed || !UnifiedWorkOpen || _unifiedWorkApply?.Disabled != true ||
            _hudMapEdge.HasValue || !expected.SetEquals(_unifiedLocalButtons.Keys) ||
            _unifiedLocalButtons.Values.Any(b => b.Disabled || !b.IsVisibleInTree()) ||
            host.StateHash != hash)
            throw new InvalidOperationException($"Active agriculture Work catalogue mismatch: open={UnifiedWorkOpen} armed={WorkArmed} confirm_disabled={_unifiedWorkApply?.Disabled} silent={SilentProduction} expected=[{string.Join(",", expected.OrderBy(x => x))}] actual=[{string.Join(",", _unifiedLocalButtons.Keys.OrderBy(x => x))}] edge={_hudMapEdge} status={_unifiedWorkStatus?.Text}");
        foreach (var crop in CropCatalog.All)
        {
            if (!_unifiedLocalButtons.TryGetValue((int)crop.Id, out var button) ||
                button.Text != CropWorkLabel(host, node, crop.Id))
                throw new InvalidOperationException("Work selector lost canonical crop potential.");
        }
        int pendingBeforeChoice = host.PendingOrderCount;
        _unifiedLocalButtons[(int)CropId.Rice].EmitSignal(Button.SignalName.Pressed);
        if (_unifiedWorkApply?.Disabled != false || host.PendingOrderCount != pendingBeforeChoice ||
            ReadPersistentQueue(worker).BaseActivity != queueBefore.BaseActivity ||
            host.StateHash != hash || !host.GetHumanPendingProductiveFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Selecting Rice changed private plans before explicit confirmation.");
        _unifiedWorkApply!.EmitSignal(Button.SignalName.Pressed);
        var q = ReadPersistentQueue(worker);
        if (WorkArmed || q.BaseActivity?.Occupation != PhysicalWorkerOccupation.Agriculture ||
            q.BaseActivity.Crop != (byte)CropId.Rice || q.Orders.Count != 0 ||
            host.StateHash != hash || !host.GetHumanPendingProductiveFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Work failed to stage the canonical crop preference privately.");
        GD.Print("GA_NEXT_R2372G4B_PRODUCTIVE_WORK_PASS active_capital=true crop=true private=true");
        ExerciseCropExecutionEvidence(host, worker, node, CropId.Rice);
        var positive = CropCatalog.All.Where(c => host.AgriculturalProduction!.Resolve(node, c.Id).WholeTurnOutput > 0UL)
            .OrderByDescending(c => host.AgriculturalProduction!.Resolve(node, c.Id).WholeTurnOutput).ToArray();
        if (positive.Length > 0 && positive[0].Id != CropId.Rice)
        {
            OnOperationalWorkerSelected(worker.Value);
            _workArm!.EmitSignal(Button.SignalName.Pressed);
            if (!_unifiedLocalButtons.TryGetValue((int)positive[0].Id, out var best))
                throw new InvalidOperationException("Positive crop Work selection unavailable.");
            best.EmitSignal(Button.SignalName.Pressed);
            if (_unifiedWorkApply?.Disabled != false)
                throw new InvalidOperationException("Positive crop Work confirmation unavailable.");
            _unifiedWorkApply!.EmitSignal(Button.SignalName.Pressed);
            ExerciseCropExecutionEvidence(host, worker, node, positive[0].Id);
        }
        GD.Print($"GA_NEXT_R2372H3_CROP_UI_PASS canonical=true closed=true positive_fixture={positive.Length > 0}");
    }

    private async Task ExerciseLogisticsGeographicWork(FoundationTacticalHumanAiTurnHost host)
    {
        var fine = _r123FineGeography!;
        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization && w.TacticalTileId.HasValue &&
            ReadPersistentQueue(w.Id).Orders.Count == 0 &&
            FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, w.TacticalTileId.Value)
                .Any(l => (l.Ownership == PhysicalTransportOwnershipKind.NoInfrastructure || l.InfrastructureOwner == _humanCivilization) &&
                    fine.CrossingAtIndices((int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1,
                    (int)l.Neighbor.FineStrategicCellId.Value - 1) == FoundationFineTransportCrossingKind.Ground));
        var node = worker.TacticalTileId!.Value;
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node)
            .First(l => (l.Ownership == PhysicalTransportOwnershipKind.NoInfrastructure || l.InfrastructureOwner == _humanCivilization) &&
                fine.CrossingAtIndices((int)node.FineStrategicCellId.Value - 1,
                (int)l.Neighbor.FineStrategicCellId.Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var hash = host.StateHash;
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        if (host.PendingOrderCount != 0) throw new InvalidOperationException("Work smoke needs an empty private plan.");
        OnOperationalWorkerSelected(worker.Id.Value);
        SetWorkArmed(true);
        OnTacticalPhysicalTileClicked(link.Neighbor);
        if (_geographicWorkApply?.Disabled != true || host.StateHash != hash)
            throw new InvalidOperationException("Remote Work was not blocked.");
        SetWorkArmed(false);
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        var map = _geographicMap ?? throw new InvalidOperationException("Missing Work diagram.");
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        ulong edge = link.Edge.FineStrategicEdgeId.Value;

        async Task SelectNativeCorridor(MouseButton mouse)
        {
            // Reparenting a Control and changing its minimum size schedules a
            // native Container sort. A real player sees the settled geometry.
            // Exercise each opening using its own current hit coordinates.
            for (int frame = 0; frame < 3; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!UnifiedWorkOpen || !WorkArmed || !map.IsVisibleInTree() ||
                map.GetParent() != _unifiedWorkMapHost || map.Source != node.FineStrategicCellId.Value ||
                map.Size.X < 200f || map.Size.Y < 200f || map.TileTargeting)
                throw new InvalidOperationException($"Work diagram layout invalid: open={UnifiedWorkOpen} armed={WorkArmed} visible={map.IsVisibleInTree()} size={map.Size} source={map.Source} expected={node.FineStrategicCellId.Value} tile_mode={map.TileTargeting}");
            var point = map.TargetPoint(edge);
            if (map.Hit(point) != edge)
                throw new InvalidOperationException($"Work corridor hit mismatch: expected={edge} actual={map.Hit(point)} point={point} size={map.Size}");
            using var click = new InputEventMouseButton { ButtonIndex = mouse, Pressed = true, Position = point };
            map._GuiInput(click);
            if (!WorkArmed || !UnifiedWorkOpen || _unifiedWorkApply?.Disabled != false ||
                _unifiedWorkChoice != 103 || _hudMapEdge != link.Edge || map.Selected != edge ||
                host.PendingOrderCount != 0 || _cityLinkDetail?.IsVisibleInTree() == true ||
                host.StateHash != hash || !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
                !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
                throw new InvalidOperationException($"Unified logistics target did not remain read-only: mouse={mouse} open={UnifiedWorkOpen} armed={WorkArmed} disabled={_unifiedWorkApply?.Disabled} choice={_unifiedWorkChoice} edge={_hudMapEdge} selected={map.Selected} pending={host.PendingOrderCount} detail={_cityLinkDetail?.IsVisibleInTree()} status={_unifiedWorkStatus?.Text}");
        }

        await SelectNativeCorridor(MouseButton.Left);
        using var esc = new InputEventKey { Keycode = Key.Escape, Pressed = true };
        _Input(esc);
        if (UnifiedWorkOpen || WorkArmed || host.PendingOrderCount != 0 || host.StateHash != hash)
            throw new InvalidOperationException("Closing Work staged an order.");
        _workArm.EmitSignal(Button.SignalName.Pressed);
        await SelectNativeCorridor(MouseButton.Right);
        _unifiedWorkApply!.EmitSignal(Button.SignalName.Pressed);
        GD.Print("GA_NEXT_R2372J3_LOGISTICS_PASS native_corridor=true no_funding=true escape=true explicit_confirm=true");
        var q = ReadPersistentQueue(worker.Id);
        if (WorkArmed || q.BaseActivity?.Occupation != PhysicalWorkerOccupation.LandTransport ||
            q.Orders.Count != 0 || host.StateHash != hash ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Work did not stage a private node logistics role.");
        // Close through the ordinary collective path, not a test-only executor.
        EndFineCollectiveTurn();
        var committed = host.Snapshot.Workers.Workers.Single(w => w.Id == worker.Id);
        if (committed.TacticalTileId != node || committed.Occupation != PhysicalWorkerOccupation.LandTransport ||
            host.StateHash == hash || host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).BaseActivity?.Occupation != PhysicalWorkerOccupation.LandTransport)
            throw new InvalidOperationException("Local Work did not close as canonical logistics activity.");
        GD.Print("GA_NEXT_R2372G4B_LOGISTICS_WORK_PASS node_role=true local_only=true private=true");
    }
}
