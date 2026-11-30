using Godot;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private async Task ExerciseCollectiveFunding(FoundationTacticalHumanAiTurnHost host)
    {
        var own = host.Snapshot.Workers.Workers.Where(w => w.Owner == _humanCivilization)
            .OrderBy(w => w.Id.Value).Take(2).Select(w => w.Id).ToArray();
        if (own.Length != 2) throw new InvalidOperationException("Collective funding requires two own workers.");
        var source = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
            w.TacticalTileId.HasValue && _r123FineGeography!.SurfaceAtIndex(
                (int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land).TacticalTileId!.Value;
        var links = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, source)
            .Where(l => host.Snapshot.Transport.Edges.Any(p => p.Edge == l.Edge &&
                p.NaturalConstructionCostMoneyMicro is > 0UL && p.CargoMicroAtReferenceLoad != ulong.MaxValue &&
                p.OwnershipKind != PhysicalTransportOwnershipKind.UnownedInfrastructure &&
                (p.OwnershipKind != PhysicalTransportOwnershipKind.Owned || p.InfrastructureOwner == _humanCivilization)) &&
                !host.Snapshot.Constructions.Projects.Any(p => p.Edge == l.Edge && !p.IsActivated))
            .Take(2).ToArray();
        if (links.Length != 2) throw new InvalidOperationException("Collective funding smoke requires two financeable corridors.");
        var edge = links[0].Edge;
        var second = links[1].Edge;
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        int count = host.PendingOrderCount;

        OnOperationalWorkerSelected(own[0].Value);
        SelectWorkerForOperations(own[1].Value, true);
        OnTacticalPhysicalTileClicked(source);
        _cityWindowLayer?.Hide();
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var map = _geographicMap!;
        var build = _groupInfrastructureArm!;
        if (!build.IsVisibleInTree() || build.Disabled || _infrastructureArm?.Disabled != true)
            throw new InvalidOperationException("Explicit group build control missing or single command leaked.");
        // First verify the real new group entry, then retain the existing
        // collective funding and replay regression on the transitional path.
        build.EmitSignal(Button.SignalName.Pressed);
        if (!UnifiedBuildOpen || !_buildWorkers.SequenceEqual(own))
            throw new InvalidOperationException("Unified group Build lost captured workforce.");
        CloseUnifiedBuild();
        SetInfrastructureArmed(true, allowGroup: true);
        if (!InfrastructureArmed || HudMoveArmed) throw new InvalidOperationException("Group build did not arm.");
        OnTacticalPhysicalTileClicked(source);
        if (!InfrastructureArmed || _cityWindowLayer?.Visible == true)
            throw new InvalidOperationException("Geographic selection interrupted group build.");
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var right = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true,
            Position = map.TargetPoint(edge.FineStrategicEdgeId.Value) };
        map._GuiInput(right);
        if (_quickFundingEdge != edge || !_quickFundingWorkers.SequenceEqual(own) ||
            InfrastructureArmed || host.PendingOrderCount != count || host.StateHash != hash)
            throw new InvalidOperationException("Group draft did not capture exact workforce read-only.");
        // An out-of-band change to the draft must not silently drop a worker.
        _fundingSelections[edge].Remove(own[1]);
        _connectionAmount!.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (!_connectionInvest!.Disabled) throw new InvalidOperationException("Partial captured workforce could be funded.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        if (host.PendingOrderCount != count) throw new InvalidOperationException("Invalid group draft staged funding.");
        _fundingSelections[edge].Add(own[1]);
        _connectionAmount.Text = "1000000000";
        RefreshConnectionInvestmentControls();
        if (!_connectionInvest.Disabled || _connectionFeedback?.Text.Contains("Insufficient unreserved treasury cash.") != true ||
            _connectionFeedback.GetThemeColor("font_color") != FundingInsufficientColor)
            throw new InvalidOperationException("Unaffordable group funding or existing warning contrast invalid.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        if (_quickFundingEdge.HasValue || !HasMultipleWorkerSelection || host.PendingOrderCount != count ||
            host.StateHash != hash || !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Collective draft cancel altered plans or actors.");

        SetInfrastructureArmed(true, allowGroup: true);
        map._GuiInput(right);
        _connectionAmount.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (_connectionInvest.Disabled || !_quickFundingWorkers.SequenceEqual(own) ||
            _connectionFeedback!.HasThemeColorOverride("font_color"))
            throw new InvalidOperationException("Valid group funding unavailable.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        var plan = host.GetHumanPersistentFunding(_humanCivilization).Single(f => f.Edge == edge);
        if (plan.MoneyMicro != 100_000UL || !plan.Assignments.Select(i => i.Worker).SequenceEqual(own) ||
            host.PendingOrderCount != count + 1 || host.StateHash != hash || _quickFundingEdge.HasValue)
            throw new InvalidOperationException("Collective funding did not stage exactly one canonical command.");
        var provisional = host.GetHumanConstructionAssignmentProject(_humanCivilization, edge)
            ?? throw new InvalidOperationException("Group funding lacks projected identity.");
        var projected = host.GetHumanPersistentQueues(_humanCivilization);
        foreach (var worker in own)
        {
            var before = queues.Single(q => q.Worker == worker);
            var after = projected.Single(q => q.Worker == worker);
            if (after.NextId != before.NextId + 1 || after.ActiveOrderId != before.ActiveOrderId ||
                !Equals(after.BaseActivity, before.BaseActivity) || after.Orders.Count != before.Orders.Count + 1 ||
                !after.Orders.Take(before.Orders.Count).SequenceEqual(before.Orders) ||
                after.Orders.Last().ProjectId != provisional || after.Orders.Last().Kind != FoundationWorkerOrderKind.Build)
                throw new InvalidOperationException("Group funding did not preserve queue prefix and append exact build.");
        }

        // A separate edge-first project is deliberately funded without workers.
        // Add the same hand in the same turn via ordinary edits to its local ID.
        SelectGeographicCorridor(second.FineStrategicEdgeId.Value);
        _geographicProject!.EmitSignal(Button.SignalName.Pressed);
        _connectionAmount.Text = "0.10";
        RefreshConnectionInvestmentControls();
        if (!_connectionInvest.Disabled || _quickFundingWorkers.Length != 0)
            throw new InvalidOperationException("Edge-first funding lost independent empty confirmation.");
        _quickNoWorkers!.ButtonPressed = true;
        if (_connectionInvest.Disabled) throw new InvalidOperationException("Second funding unavailable.");
        _connectionInvest.EmitSignal(Button.SignalName.Pressed);
        var pendingId = host.GetHumanConstructionAssignmentProject(_humanCivilization, second)
            ?? throw new InvalidOperationException("Workerless pending project lacks local identity.");
        var empty = host.GetHumanPersistentFunding(_humanCivilization).Single(f => f.Edge == second);
        if (empty.Assignments.Count != 0 || empty.MoneyMicro != 100_000UL || host.PendingOrderCount != count + 2)
            throw new InvalidOperationException("Workerless project was not staged independently.");
        for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SelectGeographicCorridor(second.FineStrategicEdgeId.Value);
        if (_geographicAssign?.Disabled != false)
            throw new InvalidOperationException("Pending project assignment action unavailable.");
        _geographicAssign.EmitSignal(Button.SignalName.Pressed);
        var afterAssignment = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        if (host.PendingOrderCount != count + 2 + own.Length ||
            own.Any(id => afterAssignment.Single(q => q.Worker == id).Orders.Last().ProjectId != pendingId))
            throw new InvalidOperationException("Pending project did not receive exact ordinary edits.");
        using var repeat = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true,
            Position = map.TargetPoint(second.FineStrategicEdgeId.Value) };
        map._GuiInput(repeat);
        if (host.PendingOrderCount != count + 2 + own.Length || host.StateHash != hash ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), afterAssignment) ||
            host.GetHumanPersistentFunding(_humanCivilization).Count != funding.Length + 2 ||
            _geographicAssign.Disabled != true)
            throw new InvalidOperationException("Repeat pending assignment created duplicate edits or funding.");

        host.SetHumanReady(_humanCivilization);
        var receipt = host.TryCloseTurn() ?? throw new InvalidOperationException("Collective funding turn did not close.");
        var groupEvent = receipt.PersistentFunding.Single(f => f.Investor == _humanCivilization && f.Edge == edge);
        var emptyEvent = receipt.PersistentFunding.Single(f => f.Investor == _humanCivilization && f.Edge == second);
        var edits = receipt.PersistentEdits.Where(e => e.Edit.Issuer == _humanCivilization &&
            e.Edit.OrderKind == FoundationWorkerOrderKind.Build && e.Edit.ProjectId == emptyEvent.ProjectId).ToArray();
        if (!receipt.ReplayMatched || receipt.Hash != host.StateHash ||
            receipt.PersistentFunding.Count(f => f.Investor == _humanCivilization) != 2 ||
            !edits.Select(e => e.Edit.Worker).OrderBy(id => id.Value).SequenceEqual(own) ||
            groupEvent.ProjectId == emptyEvent.ProjectId)
            throw new InvalidOperationException("Collective funding and pending assignment replay failed.");
        GD.Print("GA_NEXT_R2372E5C_FUNDING_PASS group=true frozen_workforce=true cancel=true affordability=true one_fund=true pending_assign=true replay=true");

        // The two real funded projects start with zero work. Compare their
        // committed work against the calendar, then exercise live E refresh
        // until activation if either project needs more than this close.
        var ids = new[] { groupEvent.ProjectId, emptyEvent.ProjectId };
        var progress = ids.ToDictionary(id => id, _ => 0UL);
        void VerifyClose(FoundationTacticalCollectiveReceipt closed)
        {
            if (!closed.ReplayMatched || closed.Hash != host.StateHash || closed.PersistentTimeline is not { } timeline)
                throw new InvalidOperationException("Construction progress requires a replay-matched calendar.");
            foreach (var id in ids)
            {
                var project = host.Snapshot.Constructions.Projects.Single(p => p.Id == id);
                var work = timeline.Slices.Where(s => s.ProjectId == id)
                    .Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro));
                if (project.CompletedWorkMicro != checked(progress[id] + work) ||
                    project.IsActivated != project.IsComplete)
                    throw new InvalidOperationException("Construction delta or activation differs from calendar.");
                progress[id] = project.CompletedWorkMicro;
            }
        }
        VerifyClose(receipt);
        RecordCityWorkerCropEvidence(host, receipt);
        AttachRuntimeState(host.Snapshot);
        RefreshFineTacticalWorkerControls();
        foreach (var id in ids)
        {
            var project = host.Snapshot.Constructions.Projects.Single(p => p.Id == id);
            OnTacticalPhysicalTileClicked(source);
            _cityWindowLayer?.Hide();
            SelectGeographicCorridor(project.Edge.FineStrategicEdgeId.Value);
            var visual = map.ReadInfrastructure(project.Edge.FineStrategicEdgeId.Value);
            if (visual.Pending || visual.Building != !project.IsActivated ||
                (project.IsActivated && !visual.Installed) ||
                (!project.IsActivated && (visual.CompletedWork != project.CompletedWorkMicro ||
                    visual.RequiredWork != project.RequiredWorkMicro ||
                    _worldInfrastructureProgress?.Visible != true ||
                    Math.Abs(_worldInfrastructureProgress.Value - 100d * project.CompletedWorkMicro / project.RequiredWorkMicro) > 0.001d)))
                throw new InvalidOperationException("Corridor and card progress differ from committed project.");
        }
        GD.Print("GA_NEXT_R2372I6_LOGISTICS_PASS calendar_delta=true activated_only_complete=true map_and_card=true");
    }
}
