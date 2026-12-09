using Godot;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class Main
{
    private FoundationTacticalCollectiveReceipt? _integratedLogisticsReceipt;

    // The same real turn handler as manual E, no imposed routes or worker moves.
    private async Task ExerciseIntegratedLogisticsSmoke()
    {
        try
        {
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var host = _tacticalHost ?? throw new InvalidOperationException("Missing integrated logistics host.");
            if (host.Snapshot.Treasury.HasClosedEconomicCycle)
                throw new InvalidOperationException("R247V requires a fresh opening.");
            for (ulong cycle = 1; cycle <= 2; cycle++)
            {
                _integratedLogisticsReceipt = null;
                EndFineCollectiveTurn();
                var receipt = _integratedLogisticsReceipt ?? throw new InvalidOperationException("Missing integrated close.");
                var sale = receipt.TemporalEconomicSettlement ?? throw new InvalidOperationException("Missing signed sale.");
                var view = host.GetLastClosedEconomicTradeView(_humanCivilization);
                if (receipt.Turn.Value != cycle || host.NextTurn.Value != cycle + 1 ||
                    host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != cycle ||
                    receipt.Hash != host.StateHash || !receipt.ReplayMatched ||
                    receipt.Hash.FormatVersion != CanonicalWorldStateHasher.ProgressiveNaturalCostsFormatVersion ||
                    sale.UniversalConsolidation is not { VirginPenaltyMicro: 250_000U, RelaxationDenominator: 2U, SeaLearningCargoMicro: 500_000UL } ||
                    !sale.ProceduralRiverNavigation || !sale.ProgressiveNaturalCosts ||
                    sale.GrossSalesScaled != sale.PhysicalFreightScaled + sale.TotalCivilizationCreditsScaled ||
                    !sale.UsesMixedFreight || host.Snapshot.Treasury.LastSettledCargoUnitCode != sale.CargoUnitCode ||
                    view.EconomicCycleOrdinal != cycle ||
                    view.PublishedHash != receipt.Hash || view.MixedSegments is null)
                    throw new InvalidOperationException("R247V integrated close/replay/publication mismatch.");
                GD.Print($"GA_NEXT_R247V_CLOSE cycle={cycle} hash_v=47 replay=true publication=true goods={sale.ProducedGoodsMicro} participant_segments={view.MixedSegments.Count}");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            GD.Print("GA_NEXT_R247V_SMOKE_PASS closes=2 hash_v=47 replay=true");
            GetTree().Quit(0);
        }
        catch (Exception e)
        {
            GD.PrintErr($"GA_NEXT_R247V_SMOKE_FAIL {e}");
            GetTree().Quit(1);
        }
    }
}
