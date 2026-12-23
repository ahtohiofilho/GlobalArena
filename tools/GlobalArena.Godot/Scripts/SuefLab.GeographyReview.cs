using Godot;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Explicit unsaved military and recomposed civilian previews only.
    // _map remains the normal owner projection for all decisions and UI.
    private bool _geographyReview;
    private PhysicalTacticalTileId? _reviewHydroTile;
    private SuefPlayerMap? _reviewMap;
    private SuefPlayerMap DisplayMap=>_geographyReview?
        (_faultReviewOn is not null?(_showFaultReview?_faultReviewOn:_faultReviewOff!):
            (_reviewMap??=(RecomposedCivilianPreview?_civilian.ReviewGeography(RiverCutoff):_player.ReviewGeography(RiverCutoff,_map)))):_map;
    private Color DisplayTileColor(SuefMapTile tile)
    {
        var state=tile.State;
        if(tile.LandCover is null)return _geographyReview?Terrain(state.Terrain):TileColor(state);
        var color=PlayerRelief.ContinuousLandTint(tile);
        return _geographyReview||state.UnitVisible||state.CommercialVisible?color:color.Darkened(0.45f);
    }

    private void RefreshReviewReadout()
    {
        if(_morphologyReviewOnly&&_geographyReview)
        {
            _planetReadout.Text=_morphologyReviewLabel.Replace(" | ","\n")+$"\nFULL REVIEW | {DisplayMap.Tiles.Count} tiles"+
                (_faultReviewOn is null?"":$"\nFAULTS {(_showFaultReview?"ON":"OFF")} (F6)");
            _planetReadout.TooltipText="Experimental morphology; no accepted orders or saves. M changes scale.";
            return;
        }
        _planetReadout.Text=_geographyReview?
            $"FULL GEOGRAPHY (F8) | {DisplayMap.Tiles.Count} tiles":
            $"Known / visible: {_map.Tiles.Count} tiles | {_map.Regions.Count} regions";
        _planetReadout.TooltipText=_geographyReview?
            "Review only. Real knowledge and orders unchanged. F8 restores player view.":"";
    }

    private void ToggleGeographyReview()
    {
        if(!MilitaryPreview)return;
        if(_morphologyReviewOnly&&_geographyReview)
        {
            _status.Text="WORLDGEN REVIEW — inspection only; F8 cannot enable orders.";
            return;
        }
        _geographyReview=!_geographyReview;
        _reviewHydroTile=null;ClearLakeExpansion();RefreshLakeReviewButtons();
        _dragging=false;_dragMoved=false;_hoverTile=null;_moveArmed=false;_militaryMoveArmed=false;
        // Prevent panel controls from changing worker/selection while
        // inspecting unknown geography. Existing drafts are preserved.
        _column.MouseFilter=_geographyReview?MouseFilterEnum.Ignore:MouseFilterEnum.Pass;
        _advance.Disabled=_geographyReview;
        _militaryOpen.Disabled=_geographyReview;
        RefreshReviewReadout();RequestMapRedraw();
        _status.Text=_morphologyReviewOnly?
            "WORLDGEN REVIEW — M: scale; V: relief; drag/zoom; F10: lake hydrology. No orders or saves.":
            _geographyReview?
            "GEOGRAPHY REVIEW — full terrain and rivers; F8 returns to gameplay. Click lake, then Lake hydrology (or F10). M/V/H/P/B, drag and zoom available.":
            "Player view restored. All knowledge and pending orders preserved.";
    }

    private async void RunMorphologyVisualSmoke()
    {
        try
        {
            async System.Threading.Tasks.Task Capture(string name)
            {
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                var dir=System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PLAYER_CAPTURE_DIR");
                if(string.IsNullOrEmpty(dir))return;
                System.IO.Directory.CreateDirectory(dir);
                if(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir,name+".png"))!=Error.Ok)
                    throw new InvalidOperationException("Morphology capture failed.");
            }
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var before=_player.CaptureContinuation().OpeningHash;
            if(!_morphologyReviewOnly||!_geographyReview||!_atlas||!_advance.Disabled||!_militaryOpen.Disabled||
                !DisplayMap.GeographyReview||DisplayMap.Tiles.Count!=23042||!GetWindow().Title.Contains(_morphologyReviewLabel)||
                !_planetReadout.Text.Contains(_morphologyReviewLabel.Split(" | ")[0]))
                throw new InvalidOperationException("Morphology review did not start in labelled, full strategic inspection.");
            Execute(AdvanceInteractive);Execute(()=>_player.TryBuyWorker());ToggleGeographyReview();
            if(!_geographyReview||_player.CaptureContinuation().OpeningHash!=before||_state.Turn!=0UL)
                throw new InvalidOperationException("Morphology review admitted an order or escaped review.");
            var maturity=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_MATURITY")??"off";
            if(!_morphologyReviewLabel.EndsWith("maturity "+maturity)||!_planetReadout.Text.Contains("maturity "+maturity))
                throw new InvalidOperationException("Maturity comparison label missing.");
            var tag=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_MODEL")+"-"+
                System.Environment.GetEnvironmentVariable("GA_SUEF_MILITARY_SEED")+"-"+maturity;
            await Capture("morphology-"+tag+"-atlas");
            Execute(ToggleMap);
            if(_atlas)throw new InvalidOperationException("Morphology tactical view unavailable.");
            if(!ReliefActive)ToggleRelief();
            var view=ReliefPresentation();
            if(!ReliefActive||view.Tiles.Count==0)
                throw new InvalidOperationException("Morphology tactical relief missing.");
            await Capture("morphology-"+tag+"-relief");
            if(_player.CaptureContinuation().OpeningHash!=before||_state.Turn!=0UL)
                throw new InvalidOperationException("Morphology presentation modified authority.");
            GD.Print("GA_SUEF_MORPHOLOGY_PASS full=true atlas=true relief=true locked=true authority=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }

    private async System.Threading.Tasks.Task VerifyGeographyReview(Func<string,System.Threading.Tasks.Task> capture)
    {
        var normal=_map;var before=_player.CaptureContinuation();
        var selected=_selectedTile;var worker=_selected;var draft=_militaryDraft;
        var center=_navigation.Center(NorthAxis);
        var normalTiles=normal.Tiles.Select(t=>t.State.Tile).ToHashSet();
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.F8});
        if(!_geographyReview||!DisplayMap.GeographyReview||DisplayMap.Tiles.Count<=normal.Tiles.Count||
            (ulong)DisplayMap.Tiles.Count!=DisplayMap.Physical.StrategicCellCount||!ReferenceEquals(normal,_map)||
            DisplayMap.Tiles.Where(t=>!normalTiles.Contains(t.State.Tile)).Any(t=>t.State.KnownByScouts||
                t.State.UnitVisible||t.State.CommercialVisible||t.State.LocalMinerals is not null)||
            !ReferenceEquals(DisplayMap.MilitaryUnits,normal.MilitaryUnits)||
            !ReferenceEquals(DisplayMap.ProductiveAssets,normal.ProductiveAssets))
            throw new InvalidOperationException("Review geography leaked into player scope or missed world tiles.");
        if(_lakeReviewButton is null||!_lakeReviewButton.Visible||!_lakeReviewButton.Disabled||_lakeOverlayButton is null||_lakeOverlayButton.Visible)
            throw new InvalidOperationException("Lake review mouse controls not initialized.");
        VerifyBoundedReviewProjection();
        // Deterministic cadence contract, independent of machine speed.
        _nextReviewInsetDragMs=0;
        if(!ReviewInsetDragDue(1000)||ReviewInsetDragDue(1001)||ReviewInsetDragDue(1099)||!ReviewInsetDragDue(1100))
            throw new InvalidOperationException("Review inset cadence is not bounded.");
        RequestMapRedraw();
        if(!ReviewInsetDragDue(1101))
            throw new InvalidOperationException("Final redraw did not reset review inset cadence.");
        _nextReviewInsetDragMs=0;
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.F9});
        if(!_perf.Active)throw new InvalidOperationException("Performance probe did not start.");
        var projected=Project();
        if(!ReferenceEquals(projected,Project()))throw new InvalidOperationException("Unchanged flat projection was rebuilt.");
        var frame=ReliefPresentation();
        if(!_playerRelief!.ReviewRenderOnDemand)throw new InvalidOperationException("Review relief renders continuously.");
        var extra=frame.Tiles.FirstOrDefault(t=>!normalTiles.Contains(t.Tile.State.Tile)&&
            _playerRelief!.Pick(t.Center)==t.Tile.State.Tile&&t.Center.X>=0&&t.Center.X<_canvas.Size.X&&t.Center.Y>=0&&t.Center.Y<_canvas.Size.Y);
        if(extra is null)throw new InvalidOperationException("No review-only tile in local frame.");
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=extra.Center});
        OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=extra.Center});
        if(_selectedTile!=selected||_selected!=worker)throw new InvalidOperationException("Review click changed gameplay selection.");
        if(_lakeReviewButton.Disabled||_reviewHydroTile!=extra.Tile.State.Tile)
            throw new InvalidOperationException("Review selection did not enable mouse hydrology.");
        // Use a known land selection for the no-balance path, independent
        // of whether this small smoke fixture has equilibrium lakes.
        var dry=DisplayMap.Tiles.First(t=>SuefTerrainClassifier.Surface(t.State.Terrain)==FoundationFineSurfaceKind.Land);
        _reviewHydroTile=dry.State.Tile;
        _lakeReviewButton.EmitSignal(Button.SignalName.Pressed);
        if(!_inspector.Visible||_inspector.Title!="Lake hydrology (review only)"||
            !_inspector.DialogText.Contains("no retained lake equilibrium"))
            throw new InvalidOperationException("Mouse hydrology request did not show explicit feedback.");
        _inspector.Hide();
        _reviewHydroTile=extra.Tile.State.Tile;
        await capture("15_review_relief");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.F9});
        if(_perf.Active||_perf.Calls(PerfPhase.Input)==0||_perf.Calls(PerfPhase.Hit)==0||
            _perf.Calls(PerfPhase.Projection)==0||_perf.Calls(PerfPhase.MapDraw)==0||_perf.Calls(PerfPhase.Relief)==0)
            throw new InvalidOperationException("Performance probe missed actual review interactions.");
        GD.Print("GA_SUEF_PERF_PASS opt_in=true input=true projection=true draw=true relief=true");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
        if(ReliefActive)throw new InvalidOperationException("Flat batch fixture did not switch modes.");
        await capture("15b_review_flat_batch");
        if(_mainBatch is null||!_mainBatch.Outlines)throw new InvalidOperationException("Review flat did not use batched outlines.");
        VerifyBatch(_mainBatch);
        if(!ReferenceEquals(_mainBatch,Batch(Project(),_canvas.Size,true,false)))
            throw new InvalidOperationException("Unchanged flat batch was rebuilt.");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.M});
        if(!_atlas||ReliefActive||ReferenceEquals(projected,Project()))throw new InvalidOperationException("Review strategic mode or projection invalidation failed.");
        await capture("16_review_atlas");
        if(_mainBatch is null||_insetBatch is null)throw new InvalidOperationException("Review atlas or inset did not use batched drawing.");
        VerifyBatch(_mainBatch);VerifyBatch(_insetBatch);
        GD.Print("GA_SUEF_BATCH_PASS atlas=true inset=true triangles=true edges=true");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.M});
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.F8});
        if(_geographyReview||!ReferenceEquals(DisplayMap,normal)||_selectedTile!=selected||_selected!=worker||
            _militaryDraft!=draft||_navigation.Center(NorthAxis).DistanceSquaredTo(center)>1e-10f||
            _player.CaptureContinuation().OpeningHash!=before.OpeningHash||
            _player.Snapshot().Tiles.Count!=normal.Tiles.Count)
            throw new InvalidOperationException("Review changed authoritative state, discovery or focus.");
        if(_lakeReviewButton.Visible||_lakeOverlayButton.Visible)
            throw new InvalidOperationException("Lake review controls escaped review scope.");
        ReliefPresentation();
        if(_playerRelief!.ReviewRenderOnDemand||ReferenceEquals(projected,Project()))
            throw new InvalidOperationException("Review presentation cache or viewport leaked into normal mode.");
        await capture("17_review_restored");
        GD.Print($"GA_SUEF_GEOGRAPHY_REVIEW_PASS full=true normal=true authority=true known={normal.Tiles.Count}");
    }
}
