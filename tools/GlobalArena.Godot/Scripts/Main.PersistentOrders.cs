using Godot;
using GlobalArena.Simulation;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private VBoxContainer? _persistentQueuePanel;
    private OptionButton? _cropSelector;
    private Label? _foodQuality;
    private Label? _operationalReadout;
    private CropId? SelectedCrop => _cropSelector is { Selected: >= 0 } ? (CropId)_cropSelector.GetSelectedId() : null;
    private ItemList? _persistentQueueList;
    private Button? _persistentUp, _persistentDown, _persistentRemove;
    private Button? _persistentInsert;
    private Label? _persistentWorkerSummary, _persistentCrossingLabel, _persistentEmpty;
    private ProgressBar? _persistentCrossingProgress;
    private ulong? _persistentSelectionWorker;
    private ulong? _persistentSelectedOrder;
    private int _persistentInsertionIndex = -1;

    private FoundationWorkerOrderQueue ReadPersistentQueue(PhysicalWorkerId worker) =>
        _tacticalHost!.GetHumanPersistentQueues(_humanCivilization).Single(q => q.Worker == worker);

    private void AppendPersistentOrder(PhysicalWorkerId worker, FoundationWorkerOrderKind kind,
        PhysicalTacticalTileId? destination = null, ulong? project = null, PhysicalWorkerOccupation? occupation = null)
    {
        var q = ReadPersistentQueue(worker);
        if (kind == FoundationWorkerOrderKind.Occupation &&
            (_tacticalHost!.DefaultAutomaticBaseEnabled || q.BaseActivity is not null))
        {
            var role = occupation ?? throw new InvalidOperationException("Select an occupation.");
            _tacticalHost!.QueueHumanBaseActivity(_humanCivilization, worker,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, role,
                    role == PhysicalWorkerOccupation.Agriculture && _tacticalHost.AgriculturalProduction is not null
                        ? (byte?)(SelectedCrop ?? throw new InvalidOperationException("Select a crop first.")) : null));
            _persistentInsertionIndex = -1;
            return;
        }
        var index = _persistentInsertionIndex < 0 ? q.Orders.Count : Math.Clamp(_persistentInsertionIndex, q.ActiveOrderId.HasValue ? 1 : 0, q.Orders.Count);
        _tacticalHost!.QueueHumanPersistentEdit(_humanCivilization, new FoundationPersistentOrderEdit(
            _humanCivilization, worker, FoundationPersistentOrderEditKind.Insert, Index: index,
            OrderKind: kind, Destination: destination, ProjectId: project, Occupation: occupation,
            Crop: occupation == PhysicalWorkerOccupation.Agriculture && _tacticalHost.AgriculturalProduction is not null
                ? (byte?)(SelectedCrop ?? throw new InvalidOperationException("Select a crop first.")) : null));
        _persistentInsertionIndex = -1;
    }

    private bool RemovePersistentHead(PhysicalWorkerId worker)
    {
        var q = ReadPersistentQueue(worker);
        var order = q.Orders.FirstOrDefault();
        if (order is null) return false;
        RemovePersistentOrder(q, order.Id);
        return true;
    }

    private void RemovePersistentOrder(FoundationWorkerOrderQueue q, ulong id)
    {
        _tacticalHost!.QueueHumanPersistentEdit(_humanCivilization, new FoundationPersistentOrderEdit(
            _humanCivilization, q.Worker, q.ActiveOrderId == id ? FoundationPersistentOrderEditKind.Interrupt
                : FoundationPersistentOrderEditKind.Remove, OrderId: id));
    }

    private void CreatePersistentWorkerControls(VBoxContainer parent)
    {
        _persistentQueuePanel = new VBoxContainer { Name = "GANextPersistentQueue", Visible = false };
        CreateR224WorkerWindowLauncher(parent);
        parent.AddChild(_persistentQueuePanel);
        _persistentWorkerSummary = new Label { Name = "GANextWorkerContext", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _persistentQueuePanel.AddChild(_persistentWorkerSummary);
        _foodQuality = new Label { Name = "GANextFoodQuality", Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _persistentQueuePanel.AddChild(_foodQuality);
        _operationalReadout = new Label { Name = "GANextOperationalReadout", Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _persistentQueuePanel.AddChild(_operationalReadout);
        _cropSelector = new OptionButton { Name = "GANextCropSelector", Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _persistentQueuePanel.AddChild(_cropSelector);
        _persistentCrossingLabel = new Label { Name = "GANextCrossingDetails", AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false };
        _persistentQueuePanel.AddChild(_persistentCrossingLabel);
        _persistentCrossingProgress = new ProgressBar { Name = "GANextCrossingProgress", MinValue = 0, MaxValue = 100, Step = 0, ShowPercentage = false, Visible = false };
        _persistentQueuePanel.AddChild(_persistentCrossingProgress);
        _persistentQueuePanel.AddChild(new Label { Text = "ORDER QUEUE" });
        _persistentEmpty = new Label { Text = "No orders" };
        _persistentQueuePanel.AddChild(_persistentEmpty);
        _persistentQueueList = new ItemList { CustomMinimumSize = new Vector2(0, 92), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _persistentQueueList.ItemSelected += index =>
        {
            if (_selectedLocalWorkerId is not { } worker) return;
            var q = ReadPersistentQueue(new PhysicalWorkerId(worker));
            if (index >= 0 && index < q.Orders.Count)
                _persistentSelectedOrder = q.Orders[(int)index].Id;
            RefreshPersistentQueueButtons(q);
        };
        _persistentQueuePanel.AddChild(_persistentQueueList);
        var row = new HBoxContainer();
        _persistentQueuePanel.AddChild(row);
        _persistentUp = new Button { Text = "Up" };
        _persistentDown = new Button { Text = "Down" };
        _persistentRemove = new Button { Text = "Remove" };
        row.AddChild(_persistentUp); row.AddChild(_persistentDown); row.AddChild(_persistentRemove);
        _persistentUp.Pressed += () => EditPersistentSelected(-1);
        _persistentDown.Pressed += () => EditPersistentSelected(1);
        _persistentRemove.Pressed += () => EditPersistentSelected(0);
        var insert = _persistentInsert = new Button { Text = "Insert before selected", Disabled = true };
        insert.Pressed += () =>
        {
            if (insert.Disabled || _selectedLocalWorkerId is not { } worker) return;
            var q = ReadPersistentQueue(new PhysicalWorkerId(worker));
            _persistentInsertionIndex = q.Orders.ToList().FindIndex(o => o.Id == _persistentSelectedOrder);
            if (_localOrderStatus is not null) _localOrderStatus.Text = "Choose the next order to insert.";
        };
        _persistentQueuePanel.AddChild(insert);
    }

    private void EditPersistentSelected(int delta)
    {
        try
        {
            if (_selectedLocalWorkerId is not { } worker || _persistentSelectedOrder is not { } id) return;
            var q = ReadPersistentQueue(new PhysicalWorkerId(worker));
            int i = q.Orders.ToList().FindIndex(o => o.Id == id);
            if (i < 0) return;
            if (delta == 0) RemovePersistentOrder(q, id);
            else _tacticalHost!.QueueHumanPersistentEdit(_humanCivilization, new FoundationPersistentOrderEdit(
                _humanCivilization, q.Worker, FoundationPersistentOrderEditKind.Reorder, OrderId: id, Index: i + delta));
        }
        catch (Exception ex) { if (_localOrderStatus is not null) _localOrderStatus.Text = "Order rejected: " + ex.Message; }
        RefreshFineTacticalWorkerControls();
    }

    private void RefreshPersistentQueueButtons(FoundationWorkerOrderQueue q)
    {
        if (_persistentUp is null || _persistentDown is null || _persistentRemove is null) return;
        int i = q.Orders.ToList().FindIndex(o => o.Id == _persistentSelectedOrder);
        bool ready = _tacticalHost!.ReadyCivilizations.Contains(_humanCivilization);
        bool active = i >= 0 && q.ActiveOrderId == q.Orders[i].Id;
        _persistentUp.Disabled = ready || active || i <= (q.ActiveOrderId.HasValue ? 1 : 0);
        _persistentDown.Disabled = ready || active || i < 0 || i >= q.Orders.Count - 1;
        _persistentRemove.Disabled = ready || i < 0;
        _persistentRemove.Text = active ? "Interrupt" : "Remove";
        if (_persistentInsert is not null) _persistentInsert.Disabled = ready || active || i < 0;
    }

    private void RefreshPersistentWorkerControls()
    {
        if (_persistentQueuePanel is null || _persistentQueueList is null) return;
        var host = _tacticalHost;
        _persistentQueuePanel.Visible = host?.PersistentOrdersEnabled == true;
        RefreshR224WorkerWindow();
        if (!_persistentQueuePanel.Visible || host is null || _selectedLocalWorkerId is not { } worker)
        {
            ClearWorldUnitReadout();
            RefreshWidgetUnitActions(); // restore icon-only captions even at neutral startup
            RefreshOperationalFeedback();
            RefreshHudMoveVisual();
            return;
        }
        var q = ReadPersistentQueue(new PhysicalWorkerId(worker));
        bool ready = host.ReadyCivilizations.Contains(_humanCivilization);
        if (_persistentSelectionWorker != worker)
        {
            _persistentSelectionWorker = worker;
            _persistentSelectedOrder = null;
            _persistentInsertionIndex = -1;
        }
        RefreshPersistentWorkerSummary(host, q.Worker);
        RefreshCropSelector(host, q.Worker, ready);
        RefreshFoodQuality(host, q.Worker);
        RefreshOperationalReadout(host, q.Worker);
        _persistentQueueList.Clear();
        _persistentQueueList.Visible = q.Orders.Count > 0;
        if (_persistentEmpty is not null) _persistentEmpty.Visible = q.Orders.Count == 0;
        foreach (var order in q.Orders)
        {
            string name = order.Kind switch
            {
                FoundationWorkerOrderKind.Move => $"Move to {order.Destination!.Value.FineStrategicCellId.Value}",
                FoundationWorkerOrderKind.Build => $"Build #{order.ProjectId}",
                FoundationWorkerOrderKind.BuildProductive => $"Build productive #{order.ProjectId}",
                _ => order.Crop is { } crop ? $"Grow {(CropId)crop}" : order.Occupation.ToString() ?? "Occupation"
            };
            _persistentQueueList.AddItem((q.ActiveOrderId == order.Id ? "Active | " : "") + name);
        }
        int selected = q.Orders.ToList().FindIndex(o => o.Id == _persistentSelectedOrder);
        if (selected >= 0) _persistentQueueList.Select(selected);
        else { _persistentSelectedOrder = null; _persistentInsertionIndex = -1; }
        RefreshPersistentQueueButtons(q);
        if (_localPendingLabel is not null)
        {
            var committed = host.Snapshot.WorkerOrders.Queues.Single(x => x.Worker == q.Worker);
            bool changed = !committed.Orders.SequenceEqual(q.Orders) || committed.ActiveOrderId != q.ActiveOrderId ||
                !Equals(committed.BaseActivity, q.BaseActivity);
            _localPendingLabel.Text = changed ? "Pending changes | E to submit" :
                q.Orders.Count == 0 ? "No scheduled orders" : $"{q.Orders.Count} scheduled | {(q.ActiveOrderId.HasValue ? "Active" : "Waiting")}";
        }
        if (_localMoveButton is not null)
        {
            _localMoveButton.Text = "G | Move to selected node";
            _localMoveButton.TooltipText = CompactOperationalDock ? "Shift + left-click a map node to queue a move directly." : "Select a node, then press G.";
            _localMoveButton.Disabled = ready || (!LayeredWorldDock &&
                (_tacticalPreview?.SelectedCanonicalPhysicalTileId is null ||
                _tacticalPreview.SelectedCanonicalPhysicalTileId == host.Snapshot.Workers.Workers.Single(w => w.Id == q.Worker).TacticalTileId!.Value.FineStrategicCellId.Value));
        }
        if (_localProduceButton is not null) _localProduceButton.Disabled = ready;
        if (_localCancelQueuedButton is not null)
        {
            _localCancelQueuedButton.Text = "X | Remove / interrupt head";
            _localCancelQueuedButton.Disabled = ready || q.Orders.Count == 0;
        }
        foreach (var b in new[] { _localAgricultureButton, _localForestryButton, _localMiningButton, _r149LandWorkButton, _r149PortWorkButton })
            if (b is not null) b.Disabled = ready;
        if (_fineMovementDecision is not null) _fineMovementDecision.Text = "Select a destination on the map. Orders run in sequence.";
        RefreshWorldUnitReadout(host, q);
        RefreshWidgetUnitActions();
    }

    private void RefreshOperationalReadout(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker)
    {
        if (_operationalReadout is null) return;
        _operationalReadout.Visible = host.OperationalFreight is not null;
        if (!_operationalReadout.Visible) return;
        var node = host.Snapshot.Workers.Workers.Single(w => w.Id == worker).TacticalTileId!.Value;
        var quotes = host.ReadOperationalQuotes(_humanCivilization, node);
        _operationalReadout.Text = quotes is null ? "Local logistics: no closed cycle" :
            quotes.Count == 0 ? "Local logistics: no service last cycle" :
            FormattableString.Invariant($"Local logistics: {quotes.Count} worked links | Last cycle");
        _operationalReadout.TooltipText = quotes is null ? "" : string.Join("\n", quotes.Select(q =>
            FormattableString.Invariant($"Link {q.Edge.FineStrategicEdgeId.Value}: {GaDisplayNumbers.MoneyMicro(q.OriginalPhysicalCostMicroPerWholeCargoUnit)} → {GaDisplayNumbers.MoneyMicro(q.ShadowPhysicalCostMicroPerWholeCargoUnit)} / cargo")));
    }

    private void RefreshFoodQuality(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker)
    {
        if (_foodQuality is null) return;
        var agriculture = host.AgriculturalProduction;
        _foodQuality.Visible = agriculture is not null;
        if (agriculture is null) return;
        var intake = host.ReadWorkerFoodIntake(_humanCivilization, worker);
        if (intake is null)
        {
            _foodQuality.Text = "Food quality (experimental): unavailable";
            return;
        }
        var conversions = agriculture.Commodities.ToDictionary(c => c, _ => 0.000001);
        var result = FoundationSettledFoodIntake.Evaluate(worker, intake, conversions,
            new CanonicalNutritionCandidateParameters(0.5, 0.5), f => 2.0 * f / (1.0 + f));
        _foodQuality.Text = FormattableString.Invariant($"Food quality (experimental): {result.CandidateQuality!.Value:0.000}");
        _foodQuality.TooltipText = FormattableString.Invariant($"Last closed cycle {host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal} | Intake {result.FoodPerPerson:0.000} | Diversity {result.Diversity:0.000} | No productivity effect");
    }

    private void RefreshCropSelector(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker, bool ready)
    {
        if (_cropSelector is null) return;
        var policy = host.AgriculturalProduction;
        _cropSelector.Visible = policy is not null;
        if (policy is null) return;
        var previous = SelectedCrop;
        var node = host.Snapshot.Workers.Workers.Single(w => w.Id == worker).TacticalTileId!.Value;
        _cropSelector.Clear();
        foreach (var crop in CropCatalog.All)
        {
            var output = policy.Resolve(node, crop.Id).WholeTurnOutput;
            _cropSelector.AddItem(FormattableString.Invariant($"{crop.Id} | {GaDisplayNumbers.PhysicalMicro(output)}/turn"), (int)crop.Id);
        }
        _cropSelector.Select(previous.HasValue ? (int)previous.Value - 1 : 0);
        _cropSelector.Disabled = ready;
        if (_localAgricultureButton is not null) _localAgricultureButton.Text = "A | Grow selected crop";
    }

    private void RefreshPersistentWorkerSummary(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId id)
    {
        var person = host.Snapshot.Workers.Workers.Single(w => w.Id == id);
        var committed = host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == id);
        var active = committed.Orders.FirstOrDefault(o => o.Id == committed.ActiveOrderId);
        var travel = host.Snapshot.EdgeTravels.Pending.SingleOrDefault(p => p.Worker == id);
        var vessel = host.Snapshot.EdgeTravels.NavalVoyages?.SingleOrDefault(v => v.Worker == id);
        string activity = vessel is not null ? "At sea" : travel is not null ? "Traveling" :
            person.Activity == PhysicalWorkerActivity.Producing ? person.Occupation.ToString() ?? "Producing" :
            active?.Kind == FoundationWorkerOrderKind.Build ? "Construction order active" :
            active?.Kind == FoundationWorkerOrderKind.BuildProductive ? "Productive construction order active" :
            person.Occupation is PhysicalWorkerOccupation.LandTransport or PhysicalWorkerOccupation.PortOperations ? person.Occupation.ToString()! :
            person.Activity == PhysicalWorkerActivity.Other ? "Idle" : person.Activity.ToString();
        if (host.ExperimentalLocalEconomyEnabled && travel is null && person.Activity == PhysicalWorkerActivity.Producing)
            activity = person.Occupation switch { PhysicalWorkerOccupation.Forestry => "Producing wood", PhysicalWorkerOccupation.Mining => "Producing stone", _ => activity };
        if (travel is null && person.Activity == PhysicalWorkerActivity.Producing &&
            (active?.Crop ?? (active is null ? committed.BaseActivity?.Crop : null)) is { } crop)
            activity = $"Growing {(CropId)crop}";
        string target = active?.Kind == FoundationWorkerOrderKind.Move ? $" | Target {active.Destination!.Value.FineStrategicCellId.Value}" :
            active?.Kind == FoundationWorkerOrderKind.Build ? $" | Build #{active.ProjectId}" :
            active?.Kind == FoundationWorkerOrderKind.BuildProductive ? $" | Productive build #{active.ProjectId}" : "";
        if (_persistentWorkerSummary is not null)
            _persistentWorkerSummary.Text = $"{activity} | Node {person.TacticalTileId!.Value.FineStrategicCellId.Value}{target}";
        if (_persistentCrossingLabel is null || _persistentCrossingProgress is null) return;
        _persistentCrossingLabel.Visible = _persistentCrossingProgress.Visible = travel is not null;
        if (travel is null)
        {
            _persistentCrossingLabel.Text = "";
            _persistentCrossingProgress.Value = 0;
            return;
        }
        var percent = 100m * (travel.OriginalDurationMicro - travel.RemainingMicro) / travel.OriginalDurationMicro;
        _persistentCrossingProgress.Value = (double)percent;
        _persistentCrossingLabel.Text = FormattableString.Invariant(
            $"Crossing {travel.Source.FineStrategicCellId.Value} → {travel.Destination.FineStrategicCellId.Value} | {percent:F1}%\nRemaining: {GaDisplayNumbers.PhysicalMicro(travel.RemainingMicro)} turns");
    }

    // Separate from historical UI smoke profiles; actual Main close and
    // worker selection paths, not a second simulation or synthetic event.
    private void ExerciseR234HNavalSmoke()
    {
        try
        {
            var host = _tacticalHost!;
            var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization);
            var origin = worker.TacticalTileId!.Value;
            var target = GaExplicitEconomicQaConfiguration.NavalSmokeDestination
                ?? throw new InvalidOperationException("Missing signed naval smoke destination.");
            var initialHash = host.StateHash;
            OnOperationalWorkerSelected(worker.Id.Value);
            host.QueueHumanBaseActivity(_humanCivilization, worker.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
            if (host.StateHash != initialHash) throw new InvalidOperationException("Pending work mutated committed state.");
            EndFineCollectiveTurn();
            if (host.Snapshot.EdgeTravels.PriorWorkTurn != 1UL)
                throw new InvalidOperationException("First economic work calendar was not closed.");
            AppendPersistentOrder(worker.Id, FoundationWorkerOrderKind.Move, destination: target);
            for (ulong turn = 2UL; turn <= 4UL; turn++)
            {
                EndFineCollectiveTurn();
                if (host.Snapshot.Treasury.LastNavalSettlementCycleOrdinal != turn ||
                    host.StateHash.FormatVersion != 30U)
                    throw new InvalidOperationException("Naval close did not publish its canonical journal.");
                var person = host.Snapshot.Workers.Workers.Single(w => w.Id == worker.Id);
                var afloat = host.Snapshot.EdgeTravels.NavalVoyages!.Any(v => v.Worker == worker.Id);
                OnOperationalWorkerSelected(worker.Id.Value);
                if (turn < 4UL)
                {
                    if (!afloat || person.Activity != PhysicalWorkerActivity.Traveling ||
                        _selectedUnitIdentity?.Text.Contains("At sea") != true)
                        throw new InvalidOperationException("Own worker naval state not visible.");
                }
                else if (afloat || person.TacticalTileId != target || person.TacticalTileId == origin ||
                    person.Activity != PhysicalWorkerActivity.Producing ||
                    _selectedUnitIdentity?.Text.Contains("At sea") == true ||
                    host.Snapshot.Treasury.Get(_humanCivilization).TotalNavalFareDebitsScaled != 0)
                    throw new InvalidOperationException("Free landing or residual production is incorrect.");
            }
            GD.Print("GA_NEXT_R234H_NAVAL_SMOKE_PASS cycles=4 actual_main_close=true own_readout=true free_landing=true hash_v=30");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"GA_NEXT_R234H_NAVAL_SMOKE_FAIL {ex}");
            GetTree().Quit(1);
        }
    }

    private void ExerciseCropPreview(FoundationTacticalHumanAiTurnHost host)
    {
        var before = host.StateHash;
        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization);
        OnOperationalWorkerSelected(worker.Id.Value);
        if (_cropSelector?.Visible != true || _cropSelector.ItemCount != 6)
            throw new InvalidOperationException("Six crop controls unavailable.");
        if (_foodQuality?.Visible != true || !_foodQuality.Text.Contains("unavailable"))
            throw new InvalidOperationException("Food quality must be unavailable before first close.");
        ExerciseR224WorkerWindow(host, worker.Id);
        if (ReadPersistentQueue(worker.Id).BaseActivity?.Crop != (byte)CropId.Rice ||
            ReadPersistentQueue(worker.Id).Orders.Count != 0 || host.StateHash != before)
            throw new InvalidOperationException("Crop selection did not stage real rice base intent without an indefinite task.");
        EndFineCollectiveTurn();
        var queue = host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id);
        if (queue.BaseActivity?.Crop != (byte)CropId.Rice)
            throw new InvalidOperationException("R224 base activity was not collectively published.");
        GD.Print("GA_NEXT_R224_WORKER_WINDOW_PASS actual_controls=true private_plan=true collective_commit=true queue_reused=true");
        if (queue.Orders.Count != 0 || queue.ActiveOrderId.HasValue ||
            host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != 1 ||
            !_persistentWorkerSummary!.Text.Contains("Rice"))
            throw new InvalidOperationException("Crop preview did not commit persistent rice production.");
        var committedHash = host.StateHash;
        var intake = host.ReadWorkerFoodIntake(_humanCivilization, worker.Id);
        if (intake is null || intake.Count != 6) throw new InvalidOperationException("Missing six settled foods.");
        var expected = FoundationSettledFoodIntake.Evaluate(worker.Id, intake,
            host.AgriculturalProduction!.Commodities.ToDictionary(c => c, _ => 0.000001),
            new CanonicalNutritionCandidateParameters(0.5, 0.5), f => 2.0 * f / (1.0 + f));
        if (_foodQuality!.Text != FormattableString.Invariant($"Food quality (experimental): {expected.CandidateQuality!.Value:0.000}"))
            throw new InvalidOperationException("Food quality readout did not use the committed intake.");
        var foreign = host.Snapshot.Workers.Workers.First(w => w.Owner != _humanCivilization);
        bool rejected = false;
        try { host.ReadWorkerFoodIntake(_humanCivilization, foreign.Id); }
        catch (InvalidOperationException) { rejected = true; }
        if (!rejected || host.StateHash != committedHash)
            throw new InvalidOperationException("Food read boundary leaked foreign data or mutated world.");
        if (host.OperationalFreight is not null)
        {
            var operatorWorker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
                w.Id != worker.Id && host.Incidence.FineTopology.Cells[(int)w.TacticalTileId!.Value.FineStrategicCellId.Value - 1]
                    .AdjacentCellIds.Any(c => _r123FineGeography!.CrossingAtIndices(
                        (int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1, (int)c.Value - 1) == FoundationFineTransportCrossingKind.Ground));
            OnOperationalWorkerSelected(operatorWorker.Id.Value);
            _r224Open!.EmitSignal(Button.SignalName.Pressed);
            for (int i = 0; i < _r224Activity!.ItemCount; i++)
                if (_r224Activity.GetItemId(i) == 103) _r224Activity.Select(i);
            _r224Apply!.EmitSignal(Button.SignalName.Pressed);
            CloseR224WorkerWindow();
            if (ReadPersistentQueue(operatorWorker.Id).BaseActivity?.Occupation != PhysicalWorkerOccupation.LandTransport ||
                ReadPersistentQueue(operatorWorker.Id).Orders.Count != 0 ||
                host.StateHash != committedHash)
                throw new InvalidOperationException("Operational button did not stage a real order.");
            EndFineCollectiveTurn();
            var node = host.Snapshot.Workers.Workers.Single(w => w.Id == operatorWorker.Id).TacticalTileId!.Value;
            var quotes = host.ReadOperationalQuotes(_humanCivilization, node);
            if (quotes is null || quotes.Count == 0 || quotes.Aggregate(0UL, (sum, q) => checked(sum + q.OperationalServiceMicro)) != 1_000_000UL ||
                quotes.Any(q => q.ShadowPhysicalCostMicroPerWholeCargoUnit >= q.OriginalPhysicalCostMicroPerWholeCargoUnit) ||
                !_operationalReadout!.Text.Contains("worked links"))
                throw new InvalidOperationException("Operational service did not affect closed freight quotes.");
            GD.Print("GA_NEXT_R219B_OPERATIONAL_UI_PASS real_order=true service_conserved=true freight_reduced=true");
        }
        GD.Print("GA_NEXT_R219A3_FOOD_READOUT_PASS committed=true owner_scoped=true hash_unchanged=true");
        GD.Print("GA_NEXT_R219A1_CROP_PREVIEW_PASS six_choices=true real_order=true economic_close=true");
    }

    private void ExerciseLocalEconomyPreview(FoundationTacticalHumanAiTurnHost host)
    {
        GaDisplayNumbers.ExerciseContract();
        GaCartographicStyle.ExerciseContract();
        AssertCartographicPublication(host, 0UL);
        if (!host.DefaultAutomaticBaseEnabled || host.AgriculturalProduction?.BasicResources is null)
            throw new InvalidOperationException("Missing experimental local host configuration.");
        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
            _r123FineGeography!.SurfaceAtIndex((int)w.TacticalTileId!.Value.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land);
        OnOperationalWorkerSelected(worker.Id.Value);
        AssertWorldUnitReadout(host, worker.Id);
        var detailsHash = host.StateHash;
        var details = _worldUnitDetails ?? throw new InvalidOperationException("Unit details action missing.");
        details.EmitSignal(Button.SignalName.Pressed);
        if (_r224Window?.Visible != true || _r224Identity?.Text != $"Worker #{worker.Id.Value} | Node {worker.TacticalTileId!.Value.FineStrategicCellId.Value}" ||
            host.StateHash != detailsHash)
            throw new InvalidOperationException("Unit details did not open selected own worker planner.");
        CloseR224WorkerWindow();
        ExerciseWorldTerrain(host, worker.Id, worker.TacticalTileId!.Value);
        ExerciseWorldInfrastructure(host, worker.TacticalTileId!.Value, false);
        ExerciseOpenCityWorker(host, worker.Id, worker.TacticalTileId!.Value);
        if (_r224BaseReadout?.Text.Contains("Automatic (local)") != true || ReadPersistentQueue(worker.Id).BaseActivity is not null ||
            (SilentProduction && (_r224BaseReadout.IsVisibleInTree() || _r224Activity!.IsVisibleInTree() || _r224Apply!.IsVisibleInTree())))
            throw new InvalidOperationException("Implicit automatic base must not need a visible control or synthetic command.");
        var before = host.StateHash;
        var location = worker.TacticalTileId;
        CloseR224WorkerWindow();
        ExerciseCityProductionReadout(host, location!.Value, 0UL);
        ExerciseCityConnectionTradeReadout(host, location.Value, 0UL);
        EndFineCollectiveTurn();
        ExerciseCityProductionReadout(host, location.Value, 1UL);
        ExerciseCityConnectionTradeReadout(host, location.Value, 1UL);
        AssertCartographicPublication(host, 1UL);
        ExerciseWorldInfrastructure(host, location.Value, true);
        var closed = host.Snapshot.Workers.Workers.Single(w => w.Id == worker.Id);
        if (host.StateHash == before || closed.TacticalTileId != location || closed.Activity != PhysicalWorkerActivity.Producing ||
            host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != 1UL ||
            host.GetLastClosedEconomicTradeView(_humanCivilization).EconomicCycleOrdinal != 1UL ||
            host.GetLastClosedTemporalEconomics(_humanCivilization) is null || ReadPersistentQueue(worker.Id).BaseActivity is not null)
            throw new InvalidOperationException("Uncommanded local worker failed to produce in a real closed cycle.");
        var committed = host.StateHash;
        OnOperationalWorkerSelected(worker.Id.Value);
        AssertWorldUnitReadout(host, worker.Id);
        var actualProduct = host.ReadLastClosedWorkerProduction(_humanCivilization, worker.Id);
        if (actualProduct is null || WorkerProductKey(actualProduct) is null)
            throw new InvalidOperationException("Closed automatic production has no canonical product evidence.");
        var actualTexture = _contextWorkerProduct?.Texture;
        if (SilentProduction)
        {
            ExerciseSilentWorkChoice(worker.Id, location!.Value, 101);
            var count = host.PendingOrderCount;
            ExerciseSilentWorkChoice(worker.Id, location.Value, 101);
            if (host.PendingOrderCount != count || ReadPersistentQueue(worker.Id).Orders.Count != 0)
                throw new InvalidOperationException("Repeated Work accumulated orders or duplicate edits.");
        }
        else
        {
            ExerciseOpenCityWorker(host, worker.Id, location!.Value);
            for (int i = 0; i < _r224Activity!.ItemCount; i++) if (_r224Activity.GetItemId(i) == 101) _r224Activity.Select(i);
            _r224Apply!.EmitSignal(Button.SignalName.Pressed);
        }
        if (host.StateHash != committed || ReadPersistentQueue(worker.Id).BaseActivity?.Occupation != PhysicalWorkerOccupation.Forestry)
            throw new InvalidOperationException("Manual wood override was not staged privately.");
        CloseR224WorkerWindow();
        OnOperationalWorkerSelected(worker.Id.Value);
        AssertWorldUnitReadout(host, worker.Id);
        if (_worldUnitBase?.Text != "Wood" || _worldUnitBaseState?.Texture != GaHudWidgets.Icon("pending") ||
            host.ReadLastClosedWorkerProduction(_humanCivilization, worker.Id) != actualProduct ||
            _contextWorkerProduct?.Texture != actualTexture)
            throw new InvalidOperationException("Staged preference replaced closed product evidence.");
        if (SilentProduction && (!_ownCommandStamps.TryGetValue(worker.Id.Value, out var pendingStamp) ||
            pendingStamp.Key != "work" || !pendingStamp.Pending || _dockCommandStamp?.Visible != true))
            throw new InvalidOperationException("Pending Work command stamp missing.");
        ExerciseCityProductionReadout(host, location.Value, 1UL);
        // Keep the city open across E to verify live refresh of committed evidence.
        OpenSelectedCityWindow();
        EndFineCollectiveTurn();
        if (_cityProductionStatus?.Text.Contains("CYCLE 2") != true)
            throw new InvalidOperationException("Open production tab did not refresh after close.");
        ExerciseCityProductionReadout(host, location.Value, 2UL);
        ExerciseCityConnectionTradeReadout(host, location.Value, 2UL);
        AssertCartographicPublication(host, 2UL);
        OnOperationalWorkerSelected(worker.Id.Value);
        AssertWorldUnitReadout(host, worker.Id);
        if (_worldUnitBase?.Text != "Wood" || _worldUnitBaseState?.Texture != GaHudWidgets.Icon("check") ||
            WorkerProductKey(host.ReadLastClosedWorkerProduction(_humanCivilization, worker.Id)) != "wood" ||
            _contextWorkerProduct?.Texture != GaHudWidgets.Icon("wood"))
            throw new InvalidOperationException("Unit did not show actual committed wood production.");
        if (SilentProduction && (!_ownCommandStamps.TryGetValue(worker.Id.Value, out var committedStamp) ||
            committedStamp.Key != "work" || committedStamp.Pending || _dockCommandStamp?.Visible != true))
            throw new InvalidOperationException("Committed Work command stamp missing.");
        GD.Print("GA_NEXT_R2372I4_DOCK_PASS actual_product=true pending_separate=true command_stamps=true");
        if (host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != 2UL ||
            host.Snapshot.Workers.Workers.Single(w => w.Id == worker.Id).Occupation != PhysicalWorkerOccupation.Forestry)
            throw new InvalidOperationException("Manual wood override did not close.");
        if (SilentProduction) ExerciseSilentWorkChoice(worker.Id, location!.Value, 105);
        else
        {
            ExerciseOpenCityWorker(host, worker.Id, location!.Value);
            for (int i = 0; i < _r224Activity!.ItemCount; i++) if (_r224Activity.GetItemId(i) == 105) _r224Activity.Select(i);
            _r224Apply!.EmitSignal(Button.SignalName.Pressed);
        }
        if (ReadPersistentQueue(worker.Id).BaseActivity?.Mode != FoundationWorkerBaseMode.Automatic)
            throw new InvalidOperationException("Automatic base selector did not restore automatic preference.");
        CloseR224WorkerWindow();
        EndFineCollectiveTurn();
        if (host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != 3UL ||
            host.GetLastClosedEconomicTradeView(_humanCivilization).EconomicCycleOrdinal != 3UL ||
            host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).BaseActivity?.Mode != FoundationWorkerBaseMode.Automatic)
            throw new InvalidOperationException("Automatic preference did not close.");
        ExerciseCityProductionReadout(host, location.Value, 3UL);
        ExerciseCityConnectionTradeReadout(host, location.Value, 3UL);
        AssertCartographicPublication(host, 3UL);
        ExerciseCityWorkersPrivacy(host, location.Value);
        OnOperationalWorkerSelected(worker.Id.Value);
        AssertWorldUnitReadout(host, worker.Id);
        if (_worldUnitBase?.Text != "Auto" || _worldUnitBaseState?.Texture != GaHudWidgets.Icon("check"))
            throw new InvalidOperationException("Unit did not restore automatic base.");
        if (SilentProduction)
        {
            if (_worldUnitBaseMetric?.IsVisibleInTree() == true) throw new InvalidOperationException("Automatic base metric remained visible.");
            GD.Print("GA_NEXT_R2372I1_SILENT_WORK_PASS native=true repeat_noop=true automatic=true");
        }
        GD.Print("GA_NEXT_R23061C_INFRA_WIDGET_PASS canonical_edges=true real_edge_buttons=true private_pending=true active_capital_separate=true");
        GD.Print("GA_NEXT_R2304_INFRASTRUCTURE_PASS real_edges=true private_funding=true canonical_dialog=true hash_unchanged=true");
        GD.Print("GA_NEXT_R23061B_UNIT_WIDGET_PASS icon_metrics=true pending_state=true details_action=true real_closes=true");
        GD.Print("GA_NEXT_R2303_UNIT_CARD_PASS real_activity=true private_base=true queue=true committed_only_travel=true");
        GD.Print("GA_NEXT_R2294_CONNECTION_TRADE_PASS before_close=true three_closes=true real_edges=true authorized_only=true");
        GD.Print("GA_NEXT_R2293_CITY_WORKERS_PASS scoped=true real_buttons=true private_commands=true return_to_city=true");
        GD.Print("GA_NEXT_R2292_CITY_PRODUCTION_PASS cycles=3 catalog=8 committed_only=true owner_scoped=true");
        GD.Print("GA_NEXT_R2311_CARTOGRAPHIC_PASS four_publication_states=true population_bands=true exact_authorized_edges=true");
        GD.Print("GA_NEXT_R22813C_LOCAL_ECONOMY_UI_PASS three_closes=true automatic_default=true manual_override=true trade_published=true");
    }

    internal async Task ExerciseR213PersistentInterfaceSmoke()
    {
        try
        {
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var host = _tacticalHost ?? throw new InvalidOperationException("Missing host.");
            if (!host.PersistentOrdersEnabled) throw new InvalidOperationException("Missing persistent preview.");
            var before = host.StateHash;
            if (host.ExperimentalLocalEconomyEnabled)
            {
                AssertNeutralHudStart(host);
                if (System.Environment.GetEnvironmentVariable("GA_NEXT_R2372J1B_COLUMN_SMOKE") == "1")
                {
                    await ExerciseProductionOperationalColumn(host);
                    GetTree().Quit(0);
                    return;
                }
                AssertGraphiteTopBar(host);
                AssertGraphiteFooter(host);
                if (System.Environment.GetEnvironmentVariable("GA_NEXT_R2372G4B_WORK_SMOKE") == "1")
                {
                    if (host.OperationalFreight is null) throw new InvalidOperationException("Missing explicit operational fixture.");
                    EndFineCollectiveTurn();
                    await ExerciseLogisticsGeographicWork(host);
                    GetTree().Quit(0);
                    return;
                }
                if (GaExplicitEconomicQaConfiguration.ProductivePreviewEnabled)
                {
                    ExerciseProductiveInvestmentSmoke(host);
                    GetTree().Quit(0);
                    return;
                }
                if (GaExplicitEconomicQaConfiguration.TradeFixtureMode() is { } tradeMode)
                {
                    await ExerciseEightCommodityTradeFixture(host, tradeMode);
                    GetTree().Quit(0);
                    return;
                }
                if (GaExplicitEconomicQaConfiguration.DemographicPreviewEnabled)
                {
                    await ExerciseDemographicPreview(host);
                    GetTree().Quit(0);
                    return;
                }
                await ExerciseLayeredWorldDock(host);
                await ExerciseStableOperationalColumn(host);
                await ExerciseWidgetDock(host);
                var humidityHash = host.StateHash;
                var humidityQueues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
                var humidityFunding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
                _tacticalPreview!.AssertHumidityExperiment();
                RefreshGraphiteFooter();
                if (host.StateHash != humidityHash ||
                    !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(humidityQueues) ||
                    !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(humidityFunding))
                    throw new InvalidOperationException("Humidity experiment changed authoritative or private state.");
                GD.Print("GA_NEXT_R2372F3_HUMIDITY_PASS neutral_middle=true water_ice=true snow=true reversible_mesh=true camera=true read_only=true");
                ExerciseWorldPlanet(host);
                ExerciseLocalEconomyPreview(host);
                await ExerciseUnifiedLogisticsBuild(host);
                await ExerciseProductionQuickFunding(host);
                await ExerciseWorkerHand(host);
                for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertGraphiteTopBar(host);
                AssertGraphiteFooter(host);
                ExerciseHudArmedMove(host);
                await ExerciseGeographicAssignment(host);
                AttachRuntimeState(host.Snapshot);
                await ExerciseCollectiveFunding(host);
                GetTree().Quit(0);
                return;
            }
            if (host.AgriculturalProduction is not null)
            {
                ExerciseCropPreview(host);
                GetTree().Quit(0);
                return;
            }
            var hoverWorker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization && w.Id.Value != _selectedLocalWorkerId);
            var hoverSite = hoverWorker.TacticalTileId!.Value.FineStrategicCellId.Value;
            if (!R218Available()) throw new InvalidOperationException("Site hover unavailable in persistent preview.");
            _r218Anchor = _tacticalPreview!.GetGlobalRect().GetCenter();
            // Prepare the actual panel layout before arming the hover timer.
            // Headless startup has no pointer over this site yet.
            RenderR218SiteHover(hoverSite);
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var hoverScroll = _r218Rows!.GetChildren().OfType<ScrollContainer>().Single();
            var hoverList = hoverScroll.GetChild<VBoxContainer>(0);
            var hoverButton = hoverList.GetChildren().OfType<HBoxContainer>()
                .SelectMany(r => r.GetChildren().OfType<Button>()).Single(b => b.Name.ToString() == $"R218Worker{hoverWorker.Id.Value}");
            if (!_r218Hud!.Visible) throw new InvalidOperationException("HUD hidden during layout preparation.");
            if (host.StateHash != before) throw new InvalidOperationException("HUD layout changed canonical hash.");
            // Headless has no native window mouse routing; inject actual
            // mouse events into the root viewport's GUI dispatcher.
            var position = hoverButton.GetGlobalRect().GetCenter();
            var viewport = GetViewport();
            if (!hoverButton.IsVisibleInTree() || !hoverScroll.GetGlobalRect().HasPoint(position))
                throw new InvalidOperationException("HUD target is outside its visible scroll area.");
            viewport.PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position }, true);
            _r218Candidate = hoverSite;
            _r218Elapsed = R218Delay;
            viewport.PushInput(new InputEventMouseButton {
                Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left,
                Pressed = true, ButtonMask = MouseButtonMask.Left }, true);
            try
            {
                if (!_r218ButtonHeld)
                    throw new InvalidOperationException($"Mouse-down did not reach HUD. target={position} hud={_r218Hud.GetGlobalRect()} hovered={viewport.GuiGetHoveredControl()?.Name}");
                UpdateR218SiteHover(0.016);
                if (!_r218Hud.Visible || _selectedLocalWorkerId == hoverWorker.Id.Value)
                    throw new InvalidOperationException("HUD dismissed or selected before release.");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!_r218Hud.Visible || !_r218ButtonHeld)
                    throw new InvalidOperationException("HUD lost held click across frame.");
            }
            finally
            {
                viewport.PushInput(new InputEventMouseButton {
                    Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left,
                    Pressed = false, ButtonMask = (MouseButtonMask)0 }, true);
            }
            if (_r218Hud.Visible || _selectedLocalWorkerId != hoverWorker.Id.Value || host.StateHash != before)
                throw new InvalidOperationException("HUD selection failed or mutated state.");
            GD.Print("GA_NEXT_R218_SITE_HUD_PASS canonical_roster=true real_button=true hash_unchanged=true");
            GD.Print("GA_NEXT_R2211_HUD_POINTER_PASS press_release=true different_worker=true");
            if (_selectedUnitSlot?.IsVisibleInTree() != true ||
                _selectedUnitIdentity?.Text.StartsWith($"Worker #{hoverWorker.Id.Value} |", StringComparison.Ordinal) != true ||
                _localWorkerSelector?.GetParent() != _selectedUnitSlot ||
                _workspaceWindow!.CustomMinimumSize.X != R2212DockWidth ||
                _r224Open?.IsVisibleInTree() != true ||
                _localMoveButton?.IsVisibleInTree() != true || host.StateHash != before)
                throw new InvalidOperationException("Selected unit slot did not expose existing operational controls.");
            GD.Print("GA_NEXT_R2212_CONTEXTUAL_DOCK_PASS fixed_slot=true direct_actions=true hash_unchanged=true");
            if (_r225DetailParking is null || _persistentQueuePanel!.IsVisibleInTree() ||
                _localAgricultureButton!.IsVisibleInTree() || _cropSelector!.IsVisibleInTree() ||
                _r224Open!.GetParent() != _selectedUnitSlot)
                throw new InvalidOperationException("R225 dock still exposes detailed worker controls.");
            _r224Open.EmitSignal(Button.SignalName.Pressed);
            if (!_persistentQueuePanel.IsVisibleInTree() || !_localAgricultureButton.IsVisibleInTree() ||
                _persistentQueuePanel.GetParent() != _r224Body || !_localMoveButton!.IsVisibleInTree() ||
                host.StateHash != before)
                throw new InvalidOperationException("R225 worker controls unavailable in window.");
            CloseR224WorkerWindow();
            if (_persistentQueuePanel.IsVisibleInTree() || _localAgricultureButton.IsVisibleInTree() ||
                _persistentQueuePanel.GetParent() != _r225DetailParking || host.StateHash != before)
                throw new InvalidOperationException("R225 close exposed details or mutated world.");
            GD.Print("GA_NEXT_R225_COMPACT_DOCK_PASS details_hidden=true real_controls_reused=true map_commands=true hash_unchanged=true");
            var inset = _auxiliaryPlanet ?? throw new InvalidOperationException("Missing auxiliary planet.");
            var surface = _strategicGlobe!.ReadSignedPhysicalSurface() ??
                throw new InvalidOperationException("Missing canonical signed surface.");
            var openingFocus = _tacticalPreview.CenterGeography;
            var openingZoom = _tacticalPreview.TacticalCameraState.Zoom;
            RefreshAuxiliaryPlanet();
            if (!inset.IsVisibleInTree() || inset.MouseFilter != MouseFilterEnum.Ignore ||
                !ReferenceEquals(inset.SurfaceMesh, surface.Mesh) ||
                !ReferenceEquals(inset.SurfaceMaterial, surface.Material) ||
                inset.CenterGeography.Dot(openingFocus) < 0.99999f)
                throw new InvalidOperationException("Auxiliary planet does not share the actual physical surface or focus.");
            var updates = inset.OrientationUpdates;
            RefreshAuxiliaryPlanet();
            if (updates != inset.OrientationUpdates)
                throw new InvalidOperationException("Stationary auxiliary planet redundantly updates camera.");
            var targetFocus = (openingFocus + new Vector3(0.03f, 0.045f, -0.017f)).Normalized();
            _tacticalPreview.CenterOnGeography(targetFocus);
            RefreshAuxiliaryPlanet();
            if (inset.CenterGeography.Dot(_tacticalPreview.CenterGeography) < 0.99999f ||
                inset.NorthGeography.Dot(_tacticalPreview.AuxiliaryNorthGeography) < 0.99999f ||
                inset.OrientationUpdates <= updates ||
                !ReferenceEquals(inset.SurfaceMesh, surface.Mesh))
                throw new InvalidOperationException("Auxiliary globe did not track geographic movement.");
            // Existing larger atlas remains independent and still hands focus back.
            TogglePlanetWindow();
            if (_planetWindow?.Visible != true || _strategicGlobe.CenterGeography.Dot(targetFocus) < 0.99999f)
                throw new InvalidOperationException("Auxiliary planet broke larger atlas.");
            TogglePlanetWindow();
            _tacticalPreview.CenterOnGeography(openingFocus);
            RefreshAuxiliaryPlanet();
            if (_planetWindow?.Visible != false || inset.CenterGeography.Dot(openingFocus) < 0.99999f ||
                Math.Abs(_tacticalPreview.TacticalCameraState.Zoom - openingZoom) > 0.00001f ||
                host.StateHash != before)
                throw new InvalidOperationException("Auxiliary globe altered canonical state or tactical zoom.");
            GD.Print("GA_NEXT_R2213_AUXILIARY_PLANET_PASS shared_mesh=true north_up=true stationary_no_update=true atlas_preserved=true");
            var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization);
            OnOperationalWorkerSelected(worker.Id.Value);
            _r224Open!.EmitSignal(Button.SignalName.Pressed);
            if (_persistentQueueList!.Visible || _persistentInsert!.Disabled != true ||
                _persistentCrossingProgress!.Visible || _persistentCrossingLabel!.Visible)
                throw new InvalidOperationException("Empty queue or stationary controls are incorrect.");
            _localAgricultureButton!.EmitSignal(Button.SignalName.Pressed);
            _localMiningButton!.EmitSignal(Button.SignalName.Pressed);
            var q = ReadPersistentQueue(worker.Id);
            if (q.Orders.Count != 2 || _persistentQueueList!.ItemCount != 2 || host.StateHash != before)
                throw new InvalidOperationException("Queue controls did not stage two real orders.");
            _persistentQueueList.EmitSignal(ItemList.SignalName.ItemSelected, 1L);
            if (_persistentInsert!.Disabled) throw new InvalidOperationException("Valid insertion unavailable.");
            var other = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization && w.Id != worker.Id);
            OnOperationalWorkerSelected(other.Id.Value);
            if (!_persistentInsert.Disabled || _persistentSelectedOrder.HasValue)
                throw new InvalidOperationException("Selection leaked between workers.");
            OnOperationalWorkerSelected(worker.Id.Value);
            _persistentQueueList.EmitSignal(ItemList.SignalName.ItemSelected, 1L);
            _persistentUp!.EmitSignal(Button.SignalName.Pressed);
            if (ReadPersistentQueue(worker.Id).Orders[0].Occupation != PhysicalWorkerOccupation.Mining)
                throw new InvalidOperationException("Reorder signal failed.");
            _persistentRemove!.EmitSignal(Button.SignalName.Pressed);
            if (ReadPersistentQueue(worker.Id).Orders.Count != 1)
                throw new InvalidOperationException("Remove signal failed.");
            host.ClearHumanPersistentPlan(_humanCivilization);
            CloseR224WorkerWindow();
            RefreshFineTacticalWorkerControls();
            // Earn real treasury funds through the ordinary E action.
            EndFineCollectiveTurn();
            if (host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != 1)
                throw new InvalidOperationException("Initial economic turn did not close.");
            var site = _tacticalPreview!.LocalSiteMarkerTileIds.First();
            OnCartographicLocalSiteSelected(site);
            OpenSelectedCityWindow();
            var tile = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(site));
            var links = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, tile);
            var link = links.First(l => {
                var edge = ResolveConnectionEdge(site, l.Neighbor.FineStrategicCellId.Value);
                var physical = host.Snapshot.Transport.Edges.Single(e => e.Edge == edge);
                return physical.NaturalConstructionCostMoneyMicro is > 0UL && physical.CargoMicroAtReferenceLoad != ulong.MaxValue;
            });
            var tabs = FindChild("GANextCityTabs", true, false) as TabContainer
                ?? throw new InvalidOperationException("Missing city tabs.");
            tabs.CurrentTab = 1;
            var diagram = _cityConnectionDiagram ?? throw new InvalidOperationException("Missing connection diagram.");
            var diagramHash = host.StateHash;
            if (!diagram.IsVisibleInTree() || diagram.BoundaryCount != links.Count ||
                !diagram.EdgeIds.OrderBy(x => x).SequenceEqual(links.Select(l => l.Edge.FineStrategicEdgeId.Value).OrderBy(x => x)))
                throw new InvalidOperationException("Diagram does not match actual local topology.");
            foreach (var candidate in links)
            {
                diagram.EdgeButton(candidate.Edge.FineStrategicEdgeId.Value).EmitSignal(Button.SignalName.Pressed);
                if (_connectionDestination != candidate.Neighbor.FineStrategicCellId.Value ||
                    _cityLinkDetail?.IsVisibleInTree() != true || _cityWindowPanel?.Visible != false ||
                    host.StateHash != diagramHash)
                    throw new InvalidOperationException("Diagram button opened wrong physical connection.");
                CloseConnectionDetail();
                if (tabs.CurrentTab != 1 || !diagram.IsVisibleInTree())
                    throw new InvalidOperationException("Back did not restore connection diagram.");
            }
            // Exercise both actual Goldberg cell types, not synthetic polygons.
            foreach (int sides in new[] { 5, 6 })
            {
                var cell = host.Incidence.FineTopology.Cells.First(c => c.AdjacentCellIds.Count == sides);
                var geometry = _tacticalPreview.ReadLocalConnectionGeometry(cell.Id);
                if (geometry.Boundary.Length != sides || geometry.Links.Count != sides)
                    throw new InvalidOperationException("Canonical pentagon/hexagon geometry unavailable.");
                var expectedEdges = host.Incidence.FineTopology.Edges.Where(e => e.IncidentCellIds.Contains(cell.Id))
                    .Select(e => e.Id.Value).OrderBy(x => x);
                if (!geometry.Links.Keys.OrderBy(x => x).SequenceEqual(expectedEdges))
                    throw new InvalidOperationException("Diagram geometry includes nonincident edges.");
            }
            diagram.EdgeButton(link.Edge.FineStrategicEdgeId.Value).EmitSignal(Button.SignalName.Pressed);
            GD.Print("GA_NEXT_R220_CONNECTION_DIAGRAM_PASS canonical_geometry=true real_buttons=true hash_unchanged=true");
            _connectionAmount!.Text = "0.100000";
            RefreshConnectionInvestmentControls();
            var check = _persistentFundingWorkers!.GetChildren().OfType<CheckBox>().First();
            check.ButtonPressed = true;
            var fundedBefore = host.StateHash;
            if (_connectionInvest!.Disabled) throw new InvalidOperationException("Funding control unavailable.");
            _connectionInvest.EmitSignal(Button.SignalName.Pressed);
            var funding = host.GetHumanPersistentFunding(_humanCivilization).Single();
            if (funding.Assignments.Count != 1 || funding.MoneyMicro != 100_000UL || host.StateHash != fundedBefore)
                throw new InvalidOperationException("Funding and workforce were not staged atomically.");
            _connectionCancel!.EmitSignal(Button.SignalName.Pressed);
            if (host.GetHumanPersistentFunding(_humanCivilization).Count != 0 || host.StateHash != fundedBefore)
                throw new InvalidOperationException("Funding cancel signal failed.");
            // Start a genuine natural ground crossing from the same signed geography.
            _cityWindowLayer!.Visible = false;
            OnOperationalWorkerSelected(worker.Id.Value);
            var source = host.Snapshot.Workers.Workers.Single(w => w.Id == worker.Id).TacticalTileId!.Value;
            var fine = _r123FineGeography!;
            var destination = host.Incidence.FineTopology.Cells[(int)source.FineStrategicCellId.Value - 1]
                .AdjacentCellIds.First(c => fine.CrossingAtIndices((int)source.FineStrategicCellId.Value - 1,
                    (int)c.Value - 1) == FoundationFineTransportCrossingKind.Ground);
            var target = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, destination);
            var mapEdge = ResolveConnectionEdge(source.FineStrategicCellId.Value, destination.Value);
            // Choose a genuine remote ground project one walking edge away.
            // Test UI admission, leaving the subsequent legacy movement smoke intact.
            var remote = host.Incidence.FineTopology.Edges.First(e =>
                e.IncidentCellIds.Contains(destination) && !e.IncidentCellIds.Contains(source.FineStrategicCellId) &&
                fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                    (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground &&
                host.Snapshot.Transport.Edges.Any(p => p.Edge.FineStrategicEdgeId == e.Id &&
                    p.NaturalConstructionCostMoneyMicro is > 0UL && p.CargoMicroAtReferenceLoad != ulong.MaxValue &&
                    (p.OwnershipKind == PhysicalTransportOwnershipKind.NoInfrastructure ||
                     p.InfrastructureOwner == _humanCivilization)));
            var remoteEdge = new PhysicalTacticalEdgeId(host.Incidence.Refinement.FineParameters, remote.Id);
            var remoteHash = host.StateHash;
            OnR227MapConnectionRequested(remoteEdge);
            _connectionAmount!.Text = "0.10";
            RefreshConnectionInvestmentControls();
            var remoteCheck = _persistentFundingWorkers!.GetChildren().OfType<CheckBox>()
                .Single(b => WorkforceSlotDetail(b).StartsWith($"Worker #{worker.Id.Value} |", StringComparison.Ordinal));
            if (!remoteCheck.IsVisibleInTree() || !WorkforceSlotDetail(remoteCheck).Contains("Travel required") ||
                _connectionInvest!.Disabled || !_connectionInvest.IsVisibleInTree() ||
                _connectionFunding!.IsAncestorOf(_connectionInvest))
                throw new InvalidOperationException("Remote workforce or pinned construction action unavailable.");
            remoteCheck.ButtonPressed = true;
            _connectionInvest.EmitSignal(Button.SignalName.Pressed);
            var remotePlan = host.GetHumanPersistentFunding(_humanCivilization).Single();
            if (remotePlan.Edge != remoteEdge || remotePlan.Assignments.Count != 1 ||
                remotePlan.Assignments[0].Worker != worker.Id || host.StateHash != remoteHash)
                throw new InvalidOperationException("Remote build was not staged atomically for the selected worker.");
            _connectionCancel!.EmitSignal(Button.SignalName.Pressed);
            if (host.GetHumanPersistentFunding(_humanCivilization).Count != 0 || host.StateHash != remoteHash)
                throw new InvalidOperationException("Remote funding cancellation failed.");
            _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
            GD.Print("GA_NEXT_R235A_REMOTE_CONSTRUCTION_PASS real_controls=true remote_worker=true private_hash=true");
            var mapEdgeHash = host.StateHash;
            var mapEdgeOrders = host.GetHumanPersistentQueues(_humanCivilization).Select(q => (q.Worker, Count: q.Orders.Count)).ToArray();
            var mapEdgeFunding = host.GetHumanPersistentFunding(_humanCivilization).Count;
            void AssertMapEdgeReadOnly()
            {
                if (host.StateHash != mapEdgeHash || host.GetHumanPersistentFunding(_humanCivilization).Count != mapEdgeFunding ||
                    !host.GetHumanPersistentQueues(_humanCivilization).Select(q => (q.Worker, Count: q.Orders.Count)).SequenceEqual(mapEdgeOrders))
                    throw new InvalidOperationException("R227 map interaction mutated canonical state or private plans.");
            }
            _tacticalPreview!.ExerciseR227ConnectionGesture(mapEdge,
                () =>
                {
                    if (_cityLinkDetail?.IsVisibleInTree() == true)
                        throw new InvalidOperationException("R227 opened a connection without explicit gesture.");
                    AssertMapEdgeReadOnly();
                },
                () =>
                {
                    if (_cityLinkDetail?.IsVisibleInTree() != true || !_cityConnectionSource.HasValue ||
                        !_connectionDestination.HasValue || ResolveConnectionEdge(_cityConnectionSource.Value, _connectionDestination.Value) != mapEdge)
                        throw new InvalidOperationException("R227 opened wrong canonical connection.");
                    AssertMapEdgeReadOnly();
                });
            _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
            if (_cityWindowLayer?.Visible != false || _cityLinkDetail?.Visible != false)
                throw new InvalidOperationException("R227 direct connection did not close to map.");
            AssertMapEdgeReadOnly();
            GD.Print("GA_NEXT_R227_MAP_CONNECTION_PASS canonical_edge=true explicit_gesture=true read_only=true close_to_map=true");

            var gestureHash = host.StateHash;
            var initialOrders = ReadPersistentQueue(worker.Id).Orders.Count;
            _tacticalPreview!.ExerciseR226MapGestures(target,
                () =>
                {
                    if (ReadPersistentQueue(worker.Id).Orders.Count != initialOrders || host.StateHash != gestureHash)
                        throw new InvalidOperationException("R226 navigation staged an involuntary order.");
                },
                () =>
                {
                    var orders = ReadPersistentQueue(worker.Id).Orders;
                    if (orders.Count != initialOrders + 1 || orders.Last().Kind != FoundationWorkerOrderKind.Move ||
                        orders.Last().Destination != target || host.StateHash != gestureHash)
                        throw new InvalidOperationException("R226 explicit gesture did not stage exactly one private move.");
                });
            GD.Print("GA_NEXT_R226_MAP_ORDERS_PASS explicit_move=true navigation_safe=true private_hash=true");
            RefreshFineTacticalWorkerControls();
            if (_persistentCrossingProgress!.Visible || _localPendingLabel!.Text != "Pending changes | E to submit")
                throw new InvalidOperationException("Staged journey presented as committed crossing.");
            EndFineCollectiveTurn();
            var travel = host.Snapshot.EdgeTravels.Pending.Single(p => p.Worker == worker.Id);
            var expected = 100m * (travel.OriginalDurationMicro - travel.RemainingMicro) / travel.OriginalDurationMicro;
            var travelHash = host.StateHash;
            if (!_persistentCrossingProgress.Visible || !_persistentCrossingLabel!.Visible ||
                Math.Abs(_persistentCrossingProgress.Value - (double)expected) > 0.00001 ||
                !_persistentCrossingLabel.Text.Contains(FormattableString.Invariant($"Remaining: {GaDisplayNumbers.PhysicalMicro(travel.RemainingMicro)} turns")) ||
                !_persistentWorkerSummary!.Text.StartsWith("Traveling", StringComparison.Ordinal))
                throw new InvalidOperationException($"Crossing readout mismatch: expected={expected}, bar={_persistentCrossingProgress.Value}, visible={_persistentCrossingProgress.Visible}, label={_persistentCrossingLabel?.Text}, summary={_persistentWorkerSummary?.Text}");
            OnOperationalWorkerSelected(other.Id.Value);
            if (_persistentCrossingProgress.Visible) throw new InvalidOperationException("Crossing leaked to stationary worker.");
            OnOperationalWorkerSelected(worker.Id.Value);
            if (!_persistentCrossingProgress.Visible || host.StateHash != travelHash)
                throw new InvalidOperationException("Context selection mutated state.");
            EndFineCollectiveTurn();
            if (host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == worker.Id) ||
                _persistentCrossingProgress.Visible || _persistentCrossingLabel!.Visible ||
                ReadPersistentQueue(worker.Id).Orders.Count != 0)
                throw new InvalidOperationException("Completed crossing retained stale UI.");
            GD.Print("GA_NEXT_R216_WORKER_CONTEXT_PASS real_crossing=true exact_progress=true selection_isolated=true");
            GD.Print("GA_NEXT_R213_PERSISTENT_UI_PASS real_signals=true queue_edit=true funding_assignment=true committed_state_unchanged=true");
            GetTree().Quit(0);
        }
        catch (Exception ex) { GD.PrintErr("GA_NEXT_R213_PERSISTENT_UI_FAIL " + ex); GetTree().Quit(213); }
    }
}
