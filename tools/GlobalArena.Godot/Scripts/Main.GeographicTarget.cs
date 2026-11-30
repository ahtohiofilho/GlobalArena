using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private VBoxContainer? _geographicTarget;
    private GaGeographicTarget? _geographicMap;
    private Label? _geographicReadout;
    private ulong? _geographicSource;

    private void ComposeGeographicTarget()
    {
        _hudTerrainSummary!.GetParent().AddChild(CreateGeographicCommandSurface());
    }

    // One native diagram and one set of canonical command handlers.
    // The next delivery can mount this surface in a command window without
    // cloning corridor hit geometry, project state or order logic.
    private VBoxContainer CreateGeographicCommandSurface()
    {
        if (_geographicTarget is not null)
            throw new InvalidOperationException("Geographic command surface already exists.");
        _geographicTarget = new VBoxContainer { Name = "GANextGeographicTarget",
            SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _geographicTarget.AddThemeConstantOverride("separation", 3);
        _geographicReadout = WorldLayerPlaceholder("");
        GaVisualFoundation.StyleHudMetric(_geographicReadout);
        _geographicMap = new GaGeographicTarget();
        _geographicTarget.AddChild(_geographicMap);
        _geographicTarget.AddChild(_geographicReadout);
        // The physical corridor already communicates selection. Keep transient
        // guidance in the existing map tooltip, not a permanent vertical row.
        _geographicReadout.Hide();
        _geographicMap.ReadoutChanged += value =>
        {
            _geographicReadout.Text = value;
            _geographicMap.TooltipText = value;
        };
        _geographicMap.CorridorSelected += OnGeographicCorridorLeftClicked;
        _geographicMap.EmptySelected += ClearGeographicCorridor;
        _geographicMap.TileSelected += SelectGeographicModeTile;
        _geographicMap.CorridorRightClicked += OnGeographicBuildTarget;
        _geographicProject = new Button { Name = "GANextGeographicProject", Text = "Project", Visible = false };
        _geographicProject.Pressed += OpenGeographicProject;
        _geographicTarget.AddChild(_geographicProject);
        ComposeGeographicAssignment();
        ComposeGeographicProductiveBuild();
        ComposeGeographicWork();
        return _geographicTarget;
    }

    private void RefreshGeographicTarget(PanelContainer? card)
    {
        if (_geographicTarget is null || _geographicMap is null) return;
        var host = _tacticalHost;
        var fine = _r123FineGeography;
        var source = _hudMapEdge.HasValue ? _hudMapEdgeSource : ReadWorldContextNode();
        bool explicitTarget = card == _worldInfrastructureCard || card == _worldTerrainCard;
        if (!explicitTarget || host is null || fine is null || !source.HasValue || _tacticalPreview is null)
        {
            _geographicTarget.Hide();
            if (_geographicAssign is not null) _geographicAssign.Hide();
            _geographicSource = null;
            RefreshGeographicProductiveBuild();
            RefreshGeographicWork();
            return;
        }
        if (_stableColumn is null)
        {
            var summary = card == _worldInfrastructureCard ? _hudInfrastructureSummary! : _hudTerrainSummary!;
            var parent = summary.GetParent();
            if (_geographicTarget.GetParent() != parent) _geographicTarget.Reparent(parent, false);
            if (_geographicTarget.GetIndex() > summary.GetIndex())
                parent.MoveChild(_geographicTarget, summary.GetIndex());
        }
        // Production: keep canonical geometry current in invisible parking.
        if (_geographicSource != source)
        {
            var polygons = new Dictionary<ulong, Vector2[]>();
            var id = new StrategicCellId(source.Value);
            var geometry = _tacticalPreview.ReadLocalConnectionGeometry(id, polygons);
            var tile = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, id);
            var links = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, tile);
            Color Surface(ulong n) => fine.SurfaceAtIndex(checked((int)n - 1)) switch
            {
                FoundationFineSurfaceKind.Land => new Color("#819b68"),
                FoundationFineSurfaceKind.OpenWater => new Color("#356783"),
                FoundationFineSurfaceKind.FirmSeaIce => new Color("#c3dce0"),
                _ => new Color("#737b7d")
            };
            var corridors = links.Select(link =>
            {
                var g = geometry.Links[link.Edge.FineStrategicEdgeId.Value];
                var neighbor = link.Neighbor.FineStrategicCellId.Value;
                return new GaGeographicTarget.Corridor(link, g.A, g.B, g.Neighbor, polygons[neighbor], Surface(neighbor));
            }).ToArray();
            _geographicMap.Configure(source.Value, geometry.Boundary, Surface(source.Value), corridors);
            _geographicSource = source;
        }
        RefreshGeographicInfrastructureStates(host);
        _geographicMap.SetTileTargeting(HudMoveArmed);
        _geographicMap.SelectEdge(_hudMapEdge?.FineStrategicEdgeId.Value);
        _geographicProject!.Visible = _hudMapEdge.HasValue && host.PersistentOrdersEnabled && !WorkArmed && !HudMoveArmed;
        _geographicProject.Disabled = host.ReadyCivilizations.Contains(_humanCivilization);
        RefreshGeographicAssignment();
        _geographicTarget.Visible = _stableColumn is null && !UnifiedBuildOpen && !UnifiedWorkOpen;
        RefreshGeographicProductiveBuild();
        RefreshGeographicWork();
    }

    private void OnGeographicCorridorLeftClicked(ulong id)
    {
        if (UnifiedBuildOpen) { ChooseUnifiedBuildCorridor(id); return; }
        if (UnifiedWorkOpen) { ChooseUnifiedWorkCorridor(id); return; }
        SelectGeographicCorridor(id);
        // Preserve targeting modes and the existing right-click Build/Work path.
        if (!HudMoveArmed && !WorkArmed && !InfrastructureArmed && !_quickFundingEdge.HasValue &&
            _hudMapEdge is { } edge && edge.FineStrategicEdgeId.Value == id)
            OnR227MapConnectionRequested(edge);
    }

    private void RefreshGeographicInfrastructureStates(FoundationTacticalHumanAiTurnHost host)
    {
        if (_geographicMap is null) return;
        var pending = host.PersistentOrdersEnabled
            ? host.GetHumanPersistentFunding(_humanCivilization).Select(p => p.Edge).ToHashSet()
            : new HashSet<PhysicalTacticalEdgeId>();
        var building = host.Snapshot.Constructions.Projects.Where(p => !p.IsActivated && p.Investor == _humanCivilization)
            .ToDictionary(p => p.Edge);
        var active = _worldInfrastructureLinks.ToDictionary(l => l.Edge, l => l.InvestedMoneyMicro > 0UL);
        _geographicMap.PresentInfrastructure(_geographicMap.Corridors.ToDictionary(c => c.Link.Edge.FineStrategicEdgeId.Value,
            c =>
            {
                building.TryGetValue(c.Link.Edge, out var project);
                return new GaGeographicTarget.InfrastructureState(active.TryGetValue(c.Link.Edge, out bool installed) && installed,
                    pending.Contains(c.Link.Edge), project is not null, project?.CompletedWorkMicro ?? 0UL,
                    project?.RequiredWorkMicro ?? 0UL);
            }));
    }

    private void SelectGeographicCorridor(ulong id)
    {
        var host = _tacticalHost;
        if (host is null || !_geographicSource.HasValue || HudMoveArmed) return;
        var source = _geographicSource.Value;
        var node = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(source));
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node)
            .SingleOrDefault(l => l.Edge.FineStrategicEdgeId.Value == id);
        if (link is null) return;
        _hudMapEdge = link.Edge;
        _hudMapEdgeSource = source;
        _operationalSelectedTile = source;
        _contextConnectionPicker = false;
        RefreshWorldInfrastructure();
        RefreshContextualDock();
        RefreshGraphiteFooter();
    }

    private void AssertGeographicTarget(FoundationTacticalHumanAiTurnHost host, ulong source, ulong worker)
    {
        var map = _geographicMap!;
        var expected = host.Incidence.FineTopology.Cells[checked((int)source - 1)];
        var actual = map.Corridors.Select(c => c.Link.Neighbor.FineStrategicCellId.Value).OrderBy(n => n);
        if (!map.IsVisibleInTree() || map.Source != source ||
            map.BoundaryCount != expected.AdjacentCellIds.Count ||
            !actual.SequenceEqual(expected.AdjacentCellIds.Select(n => n.Value).OrderBy(n => n)) ||
            map.Selected != _hudMapEdge?.FineStrategicEdgeId.Value ||
            map.Hit(map.CenterPoint).HasValue ||
            !_worldLayerScroll!.IsAncestorOf(map) ||
            _geographicReadout?.IsVisibleInTree() != false)
            throw new InvalidOperationException("Geographic target identity/visibility contract failed.");
        var summary = ReadContextualEntity() == ContextualEntity.Connection ? _hudInfrastructureSummary! : _hudTerrainSummary!;
        if (_geographicTarget!.GetGlobalRect().End.Y > summary.GetGlobalRect().Position.Y + 1f ||
            map.GetGlobalRect().Position.Y < _worldUnitCard!.GetGlobalRect().End.Y - 1f)
            throw new InvalidOperationException("Geographic map overlaps adjacent operational controls.");
        AssertRetainedActor(worker);
    }

    private async Task ExerciseGeographicCorridors(FoundationTacticalHumanAiTurnHost host, ulong worker, ulong water,
        PhysicalTacticalEdgeId restore)
    {
        var hash = host.StateHash;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        var camera = _tacticalPreview!.TacticalCameraState;
        var map = _geographicMap!;
        foreach (int count in new[] { 6, 5 })
        {
            var cell = host.Incidence.FineTopology.Cells.First(c => c.AdjacentCellIds.Count == count);
            OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, cell.Id));
            if (_cityWindowLayer is not null) _cityWindowLayer.Hide();
            for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertGeographicTarget(host, cell.Id.Value, worker);
            foreach (var c in map.Corridors)
            {
                ulong id = c.Link.Edge.FineStrategicEdgeId.Value;
                if (map.Hit(map.TargetPoint(id)) != id || map.Hit(map.InteriorPoint(id, true)) != id)
                    throw new InvalidOperationException($"Corridor hit ambiguity: {id}");
            }
            var chosen = map.Corridors.First();
            ulong edge = chosen.Link.Edge.FineStrategicEdgeId.Value;
            using var motion = new InputEventMouseMotion { Position = map.TargetPoint(edge) };
            map._GuiInput(motion);
            if (map.Hovered != edge || _hudMapEdge.HasValue || host.StateHash != hash)
                throw new InvalidOperationException("Corridor hover changed selection/world.");
            using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
                Position = map.TargetPoint(edge) };
            map._GuiInput(click);
            for (int frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertContextualSelection(ContextualEntity.Connection);
            if (_cityLinkDetail?.IsVisibleInTree() != true || _quickFundingEdge.HasValue)
                throw new InvalidOperationException("Left corridor click did not open canonical Connection.");
            _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
            AssertGeographicTarget(host, cell.Id.Value, worker);
            if (_hudMapEdge != chosen.Link.Edge || SelectedWorldInfrastructure?.Edge != chosen.Link.Edge ||
                _hudMapEdgeSource != cell.Id.Value || host.StateHash != hash ||
                !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(queues) ||
                !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
                throw new InvalidOperationException("Corridor selection resolved wrong edge or created an order.");
        }
        OnTacticalPhysicalTileClicked(new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(water)));
        OnR227MapConnectionRequested(restore);
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        SetWidgetSectionExpanded("Infrastructure", false);
        if (host.StateHash != hash || _tacticalPreview.TacticalCameraState != camera)
            throw new InvalidOperationException("Geographic targeting moved camera or mutated world.");
        GD.Print("GA_NEXT_R2372H5A_CONNECTION_CLICK_PASS canonical=true read_only=true");
        GD.Print("GA_NEXT_R2372E3_CORRIDOR_PASS real_polygons=true hexagon=true pentagon=true hover_read_only=true exact_edge=true retained_actor=true");
    }
}
