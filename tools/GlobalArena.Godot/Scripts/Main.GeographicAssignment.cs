using Godot;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private Button? _geographicAssign;

    private void ComposeGeographicAssignment()
    {
        _geographicAssign = new Button { Name = "GANextGeographicAssign", Visible = false,
            Text = "Assign workers", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _geographicAssign.Pressed += () =>
        {
            if (_hudMapEdge is { } edge && _geographicAssign.Disabled == false)
                AssignSelectedWorkers(edge);
        };
        _geographicTarget!.AddChild(_geographicAssign);
    }

    private PhysicalWorkerId[] ReadAssignmentSelection() =>
        _selectedLocalWorkerId is { } id
            ? (HasMultipleWorkerSelection ? _workerSelection.ToArray() : new[] { id })
                .Distinct().OrderBy(value => value).Select(value => new PhysicalWorkerId(value)).ToArray()
            : Array.Empty<PhysicalWorkerId>();

    private void RefreshGeographicAssignment()
    {
        if (_geographicAssign is null) return;
        var host = _tacticalHost;
        var edge = _hudMapEdge;
        var project = host?.PersistentOrdersEnabled == true && edge.HasValue
            ? host.GetHumanConstructionAssignmentProject(_humanCivilization, edge.Value)
            : null;
        var workers = ReadAssignmentSelection();
        _geographicAssign.Visible = project is not null && workers.Length != 0 && !WorkArmed && !HudMoveArmed;
        _geographicAssign.Disabled = true;
        if (!_geographicAssign.Visible || project is null || host is null) return;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToDictionary(q => q.Worker);
        int unassigned = workers.Count(worker => queues.TryGetValue(worker, out var q) &&
            !q.Orders.Any(o => o.Kind == FoundationWorkerOrderKind.Build && o.ProjectId == project.Value));
        _geographicAssign.Text = unassigned == 0 ? "Workforce scheduled" : $"Assign {unassigned} {(unassigned == 1 ? "worker" : "workers")}";
        _geographicAssign.TooltipText = $"Logistics project · {workers.Length - unassigned}/{workers.Length} selected already scheduled. Right-click corridor or press Assign. No additional funding.";
        _geographicAssign.Disabled = host.ReadyCivilizations.Contains(_humanCivilization) ||
            workers.Any(worker => !queues.ContainsKey(worker)) || unassigned == 0;
    }

    private bool TryAssignGeographicCorridor(ulong id)
    {
        var host = _tacticalHost;
        if (host?.PersistentOrdersEnabled != true || !_geographicSource.HasValue) return false;
        var tile = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters,
            new StrategicCellId(_geographicSource.Value));
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, tile)
            .SingleOrDefault(l => l.Edge.FineStrategicEdgeId.Value == id);
        if (link is null || !host.GetHumanConstructionAssignmentProject(_humanCivilization, link.Edge).HasValue)
            return false;
        SelectGeographicCorridor(id);
        if (_hudMapEdge == link.Edge) AssignSelectedWorkers(link.Edge);
        return true;
    }

    private void AssignSelectedWorkers(PhysicalTacticalEdgeId edge)
    {
        var host = _tacticalHost;
        if (host?.PersistentOrdersEnabled != true || _hudMapEdge != edge) return;
        var workers = ReadAssignmentSelection();
        if (workers.Length == 0) return;
        SetHudMoveArmed(false);
        SetInfrastructureArmed(false);
        string message;
        try
        {
            int count = host.QueueHumanConstructionAssignments(_humanCivilization, edge, workers);
            message = count == 0 ? "Selected workforce already scheduled." :
                $"{count} worker(s) scheduled for construction. E to commit.";
        }
        catch (Exception ex) { message = "Assignment rejected: " + ex.Message; }
        if (_localOrderStatus is not null) _localOrderStatus.Text = message;
        RefreshFineTacticalWorkerControls();
        RefreshGeographicAssignment();
        if (_geographicAssign is not null)
            _geographicAssign.TooltipText = message + "\n" + _geographicAssign.TooltipText;
    }

    // ProjectPersistentPlan rebuilds edited queues on every read. The queue
    // is an immutable class, not a value record; compare every canonical field.
    private static bool SameAssignmentQueue(FoundationWorkerOrderQueue a, FoundationWorkerOrderQueue b) =>
        a.Worker == b.Worker && a.Owner == b.Owner && a.NextId == b.NextId &&
        a.ActiveOrderId == b.ActiveOrderId && Equals(a.BaseActivity, b.BaseActivity) &&
        a.Orders.SequenceEqual(b.Orders);

    private static bool SameAssignmentQueues(IReadOnlyList<FoundationWorkerOrderQueue> a,
        IReadOnlyList<FoundationWorkerOrderQueue> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => SameAssignmentQueue(pair.First, pair.Second));

    private async Task ExerciseGeographicAssignment(FoundationTacticalHumanAiTurnHost host)
    {
        // Fund a real project without workers, then close once so the new
        // assignment path is exercised against a committed project identity.
        var source = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
            w.TacticalTileId.HasValue && _r123FineGeography!.SurfaceAtIndex(
                (int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land).TacticalTileId!.Value;
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, source)
            .First(l => host.Snapshot.Transport.Edges.Any(p => p.Edge == l.Edge &&
                p.NaturalConstructionCostMoneyMicro is > 0UL && p.CargoMicroAtReferenceLoad != ulong.MaxValue &&
                p.OwnershipKind != PhysicalTransportOwnershipKind.UnownedInfrastructure &&
                (p.OwnershipKind != PhysicalTransportOwnershipKind.Owned || p.InfrastructureOwner == _humanCivilization)) &&
                !host.GetHumanPersistentFunding(_humanCivilization).Any(p => p.Edge == l.Edge) &&
                !host.Snapshot.Constructions.Projects.Any(p => p.Edge == l.Edge && !p.IsActivated));
        host.QueueHumanFundedConstruction(_humanCivilization, link.Edge, 100_000UL,
            Array.Empty<FoundationFundedWorkerInsertion>());
        var beforeFunding = host.StateHash;
        EndFineCollectiveTurn();
        var project = host.Snapshot.Constructions.Projects.Single(p => p.Edge == link.Edge &&
            !p.IsComplete && !p.IsActivated && p.Investor == _humanCivilization);
        if (host.StateHash == beforeFunding || project.FundedMoneyMicro != 100_000UL)
            throw new InvalidOperationException("Assignment smoke requires real committed workerless funding.");
        var own = host.Snapshot.Workers.Workers.Where(w => w.Owner == _humanCivilization)
            .OrderBy(w => w.Id.Value).Take(2).Select(w => w.Id).ToArray();
        if (own.Length != 2) throw new InvalidOperationException("Assignment smoke requires two actual workers.");
        var foreign = host.Snapshot.Workers.Workers.First(w => w.Owner != _humanCivilization).Id;
        var hash = host.StateHash;
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        int initialPending = host.PendingOrderCount;
        bool rejected = false;
        try { host.QueueHumanConstructionAssignments(_humanCivilization, link.Edge, new[] { own[0], foreign }); }
        catch (InvalidOperationException) { rejected = true; }
        if (!rejected || host.StateHash != hash || host.PendingOrderCount != initialPending ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Invalid mixed assignment was not rejected atomically.");

        OnOperationalWorkerSelected(own[0].Value);
        SelectWorkerForOperations(own[1].Value, true);
        OnTacticalPhysicalTileClicked(source);
        _cityWindowLayer?.Hide();
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var map = _geographicMap!;
        using var left = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
            Position = map.TargetPoint(link.Edge.FineStrategicEdgeId.Value) };
        map._GuiInput(left);
        if (_cityLinkDetail?.IsVisibleInTree() != true || !map.ReadInfrastructure(link.Edge.FineStrategicEdgeId.Value).Building ||
            _connectionCapitalComparison?.Addition != project.FundedMoneyMicro ||
            _hudMapEdge != link.Edge || _geographicAssign?.Disabled != false ||
            !HasMultipleWorkerSelection || host.StateHash != hash || host.PendingOrderCount != initialPending ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues))
            throw new InvalidOperationException("Left corridor selection did not expose exact assignment read-only.");
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var right = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true,
            Position = map.TargetPoint(link.Edge.FineStrategicEdgeId.Value) };
        var camera = _tacticalPreview!.TacticalCameraState;
        map._GuiInput(right);
        var after = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        foreach (var prior in queues)
        {
            var next = after.Single(q => q.Worker == prior.Worker);
            if (own.Contains(prior.Worker))
            {
                if (next.Owner != prior.Owner || next.ActiveOrderId != prior.ActiveOrderId ||
                    !Equals(next.BaseActivity, prior.BaseActivity) || next.NextId != prior.NextId + 1 ||
                    next.Orders.LastOrDefault()?.Id != prior.NextId ||
                    next.Orders.Count != prior.Orders.Count + 1 ||
                    !next.Orders.Take(prior.Orders.Count).SequenceEqual(prior.Orders) ||
                    next.Orders.Last().Kind != FoundationWorkerOrderKind.Build ||
                    next.Orders.Last().ProjectId != project.Id)
                    throw new InvalidOperationException("Assignment did not append exact ordinary Build edit.");
            }
            else if (!SameAssignmentQueue(prior, next))
                throw new InvalidOperationException("Unselected worker queue changed.");
        }
        if (host.PendingOrderCount != initialPending + own.Length)
            throw new InvalidOperationException("Assignment did not stage exactly one command per selected worker.");
        map._GuiInput(right);
        bool scheduled = _geographicAssign.Disabled;
        bool edgeRetained = _hudMapEdge == link.Edge;
        bool actorsRetained = HasMultipleWorkerSelection && ReadAssignmentSelection().SequenceEqual(own);
        bool cameraRetained = _tacticalPreview.TacticalCameraState == camera;
        bool hashRetained = host.StateHash == hash;
        bool fundingRetained = host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding);
        bool queuesRetained = SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), after);
        bool countRetained = host.PendingOrderCount == initialPending + own.Length;
        if (!scheduled || !edgeRetained || !actorsRetained || !cameraRetained ||
            !hashRetained || !fundingRetained || !queuesRetained || !countRetained)
            throw new InvalidOperationException(
                $"Repeat assignment invariant failed: scheduled={scheduled}, edge={edgeRetained}, " +
                $"actors={actorsRetained}, camera={cameraRetained}, hash={hashRetained}, " +
                $"funding={fundingRetained}, queues={queuesRetained}, command_count={countRetained}.");

        // Final smoke close verifies the same ordinary edit events and replay.
        host.SetHumanReady(_humanCivilization);
        var receipt = host.TryCloseTurn() ?? throw new InvalidOperationException("Assignment turn did not close.");
        var edits = receipt.PersistentEdits.Where(e => e.Edit.Issuer == _humanCivilization &&
            e.Edit.OrderKind == FoundationWorkerOrderKind.Build && e.Edit.ProjectId == project.Id).ToArray();
        if (!receipt.ReplayMatched || receipt.Hash != host.StateHash ||
            receipt.PersistentFunding.Any(f => f.Investor == _humanCivilization) ||
            !edits.Select(e => e.Edit.Worker).OrderBy(id => id.Value).SequenceEqual(own))
            throw new InvalidOperationException("Assignment close changed funding or failed canonical replay.");
        GD.Print("GA_NEXT_R2372E5B_ASSIGN_PASS existing_project=true exact_edge=true atomic_reject=true idempotent=true no_refunding=true replay=true");
    }
}
