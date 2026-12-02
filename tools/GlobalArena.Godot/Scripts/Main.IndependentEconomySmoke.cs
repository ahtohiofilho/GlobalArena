using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private FoundationTacticalCollectiveReceipt? _independentEconomyReceipt;

    // Actual balanced singleton profile, without either birth policy.
    private async Task ExerciseIndependentEconomySmoke()
    {
        try
        {
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var host = _tacticalHost ?? throw new InvalidOperationException("Missing independent economy host.");
            var human = _humanCivilization;
            var start = host.Snapshot;
            if (host.PurchasedDemographyEnabled || start.PurchasedDemography.IsInitialized ||
                !host.InstalledInventoryDemandEnabled || !host.DefaultAutomaticBaseEnabled ||
                host.MineralProduction is null || start.WorldBinding?.HasMineralWorldIdentity != true ||
                start.ProductiveInfrastructure.References.Count != 15 ||
                start.Workers.Workers.GroupBy(w => w.Owner).Any(g => g.Count() != 1) ||
                start.Treasury.Accounts.Any(a => !a.CashScaled.IsZero))
                throw new InvalidOperationException("Independent singleton opening mismatch.");
            var fine = _r123FineGeography ?? throw new InvalidOperationException("Missing signed geography.");
            var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(
                host.Session.GeneratedWorld, host.Incidence, fine);
            var projector = new FoundationInventoryDemandProjector(host.Session.GeneratedWorld,
                host.Incidence, fine, signature, FoundationInventoryDemandPolicy.CreateMaturingCandidate());
            var founder = start.Workers.Workers.Single(w => w.Owner == human);
            var ids = start.Workers.Workers.Select(w => w.Id).ToHashSet();
            bool installedObserved = false;
            for (ulong cycle = 1; cycle <= 4; cycle++)
            {
                var before = host.Snapshot;
                var beforeHash = host.StateHash;
                if (cycle == 2)
                    host.QueueHumanProductiveFunding(human,
                        new FoundationProductiveTarget(founder.TacticalTileId!.Value, FoundationProductiveActivity.Agriculture),
                        100_000UL, new[] { new FoundationFundedWorkerInsertion(founder.Id, 0) });
                var forecast = host.GetHumanProjectedCalendar(human);
                if (forecast.Any(s => s.Worker != founder.Id) ||
                    forecast.Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro)) != 1_000_000UL ||
                    host.StateHash != beforeHash)
                    throw new InvalidOperationException("Private calendar not isolated or incomplete.");
                var installed = projector.Project(before);
                if (cycle == 1 && installed.Count != 0)
                    throw new InvalidOperationException("Opening installed demand is not zero.");
                var byKey = installed.ToDictionary(r => (r.Owner, r.Node, r.Commodity), r => r.DemandMicro);
                _independentEconomyReceipt = null;
                EndFineCollectiveTurn();
                var receipt = _independentEconomyReceipt ?? throw new InvalidOperationException("Missing committed close.");
                var timeline = receipt.PersistentTimeline ?? throw new InvalidOperationException("Missing committed calendar.");
                var sale = receipt.TemporalEconomicSettlement ?? throw new InvalidOperationException("Missing economic settlement.");
                var after = host.Snapshot;
                if (!receipt.ReplayMatched || receipt.Hash != host.StateHash || receipt.Turn.Value != cycle ||
                    host.NextTurn.Value != cycle + 1UL || after.WorldBinding != start.WorldBinding ||
                    after.PurchasedDemography.IsInitialized || receipt.BirthBatch is not null ||
                    !ids.SetEquals(after.Workers.Workers.Select(w => w.Id)) ||
                    after.Treasury.Accounts.Any(a => !a.TotalDemographicPurchaseDebitsScaled.IsZero) ||
                    sale.ProducedGoodsMicro == 0UL ||
                    // Physical allocation conservation is enforced by the replayed
                    // FoundationTemporalFinancialReconciler, not a legacy receipt field.
                    sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled != sale.GrossSalesScaled)
                    throw new InvalidOperationException("Independent close/replay or conservation mismatch.");
                if (cycle == 1 && !forecast.SequenceEqual(timeline.Slices.Where(s => s.Worker == founder.Id)))
                    throw new InvalidOperationException("Opening private forecast mismatch.");
                foreach (var node in timeline.Slices.Where(s => s.Worker == founder.Id).GroupBy(s => s.Node))
                {
                    ulong duration = node.Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro));
                    var local = host.GetLastClosedLocalEconomics(human, node.Key) ??
                        throw new InvalidOperationException("Missing own demand read.");
                    if (!local.Commodities.Select(r => r.Commodity.Value).OrderBy(v => v)
                            .SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v)))
                        throw new InvalidOperationException("Market lost an independent commodity.");
                    foreach (var row in local.Commodities)
                    {
                        ulong intensity = row.Commodity.Value <= 2U ? 1_599_984UL :
                            row.Commodity.Value <= 8U ? 999_990UL : 33_333UL;
                        ulong inventory = byKey.GetValueOrDefault((human, node.Key, row.Commodity));
                        ulong expected = checked((ulong)((UInt128)founder.DemandMultiplierMicro * intensity * duration /
                            1_000_000_000_000UL) + inventory);
                        if (row.DemandMicro != expected)
                            throw new InvalidOperationException("Independent worker plus installed demand mismatch.");
                        installedObserved |= inventory > 0UL;
                    }
                }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            if (!installedObserved)
                throw new InvalidOperationException("Funded infrastructure did not contribute observed demand.");
            GD.Print("GA_NEXT_R239B_INDEPENDENT_PASS cycles=4 commodities=20 inventory=true own_calendar=true replay=true purchases=false births=false");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"GA_NEXT_R239B_INDEPENDENT_FAIL {ex}");
            GetTree().Quit(1);
        }
    }
}
