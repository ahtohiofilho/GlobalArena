using System;
using System.Linq;
using Godot;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    // No new agronomy, forecast, market calculation or access scope. Natural
    // full-effort output is the exact same reading used by the scheduler.
    private static string CropNaturalOutput(FoundationTacticalHumanAiTurnHost host, PhysicalTacticalTileId node, CropId crop)
    {
        ulong micro = host.AgriculturalProduction!.Resolve(node, crop).WholeTurnOutput;
        return micro == 0UL ? "0 (unsuitable)" : GaDisplayNumbers.PhysicalMicro(micro);
    }

    private static string CropWorkLabel(FoundationTacticalHumanAiTurnHost host, PhysicalTacticalTileId node, CropId crop) =>
        $"Grow {crop} | {CropNaturalOutput(host, node, crop)}";

    private static string CropPotentialSummary(FoundationTacticalHumanAiTurnHost host, PhysicalTacticalTileId node) =>
        "Natural output / worker-turn (before infrastructure)\n" +
        string.Join("  ·  ", CropCatalog.All.Select(c => $"{c.Id} {CropNaturalOutput(host, node, c.Id)}"));

    private string? CommittedCropIdleReason(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerRuntimeRecord worker)
    {
        if (worker.Owner != _humanCivilization || !host.PersistentOrdersEnabled ||
            host.AgriculturalProduction is null || worker.TacticalTileId is not { } node ||
            worker.Activity != PhysicalWorkerActivity.Other ||
            worker.Occupation != PhysicalWorkerOccupation.Unassigned ||
            host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == worker.Id) ||
            host.Snapshot.EdgeTravels.NavalVoyages?.Any(v => v.Worker == worker.Id) == true) return null;
        var q = host.Snapshot.WorkerOrders.Queues.SingleOrDefault(q => q.Worker == worker.Id);
        if (q is null || q.Orders.Count != 0 || q.BaseActivity?.Mode != FoundationWorkerBaseMode.Manual ||
            q.BaseActivity.Crop is not { } crop) return null;
        return host.AgriculturalProduction.Resolve(node, (CropId)crop).WholeTurnOutput == 0UL
            ? "Idle: unsuitable crop" : null;
    }

    // QA-only witness; never expose arbitrary tile data through player UI.
    private void LogCropDiagnosticWitness(FoundationTacticalHumanAiTurnHost host, PhysicalTacticalTileId node)
    {
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        var geo = _r123FineGeography!;
        GD.Print($"GA_NEXT_R2372H3_CROP_WITNESS tile={node.FineStrategicCellId.Value} " +
            $"fine={node.FineGoldbergParameters} surface={geo.SurfaceAtIndex(index)} " +
            $"temperature_raw={geo.FineTemperatureRaw[index]} moisture_raw={geo.FineMoistureRaw[index]} " +
            string.Join(" ", CropCatalog.All.Select(c => $"{c.Id}={host.AgriculturalProduction!.Resolve(node, c.Id).WholeTurnOutput}")));
    }

    private void ExerciseCropExecutionEvidence(FoundationTacticalHumanAiTurnHost host, PhysicalWorkerId worker,
        PhysicalTacticalTileId node, CropId crop)
    {
        var expected = host.AgriculturalProduction!.Resolve(node, crop);
        for (int turn = 0; turn < 2; turn++)
        {
            var ordinal = host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal;
            EndFineCollectiveTurn();
            var person = host.Snapshot.Workers.Workers.Single(w => w.Id == worker);
            var queue = host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker);
            if (host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != ordinal + 1UL ||
                queue.BaseActivity?.Crop != (byte)crop || queue.Orders.Count != 0 || person.TacticalTileId != node)
                throw new InvalidOperationException("Crop preference did not persist through collective close.");
            if (expected.WholeTurnOutput == 0UL)
            {
                if (person.Activity != PhysicalWorkerActivity.Other || CommittedCropIdleReason(host, person) is null)
                    throw new InvalidOperationException("Unsuitable crop should retain preference without production.");
            }
            else
            {
                var read = host.GetLastClosedLocalEconomics(_humanCivilization, node);
                if (person.Activity != PhysicalWorkerActivity.Producing ||
                    CityWorkerClosedCrop(host, person) != crop.ToString() ||
                    read is null || !read.Commodities.Any(c => c.Commodity == expected.Commodity && c.ProducedMicro > 0UL))
                    throw new InvalidOperationException("Suitable manual crop failed to produce in a closed cycle.");
            }
        }
        GD.Print($"GA_NEXT_R2372H3_CROP_EXECUTION crop={crop} potential_micro={expected.WholeTurnOutput} persisted_two_closes=true");
    }
}
