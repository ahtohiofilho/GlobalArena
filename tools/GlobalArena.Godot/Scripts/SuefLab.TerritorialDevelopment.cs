using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Optional advanced inspection only. No per-frame or hover market
    // evaluation. A single accepted-opening candidate, never a draft
    // batch forecast or an automatic recommendation.
    private void RefreshWorkerDecisionSignal()
    {
        _workerDecisionSignal.Hide();
        if(!_continuousTerritorial||!_workerAdvanced.Visible||!_actorSelected||HasRecomposedDraft)return;
        int index=_workerContextOptions.Selected;
        if(index<0||index>=_workerContextChoices.Count)return;
        var choice=_workerContextChoices[index];
        if(!choice.Affordable)return;
        string Goods(IEnumerable<SuefLocalMarginalProduction.Goods> goods)
        {
            var changed=goods.Where(g=>!g.Delta.IsZero).Select(g=>
                $"{ItemReading(g.Item)} {(g.Delta.Sign>0?"+":"")}{FormatMicro(g.Delta)}");
            var text=string.Join(" | ",changed);
            return text.Length==0?"No projected output change":text;
        }
        string? signal=null;
        if(choice.Action==SuefWorkerContextAction.Produce&&
            WorkerContextSession.ReadLocalProduction(choice) is { } production)
        {
            signal="Potential / turn at current conditions\n"+Goods(production.Alternatives.Single().Goods);
        }
        else if(choice.Action==SuefWorkerContextAction.Upgrade&&
            WorkerContextSession.ReadLocalInvestment(choice) is { } investment)
        {
            var row=investment.Alternatives.Single();
            signal=$"Solo build: ~{row.ConstructionTurns} turn(s) | consumption continues\n"+
                "During / turn: "+Goods(row.DuringConstructionPerTurn)+"\n"+
                "Potential after completion / turn: "+Goods(row.CompletedPerTurn);
        }
        if(signal is null)return;
        _workerDecisionSignal.Text=signal+"\nNot a cash or price forecast.";
        _workerDecisionSignal.Show();
    }

    // Real viewport mouse input (not direct position setters). The title
    // must own the drag; the world cannot receive a pan or an order.
    private async System.Threading.Tasks.Task DragAtlasTitle(Control title,Vector2 delta)
    {
        var from=title.GetGlobalRect().GetCenter();
        var to=from+delta;
        var viewport=GetViewport();
        viewport.PushInput(new InputEventMouseMotion{Position=from,GlobalPosition=from},inLocalCoords:true);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        viewport.PushInput(new InputEventMouseButton{Position=from,GlobalPosition=from,
            ButtonIndex=MouseButton.Left,Pressed=true,ButtonMask=MouseButtonMask.Left},inLocalCoords:true);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        viewport.PushInput(new InputEventMouseMotion{Position=to,GlobalPosition=to,Relative=delta,
            ButtonMask=MouseButtonMask.Left},inLocalCoords:true);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        viewport.PushInput(new InputEventMouseButton{Position=to,GlobalPosition=to,
            ButtonIndex=MouseButton.Left,Pressed=false},inLocalCoords:true);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
    }

    private void VerifyAtlasPlacement(Control panel,Vector2 expected,Vector2 size,
        GlobalArena.Runtime.PhysicalWorkerId selected)
    {
        if(panel.Position.DistanceSquaredTo(expected)>.01f||panel.Size!=size||_selected!=selected||
            HasRecomposedDraft||_dragging)
            throw new InvalidOperationException($"Atlas window placement mismatch: expected={expected}, actual={panel.Position}, size={panel.Size}.");
    }

    // A dedicated short scene smoke; baseline worker-context smoke remains
    // on the historical profile and keeps its exact reference assertions.
    private async System.Threading.Tasks.Task RunContinuousTerritorialSmoke()
    {
        if(!WorkerContextSession.ContinuousTerritorialEnabled||_state.Turn!=0||
            _state.Workers.Count!=1||_state.OwnProductiveProjects.Count!=0||_state.CashScaled!=0)
            throw new InvalidOperationException("Require genuine territorial D1 genesis.");
        _selected=_state.Workers.Single().Worker;_actorSelected=true;
        var original=_civilian.Read().OpeningHash;
        if(_referenceEconomy)
        {
            VerifyOwnClosePanel();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        }
        if(_referenceEconomy)
        {
            var before=_ownClosePanel!.Position;
            var size=_ownClosePanel.Size;
            var camera=_navigation.Center(NorthAxis);
            await DragAtlasTitle(_closeTitle,new Vector2(72,-32));
            VerifyAtlasPlacement(_ownClosePanel,before+new Vector2(72,-32),size,_selected);
            if(!_economyPlacement.HasPlacement||_civilian.Read().OpeningHash!=original||
                _navigation.Center(NorthAxis).DistanceSquaredTo(camera)>1e-10f)
                throw new InvalidOperationException("Economy drag changed accepted authority or map focus.");
        }
        var reportRect=_referenceEconomy?_ownClosePanel!.GetGlobalRect():default;
        var closeRect=_referenceEconomy?_ownCloseDismiss.GetGlobalRect():default;
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.C});
        if(!_contextDrafts.ContainsKey(_selected)||_civilian.Read().OpeningHash!=original)
            throw new InvalidOperationException("Cultivation did not remain an unpublished order.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=1||!_state.OwnProductiveProjects.Single().IsActivated)
            throw new InvalidOperationException("D1 cultivation did not commission.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=2||_state.Workers.Single().Activity!=PhysicalWorkerActivity.Producing)
            throw new InvalidOperationException("D1 ordinary production did not start.");
        if(_referenceEconomy)
        {
            for(ulong turn=2;turn<=5;turn++)
            {
                if(turn>2)_advance.EmitSignal(Button.SignalName.Pressed);
                var accepted=_civilian.Read();
                // This smoke commissions exactly one owned asset and no
                // roads. Read its public scoped capital projection without
                // reaching into the kernel's private asset-key fields.
                var stock=accepted.Snapshot.OwnCapital.Single();
                var report=WorkerContextSession.ReadOwnCloseReport()!;
                if(accepted.Snapshot.Turn!=turn||_state.Turn!=turn||
                    stock.CommissionedMoneyMicro!=1_000_000UL||stock.SurvivingMoneyMicro!=stock.CommissionedMoneyMicro||
                    !WorkerContextSession.RootMaintenanceEnabled||WorkerContextSession.WorkerBasketMicro!=999_900UL||
                    report.Close.CashScaled!=accepted.Snapshot.CashScaled||report.Close.Turn!=turn)
                    throw new InvalidOperationException("Reference primitive close did not preserve bound capital and finance.");
                if(_ownClosePanel?.Visible!=true)
                    throw new InvalidOperationException("Economic inspection closed on E.");
                VerifyOwnClosePanel();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                if(_ownClosePanel.GetGlobalRect()!=reportRect||_ownCloseDismiss.GetGlobalRect()!=closeRect)
                    throw new InvalidOperationException("Economic close changed report geometry.");
                GD.Print($"GA_ECON_REFERENCE_HOST_CLOSE physical={_map.Physical.M} turn={turn} stock_micro={stock.SurvivingMoneyMicro} cash_scaled={report.Close.CashScaled}");
            }
            // Exercise explicit close/reopen using actual controls.
            _ownCloseDismiss.EmitSignal(Button.SignalName.Pressed);
            if(_ownClosePanel!.Visible)throw new InvalidOperationException("Economic close button did not close.");
            VerifyOwnClosePanel();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            if(_ownClosePanel.GetGlobalRect()!=reportRect||_ownCloseDismiss.GetGlobalRect()!=closeRect)
                throw new InvalidOperationException("Economic placement lost on reopen.");
            _ownCloseToggle.EmitSignal(Button.SignalName.Pressed);
            if(_ownClosePanel.Visible)throw new InvalidOperationException("Economic report toggle did not close.");
            GD.Print($"GA_ATLAS_ECONOMY_PANEL_PASS physical={_map.Physical.M} unobserved=true exact_fields=true fixed_geometry=true refreshed=true readonly=true");
            GD.Print($"GA_ECON_REFERENCE_HOST_PASS physical={_map.Physical.M} regional={_map.Regional.M} turns=5 root=true primitive=true actual=true");
        }
        var opening=_civilian.Read().OpeningHash;
        OpenWorkerContext();
        if(_humanConditionInertia)
        {
            var evidence=WorkerContextSession.ReadOwnNutritionEvidence(_selected);
            if(evidence is null||evidence.PriorConditionMicro is not { } prior||evidence.DietTargetMicro is not { } target||
                evidence.EfficiencyMicro!=FoundationHumanConditionResponse.Advance(prior,target,new(1,10))||
                !_workerDockEfficiency.Text.Contains(FormatMicro(evidence.EfficiencyMicro))||
                !NutritionDetail(evidence).Contains("Diet target")||!NutritionDetail(evidence).Contains("last change"))
                throw new InvalidOperationException("Missing accepted human condition evidence.");
            GD.Print($"GA_SUSTAINABILITY02_GODOT_PASS prior={prior} target={target} current={evidence.EfficiencyMicro} readonly=true");
        }
        int produce=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
            _workerContextChoices[i].Action==SuefWorkerContextAction.Produce);
        _workerContextOptions.Select(produce);
        if(_workerDecisionSignal.Visible)throw new InvalidOperationException("Decision read must be optional.");
        _workerDockDetails.EmitSignal(Button.SignalName.Pressed);
        if(!_workerDecisionSignal.Visible||!_workerDecisionSignal.Text.Contains("Potential")||
            !_workerDecisionSignal.Text.Contains("Not a cash or price forecast"))
            throw new InvalidOperationException("Missing local production signal.");
        BeginPrimaryProspecting();
        if(_spatialProspects.Count==0||!PrimaryProspectReading(_spatialProspects.Keys.First()).Contains("Crossing"))
            throw new InvalidOperationException("Missing disclosed spatial signal.");
        if(_civilian.Read().OpeningHash!=opening||HasRecomposedDraft)
            throw new InvalidOperationException("Decision inspection altered accepted authority.");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        GD.Print("GA_TERRITORIAL19_GODOT_PASS genesis=true cultivation=true production=true local=true spatial=true readonly=true");
        if(_referenceEconomy)await RunReferenceWorkerInspectionSmoke();
        GetTree().Quit();
    }

    private async System.Threading.Tasks.Task RunReferenceWorkerInspectionSmoke()
    {
        CancelPrimaryProspecting();
        OpenWorkerContext();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        void CaptureArt(string name)
        {
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is not { } folder)return;
            System.IO.Directory.CreateDirectory(folder);
            using var image=GetViewport().GetTexture().GetImage();
            if(image.SavePng(System.IO.Path.Combine(folder,name+".png"))!=Error.Ok)
                throw new InvalidOperationException("Atlas worker art capture failed.");
        }
        // Capture before the compact guard so a failed layout is also
        // available for visual diagnosis, without relaxing its budget.
        CaptureArt("atlas-worker-compact");
        var commands=_workerDockActions.GetChildren().OfType<Button>().ToArray();
        bool missingCaption=commands.Any(button=>
            button.GetNodeOrNull<Label>("CommandCaption") is not { } caption||caption.Text.Length==0);
        GD.Print($"GA_ATLAS_WORKER_COMPACT_LAYOUT physical={_map.Physical.M} dock={_workerContextDialog.Size} strip={_workerActionViewport.Size} commands={commands.Length} missing_caption={missingCaption} tabs={_workerDetailTabs.Visible}");
        if(_workerMiniature.Texture is null||_workerDockStatus.Text.Length==0||
            _workerContextDialog.Size.Y>230||_workerActionViewport.Size.Y>WorkerActionHeight+1||
            _workerDetailTabs.Visible||_workerAdvanced.Visible||missingCaption||
            commands.Any(button=>button.Size.Y<52))
            throw new InvalidOperationException($"Compact worker art invalid: dock={_workerContextDialog.Size}, strip={_workerActionViewport.Size}, miniature={_workerMiniature.Texture is not null}, status={_workerDockStatus.Text}, missing_caption={missingCaption}, tabs={_workerDetailTabs.Visible}.");
        _workerDockDetails.EmitSignal(Button.SignalName.Pressed);
        var founder=_selected;
        var initial=_state.Turn;
        // Actual E while details are open, including accepted data refresh.
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=initial+1||_selected!=founder||!_workerContextDialog.Visible||
            !_workerAdvanced.Visible||!_workerDockDetails.ButtonPressed||
            !WorkerNutritionMatches(WorkerContextSession.ReadOwnNutritionEvidence(founder)))
            throw new InvalidOperationException("Expanded inspection was reset or stale after E.");
        if(!_tileWorkerPrevious.Disabled||!_tileWorkerNext.Disabled||
            _tileWorkerPrevious.Modulate.A!=0||_tileWorkerNext.Modulate.A!=0||_tileWorkerIds.Length!=1||_buy.Disabled)
            throw new InvalidOperationException("Require one initial worker and earned purchase.");
        _buy.EmitSignal(Button.SignalName.Pressed);
        _advance.EmitSignal(Button.SignalName.Pressed);
        var child=_state.Workers.Single(w=>w.Worker!=founder);
        var parent=_state.Workers.Single(w=>w.Worker==founder);
        if(child.Tile!=parent.Tile||_tileWorkerPrevious.Disabled||_tileWorkerNext.Disabled||
            _tileWorkerPrevious.Modulate.A!=1||_tileWorkerNext.Modulate.A!=1||_tileWorkerIds.Length!=2||
            !_workerAdvanced.Visible||!_workerDockDetails.ButtonPressed)
            throw new InvalidOperationException("Local roster did not refresh on birth.");
        var accepted=_civilian.Read().OpeningHash;
        async System.Threading.Tasks.Task LayoutFrame()
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        }
        await LayoutFrame();
        await LayoutFrame();
        void VerifyDetailLayout()
        {
            foreach(var label in new[]{_workerNutritionState,_workerNutritionReceipt,_workerContextSummary,_workerDecisionSignal})
            {
                if(!label.IsVisibleInTree()||string.IsNullOrWhiteSpace(label.Text))continue;
                int lines=label.GetLineCount();
                if(lines<1||label.Size.Y<label.GetLineHeight()||label.GetVisibleLineCount()!=lines)
                    throw new InvalidOperationException($"Worker detail text clipped by label geometry: {label.Text}; lines={lines}, visible={label.GetVisibleLineCount()}, size={label.Size}.");
            }
            if(_workerNutritionState.Text.Length==0||_workerContextSummary.Text.Length==0||
                _workerNutritionReceipt.Text.Length==0)
                throw new InvalidOperationException("Missing worker detail text.");
        }
        VerifyDetailLayout();
        CaptureArt("atlas-worker-expanded");
        // One direct tab press replaces searching for orders below food.
        var beforeTabs=_workerContextDialog.GetGlobalRect();
        var beforeTabInfo=_workerDockDetails.GetGlobalRect();
        _workerOrdersTab.EmitSignal(Button.SignalName.Pressed);
        await LayoutFrame();await LayoutFrame();VerifyDetailLayout();
        if(!_workerOrdersSelected||!_workerOrdersTab.ButtonPressed||_workerConditionTab.ButtonPressed||
            !_workerOrdersPage.IsVisibleInTree()||_workerConditionPage.IsVisibleInTree()||
            !_workerContextQueue.IsVisibleInTree()||_civilian.Read().OpeningHash!=accepted||HasRecomposedDraft||
            _workerContextDialog.GetGlobalRect()!=beforeTabs||_workerDockDetails.GetGlobalRect()!=beforeTabInfo)
            throw new InvalidOperationException("Order page failed to preserve shell or accepted authority.");
        CaptureArt("atlas-worker-orders");
        _workerConditionTab.EmitSignal(Button.SignalName.Pressed);
        await LayoutFrame();await LayoutFrame();VerifyDetailLayout();
        if(_workerOrdersSelected||!_workerConditionTab.ButtonPressed||
            !_workerConditionPage.IsVisibleInTree()||_workerOrdersPage.IsVisibleInTree())
            throw new InvalidOperationException("Condition page failed to restore.");
        var dockRect=_workerContextDialog.GetGlobalRect();
        var previousRect=_tileWorkerPrevious.GetGlobalRect();
        var nextRect=_tileWorkerNext.GetGlobalRect();
        var detailsRect=_workerDockDetails.GetGlobalRect();
        void StableGeometry()
        {
            if(_workerContextDialog.GetGlobalRect()!=dockRect||
                _tileWorkerPrevious.GetGlobalRect()!=previousRect||_tileWorkerNext.GetGlobalRect()!=nextRect||
                _workerDockDetails.GetGlobalRect()!=detailsRect)
                throw new InvalidOperationException("Worker switch moved a fixed navigation hitbox.");
        }
        // Isolate presentation-only long names and numbers, independent of
        // the language/seed's actual names. No mutation of accepted worker.
        var name=_workerDockIdentity.Text;
        var efficiency=_workerDockEfficiency.Text;
        _workerDockIdentity.Text=new string('W',96);
        _workerDockEfficiency.Text=new string('9',48);
        _workerContextDialog.ResetSize();RequestMapRedraw();
        await LayoutFrame();StableGeometry();
        _workerDockIdentity.Text=name;_workerDockEfficiency.Text=efficiency;
        _workerContextDialog.ResetSize();RequestMapRedraw();
        await LayoutFrame();StableGeometry();
        async System.Threading.Tasks.Task SelectLocal(Button arrow,PhysicalWorkerId id,int ordinal)
        {
            if(arrow.Disabled)throw new InvalidOperationException("Local navigation arrow disabled.");
            arrow.EmitSignal(Button.SignalName.Pressed);
            if(_selected!=id||_state.Workers[_workers.Selected].Worker!=id||
                !_tileWorkerLabel.Text.EndsWith($" · {ordinal}/2",StringComparison.Ordinal)||
                !_workerAdvanced.Visible||!_workerDockDetails.ButtonPressed||
                !WorkerNutritionMatches(WorkerContextSession.ReadOwnNutritionEvidence(id))||
                _civilian.Read().OpeningHash!=accepted||HasRecomposedDraft)
                throw new InvalidOperationException("Local navigation changed authority or inspection context.");
            await LayoutFrame();StableGeometry();VerifyDetailLayout();
        }
        // Both arrows advance immediately with one press; exercise both
        // wrap boundaries and preserve the current expanded inspection.
        await SelectLocal(_tileWorkerPrevious,child.Worker,2);
        _workerOrdersTab.EmitSignal(Button.SignalName.Pressed);
        await LayoutFrame();StableGeometry();
        await SelectLocal(_tileWorkerNext,founder,1);
        if(!_workerOrdersSelected||!_workerOrdersTab.ButtonPressed||!_workerOrdersPage.IsVisibleInTree())
            throw new InvalidOperationException("Local navigation reset the selected detail page.");
        await SelectLocal(_tileWorkerNext,child.Worker,2);
        _workerConditionTab.EmitSignal(Button.SignalName.Pressed);
        await LayoutFrame();StableGeometry();
        await SelectLocal(_tileWorkerPrevious,founder,1);
        await SelectLocal(_tileWorkerNext,child.Worker,2);
        GD.Print($"GA_ATLAS_WORKER_ART_PASS physical={_map.Physical.M} miniature=true labeled_commands=true compact=true expanded=true");
        GD.Print($"GA_ATLAS_WORKER_READABILITY_PASS physical={_map.Physical.M} full_lines=true order_tab=true stable=true");
        GD.Print($"GA_ATLAS_WORKER_GEOMETRY_PASS physical={_map.Physical.M} fixed_width=true fixed_hitboxes=true long_text=true structured_nutrition=true");
        // Move the expanded worker panel, then cycle at its new location.
        var workerBefore=_workerContextDialog.Position;
        var workerSize=_workerContextDialog.Size;
        var cameraBefore=_navigation.Center(NorthAxis);
        await DragAtlasTitle(_workerDockIdentity,new Vector2(92,-24));
        var workerPlaced=workerBefore+new Vector2(92,-24);
        VerifyAtlasPlacement(_workerContextDialog,workerPlaced,workerSize,child.Worker);
        if(!_workerPlacement.HasPlacement||_civilian.Read().OpeningHash!=accepted||
            _navigation.Center(NorthAxis).DistanceSquaredTo(cameraBefore)>1e-10f)
            throw new InvalidOperationException("Worker drag changed accepted authority or map focus.");
        dockRect=_workerContextDialog.GetGlobalRect();
        previousRect=_tileWorkerPrevious.GetGlobalRect();
        nextRect=_tileWorkerNext.GetGlobalRect();
        detailsRect=_workerDockDetails.GetGlobalRect();
        await SelectLocal(_tileWorkerNext,founder,1);
        await SelectLocal(_tileWorkerNext,child.Worker,2);
        _workerContextDialog.Hide();
        OpenWorkerContext();
        _workerDockDetails.EmitSignal(Button.SignalName.Pressed);
        await LayoutFrame();StableGeometry();
        if(_civilian.Read().OpeningHash!=accepted||HasRecomposedDraft)
            throw new InvalidOperationException("Worker window reopen changed authority.");
        // Real adjacent movement; a separated worker must no longer occur
        // in the local roster. No extra world preparation or invented units.
        var spatial=WorkerContextSession.ReadSpatialDevelopment(child.Worker)!;
        var destination=spatial.Neighbors.Where(n=>n.EstimatedArrivalTurn<=8)
            .OrderBy(n=>n.EstimatedArrivalTurn).ThenBy(n=>n.Natural.Tile.FineStrategicCellId.Value).First();
        Execute(()=>QueueRecomposedMove(destination.Natural.Tile));
        _advance.EmitSignal(Button.SignalName.Pressed);
        for(ulong step=1;step<destination.EstimatedArrivalTurn;step++)
            _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Workers.Single(w=>w.Worker==child.Worker).Tile!=destination.Natural.Tile)
            throw new InvalidOperationException("Local roster test requires actual arrival.");
        OpenWorkerContext();
        if(!_tileWorkerPrevious.Disabled||!_tileWorkerNext.Disabled||
            _tileWorkerPrevious.Modulate.A!=0||_tileWorkerNext.Modulate.A!=0||!_tileWorkerIds.SequenceEqual(new[]{child.Worker}))
            throw new InvalidOperationException("Remote worker leaked into local roster.");
        _workerDockDetails.EmitSignal(Button.SignalName.Pressed);
        _workerOrdersTab.EmitSignal(Button.SignalName.Pressed);
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(!_workerAdvanced.Visible||!_workerDockDetails.ButtonPressed||!_workerOrdersSelected||
            !_workerOrdersTab.ButtonPressed||!_workerOrdersPage.IsVisibleInTree())
            throw new InvalidOperationException("Moved worker inspection or selected page reset on E.");
        await LayoutFrame();
        VerifyAtlasPlacement(_workerContextDialog,workerPlaced,workerSize,child.Worker);
        _workerDockDetails.EmitSignal(Button.SignalName.Pressed);
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_workerAdvanced.Visible||_workerDockDetails.ButtonPressed)
            throw new InvalidOperationException("Explicit collapse did not persist.");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        GD.Print($"GA_ATLAS_WINDOW_PLACEMENT_PASS physical={_map.Physical.M} real_pointer=true worker=true economy=true reopen=true turn=true readonly=true");
        GD.Print($"GA_UI_WORKER_LOCAL_PASS physical={_map.Physical.M} persistence=true birth=true local=true separation=true readonly=true collapse=true arrows=true wrap=true");
    }
}
