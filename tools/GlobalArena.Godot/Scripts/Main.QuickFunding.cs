using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using System.Globalization;

namespace GlobalArena.Godot;

public partial class Main
{
    private Button? _infrastructureArm, _geographicProject;
    private Button? _groupInfrastructureArm;
    private PhysicalWorkerId[] _armedInfrastructureWorkers = Array.Empty<PhysicalWorkerId>();
    private PhysicalTacticalEdgeId? _quickFundingEdge;
    private PhysicalWorkerId[] _quickFundingWorkers = Array.Empty<PhysicalWorkerId>();
    private VBoxContainer? _quickFundingControls;
    private Label? _quickFundingActor;
    private CheckBox? _quickNoWorkers;
    private bool InfrastructureArmed => _armedInfrastructureWorkers.Length != 0 &&
        _armedInfrastructureWorkers.SequenceEqual(ReadAssignmentSelection());

    private bool CanArmInfrastructure(PhysicalWorkerId[] workers)
    {
        var host = _tacticalHost;
        if (host?.PersistentOrdersEnabled != true || workers.Length == 0 ||
            host.ReadyCivilizations.Contains(_humanCivilization) || _quickFundingEdge.HasValue) return false;
        var own = host.GetHumanPersistentQueues(_humanCivilization).Select(q => q.Worker).ToHashSet();
        return workers.All(own.Contains);
    }

    private void ComposeBuildAction(HBoxContainer row)
    {
        _infrastructureArm = new Button { Name = "GANextInfrastructureArm", ToggleMode = true, Disabled = true };
        GaHudWidgets.IconButton(_infrastructureArm, "build", "Build logistics: right-click a corridor");
        // Four compact actions share the previous facts compartment.
        _infrastructureArm.CustomMinimumSize = new Vector2(34, 30);
        foreach (var button in row.GetChildren().OfType<Button>())
            button.CustomMinimumSize = new Vector2(34, 30);
        row.AddChild(_infrastructureArm);
        row.MoveChild(_infrastructureArm, 1);
        _infrastructureArm.Pressed += OpenUnifiedBuild;
    }

    private void SetInfrastructureArmed(bool armed, bool allowGroup = false)
    {
        var workers = ReadAssignmentSelection();
        _armedInfrastructureWorkers = armed && (allowGroup || workers.Length == 1) &&
            CanArmInfrastructure(workers) ? workers : Array.Empty<PhysicalWorkerId>();
        if (InfrastructureArmed)
        {
            SetHudMoveArmed(false);
            SetWorkArmed(false);
            if (_cityWindowLayer?.Visible == true) CloseConnectionDetail();
            if (_cityWindowLayer is not null) _cityWindowLayer.Hide();
        }
        RefreshInfrastructureArming();
        RefreshWorkerCommandModes();
    }

    private void RefreshInfrastructureArming()
    {
        if (_infrastructureArm is null) return;
        var workers = ReadAssignmentSelection();
        bool eligible = CanArmInfrastructure(workers);
        if (!eligible || !InfrastructureArmed) _armedInfrastructureWorkers = Array.Empty<PhysicalWorkerId>();
        bool armed = InfrastructureArmed;
        bool planner = UnifiedBuildOpen;
        int actorCount = planner ? _buildWorkers.Length : workers.Length;
        _infrastructureArm.Disabled = planner || !eligible || workers.Length != 1;
        _infrastructureArm.SetPressedNoSignal((armed || planner) && actorCount == 1);
        string hint = planner ? "Build planner open. Esc closes." : armed ? "Select a tile for productive construction, or right-click a corridor for logistics. Esc cancels."
            : "Build: open construction planner";
        _infrastructureArm.TooltipText = hint;
        if (_groupInfrastructureArm is not null)
        {
            _groupInfrastructureArm.Disabled = planner || !eligible || workers.Length < 2;
            _groupInfrastructureArm.SetPressedNoSignal((armed || planner) && actorCount > 1);
            _groupInfrastructureArm.TooltipText = hint;
        }
    }

