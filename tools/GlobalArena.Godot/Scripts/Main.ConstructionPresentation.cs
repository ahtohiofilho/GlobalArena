using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class Main
{
    // View-only copy of positive work intervals from the last replay-matched
    // calendar, scoped to own workers. Project namespaces are kept distinct.
    private readonly Dictionary<(bool Productive, ulong Project, PhysicalWorkerId Worker), ulong> _closedConstructionWork = new();

    private bool HasCurrentConstructionEvidence(FoundationTacticalHumanAiTurnHost host) =>
        ReferenceEquals(_cityWorkerCropHost, host) && _cityWorkerCropTurn == host.NextTurn.Value;

    private string DescribeOwnConstruction(FoundationTacticalHumanAiTurnHost host, ulong id, bool productive,
        IReadOnlyList<FoundationWorkerOrderQueue>? projected = null)
    {
        var kind = productive ? FoundationWorkerOrderKind.BuildProductive : FoundationWorkerOrderKind.Build;
        bool Assigned(FoundationWorkerOrderQueue q) => q.Orders.Any(o => o.Kind == kind && o.ProjectId == id);
        bool Head(FoundationWorkerOrderQueue q) => q.Orders.FirstOrDefault() is { } o && o.Kind == kind && o.ProjectId == id;
        var committed = host.Snapshot.WorkerOrders.Queues.Where(q => q.Owner == _humanCivilization && Assigned(q)).ToArray();
        var plans = (projected ?? host.GetHumanPersistentQueues(_humanCivilization)).Where(Assigned).ToArray();
        bool staged = plans.Any(q => !committed.Any(c => c.Worker == q.Worker)) ||
            committed.Any(q => !plans.Any(c => c.Worker == q.Worker));
        if (committed.Length == 0) return plans.Length == 0 ? "Awaiting workforce" : "Assignment scheduled (E)";
        bool known = HasCurrentConstructionEvidence(host);
        ulong work = known ? _closedConstructionWork.Where(p => p.Key.Productive == productive && p.Key.Project == id)
            .Aggregate(0UL, (sum, p) => checked(sum + p.Value)) : 0UL;
        bool traveling = committed.Where(Head).Any(q => host.Snapshot.EdgeTravels.Pending.Any(t => t.Worker == q.Worker) ||
            host.Snapshot.Workers.Workers.Any(w => w.Id == q.Worker && w.Activity == PhysicalWorkerActivity.Traveling));
        string phase = work > 0 ? $"Work last turn: {GaDisplayNumbers.PhysicalMicro(work)}" :
            traveling ? "Workforce en route" :
            !committed.Any(Head) ? "Waiting for earlier orders" :
            known ? "No work last turn" : "Workforce scheduled";
        return phase + (staged ? " | Assignment change pending (E)" : "");
    }

    private string? ReadCommittedWorkerBuildActivity(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerRuntimeRecord worker)
    {
        if (!host.PersistentOrdersEnabled || worker.Owner != _humanCivilization) return null;
        var q = host.Snapshot.WorkerOrders.Queues.SingleOrDefault(q => q.Worker == worker.Id);
        var order = q?.Orders.FirstOrDefault(o => o.Id == q.ActiveOrderId);
        if (order?.ProjectId is not { } id || order.Kind is not (FoundationWorkerOrderKind.Build or FoundationWorkerOrderKind.BuildProductive))
            return null;
        return HasCurrentConstructionEvidence(host) &&
            _closedConstructionWork.GetValueOrDefault((order.Kind == FoundationWorkerOrderKind.BuildProductive, id, worker.Id)) > 0
            ? "Build · Worked last turn" : "Build · Waiting";
    }
}
