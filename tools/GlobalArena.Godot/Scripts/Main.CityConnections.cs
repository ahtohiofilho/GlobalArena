using Godot;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

/// <summary>
/// R180 presentation-only city window. Tabs enumerate the selected physical
/// node and its immediate links, never synthetic long-distance trade routes.
/// </summary>
public partial class Main
{
    private Control? _cityWindowLayer;
    private GaFloatingWindow? _cityWindowPanel;
    private bool _cityWindowPositioned;
    private ulong? _cityConnectionSource;
    private Label? _cityWindowTitle;
    private Label? _cityOverview;
    private VBoxContainer? _cityLinksList;
    private GaLocalConnectionDiagram? _cityConnectionDiagram;
    private PanelContainer? _cityLinkDetail;
    private Label? _cityLinkDetailText, _connectionHeading;
    private Button? _connectionInvest;
    private LineEdit? _connectionAmount;
    private HBoxContainer? _connectionMoneySteps;
    private Label? _connectionProjection;
    private GaConnectionCapitalComparison? _connectionCapitalComparison;
    private Button? _connectionCancel;
    private Label? _connectionFeedback;
    private VBoxContainer? _connectionFunding;
    private Container? _persistentFundingWorkers;
    private Label? _fundingWorkforceHeading;
    private readonly Dictionary<PhysicalTacticalEdgeId, HashSet<PhysicalWorkerId>> _fundingSelections = new();
    private Label? _constructionWorkforceTitle;
    private ulong? _connectionDestination;
    private bool _r227DirectConnection;
    private Button? _r227CloseConnection;
    private VBoxContainer? _constructionSection;
    private Label? _constructionStatus;
    private ProgressBar? _constructionProgress;
    private Container? _constructionWorkers;

