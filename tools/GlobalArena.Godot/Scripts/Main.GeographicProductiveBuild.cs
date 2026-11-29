using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private Button? _geographicProductiveBuild;

    private void ComposeGeographicProductiveBuild()
    {
        _geographicProductiveBuild = new Button { Name = "GANextGeographicProductiveBuild",
            Text = "Build productive", Visible = false };
        _geographicProductiveBuild.Pressed += OpenGeographicProductiveBuild;
        _geographicTarget!.AddChild(_geographicProductiveBuild);
    }

    private bool CanOpenGeographicProductiveBuild()
    {
        var host = _tacticalHost;
        if (!InfrastructureArmed || WorkArmed || HudMoveArmed || _hudMapEdge.HasValue ||
            host?.ProductiveInfrastructureEnabled != true || !_interactiveEconomicPreviewActive ||
            _geographicSource is not { } tile || _tacticalPreview?.LocalSiteMarkerTileIds.Contains(tile) != true ||
            host.ReadyCivilizations.Contains(_humanCivilization)) return false;
        // The host supplies the participant-scoped admission/read model.
        // Do not probe foreign capital or allow funding at a remote empty node.
        var node = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(tile));
        try { return host.GetHumanProductiveCapital(_humanCivilization, node).Count != 0; }
        catch (InvalidOperationException) { return false; }
    }

    private void RefreshGeographicProductiveBuild()
    {
        if (_geographicProductiveBuild is null) return;
        bool eligible = CanOpenGeographicProductiveBuild();
        _geographicProductiveBuild.Visible = eligible;
        _geographicProductiveBuild.Disabled = !eligible;
    }

    private void OpenGeographicProductiveBuild()
    {
        if (!CanOpenGeographicProductiveBuild() || _geographicSource is not { } tile) return;
        var workers = _armedInfrastructureWorkers.ToArray();
        SetInfrastructureArmed(false);
        _selectedCartographicSite = tile;
        OpenSelectedCityWindow();
        if (_cityConnectionSource != tile || _cityProductionTab?.GetParent() is not TabContainer tabs ||
            _productiveActivity is null) return;
        tabs.CurrentTab = _cityProductionTab.GetIndex();
        RefreshCityProduction();
        if (_productivePanel?.IsVisibleInTree() != true) return;
        _productiveSelectedWorkers.Clear();
        foreach (var worker in workers) _productiveSelectedWorkers.Add(worker);
        _productiveNoWorkers?.SetPressedNoSignal(false);
        RefreshProductiveInvestmentControls();
    }
}
