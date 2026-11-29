using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using System.Globalization;

namespace GlobalArena.Godot;

public partial class Main
{
    private Button? _infrastructureArm, _geographicProject;
    private ulong? _armedInfrastructureWorker;
    private PhysicalTacticalEdgeId? _quickFundingEdge;
    private PhysicalWorkerId? _quickFundingWorker;
    private VBoxContainer? _quickFundingControls;
    private Label? _quickFundingActor;
    private CheckBox? _quickNoWorkers;
    private readonly List<Button> _quickIncrements = new();
    private bool InfrastructureArmed => _armedInfrastructureWorker.HasValue &&
        _armedInfrastructureWorker == _selectedLocalWorkerId;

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
        _infrastructureArm.Pressed += () => SetInfrastructureArmed(!InfrastructureArmed);
    }

    private void SetInfrastructureArmed(bool armed)
    {
        var host = _tacticalHost;
        _armedInfrastructureWorker = armed && !HasMultipleWorkerSelection && host?.PersistentOrdersEnabled == true &&
            !host.ReadyCivilizations.Contains(_humanCivilization) &&
            host.GetHumanPersistentQueues(_humanCivilization).Any(q => q.Worker.Value == _selectedLocalWorkerId)
            ? _selectedLocalWorkerId : null;
        if (InfrastructureArmed)
        {
            SetHudMoveArmed(false);
            if (_cityWindowLayer?.Visible == true) CloseConnectionDetail();
            if (_cityWindowLayer is not null) _cityWindowLayer.Hide();
        }
        RefreshInfrastructureArming();
    }

    private void RefreshInfrastructureArming()
    {
        if (_infrastructureArm is null) return;
        var host = _tacticalHost;
        bool eligible = !HasMultipleWorkerSelection && host?.PersistentOrdersEnabled == true && _selectedLocalWorkerId.HasValue &&
            !host.ReadyCivilizations.Contains(_humanCivilization) &&
            host.GetHumanPersistentQueues(_humanCivilization).Any(q => q.Worker.Value == _selectedLocalWorkerId);
        if (!eligible || !InfrastructureArmed) _armedInfrastructureWorker = null;
        _infrastructureArm.Disabled = !eligible;
        _infrastructureArm.SetPressedNoSignal(InfrastructureArmed);
        _infrastructureArm.TooltipText = InfrastructureArmed
            ? "Select a tile, then right-click a corridor. Esc cancels."
            : "Build logistics: right-click a corridor";
    }

    private void OnGeographicBuildTarget(ulong edge)
    {
        if (HudMoveArmed) return;
        // Existing own projects accept a direct assignment from the hand.
        // New funding still follows the previously approved explicit Build path.
        if (_selectedLocalWorkerId.HasValue && TryAssignGeographicCorridor(edge)) return;
        if (!InfrastructureArmed || !_armedInfrastructureWorker.HasValue) return;
        ulong actor = _armedInfrastructureWorker.Value;
        SelectGeographicCorridor(edge);
        if (_hudMapEdge?.FineStrategicEdgeId.Value != edge) return;
        var host = _tacticalHost!;
        var worker = host.GetHumanPersistentQueues(_humanCivilization).SingleOrDefault(q => q.Worker.Value == actor);
        if (worker is null) return;
        SetInfrastructureArmed(false);
        OpenQuickFunding(_hudMapEdge.Value, worker.Worker);
    }

    private void OpenGeographicProject()
    {
        if (_hudMapEdge is not { } edge) return;
        SetInfrastructureArmed(false);
        OpenQuickFunding(edge, null);
    }

    private void ComposeQuickFundingControls(VBoxContainer funding)
    {
        _quickFundingControls = new VBoxContainer { Name = "GANextQuickFunding", Visible = false };
        funding.AddChild(_quickFundingControls);
        var increments = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _quickFundingControls.AddChild(increments);
        foreach (int increment in new[] { 1, 10, 100 })
        {
            var button = new Button { Text = $"+{increment}", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            button.Pressed += () => IncrementQuickFunding(increment);
            increments.AddChild(button);
            _quickIncrements.Add(button);
        }
        _quickFundingActor = WorldLayerPlaceholder("");
        _quickFundingControls.AddChild(_quickFundingActor);
        _quickNoWorkers = new CheckBox { Text = "Confirm funding without workers" };
        _quickNoWorkers.Toggled += _ => RefreshConnectionInvestmentControls();
        _quickFundingControls.AddChild(_quickNoWorkers);
    }

    private void IncrementQuickFunding(int increment)
    {
        if (!_quickFundingEdge.HasValue || _connectionAmount?.Editable != true) return;
        if (!decimal.TryParse(_connectionAmount.Text, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount) ||
            amount < 0m || amount > ulong.MaxValue / 1000000m - increment ||
            decimal.Truncate(amount * 1000000m) != amount * 1000000m)
            return;
        _connectionAmount.Text = (amount + increment).ToString("0.######", CultureInfo.InvariantCulture);
        RefreshConnectionInvestmentControls();
    }

    private void OpenQuickFunding(PhysicalTacticalEdgeId edge, PhysicalWorkerId? worker)
    {
        var host = _tacticalHost;
        if (host?.PersistentOrdersEnabled != true || host.ReadyCivilizations.Contains(_humanCivilization) ||
            (worker.HasValue && !host.GetHumanPersistentQueues(_humanCivilization).Any(q => q.Worker == worker.Value)))
            return;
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
        _quickFundingWorker = worker;
        _fundingSelections[edge] = worker.HasValue
            ? new HashSet<PhysicalWorkerId> { worker.Value } : new HashSet<PhysicalWorkerId>();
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
        _persistentFundingWorkers!.Hide();
        _cityLinkDetailText!.Hide();
        _connectionTradeDetail!.Hide();
        _r227CloseConnection!.Text = "Cancel";
        _connectionInvest!.Text = "Confirm";
        if (_connectionHeading is not null)
            _connectionHeading.Text = $"Logistics investment | {_cityConnectionSource} — {_connectionDestination}";
        _quickFundingActor!.Text = _quickFundingWorker.HasValue
            ? $"Assigned worker: #{_quickFundingWorker.Value.Value}"
            : "Assigned workers: 0 · Assign later";
        _quickNoWorkers!.Visible = !_quickFundingWorker.HasValue;
        foreach (var button in _quickIncrements) button.Disabled = _connectionAmount?.Editable != true;
        if (pending || existing || (!_quickFundingWorker.HasValue && !_quickNoWorkers.ButtonPressed))
            _connectionInvest.Disabled = true;
        if (!_quickFundingWorker.HasValue && !_quickNoWorkers.ButtonPressed && !pending && !existing)
            _connectionFeedback!.Text += " Confirm funding without workers to continue.";
    }

    private void ResetQuickFunding()
    {
        if (!_quickFundingEdge.HasValue) return;
        _fundingSelections.Remove(_quickFundingEdge.Value);
        _quickFundingEdge = null;
        _quickFundingWorker = null;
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
        build.EmitSignal(Button.SignalName.Pressed);
        if (!InfrastructureArmed || HudMoveArmed) throw new InvalidOperationException("Build mode failed to arm.");
        OnTacticalPhysicalTileClicked(source);
        if (!InfrastructureArmed || _cityWindowLayer?.Visible == true)
            throw new InvalidOperationException("Tile targeting interrupted build mode.");
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var map = _geographicMap!;
        using var right = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true,
            Position = map.TargetPoint(edge.FineStrategicEdgeId.Value) };
        map._GuiInput(right);
        if (_quickFundingEdge != edge || _quickFundingWorker != worker || InfrastructureArmed ||
            _cityLinkDetail?.IsVisibleInTree() != true || host.StateHash != hash ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Worker-first funding did not capture exact edge/actor read-only.");
        foreach (var button in _quickIncrements) button.EmitSignal(Button.SignalName.Pressed);
        if (!TryReadConnectionAmount(out var total) || total != 111_000_000UL)
            throw new InvalidOperationException("Funding increments lost exact decimal amount.");
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        if (_quickFundingEdge.HasValue || host.StateHash != hash ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding) ||
            !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues))
            throw new InvalidOperationException("Cancel changed private plan or committed world.");
        _infrastructureArm.EmitSignal(Button.SignalName.Pressed);
        map._GuiInput(right);
        _connectionAmount!.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (_connectionInvest!.Disabled) throw new InvalidOperationException("Worker funding unexpectedly disabled.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        var plan = host.GetHumanPersistentFunding(_humanCivilization).Single(p => p.Edge == edge);
        if (plan.MoneyMicro != 100_000UL || plan.Assignments.Count != 1 ||
            plan.Assignments[0].Worker != worker || host.StateHash != hash || _quickFundingEdge.HasValue)
            throw new InvalidOperationException("Worker funding was not staged atomically.");
        if (!host.CancelHumanPersistentFunding(_humanCivilization, edge))
            throw new InvalidOperationException("Funding fixture cleanup failed.");
        RefreshFineTacticalWorkerControls();
        _geographicProject!.EmitSignal(Button.SignalName.Pressed);
        _connectionAmount.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (_quickFundingEdge != edge || _quickFundingWorker.HasValue || !_connectionInvest.Disabled)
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
        GD.Print("GA_NEXT_R2372E4_FUNDING_PASS worker_first=true edge_first=true increments=true explicit_empty=true cancel_read_only=true canonical_staging=true");
    }
}