    private void CreateCityWindow()
    {
        var overlay = new Control
        {
            Name = "GANextCityWindowLayer",
            ZIndex = FloatingUiLayer,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(overlay);
        _cityWindowLayer = overlay;

        var panel = new GaFloatingWindow
        {
            Name = "GANextCityWindow",
            Size = new Vector2(575f, 450f),
            MinimumFloatingSize = new Vector2(440f, 300f),
            MouseFilter = MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", GaVisualFoundation.WindowSurface());
        overlay.AddChild(panel);
        _cityWindowPanel = panel;
        overlay.Resized += () =>
        {
            if (overlay.Visible && _cityWindowPositioned) panel.ClampIntoParent();
        };
        var column = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddChild(column);

        var header = new HBoxContainer();
        column.AddChild(header);
        _cityWindowTitle = new Label
        {
            Name = "GANextCityDragHandle",
            Text = "CITY | Select a node",
            TooltipText = "Drag to move city window",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        header.AddChild(_cityWindowTitle);
        panel.AttachTitleBar(_cityWindowTitle);
        var close = new Button { Text = "CLOSE" };
        close.Pressed += () => overlay.Visible = false;
        header.AddChild(close);

        var tabs = new TabContainer
        {
            Name = "GANextCityTabs",
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        column.AddChild(tabs);
        // Every city tab must bound its contents independently. In particular,
        // an autowrapping Overview label measured before the first layout can
        // otherwise inflate the floating panel's minimum height.
        var overview = new ScrollContainer { Name = "Overview",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto };
        tabs.AddChild(overview);
        _cityOverview = new Label
        {
            Text = "Select a physical node on the map.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Top,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkBegin
        };
        overview.AddChild(_cityOverview);

        var links = new ScrollContainer { Name = "Connections" };
        tabs.AddChild(links);
        _cityLinksList = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        var connectionColumn = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        links.AddChild(connectionColumn);
        connectionColumn.AddChild(new Label { Text = "Select a connection" });
        _cityConnectionDiagram = new GaLocalConnectionDiagram { Visible = false };
        connectionColumn.AddChild(_cityConnectionDiagram);
        _cityTradeStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        connectionColumn.AddChild(_cityTradeStatus);
        connectionColumn.AddChild(_cityLinksList);
        CreateCityProductionTab(tabs);
        CreateCityWorkersTab(tabs);

        var gripRow = new HBoxContainer();
        column.AddChild(gripRow);
        gripRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var grip = new Button
        {
            Name = "GANextCityResizeGrip",
            Text = "◢",
            TooltipText = "Drag to resize city window",
            CustomMinimumSize = new Vector2(30f, 25f)
        };
        gripRow.AddChild(grip);
        panel.AttachResizeGrip(grip);

        // The compact connection detail keeps its independent centered layout.
        // The non-container overlay must not override the floating city's bounds.
        var detailCenter = new CenterContainer { Name = "GANextConnectionCenter",
            MouseFilter = MouseFilterEnum.Ignore };
        overlay.AddChild(detailCenter);
        detailCenter.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _cityLinkDetail = new PanelContainer
        {
            Name = "GANextConnectionDetail",
            Visible = false,
            CustomMinimumSize = new Vector2(440f, 410f),
            MouseFilter = MouseFilterEnum.Stop
        };
        _cityLinkDetail.AddThemeStyleboxOverride("panel", GaVisualFoundation.WindowSurface());
        detailCenter.AddChild(_cityLinkDetail);
        var details = new VBoxContainer();
        _cityLinkDetail.AddChild(details);
        var detailsHeader = new HBoxContainer();
        details.AddChild(detailsHeader);
        _connectionHeading = new Label
        {
            Text = "CONNECTION",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        detailsHeader.AddChild(_connectionHeading);
        var hideDetails = _r227CloseConnection = new Button { Text = "BACK TO CITY" };
        hideDetails.Pressed += CloseConnectionDetail;
        detailsHeader.AddChild(hideDetails);
        // A bounded scroll viewport prevents a large workforce from growing
        // the window beyond its normal footprint. Header stays accessible.
        var connectionScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            ClipContents = true
        };
        details.AddChild(connectionScroll);
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        connectionScroll.AddChild(body);
        _cityLinkDetailText = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };

        _connectionTradeDetail = new Label { Name = "GANextConnectionTradeDetail", AutowrapMode = TextServer.AutowrapMode.WordSmart };

        _connectionFunding = new VBoxContainer();
        _connectionCapitalComparison = new GaConnectionCapitalComparison();
        body.AddChild(_connectionCapitalComparison);
        body.AddChild(_connectionFunding);
        _connectionFunding.AddChild(new Label { Text = "BUILD / IMPROVE TRANSPORT" });
        _connectionFunding.AddChild(GaHudWidgets.MetricRow("capital", "Investment amount ($)", "Incremental investment", out _));
        _connectionAmount = new LineEdit { Text = "0.10" };
        GaMoneyInput.BindEditor(_connectionAmount, RefreshConnectionInvestmentControls);
        _connectionFunding.AddChild(_connectionAmount);
        _connectionMoneySteps = GaMoneyInput.CreateSteps(_connectionAmount, RefreshConnectionInvestmentControls);
        _connectionFunding.AddChild(_connectionMoneySteps);
        ComposeQuickFundingControls(_connectionFunding);
        _connectionProjection = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        body.AddChild(_connectionProjection);
        _connectionInvest = new Button
        {
            Text = "QUEUE INVESTMENT",
            Disabled = true
        };
        _connectionInvest.Pressed += () => ChangeConnectionInvestment(false);
        _fundingWorkforceHeading = new Label { Text = "WORKFORCE", Visible = false };
        _connectionFunding.AddChild(_fundingWorkforceHeading);
        _persistentFundingWorkers = CreateWorkforceSlots("GANextFundingWorkers");
        _persistentFundingWorkers.Hide();
        _connectionFunding.AddChild(_persistentFundingWorkers);

        _connectionCancel = new Button { Text = "CANCEL PENDING INVESTMENT", Disabled = true };
        _connectionCancel.Pressed += () => ChangeConnectionInvestment(true);

        _connectionFeedback = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };

        _constructionSection = new VBoxContainer { Name = "GANextConstruction", Visible = false };
        body.AddChild(_constructionSection);
        _constructionSection.AddChild(new Label { Text = "CONSTRUCTION" });
        _constructionStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _constructionSection.AddChild(_constructionStatus);
        _constructionProgress = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = true };
        if (LayeredWorldDock) _constructionProgress.CustomMinimumSize = new Vector2(0, 18);
        _constructionSection.AddChild(_constructionProgress);
        _constructionWorkforceTitle = new Label { Text = "WORKFORCE" };
        _constructionSection.AddChild(_constructionWorkforceTitle);
        _constructionWorkers = CreateWorkforceSlots("GANextConstructionWorkers");
        _constructionSection.AddChild(_constructionWorkers);
        body.AddChild(new HSeparator());
        body.AddChild(_cityLinkDetailText);
        body.AddChild(_connectionTradeDetail);
        // Keep command and rejection feedback outside the scroll viewport.
        // Long readouts and growing workforces cannot hide the funding action.
        var actions = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        details.AddChild(actions);
        _connectionInvest.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _connectionCancel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        actions.AddChild(_connectionInvest);
        actions.AddChild(_connectionCancel);
        details.AddChild(_connectionFeedback);
    }

    private void OpenSelectedCityWindow()
    {
        _productiveNoWorkers?.SetPressedNoSignal(false);
        if (_cityWindowLayer is null || _cityOverview is null ||
            _cityLinksList is null || _cityWindowTitle is null ||
            _cityLinkDetail is null) return;

        foreach (Node old in _cityLinksList.GetChildren())
        {
            _cityLinksList.RemoveChild(old);
            old.QueueFree();
        }
        _cityTradeButtons.Clear();
        if (_cityTradeStatus is not null) _cityTradeStatus.Text = "Select a city on the map.";
        CloseConnectionDetail();
        if (_cityConnectionDiagram is not null) _cityConnectionDiagram.Visible = false;
        _cityConnectionSource = null;
        // Main management windows are mutually exclusive.
        if (_civilizationWindowLayer is not null)
            _civilizationWindowLayer.Visible = false;
        _cityWindowLayer.Visible = true;
        if (_cityWindowPanel is { } floating)
        {
            if (!_cityWindowPositioned)
            {
                // The node was created hidden, before its children received
                // their final layout. Reset any transient auto-grown size
                // only on the first open, never after user resizing.
                floating.Size = new Vector2(575f, 450f);
                floating.Position = (_cityWindowLayer.Size - floating.Size) * 0.5f;
                _cityWindowPositioned = true;
            }
            floating.ClampIntoParent();
        }

        var host = _tacticalHost;
        var selected = _selectedCartographicSite;
        if (host is null || selected is null ||
            _tacticalPreview?.IsCartographicSiteMode != true ||
            !_tacticalPreview.LocalSiteMarkerTileIds.Contains(selected.Value))
        {
            _cityWindowTitle.Text = "CITY | Select a settlement";
            _cityOverview.Text = "Select a city on the map.";
            RefreshCityProduction();
            RefreshCityWorkers();
            _cityLinksList.AddChild(new Label
            {
                Text = "Local connections appear after selecting a city."
            });
            return;
        }

        var node = new PhysicalTacticalTileId(
            host.Incidence.Refinement.FineParameters,
            new StrategicCellId(selected.Value));
        var rows = FoundationLocalConnectionsProjector.Read(
            host.Snapshot, host.Incidence, node);
        _cityConnectionSource = selected.Value;
        RefreshCityProduction();
        RefreshCityWorkers();
        if (_cityConnectionDiagram is not null && _tacticalPreview is not null)
        {
            var geometry = _tacticalPreview.ReadLocalConnectionGeometry(node.FineStrategicCellId);
            _cityConnectionDiagram.Configure(geometry.Boundary, geometry.Links, rows, link =>
            {
                // Resolve fresh canonical values, not the old display snapshot.
                var current = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node)
                    .Single(r => r.Edge == link.Edge);
                ShowCityConnectionDetail(current);
            });
            _cityConnectionDiagram.Visible = true;
        }
        _cityWindowTitle.Text = LocalityWindowTitle(selected.Value);
        RefreshCityOverview();
        foreach (var link in rows)
        {
            var edge = link.Edge;
            var button = new Button { Alignment = HorizontalAlignment.Left };
            button.Pressed += () =>
            {
                var current = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node)
                    .Single(r => r.Edge == edge);
                ShowCityConnectionDetail(current);
            };
            _cityTradeButtons.Add(edge, button);
            _cityLinksList.AddChild(button);
        }
        RefreshCityConnectionTrade();
    }

    private void RefreshCityOverview()
    {
        if (_cityOverview is null || _cityWindowLayer?.Visible != true || _cityWindowPanel?.Visible != true) return;
        var host = _tacticalHost;
        if (host is null || _cityConnectionSource is not { } source)
        {
            _cityOverview.Text = "Select a city on the map.";
            return;
        }
        var node = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters, new StrategicCellId(source));
        if (_cityWindowTitle is not null) _cityWindowTitle.Text = LocalityWindowTitle(source);
        string terrain = "Unavailable";
        if (_r123FineGeography is { } fine && source > 0UL && source <= (ulong)fine.FineElevationRaw.Count)
            terrain = fine.SurfaceAtIndex(checked((int)source - 1)) switch
            {
                FoundationFineSurfaceKind.Land => "Land",
                FoundationFineSurfaceKind.OpenWater => "Open water",
                FoundationFineSurfaceKind.FirmSeaIce => "Firm sea ice",
                _ => "Unknown surface"
            };
        var own = host.Snapshot.Workers.Workers.Where(w => w.Owner == _humanCivilization &&
            w.TacticalTileId == node && !host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == w.Id) &&
            host.Snapshot.EdgeTravels.NavalVoyages?.Any(v => v.Worker == w.Id) != true)
            .OrderBy(w => w.Id.Value).ToArray();
        var links = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, node);
        _cityOverview.Text = (LayeredWorldDock ? "" : $"Node {source} | ") + $"Terrain: {terrain}\n{links.Count} direct connections\n\nOwn workers at site: {own.Length}";
        if (own.Length > 0)
            _cityOverview.Text += "\n" + string.Join("\n", own.Take(6).Select(w =>
                $"Worker #{w.Id.Value} | {DescribeCommittedCityWorkerActivity(host, w)}"));
        if (own.Length > 6) _cityOverview.Text += $"\n+ {own.Length - 6} more | See Workers tab";
    }

    private void CloseConnectionDetail()
    {
        bool wasQuick = _quickFundingEdge.HasValue;
        ResetQuickFunding();
        if (_r227DirectConnection && _cityWindowLayer is not null) _cityWindowLayer.Visible = false;
        _r227DirectConnection = false;
        if (_r227CloseConnection is not null) _r227CloseConnection.Text = "BACK TO CITY";
        _connectionDestination = null;
        if (_cityLinkDetail is not null) _cityLinkDetail.Visible = false;
        if (_cityWindowPanel is not null) _cityWindowPanel.Visible = true;
        RefreshCityProduction();
        RefreshCityWorkers();
        RefreshCityConnectionTrade();
        if (wasQuick)
        {
            RefreshInfrastructureArming();
            RefreshGeographicAssignment();
        }
    }

    private void OnR227MapConnectionRequested(PhysicalTacticalEdgeId id)
    {
        var host = _tacticalHost;
        if (host is null || !CompactOperationalDock || _cityWindowLayer is null ||
            _tacticalPreview?.IsCartographicSiteMode != true) return;
        if (!host.Snapshot.Transport.Edges.Any(e => e.Edge == id)) return;
        var edge = host.Incidence.FineTopology.Edges.Single(e => e.Id == id.FineStrategicEdgeId);
        var source = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters,
            edge.IncidentCellIds.OrderBy(c => c.Value).First());
        if (LayeredWorldDock)
        {
            SetHudMoveArmed(false);
            _hudMapEdge = id;
            _contextConnectionPicker = false;
            var context = ReadWorldContextNode();
            _hudMapEdgeSource = context.HasValue && edge.IncidentCellIds.Any(x => x.Value == context.Value)
                ? context : source.FineStrategicCellId.Value;
            source = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters,
                new StrategicCellId(_hudMapEdgeSource.Value));
            // The edge's canonical incident endpoint becomes the target tile,
            // without replacing the selected actor.
            _operationalSelectedTile = _hudMapEdgeSource;
            _operationalCitySelected = _tacticalPreview.LocalSiteMarkerTileIds.Contains(_hudMapEdgeSource.Value);
            _selectedCartographicSite = _operationalCitySelected ? _hudMapEdgeSource : null;
            RefreshWorldInfrastructure();
            RefreshWorldTerrain();
            RefreshContextualDock();
            RefreshGraphiteFooter();
        }
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, source)
            .Single(r => r.Edge == id);
        CloseConnectionDetail();
        if (_civilizationWindowLayer is not null) _civilizationWindowLayer.Visible = false;
        _cityConnectionSource = source.FineStrategicCellId.Value;
        _r227DirectConnection = true;
        if (_r227CloseConnection is not null) _r227CloseConnection.Text = "CLOSE";
        _cityWindowLayer.Visible = true;
        ShowCityConnectionDetail(link);
    }

    private void ShowCityConnectionDetail(FoundationLocalConnection link)
    {
        if (_cityLinkDetail is null || _cityLinkDetailText is null ||
            _cityWindowPanel is null || !_cityConnectionSource.HasValue)
            return;
        _connectionDestination = link.Neighbor.FineStrategicCellId.Value;
        if (_connectionHeading is not null) _connectionHeading.Text = LayeredWorldDock ? "CONNECTION" : $"CONNECTION | {_cityConnectionSource.Value} - {_connectionDestination.Value}";
        _cityWindowPanel.Visible = false;
        _cityLinkDetail.Visible = true;
        _cityLinkDetailText.Text =
            (LayeredWorldDock ? "" : $"From node: {_cityConnectionSource.Value}\nTo node: {link.Neighbor.FineStrategicCellId.Value}\n") +
            $"Current freight: {FormatMoneyMicroForDisplay(link.UnitPhysicalFreightMicro)}/cargo\n" +
            $"External tariff: {FormatMoneyMicroForDisplay(link.ExternalTariffMicro)}/cargo\n" +
            $"Owner: {(link.InfrastructureOwner.HasValue
                ? link.InfrastructureOwner.Value.Value.ToString()
                : "Unowned")}\n" +
            $"Active capital: {FormatMoneyMicroForDisplay(link.InvestedMoneyMicro)}\n" +
            ReadConnectionWorkforce(_cityConnectionSource.Value,
                link.Neighbor.FineStrategicCellId.Value) + "\n" +
            ReadConnectionInvestment(_cityConnectionSource.Value,
                link.Neighbor.FineStrategicCellId.Value);
        RefreshConnectionTradeDetail(link);
        RefreshConnectionInvestmentControls();
    }

    private PhysicalTacticalEdgeId ResolveConnectionEdge(ulong source, ulong destination)
    {
        var host = _tacticalHost ?? throw new InvalidOperationException("Host unavailable.");
        var edge = host.Incidence.FineTopology.Edges.Single(e =>
            e.IncidentCellIds.Any(c => c.Value == source) &&
            e.IncidentCellIds.Any(c => c.Value == destination));
        return new PhysicalTacticalEdgeId(host.Incidence.Refinement.FineParameters, edge.Id);
    }

    private bool TryReadConnectionAmount(out ulong micro) =>
        GaMoneyInput.TryRead(_connectionAmount?.Text, out micro) && micro > 0UL;

    private void RefreshConnectionInvestmentControls()
    {
        if (_connectionInvest is null || _connectionCancel is null || _connectionFeedback is null)
            return;
        _connectionInvest.Disabled = _connectionCancel.Disabled = true;
        if (_connectionProjection is not null) _connectionProjection.Text = "Projection unavailable.";
        _connectionCapitalComparison?.Hide();
        var host = _tacticalHost;
        if (!_interactiveEconomicPreviewActive || host is null ||
            !_cityConnectionSource.HasValue || !_connectionDestination.HasValue)
        {
            SetFundingFeedback(_connectionFeedback, "Investment commands unavailable in this preview.");
            return;
        }
        var id = ResolveConnectionEdge(_cityConnectionSource.Value, _connectionDestination.Value);
        var plans = host.PersistentOrdersEnabled
            ? host.GetHumanPersistentFunding(_humanCivilization).Select(p => new FoundationMonetaryInfrastructureCommand(p.Id, p.Issuer, p.Edge, p.MoneyMicro)).ToArray()
            : host.GetHumanMonetaryInvestments(_humanCivilization).ToArray();
        var pendingPlan = plans.SingleOrDefault(p => p.Edge == id);
        bool pending = pendingPlan is not null;
        bool construction = host.Snapshot.Constructions.IsInitialized;
        var project = host.Snapshot.Constructions.Projects.LastOrDefault(p => p.Edge == id && !p.IsActivated);
        _connectionInvest.Text = construction ? "QUEUE CONSTRUCTION" : "QUEUE INVESTMENT";
        _connectionCancel.Text = construction ? "CANCEL PENDING FUNDING" : "CANCEL PENDING INVESTMENT";
        bool ready = host.ReadyCivilizations.Contains(_humanCivilization);
        var physical = host.Snapshot.Transport.Edges.Single(e => e.Edge == id);
        bool financeable = physical.NaturalConstructionCostMoneyMicro is > 0UL &&
            physical.CargoMicroAtReferenceLoad != ulong.MaxValue &&
            physical.OwnershipKind != PhysicalTransportOwnershipKind.UnownedInfrastructure &&
            (physical.OwnershipKind != PhysicalTransportOwnershipKind.Owned ||
                physical.InfrastructureOwner == _humanCivilization);
        var reserved = plans.Aggregate(System.Numerics.BigInteger.Zero,
            (sum, p) => sum + GlobalArenaMoneyScale.FromMoneyMicro(p.MoneyMicro));
        if (host.ProductiveInfrastructureEnabled)
            reserved += host.GetHumanPendingProductiveFunding(_humanCivilization).Aggregate(System.Numerics.BigInteger.Zero,
                (sum, p) => sum + GlobalArenaMoneyScale.FromMoneyMicro(p.MoneyMicro));
        var available = host.Snapshot.Treasury.Get(_humanCivilization).CashScaled - reserved;
        bool valid = TryReadConnectionAmount(out var amount);
        var projectedAmount = project?.FundedMoneyMicro ?? pendingPlan?.MoneyMicro ?? amount;
        bool withinRange = projectedAmount <= ulong.MaxValue - physical.CommittedInvestmentMoneyMicro.GetValueOrDefault();
        bool affordable = valid && available >= GlobalArenaMoneyScale.FromMoneyMicro(amount);
        if (LayeredWorldDock && _connectionCapitalComparison is not null)
        {
            ulong existing = physical.CommittedInvestmentMoneyMicro.GetValueOrDefault();
            ulong addition = financeable && withinRange && (project is not null || pending || valid) &&
                (project is null || project.Investor == _humanCivilization) ? projectedAmount : 0UL;
            _connectionCapitalComparison.Present(existing, addition, project is not null ? "Funded" : pending ? "Scheduled" : "Planned");
            _connectionCapitalComparison.Show();
        }
        if (_connectionFunding is not null) _connectionFunding.Visible = project is null;
        if (_connectionAmount is not null && pendingPlan is not null && construction)
        {
            // The authoritative reservation, not a stale value from another edge.
            _connectionAmount.Text = GaDisplayNumbers.ExactMoneyInput(pendingPlan.MoneyMicro);
        }
        if (_connectionAmount is not null) _connectionAmount.Editable = !ready && !pending && project is null;
        GaMoneyInput.RefreshSteps(_connectionMoneySteps, _connectionAmount);
        if (_connectionProjection is not null && financeable && (project is not null || pending || valid) && withinRange)
        {
            var before = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(physical);
            var after = FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(physical, projectedAmount);
            _connectionProjection.Text =
                $"Projected freight: {FormatMoneyMicroForDisplay(after)}/cargo\n" +
                $"Reduction: {FormatMoneyMicroForDisplay(before - after)} | {(construction ? "Next cycle after completion." : "After settlement.")}";
        }
        _connectionInvest.Disabled = ready || pending || project is not null || !financeable || !affordable || !withinRange;
        _connectionCancel.Disabled = ready || !pending;
        _connectionCancel.Visible = project is null && (!construction || pending);
        _connectionInvest.Visible = project is null && (!construction || !pending);
        SetFundingFeedback(_connectionFeedback, ready ? "Turn already submitted." :
            project is not null ? (project.Investor == _humanCivilization ? "Assign workers for this turn." : "Project funded by another civilization.") :
            pending ? "Funding pending. Press E to commit the turn." :
            !financeable ? "This connection cannot be financed by your civilization." :
            !valid ? "Enter a positive amount with at most six decimal places." :
            !withinRange ? "Capital exceeds the canonical money range." :
            !affordable ? "Insufficient unreserved treasury cash." :
            "Select workforce and queue construction. Cash is debited on turn settlement.");
        RefreshPersistentFundingWorkers(id, ready, pending, project is null && financeable);
        if (host.PersistentOrdersEnabled && project is not null && project.Investor == _humanCivilization)
            SetFundingFeedback(_connectionFeedback, "Assign or remove persistent construction orders.");
        RefreshConstructionSection(id, ready);
        RefreshQuickFundingPresentation(id, pending, project is not null);
    }

    private void RefreshConstructionSection(PhysicalTacticalEdgeId id, bool ready)
    {
        var host = _tacticalHost;
        if (_constructionSection is null || _constructionStatus is null || _constructionProgress is null || _constructionWorkers is null || host is null) return;
        foreach (Node child in _constructionWorkers.GetChildren()) { _constructionWorkers.RemoveChild(child); child.QueueFree(); }
        var project = host.Snapshot.Constructions.Projects.LastOrDefault(p => p.Edge == id && !p.IsActivated);
        _constructionSection.Visible = host.Snapshot.Constructions.IsInitialized && project is not null;
        _constructionProgress.Value = 0;
        _constructionStatus.Text = "";
        if (project is null || !_constructionSection.Visible) return;
        _constructionProgress.Value = 100.0 * project.CompletedWorkMicro / project.RequiredWorkMicro;
        _constructionStatus.Text =
            $"Project #{project.Id} | {(project.IsComplete ? "Awaiting activation" : "Under construction")}\nFunded capital: {FormatMoneyMicroForDisplay(project.FundedMoneyMicro)}\nWork: {FormatPhysicalMicroForDisplay(project.CompletedWorkMicro)} / {FormatPhysicalMicroForDisplay(project.RequiredWorkMicro)}";
        bool showWorkers = !project.IsComplete && project.Investor == _humanCivilization;
        if (_constructionWorkforceTitle is not null) _constructionWorkforceTitle.Visible = showWorkers;
        _constructionWorkers.Visible = showWorkers;
        if (!showWorkers) return;
        if (host.PersistentOrdersEnabled)
        {
            RefreshPersistentConstructionWorkers(project, ready);
            return;
        }
        var plans = host.GetHumanConstructionOrders(_humanCivilization);
        var otherOrders = host.GetHumanOrders(_humanCivilization);
        var edge = host.Incidence.FineTopology.Edges.Single(e => e.Id == id.FineStrategicEdgeId);
        var fine = _r123FineGeography;
        if (fine is null) return;
        var kind = fine.CrossingAtIndices((int)edge.IncidentCellIds[0].Value - 1, (int)edge.IncidentCellIds[1].Value - 1);
        foreach (var worker in host.Snapshot.Workers.Workers.Where(w => w.Owner == _humanCivilization && w.TacticalTileId.HasValue && edge.IncidentCellIds.Contains(w.TacticalTileId.Value.FineStrategicCellId)))
        {
            var plan = plans.SingleOrDefault(p => p.Worker == worker.Id);
            bool assigned = plan?.ProjectId == project.Id;
            bool eligible = worker.Activity == PhysicalWorkerActivity.Other && worker.Occupation == PhysicalWorkerOccupation.Unassigned &&
                !host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == worker.Id) && !otherOrders.Any(o => o.WorkerId == worker.Id) &&
                (kind == FoundationFineTransportCrossingKind.Ground || (kind == FoundationFineTransportCrossingKind.Port && fine.FineElevationRaw[(int)worker.TacticalTileId!.Value.FineStrategicCellId.Value - 1] > fine.SeaLevelRaw));
            var button = new Button { Text = $"Worker #{worker.Id.Value} | {(assigned ? "Cancel assignment" : eligible && plan is null ? "Assign" : "Unavailable")}", Disabled = ready || (!assigned && (!eligible || plan is not null)) };
            var workerId = worker.Id;
            button.Pressed += () => { try { if (assigned) host.CancelHumanConstructionWork(_humanCivilization, workerId); else host.QueueHumanConstructionWork(_humanCivilization, workerId, project.Id); RefreshOpenConnectionInvestment(); } catch (Exception ex) { if (_connectionFeedback is not null) SetFundingFeedback(_connectionFeedback, "Command rejected: " + ex.Message); } };
            _constructionWorkers.AddChild(button);
        }
        if (_constructionWorkers.GetChildCount() == 0) _constructionWorkers.AddChild(new Label { Text = "No local workers." });
    }

    private void ChangeConnectionInvestment(bool cancel)
    {
        var host = _tacticalHost;
        if (host is null || !_interactiveEconomicPreviewActive ||
            !_cityConnectionSource.HasValue || !_connectionDestination.HasValue ||
            _cityLinkDetail?.IsVisibleInTree() != true) return;
        if (cancel ? _connectionCancel?.Disabled != false : _connectionInvest?.Disabled != false)
            return;
        var source = _cityConnectionSource.Value;
        var destination = _connectionDestination.Value;
        var id = ResolveConnectionEdge(source, destination);
        bool quick = _quickFundingEdge.HasValue;
        if (quick && !cancel && !QuickFundingWorkforceValid(id)) return;
        try
        {
            if (cancel)
            {
                if (!(host.PersistentOrdersEnabled ? host.CancelHumanPersistentFunding(_humanCivilization, id) : host.CancelHumanMonetaryInvestment(_humanCivilization, id)))
                    throw new InvalidOperationException("No pending investment on this connection.");
                _r144QueuedCapital.Remove(id);
            }
            else
            {
                var edge = host.Snapshot.Transport.Edges.Single(e => e.Edge == id);
                var freight = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(edge);
                var cargo = host.GetLastClosedEconomicTradeView(_humanCivilization).UsedEdges
                    .FirstOrDefault(e => e.Edge == id)?.TotalCargoMicro ?? 0UL;
                if (!TryReadConnectionAmount(out var amount)) return;
                if (host.PersistentOrdersEnabled)
                {
                    var queues = host.GetHumanPersistentQueues(_humanCivilization);
                    var selected = _fundingSelections.GetValueOrDefault(id) ?? new HashSet<PhysicalWorkerId>();
                    var insertions = queues.Where(q => selected.Contains(q.Worker))
                        .OrderBy(q => q.Worker.Value)
                        .Select(q => new FoundationFundedWorkerInsertion(q.Worker, q.Orders.Count)).ToArray();
                    if (quick && !insertions.Select(i => i.Worker).SequenceEqual(_quickFundingWorkers))
                        throw new InvalidOperationException("Captured workforce changed; no funding staged.");
                    host.QueueHumanFundedConstruction(_humanCivilization, id, amount, insertions);
                    _fundingSelections.Remove(id);
                }
                else host.QueueHumanMonetaryInvestment(_humanCivilization, id, amount);
                if (!host.Snapshot.Constructions.IsInitialized) _r144QueuedCapital[id] = (freight, cargo, amount);
            }
            _portQaLastSettledAudit = null;
            RefreshPortInvestmentQaControls();
            RefreshOpenConnectionInvestment();
            RefreshWorldInfrastructure();
            if (quick && !cancel) CloseConnectionDetail();
        }
        catch (Exception ex)
        {
            RefreshConnectionInvestmentControls();
            if (_connectionFeedback is not null)
                SetFundingFeedback(_connectionFeedback, "Command rejected: " + ex.Message);
        }
    }

    private void RefreshPersistentFundingWorkers(PhysicalTacticalEdgeId edge, bool ready, bool pending, bool available)
    {
        if (_persistentFundingWorkers is null || _tacticalHost is not { } host) return;
        _persistentFundingWorkers.Visible = host.PersistentOrdersEnabled && available;
        foreach (Node child in _persistentFundingWorkers.GetChildren())
        { _persistentFundingWorkers.RemoveChild(child); child.QueueFree(); }
        if (_fundingWorkforceHeading is not null) _fundingWorkforceHeading.Visible = _persistentFundingWorkers.Visible;
        if (!_persistentFundingWorkers.Visible) return;
        if (!LayeredWorldDock)
            _persistentFundingWorkers.AddChild(new Label { Text = "Workers may travel to the site when their build order becomes active.", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        var endpoints = host.Incidence.FineTopology.Edges.Single(e => e.Id == edge.FineStrategicEdgeId).IncidentCellIds;
        if (!_fundingSelections.TryGetValue(edge, out var selected))
            _fundingSelections[edge] = selected = new HashSet<PhysicalWorkerId>();
        var committedPlan = host.GetHumanPersistentFunding(_humanCivilization).SingleOrDefault(p => p.Edge == edge);
        foreach (var q in host.GetHumanPersistentQueues(_humanCivilization))
        {
            var worker = host.Snapshot.Workers.Workers.Single(w => w.Id == q.Worker);
            var check = new CheckBox
            {
                Text = $"Worker #{q.Worker.Value}" + (LayeredWorldDock ? "" : $" | Node {worker.TacticalTileId!.Value.FineStrategicCellId.Value}") +
                    (worker.TacticalTileId is { } location && endpoints.Contains(location.FineStrategicCellId) ? " | At endpoint" : " | Travel required"),
                ButtonPressed = pending ? committedPlan!.Assignments.Any(a => a.Worker == q.Worker) : selected.Contains(q.Worker),
                Disabled = ready || pending
            };
            PresentWorkforceSlot(check, q.Worker.Value, check.ButtonPressed ? "Remove" : "Add", check.ButtonPressed);
            check.Toggled += value =>
            {
                if (check.Disabled) return;
                if (value) selected.Add(q.Worker); else selected.Remove(q.Worker);
                UpdateWorkforceSlotSelection(check, q.Worker.Value, value);
                if (_quickFundingEdge == edge)
                {
                    _quickFundingWorkers = selected.OrderBy(w => w.Value).ToArray();
                    _quickNoWorkers!.SetPressedNoSignal(false);
                    RefreshConnectionInvestmentControls();
                }
                else RefreshWorkforceHeading(_fundingWorkforceHeading, selected.Count);
            };
            _persistentFundingWorkers.AddChild(check);
        }
        RefreshWorkforceHeading(_fundingWorkforceHeading, pending ? committedPlan!.Assignments.Count : selected.Count);
    }

    private void RefreshPersistentConstructionWorkers(FoundationConstructionProject project, bool ready)
    {
        var host = _tacticalHost!;
        var queues = host.GetHumanPersistentQueues(_humanCivilization);
        foreach (var q in queues)
        {
            var worker = host.Snapshot.Workers.Workers.Single(w => w.Id == q.Worker);
            var order = q.Orders.FirstOrDefault(o => o.Kind == FoundationWorkerOrderKind.Build && o.ProjectId == project.Id);
            var label = order is null ? "Assign" : q.ActiveOrderId == order.Id ? "Interrupt" : "Remove";
            var button = new Button
            {
                Text = $"#{q.Worker.Value}" + (LayeredWorldDock ? "" : $" | Node {worker.TacticalTileId!.Value.FineStrategicCellId.Value}") + $" | {label}",
                Disabled = ready
            };
            button.Pressed += () =>
            {
                try
                {
                    if (order is null) host.QueueHumanPersistentEdit(_humanCivilization, new FoundationPersistentOrderEdit(
                        _humanCivilization, q.Worker, FoundationPersistentOrderEditKind.Insert, Index: q.Orders.Count,
                        OrderKind: FoundationWorkerOrderKind.Build, ProjectId: project.Id));
                    else RemovePersistentOrder(q, order.Id);
                    RefreshFineTacticalWorkerControls();
                }
                catch (Exception ex) { if (_connectionFeedback is not null) SetFundingFeedback(_connectionFeedback, "Command rejected: " + ex.Message); }
            };
            PresentWorkforceSlot(button, q.Worker.Value, label, order is not null);
            _constructionWorkers!.AddChild(button);
        }
        RefreshWorkforceHeading(_constructionWorkforceTitle, queues.Count(q => q.Orders.Any(o => o.Kind == FoundationWorkerOrderKind.Build && o.ProjectId == project.Id)));
        // Status is derived from committed authority, not projected edits.
        var active = host.Snapshot.WorkerOrders.Queues.Where(q =>
            q.Orders.Any(o => o.Id == q.ActiveOrderId && o.Kind == FoundationWorkerOrderKind.Build && o.ProjectId == project.Id)).ToArray();
        var assigned = host.Snapshot.WorkerOrders.Queues.Any(q => q.Orders.Any(o =>
            o.Kind == FoundationWorkerOrderKind.Build && o.ProjectId == project.Id));
        var crossing = host.Incidence.FineTopology.Edges.Single(e => e.Id == project.Edge.FineStrategicEdgeId);
        bool working = active.Any(q =>
        {
            var person = host.Snapshot.Workers.Workers.Single(w => w.Id == q.Worker);
            if (host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == q.Worker) ||
                person.Activity != PhysicalWorkerActivity.Other || person.Occupation != PhysicalWorkerOccupation.Unassigned ||
                !person.TacticalTileId.HasValue || !crossing.IncidentCellIds.Contains(person.TacticalTileId.Value.FineStrategicCellId))
                return false;
            var fine = _r123FineGeography;
            if (fine is null) return false;
            var kind = fine.CrossingAtIndices((int)crossing.IncidentCellIds[0].Value - 1, (int)crossing.IncidentCellIds[1].Value - 1);
            return kind == FoundationFineTransportCrossingKind.Ground ||
                (kind == FoundationFineTransportCrossingKind.Port &&
                 fine.FineElevationRaw[(int)person.TacticalTileId.Value.FineStrategicCellId.Value - 1] > fine.SeaLevelRaw);
        });
        var status = working ? "Under construction" :
            active.Any(q => host.Snapshot.EdgeTravels.Pending.Any(p => p.Worker == q.Worker)) ? "Workforce en route" :
            assigned ? "Workforce scheduled" : "Awaiting workforce";
        _constructionStatus!.Text = _constructionStatus.Text.Replace("Under construction", status);
    }

    private void RefreshOpenConnectionInvestment()
    {
        var host = _tacticalHost;
        if (host is null || _cityLinkDetail?.IsVisibleInTree() != true ||
            !_cityConnectionSource.HasValue || !_connectionDestination.HasValue) return;
        var source = new PhysicalTacticalTileId(host.Incidence.Refinement.FineParameters,
            new StrategicCellId(_cityConnectionSource.Value));
        var link = FoundationLocalConnectionsProjector.Read(host.Snapshot, host.Incidence, source)
            .Single(r => r.Neighbor.FineStrategicCellId.Value == _connectionDestination.Value);
        ShowCityConnectionDetail(link);
    }

    // Read the same authoritative pending plan as the investment laboratory.
    // Resolve the undirected physical edge by its exact incident nodes.
    private string ReadConnectionInvestment(ulong source, ulong destination)
    {
        var host = _tacticalHost;
        if (host is null) return "Pending investment: unavailable";
        var edge = host.Incidence.FineTopology.Edges.Single(e =>
            e.IncidentCellIds.Any(c => c.Value == source) &&
            e.IncidentCellIds.Any(c => c.Value == destination));
        var id = new PhysicalTacticalEdgeId(
            host.Incidence.Refinement.FineParameters, edge.Id);
        var plan = host.PersistentOrdersEnabled
            ? host.GetHumanPersistentFunding(_humanCivilization).Select(p => new FoundationMonetaryInfrastructureCommand(p.Id, p.Issuer, p.Edge, p.MoneyMicro)).SingleOrDefault(p => p.Edge == id)
            : host.GetHumanMonetaryInvestments(_humanCivilization).SingleOrDefault(p => p.Edge == id);
        return (LayeredWorldDock ? "" : $"Physical connection ID: {edge.Id.Value}\n") +
            (plan is null ? "Your pending investment: None" :
                $"Your pending investment: {FormatMoneyMicroForDisplay(plan.MoneyMicro)} (not yet spent)");
    }

    // Presence is not construction eligibility: workers can have other orders
    // or occupations. Do not authorize investment from this read-only count.
    private string ReadConnectionWorkforce(ulong source, ulong destination)
    {
        var workers = _tacticalHost?.Snapshot.Workers;
        if (workers is null || !workers.HasAuthoritativeTacticalLocations)
            return "Local workforce: unavailable";
        var own = workers.Workers.Where(w => w.Owner == _humanCivilization);
        var from = own.Count(w =>
            w.TacticalTileId.HasValue &&
            w.TacticalTileId.Value.FineStrategicCellId.Value == source);
        var to = own.Count(w =>
            w.TacticalTileId.HasValue &&
            w.TacticalTileId.Value.FineStrategicCellId.Value == destination);
        return $"Your workers at from node: {from}\n" +
            $"Your workers at to node: {to} (presence only)";
    }

    // R181: exact visual acceptance from the REAL cartographic site
    // selected in the rendered G18 world. QA never commits any turn.
    internal async Task ExerciseR181CityWindowVisualSmoke(ulong site)
    {
        if (_tacticalHost is null || _tacticalPreview is null ||
            !_tacticalPreview.LocalSiteMarkerTileIds.Contains(site))
            throw new InvalidOperationException(
                "R181 visual QA requires a currently focused actual inhabited site.");
        var beforeHash = _tacticalHost.StateHash;
        var viewport = GetViewport();
        var folder = System.Environment.GetEnvironmentVariable(
            "GA_NEXT_R181_CITY_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            throw new InvalidOperationException("R181 screenshot directory required.");
        System.IO.Directory.CreateDirectory(folder);
        async Task Frames()
        {
            for (int i = 0; i < 6; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        async Task Capture(string stage)
        {
            await Frames();
            if (_cityWindowLayer?.IsVisibleInTree() != true ||
                (_cityWindowTitle?.IsVisibleInTree() != true &&
                 _cityLinkDetail?.IsVisibleInTree() != true) ||
                _cityWindowLayer.GetGlobalRect().Intersects(
                    new Rect2(Vector2.Zero, viewport.GetVisibleRect().Size)) == false)
                throw new InvalidOperationException(
                    "R181 window exists in memory but is not actually displayed.");
            var image = viewport.GetTexture().GetImage();
            if (image is null || image.IsEmpty())
                throw new InvalidOperationException(
                    "No real rendered framebuffer for city QA.");
            var target = System.IO.Path.Combine(folder, stage + ".png");
            if (image.SavePng(target) != Error.Ok ||
                new System.IO.FileInfo(target).Length < 1500)
                throw new InvalidOperationException(
                    "R181 real city panel screenshot was not saved.");
            GD.Print($"GA_NEXT_R181_CITY_FRAME_PASS stage={stage} " +
                $"width={image.GetWidth()} height={image.GetHeight()}");
        }

        OnCartographicLocalSiteSelected(site);
        OpenSelectedCityWindow();
        var tabs = FindChild("GANextCityTabs", true, false) as TabContainer;
        var tile = new PhysicalTacticalTileId(
            _tacticalHost.Incidence.Refinement.FineParameters,
            new StrategicCellId(site));
        var rows = FoundationLocalConnectionsProjector.Read(
            _tacticalHost.Snapshot, _tacticalHost.Incidence, tile);
        if (tabs is null || tabs.GetTabCount() != 4 ||
            tabs.GetTabTitle(0) != "Overview" ||
            tabs.GetTabTitle(1) != "Connections" ||
            tabs.GetTabTitle(2) != "Production" ||
            tabs.GetTabTitle(3) != "Workers" ||
            _cityLinksList?.GetChildCount() != rows.Count ||
            _cityWindowTitle?.Text != LocalityWindowTitle(site) ||
            _cityConnectionSource != site ||
            _tacticalHost.StateHash != beforeHash)
            throw new InvalidOperationException(
                "R181 window tabs and incident-edges data do not match the physical world.");
        tabs.CurrentTab = 0;
        await Capture("01_city_overview");
        tabs.CurrentTab = 1;
        await Frames();
        if (_cityLinksList?.IsVisibleInTree() != true ||
            _cityLinksList.GetChildCount() != rows.Count ||
            rows.Count == 0)
            throw new InvalidOperationException(
                "R181 local links are hidden or not strictly incident edges.");
        await Capture("02_city_direct_links");
        ShowCityConnectionDetail(rows[0]);
        await Frames();
        if (_cityLinkDetail?.IsVisibleInTree() != true ||
            _connectionDestination != rows[0].Neighbor.FineStrategicCellId.Value ||
            (!LayeredWorldDock && _cityLinkDetailText?.Text.Contains(
                $"To node: {rows[0].Neighbor.FineStrategicCellId.Value}", StringComparison.Ordinal) != true))
            throw new InvalidOperationException(
                "R181 connection detail did not display the real neighboring node.");
        if (_cityWindowPanel?.IsVisibleInTree() != false ||
            _cityConnectionSource != site ||
            (!LayeredWorldDock && _cityLinkDetailText?.Text.Contains($"From node: {site}", StringComparison.Ordinal) != true))
            throw new InvalidOperationException("R183 connection endpoints or window exclusivity invalid.");
        var workforce = _tacticalHost.Snapshot.Workers.Workers
            .Where(w => w.Owner == _humanCivilization).ToArray();
        var destination = rows[0].Neighbor.FineStrategicCellId.Value;
        var fromCount = workforce.Count(w => w.TacticalTileId.HasValue &&
            w.TacticalTileId.Value.FineStrategicCellId.Value == site);
        var toCount = workforce.Count(w => w.TacticalTileId.HasValue &&
            w.TacticalTileId.Value.FineStrategicCellId.Value == destination);
        if (_cityLinkDetailText?.Text.Contains(
                $"Your workers at from node: {fromCount}\n", StringComparison.Ordinal) != true ||
            _cityLinkDetailText.Text.Contains(
                $"Your workers at to node: {toCount} (presence only)", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("R186 connection workforce differs from signed worker locations.");
        if (_constructionSection?.Visible != false ||
            _constructionProgress?.Value != 0)
            throw new InvalidOperationException("R202 no active construction must not show stale progress.");
        GD.Print("GA_NEXT_R202_EMPTY_CONSTRUCTION_PASS hidden=true");
        GD.Print("GA_NEXT_R186_CONNECTION_WORKFORCE_PASS physical_presence=true read_only=true");
        var realEdge = _tacticalHost.Incidence.FineTopology.Edges.Single(e =>
            e.IncidentCellIds.Any(c => c.Value == site) &&
            e.IncidentCellIds.Any(c => c.Value == destination));
        var realId = new PhysicalTacticalEdgeId(
            _tacticalHost.Incidence.Refinement.FineParameters, realEdge.Id);
        var pending = _tacticalHost.GetHumanMonetaryInvestments(_humanCivilization)
            .SingleOrDefault(p => p.Edge == realId);
        var expectedPending = pending is null ? "Your pending investment: None" :
            $"Your pending investment: {FormatMoneyMicroForDisplay(pending.MoneyMicro)} (not yet spent)";
        if ((LayeredWorldDock ? _cityLinkDetailText?.Text.Contains("Physical connection ID:", StringComparison.Ordinal) != false :
                _cityLinkDetailText?.Text.Contains($"Physical connection ID: {realEdge.Id.Value}\n", StringComparison.Ordinal) != true) ||
            !_cityLinkDetailText.Text.EndsWith(expectedPending, StringComparison.Ordinal) ||
            ReadConnectionInvestment(site, destination) != ReadConnectionInvestment(destination, site))
            throw new InvalidOperationException("R187 connection plan or undirected identity mismatch.");
        GD.Print("GA_NEXT_R187_CONNECTION_PLAN_PASS authoritative=true undirected=true read_only=true");
        if (_connectionInvest is null || _connectionCancel is null ||
            !_connectionInvest.IsVisibleInTree() || !_connectionCancel.IsVisibleInTree())
            throw new InvalidOperationException("R188 connection investment controls missing.");
        if (_connectionAmount is null || _connectionProjection is null)
            throw new InvalidOperationException("R189 amount and projection controls missing.");
        _connectionAmount.Text = "0.123456";
        RefreshConnectionInvestmentControls();
        if (!TryReadConnectionAmount(out var customAmount) || customAmount != 123456UL)
            throw new InvalidOperationException("R189 exact decimal conversion failed.");
        var physicalEdge = _tacticalHost.Snapshot.Transport.Edges.Single(e => e.Edge == realId);
        if (physicalEdge.NaturalConstructionCostMoneyMicro is > 0UL &&
            physicalEdge.CargoMicroAtReferenceLoad != ulong.MaxValue)
        {
            var current = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(physicalEdge);
            var projected = FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(physicalEdge, customAmount);
            if (projected > current ||
                FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(physicalEdge, 0UL) != current)
                throw new InvalidOperationException("R189 projection violates canonical freight.");
        }
        _connectionAmount.Text = "0.0000001";
        RefreshConnectionInvestmentControls();
        if (TryReadConnectionAmount(out _) || !_connectionInvest.Disabled)
            throw new InvalidOperationException("R189 fractional micro accepted.");
        _connectionAmount.Text = "0.123456";
        RefreshConnectionInvestmentControls();
        GD.Print("GA_NEXT_R189_CONFIGURABLE_INVESTMENT_PASS exact_amount=true canonical_projection=true");
        var initialPlans = _tacticalHost.GetHumanMonetaryInvestments(_humanCivilization).ToArray();
        // Real UI signal on the current initial treasury; no fabricated funding.
        if (_connectionInvest.Disabled)
        {
            _connectionInvest.EmitSignal(Button.SignalName.Pressed);
            if (!_tacticalHost.GetHumanMonetaryInvestments(_humanCivilization).SequenceEqual(initialPlans))
                throw new InvalidOperationException("R188 disabled control altered the plan.");
        }
        else
        {
            _connectionInvest.EmitSignal(Button.SignalName.Pressed);
            if (!_tacticalHost.GetHumanMonetaryInvestments(_humanCivilization)
                    .Any(p => p.Edge == realId && p.MoneyMicro == customAmount) ||
                _connectionCancel.Disabled)
                throw new InvalidOperationException("R188 queue did not reach authoritative host.");
            _connectionCancel.EmitSignal(Button.SignalName.Pressed);
            if (!_tacticalHost.GetHumanMonetaryInvestments(_humanCivilization).SequenceEqual(initialPlans))
                throw new InvalidOperationException("R188 cancellation failed to restore plan.");
        }
        if (_tacticalHost.StateHash != beforeHash)
            throw new InvalidOperationException("R188 pending controls changed committed state.");
        GD.Print("GA_NEXT_R188_CONNECTION_CONTROLS_PASS real_signals=true committed_state_unchanged=true");
        await Capture("03_local_connection_detail");
        CloseConnectionDetail();
        if (_cityWindowPanel?.IsVisibleInTree() != true ||
            _cityLinkDetail?.Visible != false || tabs.CurrentTab != 1)
            throw new InvalidOperationException("R183 Back must restore the city Links tab.");
        GD.Print("GA_NEXT_R183_CONNECTION_WINDOW_PASS language=en read_only=true back_to_city=true");
        if (_tacticalHost.StateHash != beforeHash)
            throw new InvalidOperationException(
                "City presentation must not mutate economic or physical state.");
        _cityWindowLayer!.Visible = false;
        GD.Print($"GA_NEXT_R181_CITY_VISUAL_PASS site={site} " +
            $"direct_edges={rows.Count} frames=3 tabs=2 " +
            "map_background=true real_incidence=true no_economy_mutation=true");
    }

    // Execute the exact existing cartographic selection handler; this is
    // UI-only QA, not a worker, infrastructure or settlement mutation.
    internal void ExerciseR180CityWindowSmoke(ulong site)
    {
        if (_tacticalHost is null || _tacticalPreview is null ||
            !_tacticalPreview.LocalSiteMarkerTileIds.Contains(site))
            throw new InvalidOperationException(
                "R180 city QA requires a real visible inhabited site.");
        var before = _tacticalHost.StateHash;
        OnCartographicLocalSiteSelected(site);
        OpenSelectedCityWindow();
        var tile = new PhysicalTacticalTileId(
            _tacticalHost.Incidence.Refinement.FineParameters,
            new StrategicCellId(site));
        var expected = FoundationLocalConnectionsProjector.Read(
            _tacticalHost.Snapshot, _tacticalHost.Incidence, tile);
        if (_cityWindowLayer?.Visible != true ||
            _cityLinksList?.GetChildCount() != expected.Count ||
            _cityWindowTitle?.Text != LocalityWindowTitle(site) ||
            _cityConnectionSource != site ||
            _tacticalHost.StateHash != before)
            throw new InvalidOperationException(
                "R180 city tabs did not show exactly real adjacent links.");
        _cityWindowLayer.Visible = false;
        GD.Print($"GA_NEXT_R180_CITY_LINKS_PASS site={site} " +
            $"direct_edges={expected.Count} real_transport=true " +
            "no_fake_routes=true no_economy_mutation=true");
    }
}
