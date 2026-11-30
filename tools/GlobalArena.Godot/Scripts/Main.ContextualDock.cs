using Godot;

namespace GlobalArena.Godot;

/// <summary>R237.2E.2: independent actor and geographic context slots,
/// backed by the original canonical selection references and controls.</summary>
public partial class Main
{
    private enum ContextualEntity { None, Worker, Connection, City, Terrain }
    private bool _contextConnectionPicker;
    private ContextualEntity _lastContextualEntity;
    private bool _lastActorVisible;
    private bool HasContextActor => _selectedLocalWorkerId.HasValue;
    private Label? _contextEmpty, _contextCityIdentity;
    private Button? _contextConnectionsAction;

    private ContextualEntity ReadContextualEntity()
    {
        if (_hudMapEdge.HasValue || (_contextConnectionPicker && ReadWorldContextNode().HasValue))
            return ContextualEntity.Connection;
        if (_operationalCitySelected && _selectedCartographicSite.HasValue) return ContextualEntity.City;
        if (_operationalSelectedTile.HasValue) return ContextualEntity.Terrain;
        if (_selectedLocalWorkerId.HasValue) return ContextualEntity.Worker;
        return ContextualEntity.None;
    }

    private PanelContainer? ActiveContextualCard(ContextualEntity entity) => entity switch
    {
        ContextualEntity.Worker => _worldUnitCard,
        ContextualEntity.Connection => _worldInfrastructureCard,
        ContextualEntity.City or ContextualEntity.Terrain => _worldTerrainCard,
        _ => null
    };

    private void ComposeContextualDock()
    {
        _contextEmpty = new Label
        {
            Name = "GANextContextEmpty", Text = "No selection",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _contextEmpty.AddThemeColorOverride("font_color", GaGraphiteTokens.SecondaryText);
        _worldLayerStack!.AddChild(_contextEmpty);
        ComposeGeographicTarget();
        RefreshContextualDock();
    }

    private void OpenContextConnections()
    {
        if (_contextEmpty is null || !ReadWorldContextNode().HasValue) return;
        SetHudMoveArmed(false);
        _contextConnectionPicker = true;
        RefreshWorldInfrastructure();
        RefreshContextualDock();
        SetWidgetSectionExpanded("Infrastructure", true);
        RefreshGraphiteFooter();
    }

    private void RefreshContextualDock()
    {
        if (_contextEmpty is null) return;
        var active = ReadContextualEntity();
        var card = ActiveContextualCard(active);
        _worldUnitCard!.Visible = HasContextActor;
        _worldInfrastructureCard!.Visible = card == _worldInfrastructureCard;
        _worldTerrainCard!.Visible = card == _worldTerrainCard;
        _contextEmpty.Visible = active == ContextualEntity.None;
        bool isCity = active == ContextualEntity.City;
        _contextCityIdentity!.Visible = isCity;
        _contextCityIdentity.Text = isCity ? LocalityName(_selectedCartographicSite!.Value) : "";
        _terrainSurface!.Visible = false;
        _contextTerrainTitle!.Visible = !isCity;
        if (isCity && _contextCityIdentity.Text == "City")
        {
            _terrainSurfaceIcon!.Texture = GaEntityArt.Read("city");
            _terrainSurfaceIcon.TooltipText = "City type illustration";
            _terrainSurfaceIcon.Modulate = Colors.White;
        }
        _hudTerrainCity!.Visible = isCity;
        _contextConnectionsAction!.Hide();
        _widgetSections["Terrain"].Header.Hide();
        _widgetSections["Infrastructure"].Header.Hide();
        RefreshGeographicTarget(card);
        RefreshStableOperationalColumn();
        if (_lastContextualEntity != active || _lastActorVisible != HasContextActor)
        {
            _lastContextualEntity = active;
            _lastActorVisible = HasContextActor;
            if (_worldLayerScroll is not null) _worldLayerScroll.ScrollVertical = 0;
        }
    }

    private void AssertRetainedActor(ulong worker)
    {
        if (_selectedLocalWorkerId != worker || _worldUnitCard?.IsVisibleInTree() != true ||
            _contextWorkerTitle?.Text != $"Worker #{worker}" ||
            _worldUnitReadout?.IsVisibleInTree() != true)
            throw new InvalidOperationException($"Independent actor was lost: {worker}.");
    }

    private void AssertContextualSelection(ContextualEntity expected)
    {
        if (_contextEmpty is null || ReadContextualEntity() != expected)
            throw new InvalidOperationException($"Expected contextual {expected}; actual={ReadContextualEntity()}.");
        var active = ActiveContextualCard(expected);
        if (_worldUnitCard!.Visible != HasContextActor)
            throw new InvalidOperationException("Actor slot failed independent visibility.");
        foreach (var card in new[] { _worldInfrastructureCard!, _worldTerrainCard! })
            if (card.Visible != (card == active))
                throw new InvalidOperationException($"Geographic view leaked: {card.Name} expected={expected}");
        var layout = _stableColumn ?? throw new InvalidOperationException("Missing production column.");
        if (layout.Unit.IsNeutral == HasContextActor ||
            layout.Context.IsNeutral != (expected is ContextualEntity.None or ContextualEntity.Worker) ||
            !layout.Unit.IsVisibleInTree() || !layout.Context.IsVisibleInTree() ||
            _contextConnectionsAction?.IsVisibleInTree() != false)
            throw new InvalidOperationException("Permanent slots do not match independent selections.");
        if (_contextEmpty.Visible != (expected == ContextualEntity.None) ||
            _contextCityIdentity?.Visible != (expected == ContextualEntity.City) ||
            _worldPlanetCard?.Visible != true)
            throw new InvalidOperationException($"Contextual empty/city/planet state invalid for {expected}.");
    }
}
