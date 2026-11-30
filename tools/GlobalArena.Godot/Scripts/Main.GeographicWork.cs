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
    private string ReadGeographicWorkChoices()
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
        if (_hudMapEdge is { } edge)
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
        int id = _geographicWorkRole!.GetSelectedId();
        ReadGeographicWorkChoices();
        var index = _geographicWorkChoices.FindIndex(c => c.Id == id);
        if (index < 0) { RefreshGeographicWork(); return; }
        var choice = _geographicWorkChoices[index];
        try
        {
            host.QueueHumanBaseActivity(_humanCivilization, new PhysicalWorkerId(actor),
                choice.Id == 105 ? new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic) :
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, choice.Occupation, choice.Crop));
            SetWorkArmed(false);
            _localOrderStatus!.Text = "Work activity queued. E to submit.";
            RefreshFineTacticalWorkerControls();
        }
        catch (Exception ex)
        {
            _localOrderStatus!.Text = "Work rejected: " + ex.Message;
            RefreshOperationalFeedback();
        }
    }

    private void ExerciseSilentWorkChoice(PhysicalWorkerId worker, PhysicalTacticalTileId node, int id)
    {
        _cityWindowLayer?.Hide();
        OnOperationalWorkerSelected(worker.Value);
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        OnTacticalPhysicalTileClicked(node);
        int choice = _geographicWorkChoices.FindIndex(c => c.Id == id);
        if (!WorkArmed || choice < 0 || _geographicWorkApply?.Disabled != false)
            throw new InvalidOperationException("Contextual Work choice unavailable.");
        _geographicWorkRole!.Select(choice);
        _geographicWorkApply.EmitSignal(Button.SignalName.Pressed);
        if (WorkArmed) throw new InvalidOperationException("Work confirmation did not close targeting.");
    }

    private void ExerciseProductiveGeographicWork(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker, PhysicalTacticalTileId node)
    {
        var hash = host.StateHash;
        var funding = host.GetHumanPendingProductiveFunding(_humanCivilization).ToArray();
        _cityWindowLayer!.Hide();
        OnOperationalWorkerSelected(worker.Value);
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        OnTacticalPhysicalTileClicked(node);
        if (!WorkArmed || _geographicWork?.IsVisibleInTree() != true || _geographicWorkApply?.Disabled != false ||
            _geographicWorkChoices.Count(c => c.Crop.HasValue) != CropCatalog.All.Count() || host.StateHash != hash)
            throw new InvalidOperationException("Active agriculture Work choices missing.");
        foreach (var crop in CropCatalog.All)
        {
            int item = _geographicWorkChoices.FindIndex(c => c.Crop == (byte)crop.Id);
            if (item < 0 || _geographicWorkRole!.GetItemText(item) != CropWorkLabel(host, node, crop.Id))
                throw new InvalidOperationException("Work selector lost canonical crop potential.");
        }
        int index = _geographicWorkChoices.FindIndex(c => c.Crop == (byte)CropId.Rice);
        _geographicWorkRole!.Select(index);
        _geographicWorkApply.EmitSignal(Button.SignalName.Pressed);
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
            OnTacticalPhysicalTileClicked(node);
            int best = _geographicWorkChoices.FindIndex(c => c.Crop == (byte)positive[0].Id);
            if (best < 0 || _geographicWorkApply?.Disabled != false)
                throw new InvalidOperationException("Positive crop Work selection unavailable.");
            _geographicWorkRole!.Select(best);
            _geographicWorkApply.EmitSignal(Button.SignalName.Pressed);
            ExerciseCropExecutionEvidence(host, worker, node, positive[0].Id);
        }
        GD.Print($"GA_NEXT_R2372H3_CROP_UI_PASS canonical=true closed=true positive_fixture={positive.Length > 0}");
    }

    private void ExerciseLogisticsGeographicWork(FoundationTacticalHumanAiTurnHost host)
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
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        OnTacticalPhysicalTileClicked(link.Neighbor);
        if (_geographicWorkApply?.Disabled != true || host.StateHash != hash)
            throw new InvalidOperationException("Remote Work was not blocked.");
        OnTacticalPhysicalTileClicked(node);
        SelectGeographicCorridor(link.Edge.FineStrategicEdgeId.Value);
        if (!WorkArmed || _geographicWorkApply?.Disabled != false ||
            _geographicWorkChoices.Count != 1 || host.PendingOrderCount != 0)
            throw new InvalidOperationException("Local logistics Work target did not remain read-only.");
        _geographicWorkApply.EmitSignal(Button.SignalName.Pressed);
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
