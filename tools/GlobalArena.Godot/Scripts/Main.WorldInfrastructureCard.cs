using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

/// <summary>Infrastructure is an actual incident physical edge, not an
/// invented tile building. Funding and construction commands stay in the
/// existing connection dialog. Staged own funding is not active capital.</summary>
public partial class Main
{
    private Label? _worldInfrastructureContext, _worldInfrastructureDetail;
    private OptionButton? _worldInfrastructureSelector;
    private Button? _worldInfrastructureManage;
    private ProgressBar? _worldInfrastructureProgress;
    private ulong? _worldInfrastructureNode, _worldDiagramNode;
    private PhysicalTacticalEdgeId? _hudMapEdge;
    private ulong? _hudMapEdgeSource;
    private GaLocalConnectionDiagram? _worldInfrastructureDiagram;
    private VBoxContainer? _worldInfrastructureMetrics;
    private Label? _worldCapitalValue, _worldFreightValue, _worldFundingValue, _worldBuildValue;
    private HBoxContainer? _worldFundingMetric, _worldBuildMetric;
    private IReadOnlyList<FoundationLocalConnection> _worldInfrastructureLinks = Array.Empty<FoundationLocalConnection>();

    private ulong? ReadWorldContextNode()
    {
        if (_operationalCitySelected && _selectedCartographicSite.HasValue)
            return _selectedCartographicSite.Value;
        if (_operationalSelectedTile.HasValue) return _operationalSelectedTile.Value;
        return _tacticalHost?.Snapshot.Workers.Workers.FirstOrDefault(w =>
            w.Owner == _humanCivilization && w.Id.Value == _selectedLocalWorkerId)
            ?.TacticalTileId?.FineStrategicCellId.Value;
    }

