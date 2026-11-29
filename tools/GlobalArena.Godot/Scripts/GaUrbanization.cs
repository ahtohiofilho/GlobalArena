using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

// Pure classification from committed productive history, never pending plans,
// logistics capital, a population estimate or an independent mutable city ledger.
internal static class GaUrbanization
{
    internal const ulong CityThreshold = 1_000_000UL;

    internal static HashSet<ulong> OwnCities(FoundationProductiveInfrastructureRuntimeState ledger, CivilizationId owner)
    {
        var result = new HashSet<ulong>();
        foreach (var group in ledger.Projects.Where(p => p.Investor == owner && p.IsActivated)
            .GroupBy(p => p.Target.Node.FineStrategicCellId.Value))
        {
            ulong remaining = CityThreshold;
            foreach (var project in group)
            {
                if (project.FundedMoneyMicro >= remaining)
                {
                    result.Add(group.Key);
                    break;
                }
                remaining -= project.FundedMoneyMicro;
            }
        }
        return result;
    }
}

public partial class Main
{
    private HashSet<ulong> _ownUrbanCityTiles = new();
    private bool UrbanizationEnabled => LayeredWorldDock && _tacticalHost?.ProductiveInfrastructureEnabled == true;

    private void RefreshUrbanizationProjection()
    {
        // Only the player's own commissioned holdings enter this projection.
        // The host's existing presence-based detailed reads remain unchanged.
        _ownUrbanCityTiles = UrbanizationEnabled
            ? GaUrbanization.OwnCities(_tacticalHost!.Snapshot.ProductiveInfrastructure, _humanCivilization)
            : new HashSet<ulong>();
        _tacticalPreview?.PresentOwnUrbanSites(UrbanizationEnabled ? _ownUrbanCityTiles : null);
    }

    private string LocalityName(ulong tile)
    {
        if (!UrbanizationEnabled) return "City";
        if (_ownUrbanCityTiles.Contains(tile)) return "City";
        return _tacticalHost!.Snapshot.Workers.Workers.Any(w => w.Owner == _humanCivilization &&
            w.TacticalTileId?.FineStrategicCellId.Value == tile) ? "Settlement" :
            _tacticalPreview?.LocalSiteMarkerTileIds.Contains(tile) == true ? "Site" : "Terrain";
    }

    private string LocalityWindowTitle(ulong tile) => LayeredWorldDock
        ? LocalityName(tile).ToUpperInvariant() : $"CITY | NODE {tile}";

    // Detached real ledger: below threshold, pending and completed-but-not-
    // activated capital, cumulative cross-activity investment, foreign title.
    private void ExerciseUrbanizationPolicy(FoundationTacticalHumanAiTurnHost host, PhysicalTacticalTileId site)
    {
        var ledger = FoundationProductiveInfrastructureRuntimeState.CreateEmpty(host.Snapshot.ProductiveInfrastructure.References);
        var target = new FoundationProductiveTarget(site, FoundationProductiveActivity.Agriculture);
        var second = new FoundationProductiveTarget(site, FoundationProductiveActivity.Forestry);
        var third = new FoundationProductiveTarget(site, FoundationProductiveActivity.Mining);
        var foreign = host.Snapshot.Workers.Workers.First(w => w.Owner != _humanCivilization).Owner;
        var tile = site.FineStrategicCellId.Value;
        ledger = ledger.Reserve(target, _humanCivilization, 600_000UL, 1UL).RecordWork(1UL, 1UL).Activate(1UL);
        if (GaUrbanization.OwnCities(ledger, _humanCivilization).Contains(tile))
            throw new InvalidOperationException("Subthreshold capital promoted a city.");
        ledger = ledger.Reserve(third, foreign, 1_000_000UL, 1UL).RecordWork(2UL, 1UL).Activate(2UL);
        if (GaUrbanization.OwnCities(ledger, _humanCivilization).Contains(tile))
            throw new InvalidOperationException("Foreign capital promoted a human city.");
        ledger = ledger.Reserve(second, _humanCivilization, 400_000UL, 1UL).RecordWork(3UL, 1UL);
        if (GaUrbanization.OwnCities(ledger, _humanCivilization).Contains(tile))
            throw new InvalidOperationException("Completed but not activated capital promoted a city.");
        ledger = ledger.Activate(3UL);
        if (!GaUrbanization.OwnCities(ledger, _humanCivilization).Contains(tile))
            throw new InvalidOperationException("Cumulative active capital did not qualify independently of occupancy.");
    }
}
