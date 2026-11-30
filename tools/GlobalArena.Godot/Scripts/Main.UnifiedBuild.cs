using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private Control? _buildLayer;
    private VBoxContainer? _buildMapHost, _buildForm;
    private ScrollContainer? _buildProductiveScroll;
    private Label? _buildHint, _buildTitle;
    private Button? _buildClose;
    private readonly Dictionary<FoundationProductiveActivity, Button> _buildActivities = new();
    private Node? _buildMapHome, _buildDetailHome, _buildProductiveHome, _buildAssignHome;
    private bool _buildSwitching, _buildProductiveMounted;
    private ulong? _buildSource;
    private PhysicalWorkerId[] _buildWorkers = Array.Empty<PhysicalWorkerId>();
    private bool UnifiedBuildOpen => _buildLayer?.Visible == true;

    private void EnsureUnifiedBuild()
    {
        if (_buildLayer is not null) return;
        var layer = _buildLayer = new Control { Name = "GANextUnifiedBuildLayer",
            ZIndex = FloatingUiLayer + 1, MouseFilter = MouseFilterEnum.Stop, Visible = false };
        AddChild(layer);
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        layer.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { Name = "GANextUnifiedBuild",
            CustomMinimumSize = new Vector2(780, 490), MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.WindowSurface());
        center.AddChild(panel);
        var body = new VBoxContainer();
        panel.AddChild(body);
        var header = new HBoxContainer();
        body.AddChild(header);
        _buildTitle = NewContextTitle("GANextUnifiedBuildTitle");
        header.AddChild(_buildTitle);
        _buildClose = new Button { Text = "Close" };
        _buildClose.Pressed += CloseUnifiedBuild;
        header.AddChild(_buildClose);
        body.AddChild(new HSeparator());
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 12);
        body.AddChild(columns);
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(270, 0) };
        columns.AddChild(left);
        left.AddChild(new Label { Text = "LOGISTIC INFRASTRUCTURE" });
        _buildMapHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        left.AddChild(_buildMapHost);
        left.AddChild(new Label { Text = "PRODUCTIVE INFRASTRUCTURE" });
        foreach (var activity in Enum.GetValues<FoundationProductiveActivity>())
        {
            var button = new Button { Text = activity == FoundationProductiveActivity.Mining ? "Mining (general)" : activity.ToString() };
            button.Pressed += () => ChooseUnifiedBuildProductive(activity);
            _buildActivities.Add(activity, button);
            left.AddChild(button);
        }
        _buildForm = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddChild(_buildForm);
        _buildHint = WorldLayerPlaceholder("Select a corridor or a productive activity.");
        _buildForm.AddChild(_buildHint);
        _buildProductiveScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            Visible = false };
        _buildForm.AddChild(_buildProductiveScroll);
    }

    private void OpenUnifiedBuild()
    {
        if (UnifiedBuildOpen) { CloseUnifiedBuild(); return; }
        var host = _tacticalHost;
        var workers = ReadAssignmentSelection();
        if (UnifiedWorkOpen || !LayeredWorldDock || host is null || !CanArmInfrastructure(workers) || _geographicMap is null) return;
        var source = ReadWorldContextNode();
        if (!source.HasValue) return;
        SetHudMoveArmed(false);
        SetWorkArmed(false);
        SetInfrastructureArmed(false);
        OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(source.Value)));
        if (_cityWindowLayer is not null) _cityWindowLayer.Hide();
        if (_civilizationWindowLayer is not null) _civilizationWindowLayer.Hide();
        EnsureUnifiedBuild();
        if (_geographicSource != source) return;
        _buildSource = source;
        _buildWorkers = workers;
        _buildTitle!.Text = workers.Length == 1 ? $"BUILD | Worker #{workers[0].Value}" : $"BUILD | {workers.Length} workers";
        _buildMapHome = _geographicMap.GetParent();
        _geographicMap.Reparent(_buildMapHost!, false);
        _buildAssignHome = _geographicAssign!.GetParent();
        _geographicAssign.Reparent(_buildMapHost!, false);
        _geographicAssign.Hide();
        _geographicMap.CustomMinimumSize = new Vector2(0, 210);
        _geographicMap.SetTileTargeting(false);
        _buildHint!.Text = "Select a corridor or a productive activity.";
        _buildHint.Show();
        _buildLayer!.Show();
        _geographicTarget!.Hide();
        bool productive = CanUseUnifiedProductive();
        foreach (var button in _buildActivities.Values) button.Disabled = !productive;
        RefreshInfrastructureArming();
        RefreshGeographicAssignment();
    }

    private bool BuildSelectionValid() => UnifiedBuildOpen && _buildSource.HasValue &&
        _buildWorkers.SequenceEqual(ReadAssignmentSelection()) &&
        _tacticalHost?.PersistentOrdersEnabled == true &&
        !_tacticalHost.ReadyCivilizations.Contains(_humanCivilization);

    private bool CanUseUnifiedProductive()
    {
        var host = _tacticalHost;
        if (host?.ProductiveInfrastructureEnabled != true || !_interactiveEconomicPreviewActive ||
            _buildSource is not { } source || _tacticalPreview?.LocalSiteMarkerTileIds.Contains(source) != true) return false;
        try
        {
            return host.GetHumanProductiveCapital(_humanCivilization,
                new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(source))).Count != 0;
        }
        catch (InvalidOperationException) { return false; }
    }

    private void RestoreUnifiedBuildForm()
    {
        if (_buildDetailHome is not null)
        {
            _cityLinkDetail!.Hide();
            _cityLinkDetail.Reparent(_buildDetailHome, false);
            _buildDetailHome = null;
        }
        _geographicAssign?.Hide();
        if (_buildProductiveHome is not null)
        {
            _buildProductiveMounted = false;
            _productivePanel!.Hide();
            _productivePanel.Reparent(_buildProductiveHome, false);
            _productiveActivity!.Show();
            _buildProductiveHome = null;
        }
        _buildProductiveScroll?.Hide();
        RefreshStableOperationalColumn();
    }

    private void ResetUnifiedBuildChoice()
    {
        _buildSwitching = true;
        try
        {
            RestoreUnifiedBuildForm();
            CloseConnectionDetail();
            _cityWindowLayer?.Hide();
            _buildHint?.Show();
        }
        finally { _buildSwitching = false; }
    }

    private void ChooseUnifiedBuildCorridor(ulong edge)
    {
        if (!BuildSelectionValid() || _geographicSource != _buildSource) return;
        ResetUnifiedBuildChoice();
        _buildSwitching = true;
        try
        {
            SelectGeographicCorridor(edge);
            if (_hudMapEdge is not { } selected || selected.FineStrategicEdgeId.Value != edge) return;
            // Opening an existing project remains read-only; its canonical
            // assignment controls are reused, not a second funding request.
            OpenQuickFunding(selected, _buildWorkers);
            if (_cityLinkDetail?.IsVisibleInTree() != true) return;
            _buildDetailHome = _cityLinkDetail.GetParent();
            _cityLinkDetail.Reparent(_buildForm!, false);
            _cityWindowPanel?.Hide();
            _buildHint?.Hide();
            _r227CloseConnection!.Text = "Close";
            RefreshGeographicAssignment();
        }
        finally { _buildSwitching = false; }
    }

    private void ChooseUnifiedBuildProductive(FoundationProductiveActivity activity)
    {
        if (!BuildSelectionValid() || !CanUseUnifiedProductive()) return;
        ResetUnifiedBuildChoice();
        _buildSwitching = true;
        try
        {
            ClearGeographicCorridor();
            _selectedCartographicSite = _buildSource;
            OpenSelectedCityWindow();
            if (_cityConnectionSource != _buildSource || _productivePanel is null || _productiveActivity is null) return;
            for (int i = 0; i < _productiveActivity.ItemCount; i++)
                if (_productiveActivity.GetItemId(i) == (int)activity) { _productiveActivity.Select(i); break; }
            RefreshProductiveInvestmentControls();
            if (!_productivePanel.Visible) return;
            _productiveSelectedWorkers.Clear();
            foreach (var worker in _buildWorkers) _productiveSelectedWorkers.Add(worker);
            _productiveNoWorkers?.SetPressedNoSignal(false);
            _productiveAmount!.Text = "0";
            _buildProductiveHome = _productivePanel.GetParent();
            _productivePanel.Reparent(_buildProductiveScroll!, false);
            _buildProductiveMounted = true;
            _productiveActivity.Hide();
            _buildProductiveScroll!.Show();
            _cityWindowPanel?.Hide();
            _buildHint?.Hide();
            RefreshProductiveInvestmentControls();
        }
        finally { _buildSwitching = false; }
    }

    private void CloseUnifiedBuild()
    {
        if (!UnifiedBuildOpen) return;
        _buildLayer!.Hide();
        RestoreUnifiedBuildForm();
        CloseConnectionDetail();
        _cityWindowLayer?.Hide();
        if (_buildMapHome is not null)
        {
            _geographicMap!.Reparent(_buildMapHome, false);
            _buildMapHome = null;
        }
        if (_buildAssignHome is not null)
        {
            _geographicAssign!.Reparent(_buildAssignHome, false);
            _buildAssignHome = null;
        }
        _buildWorkers = Array.Empty<PhysicalWorkerId>();
        _buildSource = null;
        RefreshDockVerticalBudget((VBoxContainer)_worldLayerScroll!.GetParent());
        RefreshFineTacticalWorkerControls();
    }

    private async Task ExerciseUnifiedLogisticsBuild(FoundationTacticalHumanAiTurnHost host)
    {
        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
            w.TacticalTileId.HasValue && _r123FineGeography!.SurfaceAtIndex((int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land);
        var source = worker.TacticalTileId!.Value;
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, source).First(l =>
            host.Snapshot.Transport.Edges.Any(p => p.Edge == l.Edge && p.NaturalConstructionCostMoneyMicro is > 0UL &&
                p.CargoMicroAtReferenceLoad != ulong.MaxValue &&
                p.OwnershipKind != PhysicalTransportOwnershipKind.UnownedInfrastructure &&
                (p.OwnershipKind != PhysicalTransportOwnershipKind.Owned || p.InfrastructureOwner == _humanCivilization)) &&
            !host.GetHumanPersistentFunding(_humanCivilization).Any(p => p.Edge == l.Edge) &&
            !host.Snapshot.Constructions.Projects.Any(p => p.Edge == l.Edge && !p.IsActivated));
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        OnOperationalWorkerSelected(worker.Id.Value);
        OnTacticalPhysicalTileClicked(source);
        _cityWindowLayer?.Hide();
        _infrastructureArm!.EmitSignal(Button.SignalName.Pressed);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!UnifiedBuildOpen || _geographicMap!.GetParent() != _buildMapHost ||
            !_geographicMap.IsVisibleInTree() || _geographicTarget!.Visible || InfrastructureArmed)
            throw new InvalidOperationException("Actual Build button did not open unified window.");
        using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
            Position = _geographicMap.TargetPoint(link.Edge.FineStrategicEdgeId.Value) };
        _geographicMap._GuiInput(click);
        if (!UnifiedBuildOpen || _cityLinkDetail is not { } detail ||
            detail.GetParent() != _buildForm || !detail.IsVisibleInTree() ||
            _quickFundingEdge != link.Edge ||
            !_quickFundingWorkers.SequenceEqual(new[] { worker.Id }) || host.StateHash != hash ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Unified corridor selection did not mount canonical read-only funding.");
        _connectionAmount!.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (_connectionInvest!.Disabled) throw new InvalidOperationException("Unified funding unavailable.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        if (UnifiedBuildOpen || _quickFundingEdge.HasValue ||
            !host.GetHumanPersistentFunding(_humanCivilization).Any(f => f.Edge == link.Edge &&
                f.MoneyMicro == 100_000UL && f.Assignments.Count == 1 && f.Assignments[0].Worker == worker.Id) ||
            host.StateHash != hash)
            throw new InvalidOperationException("Unified funding confirmation failed.");
        if (!host.CancelHumanPersistentFunding(_humanCivilization, link.Edge))
            throw new InvalidOperationException("Unified funding fixture cleanup failed.");
        RefreshFineTacticalWorkerControls();
        _infrastructureArm.EmitSignal(Button.SignalName.Pressed);
        using var esc = new InputEventKey { Keycode = Key.Escape, Pressed = true };
        _Input(esc);
        if (UnifiedBuildOpen || _geographicMap.GetParent() == _buildMapHost ||
            host.StateHash != hash || !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Unified Build Escape changed world or plans.");
        GD.Print("GA_NEXT_R2372J2_LOGISTICS_PASS native_entry=true canonical_form=true explicit_funding=true escape=true");
    }

    private void ExerciseUnifiedProductiveBuild(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker, PhysicalTacticalTileId node)
    {
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPendingProductiveFunding(_humanCivilization).ToArray();
        OnTacticalPhysicalTileClicked(node);
        _cityWindowLayer?.Hide();
        _infrastructureArm!.EmitSignal(Button.SignalName.Pressed);
        if (!UnifiedBuildOpen || _buildActivities[FoundationProductiveActivity.Agriculture].Disabled)
            throw new InvalidOperationException("Unified productive Build unavailable.");
        _buildActivities[FoundationProductiveActivity.Agriculture].EmitSignal(Button.SignalName.Pressed);
        if (_stableColumn is not null && (_stableColumn.Context.ActiveContent != _stableProductiveView ||
            _stableProductiveTitle?.Text != "Agriculture"))
            throw new InvalidOperationException("Productive choice did not publish the fixed geographic context.");
        var target = new FoundationProductiveTarget(node, FoundationProductiveActivity.Agriculture);
        if (!_buildProductiveMounted || _productivePanel is not { } productive ||
            productive.GetParent() != _buildProductiveScroll || !productive.IsVisibleInTree() ||
            _productiveSelection != target ||
            !_productiveSelectedWorkers.SetEquals(new[] { worker }) || host.StateHash != hash)
            throw new InvalidOperationException("Unified productive form failed to capture target/workforce.");
        _productiveAmount!.Text = "0.01";
        RefreshProductiveInvestmentControls();
        if (_productiveQueue!.Disabled) throw new InvalidOperationException("Unified productive funding unavailable.");
        _productiveQueue.EmitSignal(Button.SignalName.Pressed);
        if (!host.GetHumanPendingProductiveFunding(_humanCivilization).Any(f => f.Target == target &&
            f.MoneyMicro == 10_000UL && f.Assignments.Count == 1 && f.Assignments[0].Worker == worker) ||
            host.StateHash != hash || !UnifiedBuildOpen)
            throw new InvalidOperationException("Unified productive confirmation failed.");
        _productiveCancel!.EmitSignal(Button.SignalName.Pressed);
        _buildClose!.EmitSignal(Button.SignalName.Pressed);
        if (UnifiedBuildOpen || _buildProductiveMounted || host.StateHash != hash ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPendingProductiveFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Unified productive cancellation changed prior plans.");
        GD.Print("GA_NEXT_R2372J2_PRODUCTIVE_PASS native_entry=true canonical_form=true explicit_funding=true cancel=true");
    }
}