    private void CreateWorldInfrastructureReadout(VBoxContainer body)
    {
        _worldInfrastructureContext = WorldLayerPlaceholder("");
        body.AddChild(_worldInfrastructureContext);
        _worldInfrastructureContext.Visible = false;
        _worldInfrastructureSelector = new OptionButton { Name = "GANextInfrastructureConnection",
            FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddChild(_worldInfrastructureSelector);
        _worldInfrastructureSelector.Visible = false;
        _worldInfrastructureSelector.TooltipText = "Choose an incident connection to manage. You can also Ctrl+click an edge on the map.";
        _worldInfrastructureSelector.ItemSelected += index =>
        {
            if (!_worldInfrastructureNode.HasValue || index < 0 || index >= _worldInfrastructureLinks.Count) return;
            _hudMapEdge = _worldInfrastructureLinks[(int)index].Edge;
            _hudMapEdgeSource = _worldInfrastructureNode;
            RefreshWorldInfrastructureDetail();
            RefreshContextualDock();
            RefreshGraphiteFooter();
        };
        _worldInfrastructureDetail = WorldLayerPlaceholder("");
        body.AddChild(_worldInfrastructureDetail);
        _worldInfrastructureDetail.Visible = false;
        var widgets = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddChild(widgets);
        _worldInfrastructureDiagram = new GaLocalConnectionDiagram { Name = "GANextHudConnectionDiagram" };
        _worldInfrastructureDiagram.UseCompactLayout();
        widgets.AddChild(_worldInfrastructureDiagram);
        _worldInfrastructureMetrics = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        widgets.AddChild(_worldInfrastructureMetrics);
        _worldInfrastructureMetrics.AddChild(GaHudWidgets.MetricRow("capital", "", "Active capital", out var capital));
        _worldCapitalValue = capital;
        _worldInfrastructureMetrics.AddChild(GaHudWidgets.MetricRow("freight", "", "Current freight per cargo", out var freight));
        _worldFreightValue = freight;
        _worldFundingMetric = GaHudWidgets.MetricRow("pending", "", "Pending own funding (E to submit)", out var funding);
        _worldFundingValue = funding;
        _worldFundingMetric.Visible = false;
        _worldInfrastructureMetrics.AddChild(_worldFundingMetric);
        _worldBuildMetric = GaHudWidgets.MetricRow("build", "", "Own committed construction progress", out var build);
        _worldBuildValue = build;
        _worldBuildMetric.Visible = false;
        _worldInfrastructureMetrics.AddChild(_worldBuildMetric);
        _worldInfrastructureProgress = new ProgressBar { MinValue = 0, MaxValue = 100,
            Step = 0, ShowPercentage = false, Visible = false };
        _worldInfrastructureMetrics.AddChild(_worldInfrastructureProgress);
        _worldInfrastructureManage = new Button { Name = "GANextInfrastructureManage", Text = "Manage connection" };
        _worldInfrastructureManage.Pressed += OpenWorldInfrastructureConnection;
        _worldInfrastructureMetrics.AddChild(_worldInfrastructureManage);
        RefreshWorldInfrastructure();
    }

    private FoundationLocalConnection? SelectedWorldInfrastructure =>
        _worldInfrastructureSelector is { Selected: >= 0 } selector &&
        selector.Selected < _worldInfrastructureLinks.Count
            ? _worldInfrastructureLinks[selector.Selected] : null;

    private void RefreshWorldInfrastructure()
    {
        if (_worldInfrastructureSelector is not { } selector || _worldInfrastructureContext is null) return;
        var host = _tacticalHost;
        var source = _hudMapEdge.HasValue ? _hudMapEdgeSource : ReadWorldContextNode();
        var oldEdge = _hudMapEdge;
        _worldInfrastructureNode = source;
        _worldInfrastructureLinks = host is not null && source.HasValue
            ? FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence,
                new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(source.Value)))
            : Array.Empty<FoundationLocalConnection>();
        selector.Clear();
        int selected = -1;
        for (int i = 0; i < _worldInfrastructureLinks.Count; i++)
        {
            var link = _worldInfrastructureLinks[i];
            selector.AddItem(LayeredWorldDock ? $"Connection {i + 1}" : $"To node {link.Neighbor.FineStrategicCellId.Value}");
            if (oldEdge.HasValue && link.Edge == oldEdge.Value) selected = i;
        }
        selector.Disabled = _worldInfrastructureLinks.Count == 0;
        selector.Visible = _worldInfrastructureLinks.Count > 0;
        selector.Select(selected);
        int improved = _worldInfrastructureLinks.Count(l => l.InvestedMoneyMicro > 0UL);
        _worldInfrastructureContext.Text = source.HasValue
            ? (LayeredWorldDock ? "" : $"Node {source.Value} | ") + $"{_worldInfrastructureLinks.Count} connections\nImproved: {improved}"
            : "Select a tile or worker.";
        RefreshWorldInfrastructureDiagram(source);
        RefreshWorldInfrastructureDetail();
    }

    private void RefreshWorldInfrastructureDiagram(ulong? source)
    {
        var diagram = _worldInfrastructureDiagram;
        if (diagram is null) return;
        diagram.Visible = source.HasValue && _worldInfrastructureLinks.Count > 0 && _tacticalPreview is not null;
        if (!diagram.Visible) { _worldDiagramNode = null; return; }
        if (_worldDiagramNode != source)
        {
            var geometry = _tacticalPreview!.ReadLocalConnectionGeometry(new StrategicCellId(source!.Value));
            diagram.Configure(geometry.Boundary, geometry.Links, _worldInfrastructureLinks, link =>
            {
                // Read-only context diagram; primary selection is on the map.
                RefreshWorldInfrastructureDetail();
            });
            foreach (var edgeId in diagram.EdgeIds)
                diagram.EdgeButton(edgeId).Disabled = true;
            _worldDiagramNode = source;
        }
    }

    private void RefreshWorldInfrastructureDetail()
    {
        if (_worldInfrastructureDetail is null || _worldInfrastructureProgress is null ||
            _worldInfrastructureManage is null) return;
        _worldInfrastructureProgress.Visible = false;
        _worldInfrastructureProgress.Value = 0;
        var host = _tacticalHost;
        var link = SelectedWorldInfrastructure;
        _worldInfrastructureManage.Disabled = host is null || _worldInfrastructureLinks.Count == 0;
        _worldInfrastructureManage.TooltipText = link is null
            ? "Choose a connection for construction or improvement"
            : "Open Connection: construction, improvement and workforce";
        if (_hudInfrastructureKind is not null) _hudInfrastructureKind.Text = _worldInfrastructureLinks.Count > 0
            ? "Choose connection" : "No connection";
        if (_worldInfrastructureMetrics is not null) _worldInfrastructureMetrics.Visible = host is not null && link is not null;
        if (_hudInfrastructurePicture is not null)
        {
            _hudInfrastructurePicture.Texture = GaHudWidgets.Picture("connection");
            _hudInfrastructurePicture.Modulate = GaVisualFoundation.Muted;
        }
        _worldInfrastructureDiagram?.SelectEdge(link?.Edge.FineStrategicEdgeId.Value);
        if (_worldCapitalValue is not null) _worldCapitalValue.Text = "—";
        if (_worldFreightValue is not null) _worldFreightValue.Text = "—";
        if (_worldFundingMetric is not null) _worldFundingMetric.Visible = false;
        if (_worldBuildMetric is not null) _worldBuildMetric.Visible = false;
        if (host is null || link is null)
        {
            _worldInfrastructureDetail.Text = "No connection selected.";
            return;
        }
        string kind = "Connection";
        if (_r123FineGeography is { } fine && _worldInfrastructureNode is { } source)
        {
            kind = fine.CrossingAtIndices(checked((int)source - 1),
                checked((int)link.Neighbor.FineStrategicCellId.Value - 1)) switch
            {
                FoundationFineTransportCrossingKind.Ground => "Land connection",
                FoundationFineTransportCrossingKind.Port => "Coastal connection",
                FoundationFineTransportCrossingKind.OpenSea => "Sea connection",
                FoundationFineTransportCrossingKind.BlockedIceSeaBoundary => "Blocked ice–sea boundary",
                _ => "Connection"
            };
        }
        var pending = host.GetHumanPersistentFunding(_humanCivilization).SingleOrDefault(p => p.Edge == link.Edge);
        var project = host.Snapshot.Constructions.Projects.LastOrDefault(p =>
            p.Edge == link.Edge && !p.IsActivated && p.Investor == _humanCivilization);
        string status = link.InvestedMoneyMicro > 0UL ? "Active infrastructure" : "No active improvement";
        string detail = $"{kind} | {status}\nCapital: {GaDisplayNumbers.MoneyMicro(link.InvestedMoneyMicro)}\n" +
            $"Freight: {GaDisplayNumbers.MoneyMicro(link.UnitPhysicalFreightMicro)}/cargo";
        if (pending is not null)
            detail += $"\nPending funding: {GaDisplayNumbers.MoneyMicro(pending.MoneyMicro)} | E to submit";
        if (project is not null)
        {
            detail += $"\n{(project.IsComplete ? "Awaiting activation" : host.PersistentOrdersEnabled ? DescribeOwnConstruction(host, project.Id, false) : "Construction project")} | Funded: {GaDisplayNumbers.MoneyMicro(project.FundedMoneyMicro)}\n" +
                $"Work: {GaDisplayNumbers.PhysicalMicro(project.CompletedWorkMicro)} / {GaDisplayNumbers.PhysicalMicro(project.RequiredWorkMicro)}";
            _worldInfrastructureProgress.Visible = true;
            _worldInfrastructureProgress.Value = 100.0 * project.CompletedWorkMicro / project.RequiredWorkMicro;
        }
        _worldInfrastructureDetail.Text = detail;
        if (_hudInfrastructureKind is not null) _hudInfrastructureKind.Text = kind switch
        {
            "Land connection" => "Land connection",
            "Coastal connection" => "Coastal connection",
            "Sea connection" => "Sea connection",
            "Blocked ice–sea boundary" => "Blocked connection",
            _ => "Connection"
        };
        if (_hudInfrastructurePicture is not null)
            _hudInfrastructurePicture.Texture = GaEntityArt.Connection(kind);
        if (_hudInfrastructurePicture is not null) _hudInfrastructurePicture.Modulate = Colors.White;
        if (_hudInfrastructureSummary is not null) _hudInfrastructureSummary.TooltipText = detail;
        _worldInfrastructureManage.TooltipText = (LayeredWorldDock ? "Manage connection" : $"Manage connection to node {link.Neighbor.FineStrategicCellId.Value}") + $"\n{detail}";
        _worldCapitalValue!.Text = GaDisplayNumbers.MoneyMicro(link.InvestedMoneyMicro);
        _worldFreightValue!.Text = GaDisplayNumbers.MoneyMicro(link.UnitPhysicalFreightMicro);
        _worldFundingMetric!.Visible = pending is not null;
        _worldFundingValue!.Text = pending is null ? "" : GaDisplayNumbers.MoneyMicro(pending.MoneyMicro);
        _worldFundingMetric.TooltipText = pending is null ? "Scheduled funding" : detail;
        _worldBuildMetric!.Visible = project is not null;
        _worldBuildValue!.Text = project is null ? "" : FormattableString.Invariant($"{_worldInfrastructureProgress.Value:0.#}%");
        _worldInfrastructureProgress.TooltipText = detail;
    }

    private void OpenWorldInfrastructureConnection()
    {
        if (SelectedWorldInfrastructure is { } link)
            OnR227MapConnectionRequested(link.Edge);
        else if (_worldInfrastructureLinks.Count > 0)
        {
            SetWidgetSectionExpanded("Infrastructure", true);
            _worldInfrastructureSelector?.GrabFocus();
        }
    }

    private void ExerciseWorldInfrastructure(FoundationTacticalHumanAiTurnHost host, PhysicalTacticalTileId node, bool fund)
    {
        var hash = host.StateHash;
        var source = node.FineStrategicCellId.Value;
        OnTacticalPhysicalTileClicked(node);
        if (_cityWindowLayer is not null) _cityWindowLayer.Hide();
        _hudMapEdge = null;
        OpenContextConnections();
        AssertContextualSelection(ContextualEntity.Connection);
        var expected = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node);
        if (_worldInfrastructureNode != source || !_worldInfrastructureLinks.SequenceEqual(expected) ||
            _worldInfrastructureSelector?.ItemCount != expected.Count ||
            _worldInfrastructureContext?.Text.Contains(LayeredWorldDock ? $"{expected.Count} connections" : $"Node {source} | {expected.Count} connections") != true)
            throw new InvalidOperationException("Infrastructure does not reflect selected physical node.");
        var selector = _worldInfrastructureSelector!;
        var manage = _worldInfrastructureManage ?? throw new InvalidOperationException("Infrastructure manage missing.");
        int index = expected.ToList().FindIndex(l => host.Snapshot.Transport.Edges.Any(p =>
            p.Edge == l.Edge && p.NaturalConstructionCostMoneyMicro is > 0UL &&
            p.CargoMicroAtReferenceLoad != ulong.MaxValue &&
            p.OwnershipKind != PhysicalTransportOwnershipKind.UnownedInfrastructure &&
            (p.OwnershipKind != PhysicalTransportOwnershipKind.Owned || p.InfrastructureOwner == _humanCivilization)));
        if (index < 0) throw new InvalidOperationException("Smoke requires a financeable incident connection.");
        var link = expected[index];
        var diagram = _worldInfrastructureDiagram ?? throw new InvalidOperationException("Missing HUD edge diagram.");
        if (!diagram.IsVisibleInTree() || !diagram.EdgeIds.OrderBy(x => x).SequenceEqual(expected.Select(x => x.Edge.FineStrategicEdgeId.Value).OrderBy(x => x)) ||
            !selector.IsVisibleInTree() || _worldInfrastructureDetail?.IsVisibleInTree() == true)
            throw new InvalidOperationException("Infrastructure widget did not replace text selector with canonical diagram.");
        var edgeButton = diagram.EdgeButton(link.Edge.FineStrategicEdgeId.Value);
        if (!edgeButton.Disabled) throw new InvalidOperationException("Dock edge must not be a primary selector.");
        // The visible selector is navigation only; no funding or movement.
        if (manage.Disabled || selector.Selected != -1)
            throw new InvalidOperationException("Unselected node must allow opening the connection picker.");
        SetWidgetSectionExpanded("Infrastructure", false);
        manage.EmitSignal(Button.SignalName.Pressed);
        if (!selector.IsVisibleInTree() || _cityLinkDetail?.IsVisibleInTree() == true)
            throw new InvalidOperationException("Infrastructure action did not reveal connection picker.");
        selector.Select(index);
        selector.EmitSignal(OptionButton.SignalName.ItemSelected, (long)index);
        if (SelectedWorldInfrastructure?.Edge != link.Edge || host.StateHash != hash)
            throw new InvalidOperationException("Picker selected wrong connection or mutated world.");
        manage.EmitSignal(Button.SignalName.Pressed);
        if (_cityLinkDetail?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Picker did not open Connection.");
        // Keep the direct map callback path covered as well.
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        OnR227MapConnectionRequested(link.Edge);
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        if (SelectedWorldInfrastructure?.Edge != link.Edge ||
            _worldCapitalValue?.Text != GaDisplayNumbers.MoneyMicro(link.InvestedMoneyMicro) ||
            _worldFreightValue?.Text != GaDisplayNumbers.MoneyMicro(link.UnitPhysicalFreightMicro))
            throw new InvalidOperationException("HUD edge selection or metric binding failed.");
        if (_worldInfrastructureDetail?.Text.Contains($"Capital: {GaDisplayNumbers.MoneyMicro(link.InvestedMoneyMicro)}") != true ||
            _worldInfrastructureDetail.Text.Contains($"Freight: {GaDisplayNumbers.MoneyMicro(link.UnitPhysicalFreightMicro)}/cargo") != true)
            throw new InvalidOperationException("Infrastructure capital or freight differs from canonical link.");
        manage.EmitSignal(Button.SignalName.Pressed);
        if (_cityLinkDetail?.IsVisibleInTree() != true || !_cityConnectionSource.HasValue ||
            !_connectionDestination.HasValue || ResolveConnectionEdge(_cityConnectionSource.Value, _connectionDestination.Value) != link.Edge ||
            host.StateHash != hash)
            throw new InvalidOperationException("Infrastructure did not open the canonical connection dialog.");
        if (fund)
        {
            var inputQueues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
            var inputFunding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
            var camera = _tacticalPreview!.TacticalCameraState;
            int pendingBeforeInput = host.PendingOrderCount;
            GaMoneyInput.ExerciseEditor(_connectionAmount!, RefreshConnectionInvestmentControls);
            if (_cityLinkDetail?.IsVisibleInTree() != true ||
                _civilizationWindowLayer?.Visible == true || _planetWindow?.Visible == true ||
                host.StateHash != hash || host.PendingOrderCount != pendingBeforeInput ||
                _tacticalPreview.TacticalCameraState != camera ||
                !host.GetHumanPersistentQueues(_humanCivilization).SequenceEqual(inputQueues) ||
                !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(inputFunding))
                throw new InvalidOperationException("Ordinary Connection editor leaked a game shortcut.");
            GD.Print("GA_NEXT_R2372I5_CONNECTION_INPUT_PASS native_keys=true exact_decimal=true shortcuts_isolated=true malformed_bulk_zero=true");
            _connectionAmount!.Text = "0.10";
            RefreshConnectionInvestmentControls();
            if (_connectionInvest?.Disabled != false) throw new InvalidOperationException("Smoke funding unavailable after close.");
            _connectionInvest.EmitSignal(Button.SignalName.Pressed);
            if (!host.GetHumanPersistentFunding(_humanCivilization).Any(p => p.Edge == link.Edge && p.MoneyMicro == 100_000UL) ||
                _worldInfrastructureDetail?.Text.Contains("Pending funding: $0.10 | E to submit") != true ||
                _worldFundingMetric?.Visible != true || _worldFundingValue?.Text != "$0.10" ||
                _worldCapitalValue?.Text != GaDisplayNumbers.MoneyMicro(link.InvestedMoneyMicro) ||
                _worldInfrastructureProgress?.Visible == true || host.StateHash != hash)
                throw new InvalidOperationException("Staged funding was not displayed privately or became active.");
            if (_connectionCancel?.Disabled != false) throw new InvalidOperationException("Funding cancellation unavailable.");
            _connectionCancel.EmitSignal(Button.SignalName.Pressed);
            if (host.GetHumanPersistentFunding(_humanCivilization).Any(p => p.Edge == link.Edge) ||
                _worldInfrastructureDetail?.Text.Contains("Pending funding:") != false ||
                _worldFundingMetric?.Visible != false || host.StateHash != hash)
                throw new InvalidOperationException("Cancelled funding remained in Infrastructure.");
        }
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        SetWidgetSectionExpanded("Infrastructure", false);
        if (_cityWindowLayer?.Visible == true || host.StateHash != hash)
            throw new InvalidOperationException("Infrastructure dialog close changed world or failed to return to map.");
    }
}
