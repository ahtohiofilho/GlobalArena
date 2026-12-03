using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private FoundationTacticalCollectiveReceipt? _automaticBirthReceipt;

    private async Task ExerciseAutomaticBirthSmoke()
    {
        try
        {
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var host = _tacticalHost ?? throw new InvalidOperationException("Missing automatic birth host.");
            var fine = _r123FineGeography ?? throw new InvalidOperationException("Missing signed geography.");
            var human = _humanCivilization;
            var start = host.Snapshot;
            if (host.PurchasedDemographyEnabled || !host.InstalledInventoryDemandEnabled ||
                !host.DefaultAutomaticBaseEnabled || host.MineralProduction is null ||
                start.Workers.Workers.GroupBy(w => w.Owner).Any(g => g.Count() != 1) ||
                start.Workers.Workers.Any(w => w.BirthWaitTurns != 0UL) ||
                start.Treasury.Accounts.Any(a => !a.CashScaled.IsZero))
                throw new InvalidOperationException("Automatic birth singleton opening mismatch.");
            int[] expectedHumanOpening = { 1, 1, 2, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
            int globalCloses = 0;
            int civilizationCount = start.Civilizations.Civilizations.Count;
            for (int index = 0; index < 29; index++)
            {
                ulong cycle = (ulong)index + 1UL;
                var before = host.Snapshot;
                var beforeHash = host.StateHash;
                var opening = before.Workers.Workers.ToDictionary(w => w.Id);
                if (index < expectedHumanOpening.Length && opening.Values.Count(w => w.Owner == human) != expectedHumanOpening[index])
                    throw new InvalidOperationException("Unexpected human opening population.");
                var forecast = host.GetHumanProjectedCalendar(human);
                if (forecast.Any(s => opening[s.Worker].Owner != human) ||
                    host.StateHash != beforeHash)
                    throw new InvalidOperationException("Private forecast changed authority or leaked another owner.");
                _automaticBirthReceipt = null;
                EndFineCollectiveTurn();
                var receipt = _automaticBirthReceipt ?? throw new InvalidOperationException("Missing automatic close.");
                var timeline = receipt.PersistentTimeline ?? throw new InvalidOperationException("Missing calendar.");
                var sale = receipt.TemporalEconomicSettlement ?? throw new InvalidOperationException("Missing economy.");
                var birth = receipt.BirthBatch ?? throw new InvalidOperationException("Missing post-close birth event, even for zero births.");
                var parents = birth.SelectedParents ?? throw new InvalidOperationException("Missing selected parent evidence.");
                var after = host.Snapshot;
                var newborns = after.Workers.Workers.Where(w => !opening.ContainsKey(w.Id)).ToArray();
                if (!receipt.ReplayMatched || receipt.Hash != host.StateHash || receipt.Turn.Value != cycle ||
                    host.NextTurn.Value != cycle + 1UL || after.Treasury.LastSettledEconomicCycleOrdinal != cycle ||
                    after.PurchasedDemography.IsInitialized ||
                    after.Treasury.Accounts.Any(a => !a.TotalDemographicPurchaseDebitsScaled.IsZero) ||
                    sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled != sale.GrossSalesScaled ||
                    parents.Count != parents.Distinct().Count() || parents.Count != newborns.Length ||
                    !birth.Newborns.SequenceEqual(newborns) ||
                    after.Workers.Workers.Count != opening.Count + newborns.Length)
                    throw new InvalidOperationException("Automatic birth replay/census/accounting mismatch.");
                var landPresence = timeline.Slices.Where(s =>
                {
                    int tile = checked((int)s.Node.FineStrategicCellId.Value - 1);
                    return s.DurationMicro > 0U && s.Activity != PhysicalWorkerActivity.Traveling &&
                        fine.SurfaceAtIndex(tile) == FoundationFineSurfaceKind.Land && fine.CanTraverseOnFoot(tile);
                }).ToLookup(s => s.Worker);
                var eligible = opening.Values.Where(w => w.BirthWaitTurns > 0UL &&
                    landPresence.Contains(w.Id)).Select(w => w.Id).ToHashSet();
                if (parents.Any(id => !eligible.Contains(id)))
                    throw new InvalidOperationException("Selected a zero-weight or physically ineligible parent.");
                if (cycle <= 12UL)
                {
                    foreach (var owner in opening.Values.Select(w => w.Owner).Distinct())
                    {
                        int expected = eligible.Any(id => opening[id].Owner == owner) ? 1 : 0;
                        if (parents.Count(id => opening[id].Owner == owner) != expected)
                            throw new InvalidOperationException("Initial parity pool mismatch.");
                    }
                }
                else
                {
                    globalCloses++;
                    if (parents.Count != Math.Min(civilizationCount, eligible.Count))
                        throw new InvalidOperationException("Global birth budget or exhaustion mismatch.");
                }
                var selected = parents.ToHashSet();
                foreach (var w in after.Workers.Workers.Where(w => opening.ContainsKey(w.Id)))
                    if (w.BirthWaitTurns != (selected.Contains(w.Id) ? 0UL : checked(opening[w.Id].BirthWaitTurns!.Value + 1UL)))
                        throw new InvalidOperationException("Waiting counter did not advance/reset.");
                for (int n = 0; n < parents.Count; n++)
                {
                    var child = birth.Newborns[n];
                    if (child.Owner != opening[parents[n]].Owner || child.BirthWaitTurns != 0UL ||
                        child.NatalNode is null || child.NatalNode != child.TacticalTileId ||
                        !landPresence[parents[n]].Any(s => s.Node == child.NatalNode) ||
                        timeline.Slices.Any(s => s.Worker == child.Id) ||
                        after.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders.Count != 0)
                        throw new InvalidOperationException("Invalid natal location, newborn activity or owner.");
                }
                GD.Print($"GA_NEXT_R239C_CYCLE cycle={cycle} human_opening={opening.Values.Count(w => w.Owner == human)} pool={(cycle <= 12UL ? "owner" : "global")} human_births={newborns.Count(w => w.Owner == human)} total_births={newborns.Length} replay=true");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            if (globalCloses != 17)
                throw new InvalidOperationException("Missing global-pool closes.");
            GD.Print("GA_NEXT_R239D_GLOBAL_PASS cycles=29 parity_closes=12 global_closes=17 zero_weight_skip=true counters=true natal=true purchases=false replay=true");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"GA_NEXT_R239C_AUTOMATIC_FAIL {ex}");
            GetTree().Quit(1);
        }
    }
}
