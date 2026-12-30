using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Actual earned two-worker replay, after agricultural L2 and recovery.
    // This is a fixture strategy, not an automated gameplay policy.
    private async System.Threading.Tasks.Task ExercisePrimaryDiversification(
        PhysicalWorkerId farmer,PhysicalWorkerId builder,string mode)
    {
        var item=new CommodityId(mode=="team-wood"?1U:2U);
        var role=mode=="team-wood"?PhysicalWorkerOccupation.Forestry:PhysicalWorkerOccupation.Mining;
        var activity=mode=="team-wood"?FoundationProductiveActivity.Forestry:FoundationProductiveActivity.Mining;
        if(_state.Workers.Count!=2||farmer==builder||_selected!=builder||!_actorSelected||HasRecomposedDraft||
            _state.Workers.Any(w=>w.Activity!=PhysicalWorkerActivity.Producing||
                w.Occupation!=PhysicalWorkerOccupation.Agriculture))
            throw new InvalidOperationException("Expected recovered two-worker food economy.");

        var prior=WorkerContextSession.ReadOwnCloseEvidence()!;
        void Publish()
        {
            var hash=_civilian.Read().OpeningHash;
            var turn=_state.Turn;
            _advance.EmitSignal(Button.SignalName.Pressed);
            var close=WorkerContextSession.ReadOwnCloseEvidence()!;
            if(_state.Turn!=turn+1||close.Turn!=_state.Turn||_map.Turn!=_state.Turn||
                _civilian.Read().OpeningHash==hash||HasRecomposedDraft||ConstructionPlacementActive||
                close.CashScaled!=_state.CashScaled||
                close.CashScaled!=prior.CashScaled+close.CreditScaled-
                    (close.InvestmentTotalScaled-prior.InvestmentTotalScaled)-
                    (close.MaintenanceTotalScaled-prior.MaintenanceTotalScaled)-
                    (close.GrowthDebitsTotalScaled-prior.GrowthDebitsTotalScaled))
                throw new InvalidOperationException("Primary diversification close did not reconcile.");
            if(_ownClosePanel?.Visible==true)
            {
                VerifyOwnClosePanel();
                var report=WorkerContextSession.ReadOwnCloseReport()!;
                if(report.BookedMaintenanceScaled!=close.MaintenanceTotalScaled-prior.MaintenanceTotalScaled||
                    report.OperatingResultScaled!=close.CashScaled-prior.CashScaled+
                        (close.InvestmentTotalScaled-prior.InvestmentTotalScaled)+
                        (close.GrowthDebitsTotalScaled-prior.GrowthDebitsTotalScaled))
                    throw new InvalidOperationException("Displayed operating result differs from accepted cash movement.");
            }
            prior=close;
            var foodWorker=_state.Workers.Single(w=>w.Worker==farmer);
            var food=WorkerContextSession.ReadOwnNutritionEvidence(farmer)!;
            var other=WorkerContextSession.ReadOwnNutritionEvidence(builder)!;
            var foodSales=WorkerContextSession.ReadOwnSoldGoods(foodWorker.Commodity);
            var sales=WorkerContextSession.ReadOwnSoldGoods(item);
            GD.Print($"GA_ECON_GROWTH34_CLOSE mode={mode} turn={turn+1} cash_scaled={close.CashScaled} farmer_efficiency={food.EfficiencyMicro} builder_efficiency={other.EfficiencyMicro} food_sold={foodSales} primary_sold={sales}");
            if(foodWorker.Activity!=PhysicalWorkerActivity.Producing||foodWorker.Occupation!=PhysicalWorkerOccupation.Agriculture||
                food.Cycle!=close.Turn||other.Cycle!=close.Turn||food.Inherited||other.Inherited||
                food.EfficiencyMicro.Sign<=0||other.EfficiencyMicro.Sign<=0||
                !food.Food.Any(r=>r.ConsumedMicro.Sign>0)||!other.Food.Any(r=>r.ConsumedMicro.Sign>0)||foodSales.Sign<=0)
                throw new InvalidOperationException("Selected two-worker primary fixture lacks actual food supply.");
            VerifyCivilianFlagHud();
        }

        var origin=_state.Workers.Single(w=>w.Worker==builder).Tile;
        _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
        var prospectButton=_workerContextDialog.FindChild("PrimaryProspecting",true,false) as Button
            ??throw new InvalidOperationException("Missing resource prospecting action.");
        var beforeProspect=_civilian.Read().OpeningHash;
        prospectButton.EmitSignal(Button.SignalName.Pressed);
        var visible=ReliefPresentation().Tiles.Select(t=>t.Tile.State.Tile).ToHashSet();
        var moves=_civilian.MoveChoices(builder).ToHashSet();
        var sites=_primaryProspects.Values.Where(p=>p.Tile!=origin&&moves.Contains(p.Tile)&&visible.Contains(p.Tile)&&
            p.CropMicro>0&&(mode=="team-wood"?p.WoodMicro:p.StoneMicro)>0&&
            !_map.ProductiveAssets.Any(a=>a.Target.Node==p.Tile))
            .OrderByDescending(p=>p.CropMicro)
            .ThenByDescending(p=>mode=="team-wood"?p.WoodMicro:p.StoneMicro)
            .ThenBy(p=>p.Tile.FineStrategicCellId.Value).ToArray();
        if(!PrimaryProspectingActive||sites.Length==0||_civilian.Read().OpeningHash!=beforeProspect)
            throw new InvalidOperationException("No suitable disclosed adjacent primary site for the fixture.");
        var site=sites[0];
        GD.Print($"GA_ECON_GROWTH34_SITE mode={mode} origin={origin.FineStrategicCellId.Value} target={site.Tile.FineStrategicCellId.Value} crop={site.CropMicro} wood={site.WoodMicro} stone={site.StoneMicro}");
        var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==site.Tile).Center;
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=point});
        if(PrimaryProspectingActive||!_contextMoves.TryGetValue(builder,out var movement)||movement.Target!=site.Tile||
            _civilian.Read().OpeningHash!=beforeProspect)
            throw new InvalidOperationException("Prospecting-to-movement order failed.");
        Publish();
        for(int i=0;_state.Workers.Single(w=>w.Worker==builder).Tile!=site.Tile||
            _state.Workers.Single(w=>w.Worker==builder).TravelDestination.HasValue;i++)
        {
            if(i==12)throw new InvalidOperationException("Primary site travel exceeded fixture bound.");
            Publish();
        }
        _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
        int buildIndex=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
            _workerContextChoices[i].Action==SuefWorkerContextAction.Upgrade&&
            _workerContextChoices[i].Target.Activity==activity&&_workerContextChoices[i].Commodity==item&&
            _workerContextChoices[i].NextLevel==1);
        var quote=_workerContextChoices[buildIndex];
        _workerContextOptions.Select(buildIndex);RefreshWorkerContextDetails();
        if(_workerContextQueue.Disabled||quote.MoneyMicro==0||quote.Target.Node!=site.Tile)
            throw new InvalidOperationException("Earned funds did not admit the primary site.");
        var opening=_civilian.Read().OpeningHash;
        var cash=_state.CashScaled;
        _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
        if(!_placementTargets.TryGetValue(site.Tile,out var admitted)||admitted!=quote||
            HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Primary construction arming changed accepted authority.");
        point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==site.Tile).Center;
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=point});
        OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=point});
        if(ConstructionPlacementActive||!_contextDrafts.TryGetValue(builder,out var draft)||draft!=quote||
            _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash)
            throw new InvalidOperationException("Primary construction draft changed accepted authority.");
        var beforeInvestment=prior.InvestmentTotalScaled;
        Publish();
        var project=_state.OwnProductiveProjects.Single(p=>p.Target==quote.Target);
        for(int i=0;!project.IsActivated&&i<12;i++)
        {
            if(WorkerContextSession.ActiveProductiveOrder(builder)!=project.Id)
                throw new InvalidOperationException("Primary construction lost persistent worker assignment.");
            Publish();
            project=_state.OwnProductiveProjects.Single(p=>p.Target==quote.Target);
        }
        if(!project.IsActivated||!project.IsComplete||project.FundedMoneyMicro!=quote.MoneyMicro||
            project.CompletedWorkMicro!=project.RequiredWorkMicro||
            WorkerContextSession.ActiveProductiveOrder(builder).HasValue||
            prior.InvestmentTotalScaled-beforeInvestment!=GlobalArenaMoneyScale.FromMoneyMicro(quote.MoneyMicro)||
            !_map.ProductiveAssets.Any(a=>a.Target==quote.Target&&a.Phase==SuefInfrastructurePhase.Active&&a.InstalledLevel==1))
            throw new InvalidOperationException("Primary project failed paid commissioning.");
        GD.Print($"GA_ECON_GROWTH34_BUILD_PASS mode={mode} turn={_state.Turn} paid={quote.MoneyMicro} site={site.Tile.FineStrategicCellId.Value}");
        _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
        int produceIndex=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
            _workerContextChoices[i].Action==SuefWorkerContextAction.Produce&&
            _workerContextChoices[i].Commodity==item&&_workerContextChoices[i].Occupation==role);
        _workerContextOptions.Select(produceIndex);RefreshWorkerContextDetails();
        if(_workerContextQueue.Disabled)throw new InvalidOperationException("Commissioned primary production unavailable.");
        _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
        if(!_contextDrafts.TryGetValue(builder,out var production)||production.Action!=SuefWorkerContextAction.Produce||
            production.Commodity!=item)
            throw new InvalidOperationException("Explicit primary production was not queued.");
        Publish();
        VerifyOwnClosePanel();
        for(int i=0;i<4;i++)Publish();
        VerifyOwnClosePanel();
        var actual=_state.Workers.Single(w=>w.Worker==builder);
        var sold=WorkerContextSession.ReadOwnSoldGoods(item);
        if(actual.Tile!=site.Tile||actual.Activity!=PhysicalWorkerActivity.Producing||
            actual.Occupation!=role||actual.Commodity!=item||sold.Sign<=0||
            !_map.ProductiveAssets.Any(a=>a.Target==quote.Target&&a.Phase==SuefInfrastructurePhase.Active&&a.InstalledLevel==1)||
            !_map.ProductiveAssets.Any(a=>a.Target.Node==origin&&a.Target.Activity==FoundationProductiveActivity.Agriculture&&
                a.Phase==SuefInfrastructurePhase.Active&&a.InstalledLevel==2))
            throw new InvalidOperationException("Primary operation lacked actual sales or commissioned assets.");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            RequestMapRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var image=GetViewport().GetTexture().GetImage();
            if(image.SavePng(System.IO.Path.Combine(folder,mode+".png"))!=Error.Ok)
                throw new InvalidOperationException("Primary diversification capture failed.");
        }
        var finalReport=WorkerContextSession.ReadOwnCloseReport()!;
        if(finalReport.Sales.Single(s=>s.Commodity==item).SoldMicro!=sold)
            throw new InvalidOperationException("Close report omitted actual primary commodity.");
        GD.Print($"GA_ECON_GROWTH35_REPORT_PASS mode={mode} turn={finalReport.Close.Turn} credit_scaled={finalReport.Close.CreditScaled} maintenance_scaled={finalReport.BookedMaintenanceScaled} operating_scaled={finalReport.OperatingResultScaled} sales={finalReport.Sales.Count} readonly=true refreshed=true");
        _ownCloseToggle.EmitSignal(Button.SignalName.Pressed);
        if(_ownClosePanel!.Visible)throw new InvalidOperationException("Report toggle failed to close.");
        GD.Print($"GA_ECON_GROWTH34_PASS mode={mode} workers=2 farmer=true earned=true commissioned=true sold={sold} closes=5 accounting=true");
    }
}
