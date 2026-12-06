using Godot;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private async Task ExerciseSingleMoveBirthContinuity(
        FoundationTacticalHumanAiTurnHost host, PhysicalWorkerRuntimeRecord founder)
    {
        const uint whole = 1_000_000;
        var human = founder.Owner;
        var route = new ulong[] { 178, 253, 255, 257, 184 };
        var destination = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters,
            new StrategicCellId(route[^1]));
        if (founder.TacticalTileId?.FineStrategicCellId.Value != route[0] ||
            host.Snapshot.HumanEfficiency?.AppliesToProduction != true ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R245E_INTEGRATED_AUDIT") != "1")
            throw new InvalidOperationException("R245F requires the signed G18 mixed live-efficiency opening.");

        AppendPersistentOrder(founder.Id, FoundationWorkerOrderKind.Move, destination);
        PhysicalWorkerId? humanChild = null;
        bool importedInTransit = false;
        var expectedRemaining = new ulong[] { 400_000, 800_000, 1_200_000, 200_000, 600_000 };
        var expectedEdges = new[] { 0, 1, 2, 2, 3 };
        for (int cycle = 1; cycle <= 7; cycle++)
        {
            var before = host.Snapshot;
            var opening = before.Workers.Workers.ToDictionary(w => w.Id);
            var beforeHash = host.StateHash;
            var forecast = host.GetHumanProjectedCalendar(human).Where(s => s.Worker == founder.Id).ToArray();
            if (host.StateHash != beforeHash)
                throw new InvalidOperationException("R245F forecast changed canonical state.");
            _automaticBirthReceipt = null;
            EndFineCollectiveTurn();
            var receipt = _automaticBirthReceipt ?? throw new InvalidOperationException("Missing R245F close.");
            var sale = receipt.TemporalEconomicSettlement ?? throw new InvalidOperationException("Missing R245F settlement.");
            var birth = receipt.BirthBatch ?? throw new InvalidOperationException("Missing R245F births.");
            var parents = birth.SelectedParents ?? throw new InvalidOperationException("Missing R245F parents.");
            var slices = receipt.PersistentTimeline?.Slices.ToLookup(s => s.Worker) ??
                throw new InvalidOperationException("Missing R245F calendar.");
            var after = host.Snapshot;
            int humanEdits = receipt.PersistentEdits.Count(e => e.Edit.Issuer == human);
            if (receipt.Turn.Value != (ulong)cycle || !receipt.ReplayMatched || receipt.Hash != host.StateHash ||
                humanEdits != (cycle == 1 ? 1 : 0) || !sale.UsesMixedFreight ||
                !sale.UsedBoundedSafeProgressiveRoutes ||
                sale.GrossSalesScaled != sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled ||
                after.Treasury.LastSettledEconomicCycleOrdinal != (ulong)cycle ||
                !slices.Select(g => g.Key).ToHashSet().SetEquals(opening.Keys) ||
                after.Workers.Workers.Count != opening.Count + birth.Newborns.Count ||
                parents.Count != birth.Newborns.Count)
                throw new InvalidOperationException("R245F close, replay, labor census or settlement mismatch.");

            var food = sale.FoodIntake ?? throw new InvalidOperationException("Missing R245F intake.");
            FoundationProductionQuantumAudit.Evaluate(before, receipt.PersistentTimeline!.Slices,
                host.AgriculturalProduction!, host.MineralProduction!, food, sale.ProducedGoodsMicro);
            foreach (var intervals in slices)
            {
                uint cursor = 0;
                foreach (var slice in intervals.OrderBy(s => s.StartMicro))
                {
                    if (slice.StartMicro != cursor || slice.DurationMicro == 0)
                        throw new InvalidOperationException("R245F calendar overlaps or has gaps.");
                    cursor = checked(cursor + slice.DurationMicro);
                }
                if (cursor != whole)
                    throw new InvalidOperationException("R245F worker did not conserve one labor turn.");
            }

            var founderSlices = slices[founder.Id].OrderBy(s => s.StartMicro).ToArray();
            var queue = after.WorkerOrders.Queues.Single(q => q.Worker == founder.Id);
            var pending = after.EdgeTravels.Pending.SingleOrDefault(p => p.Worker == founder.Id);
            var node = after.Workers.Workers.Single(w => w.Id == founder.Id).TacticalTileId!.Value;
            var local = host.GetLastClosedLocalEconomics(human, node) ??
                throw new InvalidOperationException("Missing R245F local economic close.");
            var output = local.Commodities.Sum(r => (long)r.ProducedMicro);
            var imported = local.Commodities.Sum(r => (long)r.ImportedMicro);
            var exported = local.Commodities.Sum(r => (long)r.ExportedMicro);
            if (cycle <= 5)
            {
                int edge = expectedEdges[cycle - 1];
                if (queue.Orders.Count != 1 || queue.ActiveOrderId != queue.Orders[0].Id ||
                    queue.Orders[0].Kind != FoundationWorkerOrderKind.Move || queue.Orders[0].Destination != destination ||
                    pending is null || pending.Source.FineStrategicCellId.Value != route[edge] ||
                    pending.Destination.FineStrategicCellId.Value != route[edge + 1] ||
                    pending.OriginalDurationMicro != 1_400_000UL || pending.RemainingMicro != expectedRemaining[cycle - 1] ||
                    founderSlices.Any(s => s.Activity != PhysicalWorkerActivity.Traveling) ||
                    forecast.Any(s => s.Activity != PhysicalWorkerActivity.Traveling) ||
                    output != 0 || exported != 0 || birth.Newborns.Any(w => w.Owner == human))
                    throw new InvalidOperationException("R245F founder produced, gave birth, or lost the Move during travel.");
                importedInTransit |= imported > 0;
            }
            else if (cycle == 6)
            {
                var productive = founderSlices.Where(s => s.Activity == PhysicalWorkerActivity.Producing).Single();
                if (pending is not null || queue.Orders.Count != 0 || node != destination ||
                    productive.Node != destination || productive.StartMicro != 600_000U ||
                    productive.DurationMicro != 400_000U ||
                    founderSlices.Where(s => s.StartMicro < productive.StartMicro)
                        .Any(s => s.Activity != PhysicalWorkerActivity.Traveling) || output <= 0)
                    throw new InvalidOperationException("R245F destination residual production mismatch.");
            }
            else if (humanChild is not { } childId || !opening.ContainsKey(childId) ||
                !slices[childId].Any(s => s.Activity == PhysicalWorkerActivity.Producing && s.Node == destination))
                throw new InvalidOperationException("R245F human newborn did not enter the following close at the destination.");

            for (int i = 0; i < birth.Newborns.Count; i++)
            {
                var child = birth.Newborns[i];
                var parent = parents[i];
                if (!opening.TryGetValue(parent, out var origin) || origin.Owner != child.Owner ||
                    child.NatalNode != child.TacticalTileId ||
                    !slices[parent].Any(s => s.Node == child.NatalNode && s.Activity != PhysicalWorkerActivity.Traveling) ||
                    opening.ContainsKey(child.Id) || slices.Contains(child.Id) || food.Any(r => r.Worker == child.Id) ||
                    after.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders.Count != 0 ||
                    after.EdgeTravels.Pending.Any(p => p.Worker == child.Id))
                    throw new InvalidOperationException("R245F birth lacked eligible natal presence or entered its own close.");
                if (child.Owner == human && cycle == 6 && parent == founder.Id && child.NatalNode == destination)
                    humanChild = child.Id;
                GD.Print($"GA_NEXT_R245F_BIRTH cycle={cycle} child={child.Id.Value} parent={parent.Value} natal={child.NatalNode!.Value.FineStrategicCellId.Value}");
            }

            var crossing = pending is null ? "none" :
                $"{pending.Source.FineStrategicCellId.Value}>{pending.Destination.FineStrategicCellId.Value}:{pending.RemainingMicro}";
            var intervalsText = string.Join(",", founderSlices.Select(s =>
                $"{s.Node.FineStrategicCellId.Value}:{s.StartMicro}+{s.DurationMicro}:{s.Activity}"));
            GD.Print($"GA_NEXT_R245F_CLOSE cycle={cycle} founder={founder.Id.Value} move_active={queue.ActiveOrderId.HasValue} crossing={crossing} slices={intervalsText} node_output={output} imports={imported} exports={exported} world_output={sale.ProducedGoodsMicro} replay=true");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (!importedInTransit)
            throw new InvalidOperationException("R245F trajectory did not exercise demand-only freight at a travel node.");
        GD.Print("GA_NEXT_R245F_PASS cycles=7 human_moves=1 labor=true residual=true birth=true mixed=true replay=true");
    }
}