    private void OnGeographicBuildTarget(ulong edge)
    {
        if (UnifiedBuildOpen) { ChooseUnifiedBuildCorridor(edge); return; }
        if (UnifiedWorkOpen) { ChooseUnifiedWorkCorridor(edge); return; }
        if (HudMoveArmed || _quickFundingEdge.HasValue) return;
        if (WorkArmed)
        {
            // Selection alone remains read-only. Confirm Work explicitly in
            // its dedicated activity row; never open funding or assign a build.
            SelectGeographicCorridor(edge);
            return;
        }
        // A funded project (including own pending funding) is assigned, not
        // funded again. Otherwise require an explicitly armed actor set.
        if (_selectedLocalWorkerId.HasValue && TryAssignGeographicCorridor(edge)) return;
        if (!InfrastructureArmed) return;
        var workers = _armedInfrastructureWorkers.ToArray();
        SelectGeographicCorridor(edge);
        if (_hudMapEdge?.FineStrategicEdgeId.Value != edge) return;
        SetInfrastructureArmed(false);
        OpenQuickFunding(_hudMapEdge.Value, workers);
    }

    private void OpenGeographicProject()
    {
        if (_hudMapEdge is not { } edge || _quickFundingEdge.HasValue) return;
        SetInfrastructureArmed(false);
        OpenQuickFunding(edge, Array.Empty<PhysicalWorkerId>());
    }

    private void ComposeQuickFundingControls(VBoxContainer funding)
    {
        _quickFundingControls = new VBoxContainer { Name = "GANextQuickFunding", Visible = false };
        funding.AddChild(_quickFundingControls);
        _quickFundingActor = WorldLayerPlaceholder("");
        _quickFundingControls.AddChild(_quickFundingActor);
        _quickNoWorkers = new CheckBox { Text = "Confirm funding without workers" };
        _quickNoWorkers.Toggled += _ => RefreshConnectionInvestmentControls();
        _quickFundingControls.AddChild(_quickNoWorkers);
    }

    private void OpenQuickFunding(PhysicalTacticalEdgeId edge, IReadOnlyList<PhysicalWorkerId> workers)
    {
        var host = _tacticalHost;
        if (_quickFundingEdge.HasValue || host?.PersistentOrdersEnabled != true ||
            host.ReadyCivilizations.Contains(_humanCivilization)) return;
        var captured = workers.Distinct().OrderBy(w => w.Value).ToArray();
        var own = host.GetHumanPersistentQueues(_humanCivilization).Select(q => q.Worker).ToHashSet();
        if (captured.Length != workers.Count || !captured.All(own.Contains)) return;
        OnR227MapConnectionRequested(edge);
        if (_cityLinkDetail?.IsVisibleInTree() != true || !_cityConnectionSource.HasValue ||
            !_connectionDestination.HasValue || ResolveConnectionEdge(_cityConnectionSource.Value, _connectionDestination.Value) != edge)
            return;
        // Existing funded/pending projects retain their canonical management
        // window; do not attempt to create duplicate financing.
        if (host.GetHumanPersistentFunding(_humanCivilization).Any(p => p.Edge == edge) ||
            host.Snapshot.Constructions.Projects.Any(p => p.Edge == edge && !p.IsActivated))
            return;
        _quickFundingEdge = edge;
        _quickFundingWorkers = captured;
        _fundingSelections[edge] = captured.ToHashSet();
        _quickNoWorkers!.SetPressedNoSignal(false);
        _connectionAmount!.Text = "0";
        _cityWindowLayer!.MouseFilter = MouseFilterEnum.Stop;
        RefreshConnectionInvestmentControls();
        _connectionAmount.GrabFocus();
        _connectionAmount.SelectAll();
    }

    private void RefreshQuickFundingPresentation(PhysicalTacticalEdgeId edge, bool pending, bool existing)
    {
        if (_quickFundingControls is null) return;
        bool quick = _quickFundingEdge == edge;
        _quickFundingControls.Visible = quick;
        if (!quick) return;
        // The same editable illustrated slots serve both entry paths.
        _cityLinkDetailText!.Hide();
        _connectionTradeDetail!.Hide();
        _r227CloseConnection!.Text = "Cancel";
        _connectionInvest!.Text = "Confirm";
        if (_connectionHeading is not null)
            _connectionHeading.Text = LayeredWorldDock ? "LOGISTICS INVESTMENT" : $"Logistics investment | {_cityConnectionSource} — {_connectionDestination}";
        _quickFundingActor!.Visible = !LayeredWorldDock;
        _quickFundingActor.Text = _quickFundingWorkers.Length switch
        {
            0 => "Assigned workers: 0 · Assign later",
            1 => $"Assigned worker: #{_quickFundingWorkers[0].Value}",
            _ => $"Assigned workers: {_quickFundingWorkers.Length}"
        };
        _quickFundingActor.TooltipText = string.Join(", ", _quickFundingWorkers.Select(id => $"#{id.Value}"));
        _quickNoWorkers!.Visible = _quickFundingWorkers.Length == 0;
        bool capturedValid = QuickFundingWorkforceValid(edge);
        if (pending || existing || !capturedValid)
            _connectionInvest.Disabled = true;
        if (!capturedValid && !pending && !existing)
            _connectionFeedback!.Text += _quickFundingWorkers.Length == 0
                ? " Confirm funding without workers to continue." : " Captured workforce unavailable; cancel and reselect.";
    }

