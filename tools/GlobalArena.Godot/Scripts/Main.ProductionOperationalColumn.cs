using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private GaOperationalColumnLayout? _stableColumn;
    private Control? _stableUnitView, _stableTerrainView, _stableConnectionView, _stableProductiveView;
    private Label? _stableProductiveTitle, _stableProductiveCapital, _stableProductiveStatus;
    private ProgressBar? _stableProductiveProgress;

    private static bool HistoricalOperationalColumnQa =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1" &&
        System.Environment.GetEnvironmentVariable("GA_NEXT_R2372J1B_LEGACY_QA") == "1" &&
        System.Environment.GetEnvironmentVariable("GA_NEXT_R2372J1B_COLUMN_SMOKE") != "1";

    private static ScrollContainer StableCardView(GaOperationalSlot slot, PanelContainer card)
    {
        var view = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto, Visible = false };
        slot.AddChild(view);
        view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        card.Reparent(view, false);
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        card.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        return view;
    }

    private void ActivateStableOperationalColumn(VBoxContainer dock)
    {
        var layout = new GaOperationalColumnLayout();
        dock.AddChild(layout);
        _stableColumn = layout;
        layout.Unit.AddNeutralActions("move", "build", "work", "cancel", "details");
        _geographicTarget!.Reparent(_worldLayerStack!, false);
        _geographicTarget.Hide();
        _stableUnitView = StableCardView(layout.Unit, _worldUnitCard!);
        _stableTerrainView = StableCardView(layout.Context, _worldTerrainCard!);
        _stableConnectionView = StableCardView(layout.Context, _worldInfrastructureCard!);
        var product = AddWorldLayer(_worldLayerStack!, "GANextProductiveContext", "PRODUCTIVE INFRASTRUCTURE", out var body);
        product.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudOperationalCardSurface());
        _stableProductiveTitle = NewContextTitle("GANextProductiveContextTitle");
        body.AddChild(_stableProductiveTitle);
        _stableProductiveCapital = WorldLayerPlaceholder("");
        GaVisualFoundation.StyleHudMetric(_stableProductiveCapital);
        body.AddChild(_stableProductiveCapital);
        _stableProductiveStatus = WorldLayerPlaceholder("");
        GaVisualFoundation.StyleHudMetric(_stableProductiveStatus);
        body.AddChild(_stableProductiveStatus);
        _stableProductiveProgress = new ProgressBar { MinValue = 0, MaxValue = 100, Step = 0, ShowPercentage = false };
        GaHudWidgets.CompactProgress(_stableProductiveProgress);
        body.AddChild(_stableProductiveProgress);
        _stableProductiveView = StableCardView(layout.Context, product);
        _worldPlanetCard!.Reparent(layout.Planet, false);
        layout.Planet.Present(_worldPlanetCard);
        if (_planetVisualSlot is not null)
        {
            _planetVisualSlot.CustomMinimumSize = Vector2.Zero;
            _planetVisualSlot.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            if (_planetVisualSlot.GetParent() is Control overview)
                overview.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        }
        _contextConnectionsAction!.Hide();
        _worldLayerScroll!.Hide();
        RefreshStableOperationalColumn();
    }

    private void RefreshStableOperationalColumn()
    {
        var layout = _stableColumn;
        if (layout is null) return;
        layout.Unit.Present(HasContextActor ? _stableUnitView : null);
        Control? target = _buildProductiveMounted && UnifiedBuildOpen ? _stableProductiveView :
            ReadContextualEntity() switch
            {
                ContextualEntity.Connection when _hudMapEdge.HasValue => _stableConnectionView,
                ContextualEntity.City or ContextualEntity.Terrain => _stableTerrainView,
                _ => null
            };
        layout.Context.Present(target);
    }

    private void PresentStableProductiveContext(FoundationProductiveActivity activity, ulong active, ulong pending,
        double? progress, string status)
    {
        if (_stableProductiveTitle is null || _stableProductiveCapital is null ||
            _stableProductiveStatus is null || _stableProductiveProgress is null) return;
        _stableProductiveTitle.Text = activity == FoundationProductiveActivity.Mining ? "Mining (general)" : activity.ToString();
        _stableProductiveCapital.Text = $"Active: {GaDisplayNumbers.MoneyMicro(active)} · Pending: {GaDisplayNumbers.MoneyMicro(pending)}";
        _stableProductiveStatus.Text = progress.HasValue ? $"Physical work: {progress.Value:0.#}%" :
            pending > 0UL ? "Scheduled funding" : active > 0UL ? "Active capital" : "No active capital";
        _stableProductiveStatus.TooltipText = status;
        _stableProductiveProgress.Visible = progress.HasValue;
        _stableProductiveProgress.Value = progress ?? 0;
        RefreshStableOperationalColumn();
    }

    private async Task ExerciseProductionOperationalColumn(FoundationTacticalHumanAiTurnHost host)
    {
        var layout = _stableColumn ?? throw new InvalidOperationException("Production column was not activated.");
        var map = _geographicMap ?? throw new InvalidOperationException("Missing command map.");
        var hash = host.StateHash;
        var camera = _tacticalPreview!.TacticalCameraState;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        async Task Settle()
        {
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await Settle();
        var u = layout.Unit.GetGlobalRect();
        var c = layout.Context.GetGlobalRect();
        var p = layout.Planet.GetGlobalRect();
        void CheckBounds()
        {
            if (layout.Unit.GetGlobalRect() != u || layout.Context.GetGlobalRect() != c || layout.Planet.GetGlobalRect() != p ||
                !layout.Unit.IsVisibleInTree() || !layout.Context.IsVisibleInTree() || !layout.Planet.IsVisibleInTree() ||
                Math.Abs(u.Size.Y - GaOperationalColumnLayout.SelectionHeight) > 1f ||
                Math.Abs(c.Size.Y - GaOperationalColumnLayout.SelectionHeight) > 1f ||
                Math.Abs(p.End.Y - layout.GetGlobalRect().End.Y) > 1f ||
                Math.Abs(p.Position.Y - c.End.Y - GaOperationalColumnLayout.SlotGap) > 1f ||
                _contextConnectionsAction?.IsVisibleInTree() != false || _geographicTarget?.IsVisibleInTree() != false ||
                _worldLayerScroll?.IsVisibleInTree() != false ||
                (!UnifiedBuildOpen && !UnifiedWorkOpen && map.IsVisibleInTree()))
                throw new InvalidOperationException($"Production column geometry changed: unit={layout.Unit.GetGlobalRect()} context={layout.Context.GetGlobalRect()} planet={layout.Planet.GetGlobalRect()}");
        }
        CheckBounds();
        if (!layout.Unit.IsNeutral || !layout.Context.IsNeutral || _worldPlanetCard?.IsVisibleInTree() != true ||
            _planetVisualSlot is not { } globe || globe.Size.Y < p.Size.Y - 24f ||
            _auxiliaryPlanet?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Neutral slots or elastic globe missing.");
        var worker = host.Snapshot.Workers.Workers.First(w => w.Owner == _humanCivilization &&
            w.TacticalTileId.HasValue && _r123FineGeography!.SurfaceAtIndex((int)w.TacticalTileId.Value.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land);
        var node = worker.TacticalTileId!.Value;
        OnOperationalWorkerSelected(worker.Id.Value);
        await Settle();
        CheckBounds();
        if (layout.Unit.ActiveContent != _stableUnitView || !layout.Context.IsNeutral ||
            _hudUnitActions is not { } actions || !actions.IsVisibleInTree() ||
            actions.GetGlobalRect().End.Y > u.End.Y + 1f)
            throw new InvalidOperationException("Actual worker actions do not fit the fixed slot.");
        OnTacticalPhysicalTileClicked(node);
        _cityWindowLayer?.Hide();
        await Settle();
        CheckBounds();
        if (layout.Context.ActiveContent != _stableTerrainView) throw new InvalidOperationException("Terrain context missing.");
        var link = map.Corridors.First().Link;
        OnR227MapConnectionRequested(link.Edge);
        await Settle();
        CheckBounds();
        if (layout.Context.ActiveContent != _stableConnectionView || _cityLinkDetail?.IsVisibleInTree() != true)
            throw new InvalidOperationException("Direct map Connection access missing.");
        _r227CloseConnection!.EmitSignal(Button.SignalName.Pressed);
        var other = host.Snapshot.Workers.Workers.FirstOrDefault(w => w.Owner == _humanCivilization && w.Id != worker.Id);
        if (other is not null)
        {
            SelectWorkerForOperations(other.Id.Value, true);
            await Settle();
            CheckBounds();
            if (!HasMultipleWorkerSelection || _workerHandPanel?.IsVisibleInTree() != true ||
                _groupInfrastructureArm?.Disabled != false)
                throw new InvalidOperationException("Group command access lost from fixed Unit.");
            _groupInfrastructureArm!.EmitSignal(Button.SignalName.Pressed);
            await Settle();
            CheckBounds();
            if (!UnifiedBuildOpen || !map.IsVisibleInTree()) throw new InvalidOperationException("Group Build window inaccessible.");
            CloseUnifiedBuild();
        }
        OnOperationalWorkerSelected(worker.Id.Value);
        OnTacticalPhysicalTileClicked(node);
        _cityWindowLayer?.Hide();
        _workArm!.EmitSignal(Button.SignalName.Pressed);
        await Settle();
        CheckBounds();
        if (!UnifiedWorkOpen || !map.IsVisibleInTree() ||
            (SilentProduction && !_unifiedLocalButtons.ContainsKey(101)))
            throw new InvalidOperationException("Work window lost local product or map.");
        CloseUnifiedWork();
        using (var esc = new InputEventKey { Keycode = Key.Escape, Pressed = true }) _Input(esc);
        await Settle();
        CheckBounds();
        if (!layout.Unit.IsNeutral || !layout.Context.IsNeutral || HasOperationalSelection ||
            host.StateHash != hash || _tacticalPreview.TacticalCameraState != camera ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Escape or selection changed committed state or private plans.");
        EndFineCollectiveTurn();
        if (host.ProductiveInfrastructureEnabled)
        {
            OnOperationalWorkerSelected(worker.Id.Value);
            ExerciseUnifiedProductiveBuild(host, worker.Id, node);
        }
        else
        {
            await ExerciseUnifiedLogisticsBuild(host);
            ExerciseSilentWorkChoice(worker.Id, node, 101);
            EndFineCollectiveTurn();
            if (WorkerProductKey(host.ReadLastClosedWorkerProduction(_humanCivilization, worker.Id)) != "wood")
                throw new InvalidOperationException("Production column Work failed to close Wood activity.");
            ExerciseSilentWorkChoice(worker.Id, node, 105);
        }
        await Settle();
        CheckBounds();
        GD.Print("GA_NEXT_R2372J1B_COLUMN_PASS actual=true fixed_slots=true planet_fill=true modal_commands=true escape=true");
    }
}