    private bool QuickFundingWorkforceValid(PhysicalTacticalEdgeId edge)
    {
        var host = _tacticalHost;
        if (_quickFundingEdge != edge || host?.PersistentOrdersEnabled != true ||
            !_fundingSelections.TryGetValue(edge, out var selected) ||
            !selected.SetEquals(_quickFundingWorkers)) return false;
        if (_quickFundingWorkers.Length == 0) return _quickNoWorkers?.ButtonPressed == true;
        var available = host.GetHumanPersistentQueues(_humanCivilization).Select(q => q.Worker).ToHashSet();
        return _quickFundingWorkers.All(available.Contains);
    }

    private void ResetQuickFunding()
    {
        if (!_quickFundingEdge.HasValue) return;
        _fundingSelections.Remove(_quickFundingEdge.Value);
        _quickFundingEdge = null;
        _quickFundingWorkers = Array.Empty<PhysicalWorkerId>();
        _quickFundingControls?.Hide();
        _cityLinkDetailText?.Show();
        _connectionTradeDetail?.Show();
        if (_cityWindowLayer is not null) _cityWindowLayer.MouseFilter = MouseFilterEnum.Ignore;
        if (_connectionAmount is not null) _connectionAmount.Text = "0.10";
    }

    // Only the production local-economy fixture constructs the Graphite
    // actor and geographic slots. Run after its three real economic closes.
    private async Task ExerciseProductionQuickFunding(FoundationTacticalHumanAiTurnHost host)
    {
        if (!LayeredWorldDock || _infrastructureArm is null || _geographicMap is null ||
            _geographicProject is null || host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal < 1UL)
            throw new InvalidOperationException("Production funding smoke requires live Graphite controls and earned treasury.");
        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
            w.TacticalTileId.HasValue && _r123FineGeography!.SurfaceAtIndex(
                (int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land);
        var source = worker.TacticalTileId!.Value;
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, source)
            .First(l => host.Snapshot.Transport.Edges.Any(p =>
                p.Edge == l.Edge && p.NaturalConstructionCostMoneyMicro is > 0UL &&
                p.CargoMicroAtReferenceLoad != ulong.MaxValue &&
                p.OwnershipKind != PhysicalTransportOwnershipKind.UnownedInfrastructure &&
                (p.OwnershipKind != PhysicalTransportOwnershipKind.Owned || p.InfrastructureOwner == _humanCivilization)) &&
                !host.GetHumanPersistentFunding(_humanCivilization).Any(p => p.Edge == l.Edge) &&
                !host.Snapshot.Constructions.Projects.Any(p => p.Edge == l.Edge && !p.IsActivated));
        await ExerciseQuickFunding(host, worker.Id, source, link.Edge);
    }

    // Native planner entry for the original funding/assignment regressions.
    // All hit coordinates are read after the shared diagram is reparented.
    private async Task OpenBuildCorridorForQa(PhysicalTacticalTileId source, PhysicalTacticalEdgeId edge, MouseButton mouse)
    {
        OnTacticalPhysicalTileClicked(source);
        _cityWindowLayer?.Hide();
        var button = HasMultipleWorkerSelection ? _groupInfrastructureArm : _infrastructureArm;
        if (button is null || button.Disabled || !button.IsVisibleInTree())
            throw new InvalidOperationException("Live Build command is unavailable.");
        button.EmitSignal(Button.SignalName.Pressed);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var map = _geographicMap ?? throw new InvalidOperationException("Missing Build diagram.");
        ulong id = edge.FineStrategicEdgeId.Value;
        var point = map.TargetPoint(id);
        if (!UnifiedBuildOpen || !map.IsVisibleInTree() || map.GetParent() != _buildMapHost || map.Hit(point) != id)
            throw new InvalidOperationException("Native Build corridor geometry unavailable.");
        using var click = new InputEventMouseButton { ButtonIndex = mouse, Pressed = true, Position = point };
        map._GuiInput(click);
        if (!UnifiedBuildOpen || _hudMapEdge != edge || _cityLinkDetail?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Build corridor did not mount canonical form.");
    }

    private void ClearBuildWorkforceForQa()
    {
        // The canonical form rebuilds its slots after every toggle.
        // Re-read each live checked slot, never reuse a freed control.
        while (_quickFundingWorkers.Length != 0)
        {
            int before = _quickFundingWorkers.Length;
            var slot = _persistentFundingWorkers!.GetChildren().OfType<CheckBox>().First(b => b.ButtonPressed);
            slot.ButtonPressed = false;
            if (_quickFundingWorkers.Length != before - 1)
                throw new InvalidOperationException("Explicit workforce removal failed.");
        }
    }

    private async Task ExerciseQuickFunding(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker,
        PhysicalTacticalTileId source, PhysicalTacticalEdgeId edge)
    {
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        OnOperationalWorkerSelected(worker.Value);
        var build = _infrastructureArm ?? throw new InvalidOperationException("Missing production Build action.");
        if (build.Disabled || !build.IsVisibleInTree())
            throw new InvalidOperationException("Production Build action unavailable for own worker.");
        await OpenBuildCorridorForQa(source, edge, MouseButton.Right);
        var map = _geographicMap!;
        if (_quickFundingEdge != edge || !_quickFundingWorkers.SequenceEqual(new[] { worker }) || InfrastructureArmed ||
            _cityLinkDetail?.IsVisibleInTree() != true || host.StateHash != hash ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Worker-first funding did not capture exact edge/actor read-only.");
        // Exercise real native slot signals; changing the captured selection is
        // an explicit UI action and does not stage a funding/worker edit.
        var slot = _persistentFundingWorkers!.GetChildren().OfType<CheckBox>()
            .Single(b => WorkforceSlotDetail(b).StartsWith($"Worker #{worker.Value} |", StringComparison.Ordinal));
        if (slot.Icon is null || !slot.ButtonPressed || !slot.IsVisibleInTree())
            throw new InvalidOperationException("Quick funding worker slot missing.");
        slot.ButtonPressed = false;
        if (_quickFundingWorkers.Length != 0 || _quickNoWorkers?.Visible != true || _connectionInvest?.Disabled != true || host.StateHash != hash)
            throw new InvalidOperationException("Removing last worker must require explicit workerless confirmation.");
        slot = _persistentFundingWorkers.GetChildren().OfType<CheckBox>()
            .Single(b => WorkforceSlotDetail(b).StartsWith($"Worker #{worker.Value} |", StringComparison.Ordinal));
        slot.ButtonPressed = true;
        if (!_quickFundingWorkers.SequenceEqual(new[] { worker }) || _quickNoWorkers?.Visible != false || host.StateHash != hash ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) || !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Quick funding slot selection changed authority or lost worker identity.");
        GD.Print("GA_NEXT_R2372H5B_LOGISTICS_SLOTS_PASS add_remove=true empty_guard=true read_only=true");
        GaMoneyInput.ExerciseEditor(_connectionAmount!, RefreshConnectionInvestmentControls);
        if (_quickFundingEdge != edge || _cityLinkDetail?.IsVisibleInTree() != true ||
            host.StateHash != hash || !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding) ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Quick funding editor changed command context.");
        GD.Print("GA_NEXT_R2372I5_QUICK_INPUT_PASS native_keys=true exact_decimal=true shortcuts_isolated=true malformed_bulk_zero=true");
        GaMoneyInput.ExerciseSteps(_connectionMoneySteps!, _connectionAmount!, RefreshConnectionInvestmentControls);
        _connectionAmount!.Text = "4";
        RefreshConnectionInvestmentControls();
        var capital = host.Snapshot.Transport.Edges.Single(e => e.Edge == edge).CommittedInvestmentMoneyMicro.GetValueOrDefault();
        if (_connectionCapitalComparison?.IsVisibleInTree() != true || _connectionCapitalComparison.Existing != capital ||
            _connectionCapitalComparison.Addition != 4_000_000UL)
            throw new InvalidOperationException("Capital comparison diverged from canonical investment.");
        GD.Print("GA_NEXT_R2372H5A_CAPITAL_PASS actual=true projected=true read_only=true");
        if (host.StateHash != hash || !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding) ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Money input changed private or authoritative state.");
        GD.Print("GA_NEXT_R2372H2_LOGISTICS_MONEY_PASS native=true invalid_zero=true bounded=true read_only=true");
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        if (_quickFundingEdge.HasValue || host.StateHash != hash ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding) ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Cancel changed private plan or committed world.");
        await OpenBuildCorridorForQa(source, edge, MouseButton.Left);
        _connectionAmount!.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (_connectionInvest!.Disabled) throw new InvalidOperationException("Worker funding unexpectedly disabled.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        var plan = host.GetHumanPersistentFunding(_humanCivilization).Single(p => p.Edge == edge);
        if (plan.MoneyMicro != 100_000UL || plan.Assignments.Count != 1 ||
            plan.Assignments[0].Worker != worker || host.StateHash != hash || _quickFundingEdge.HasValue)
            throw new InvalidOperationException("Worker funding was not staged atomically.");
        // Do not manually refresh here: the production funding signal itself
        // must publish the pending corridor and the private worker stamp.
        if (!map.ReadInfrastructure(edge.FineStrategicEdgeId.Value).Pending ||
            map.ReadInfrastructure(edge.FineStrategicEdgeId.Value).Installed != (capital > 0UL) ||
            !_ownCommandStamps.TryGetValue(worker.Value, out var stamp) || stamp.Key != "build" || !stamp.Pending ||
            _dockCommandStamp?.Visible != true)
            throw new InvalidOperationException("Pending corridor presentation lost committed/private distinction.");
        OnR227MapConnectionRequested(edge);
        if (_connectionCancel?.Disabled != false)
            throw new InvalidOperationException("Pending funding cancellation unavailable.");
        _connectionCancel.EmitSignal(Button.SignalName.Pressed);
        if (map.ReadInfrastructure(edge.FineStrategicEdgeId.Value).Pending ||
            host.GetHumanPersistentFunding(_humanCivilization).Any(f => f.Edge == edge) ||
            (_ownCommandStamps.TryGetValue(worker.Value, out var cancelledStamp) && cancelledStamp.Key == "build" && cancelledStamp.Pending))
            throw new InvalidOperationException("Cancelled funding remained on corridor or worker.");
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        GD.Print("GA_NEXT_R2372I6_SCHEDULE_PASS immediate=true worker_stamp=true corridor=true native_cancel=true");
        GD.Print("GA_NEXT_R2372H5A_CORRIDOR_PASS pending=true cancelled=true installed_independent=true");
        await OpenBuildCorridorForQa(source, edge, MouseButton.Left);
        ClearBuildWorkforceForQa();
        _connectionAmount.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (_quickFundingEdge != edge || _quickFundingWorkers.Length != 0 || !_connectionInvest.Disabled)
            throw new InvalidOperationException("Edge-first funding requires explicit empty workforce confirmation.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        if (!host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Unconfirmed workerless funding was staged.");
        _quickNoWorkers!.ButtonPressed = true;
        if (_connectionInvest.Disabled) throw new InvalidOperationException("Confirmed edge-first funding not available.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        var empty = host.GetHumanPersistentFunding(_humanCivilization).Single(p => p.Edge == edge);
        if (empty.MoneyMicro != 100_000UL || empty.Assignments.Count != 0 || host.StateHash != hash ||
            _quickFundingEdge.HasValue || !host.CancelHumanPersistentFunding(_humanCivilization, edge))
            throw new InvalidOperationException("Edge-first funding did not preserve canonical staging.");
        RefreshFineTacticalWorkerControls();
        if (!host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding) ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Funding fixture changed existing plans.");
        GD.Print("GA_NEXT_R2372E4_FUNDING_PASS worker_first=true workerless_modal=true increments=true explicit_empty=true cancel_read_only=true canonical_staging=true");
    }
}
