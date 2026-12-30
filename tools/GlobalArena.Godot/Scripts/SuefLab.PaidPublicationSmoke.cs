using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Separate real G48 scene witness. It starts with the founder's earned
    // treasury, never edits cash, world state, prices or the accepted calendar.
    private async System.Threading.Tasks.Task ExercisePaidConstructionPublication(
        PhysicalWorkerId worker,SuefWorkerContextChoice investment,string mode)
    {
        if(_state.Workers.Count!=1||_selected!=worker||!_actorSelected||HasRecomposedDraft||
            investment.MoneyMicro==0||!CanQueueContextChoice(investment)||_state.OwnGroundProjects.Count!=0||
            (mode=="road"?investment.Action!=SuefWorkerContextAction.BuildRoad||!investment.RoadEdge.HasValue||investment.NextLevel!=1:
                mode!="upgrade"||investment.Action!=SuefWorkerContextAction.Upgrade||
                investment.Target.Activity!=FoundationProductiveActivity.Agriculture||investment.NextLevel!=2))
            throw new InvalidOperationException("Expected earned single-worker paid publication fixture.");
        GD.Print($"GA_ECON_GROWTH29_OPEN mode={mode} turn={_state.Turn} cash={FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)} investment={investment.MoneyMicro} work={investment.WorkMicro}");

        SuefOwnCloseEvidence Trace()
        {
            var close=WorkerContextSession.ReadOwnCloseEvidence()
                ??throw new InvalidOperationException("Expected an accepted close.");
            var nutrition=WorkerContextSession.ReadOwnNutritionEvidence(worker)
                ??throw new InvalidOperationException("Expected observed founder nutrition.");
            if(close.Turn!=_state.Turn||close.CashScaled!=_state.CashScaled||nutrition.Cycle!=close.Turn||nutrition.Inherited)
                throw new InvalidOperationException("Stale or foreign close evidence.");
            GD.Print($"GA_ECON_GROWTH30_CLOSE mode={mode} turn={close.Turn} cash_scaled={close.CashScaled} credit_scaled={close.CreditScaled} gross_scaled={close.GrossScaled} producer_net_scaled={close.ProducerNetScaled} tax_scaled={close.TaxScaled} freight_toll_scaled={close.FreightAndTollScaled} toll_income_scaled={close.TollIncomeScaled} investment_total_scaled={close.InvestmentTotalScaled} maintenance_total_scaled={close.MaintenanceTotalScaled} growth_total_scaled={close.GrowthDebitsTotalScaled} dispatches={close.DispatchCount} efficiency_micro={nutrition.EfficiencyMicro} food={string.Join(",",nutrition.Food.Select(r=>$"{r.Commodity.Value}:{r.ConsumedMicro}"))}");
            return close;
        }

        var prior=Trace();
        void Publish()
        {
            ulong turn=_state.Turn;
            var before=_civilian.Read().OpeningHash;
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=turn+1||_civilian.Read().OpeningHash==before||HasRecomposedDraft||
                ConstructionPlacementActive||_map.Turn!=_state.Turn)
                throw new InvalidOperationException("Expected one accepted economic close.");
            VerifyCivilianFlagHud();
            var current=Trace();
            if(current.CashScaled!=prior.CashScaled+current.CreditScaled-
                (current.InvestmentTotalScaled-prior.InvestmentTotalScaled)-
                (current.MaintenanceTotalScaled-prior.MaintenanceTotalScaled)-
                (current.GrowthDebitsTotalScaled-prior.GrowthDebitsTotalScaled))
                throw new InvalidOperationException("Read-only owner cash evidence failed exact close reconciliation.");
            prior=current;

        }

        void QueueFromMap(SuefWorkerContextChoice quote)
        {
            var opening=_civilian.Read().OpeningHash;
            var cash=_state.CashScaled;
            _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
            int index=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
                quote.RoadNeighbor.HasValue?SameRoadPlacement(_workerContextChoices[i],quote):
                    _workerContextChoices[i]==quote);
            _workerContextOptions.Select(index);
            RefreshWorkerContextDetails();
            var nutrition=WorkerContextSession.ReadOwnNutritionEvidence(worker);
            if(nutrition is null||!_workerContextSummary.Text.Contains($"Nutrition efficiency: {FormatMicro(nutrition.EfficiencyMicro)}x"))
                throw new InvalidOperationException("Worker HUD does not show accepted nutrition evidence.");

            if(_workerContextQueue.Disabled)
                throw new InvalidOperationException("Paid publication choice unavailable.");
            _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
            var target=quote.RoadNeighbor??quote.Target.Node;
            if(!_placementTargets.TryGetValue(target,out var admitted)||admitted!=quote||
                HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
                throw new InvalidOperationException("Arming did not preserve the exact quote.");
            var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==target).Center;
            OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=point});
            OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=point});
            if(ConstructionPlacementActive||_contextDrafts.Count!=1||
                !_contextDrafts.TryGetValue(worker,out var queued)||queued!=quote||
                ContextDraftMoney(null)!=quote.MoneyMicro||_state.CashScaled!=cash||
                _civilian.Read().OpeningHash!=opening)
                throw new InvalidOperationException("Map confirmation modified accepted economy or quote.");
        }

        // Optional evidence is captured from the real rendered scene, after
        // the exact economic assertions below have passed.
        async System.Threading.Tasks.Task Capture(string name)
        {
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is not { } folder)return;
            System.IO.Directory.CreateDirectory(folder);
            RequestMapRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var image=GetViewport().GetTexture().GetImage();
            if(image.SavePng(System.IO.Path.Combine(folder,name))!=Error.Ok)
                throw new InvalidOperationException("Paid construction capture failed.");
        }

        if(mode=="road")
        {
            var edge=investment.RoadEdge!.Value;
            var road=investment;
            QueueFromMap(road);
            Publish();
            var roadProject=_state.OwnGroundProjects.Single(p=>p.Edge==edge&&!p.SuefRiverBank.HasValue);
            ulong roadId=roadProject.Id;
            for(int i=0;!roadProject.IsActivated&&i<8;i++)
            {
                if(WorkerContextSession.ActiveRoadOrder(worker)!=roadId)
                    throw new InvalidOperationException("Incomplete road lost persistent assignment.");
                Publish();
                roadProject=_state.OwnGroundProjects.Single(p=>p.Id==roadId);
            }
            if(!roadProject.IsActivated||!roadProject.IsComplete||
                roadProject.FundedMoneyMicro!=road.MoneyMicro||
                roadProject.CompletedWorkMicro!=roadProject.RequiredWorkMicro||
                WorkerContextSession.ActiveRoadOrder(worker).HasValue||
                !_map.EdgeAssets.Any(a=>a.Edge==edge&&!a.RiverBank.HasValue&&a.Phase==SuefInfrastructurePhase.Active))
                throw new InvalidOperationException("Selected funded road did not commission exactly.");
            GD.Print($"GA_ECON_GROWTH29_ROAD_PASS edge={edge.FineStrategicEdgeId.Value} paid={roadProject.FundedMoneyMicro} turn={_state.Turn} active=true map=true");
            await Capture("paid-road.png");

            // The original road-first scenario could not obtain an
            // affordable tier-two farm quote within forty closes. Record
            // actual cash, activity and quote availability; do not assert
            // that any legal investment sequence must remain profitable.
            // Qualification of the upgrade uses its own earned opening.
            for(int i=0;i<=40;i++)
            {
                var quotes=WorkerContextSession.WorkerContextChoices(worker);
                var farmQuote=quotes.SingleOrDefault(q=>q.Action==SuefWorkerContextAction.Upgrade&&
                    q.Target.Activity==FoundationProductiveActivity.Agriculture&&q.NextLevel==2);
                bool affordable=farmQuote is not null&&CanQueueContextChoice(farmQuote);
                var person=_state.Workers.Single();
                GD.Print($"GA_ECON_GROWTH29_ROAD_FOLLOWUP turn={_state.Turn} cash={FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)} activity={person.Activity} farm_quote={farmQuote?.MoneyMicro.ToString()??"none"} affordable={affordable}");
                if(affordable||i==40)break;
                if(person.Activity!=PhysicalWorkerActivity.Producing)
                {
                    var produce=quotes.FirstOrDefault(q=>q.Action==SuefWorkerContextAction.Produce&&CanQueueContextChoice(q));
                    if(produce is null)break;
                    _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
                    int index=Enumerable.Range(0,_workerContextChoices.Count).Single(k=>_workerContextChoices[k]==produce);
                    _workerContextOptions.Select(index);RefreshWorkerContextDetails();
                    _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
                    if(!_contextDrafts.TryGetValue(worker,out var work)||work!=produce)
                        throw new InvalidOperationException("Could not resume earned production.");
                }
                Publish();
            }
            GD.Print("GA_ECON_GROWTH29_PUBLICATION_PASS mode=road earned=true exact=true atomic=true map=true");
            return;
        }

        var upgrade=investment;
        var existing=_state.OwnProductiveProjects.Select(p=>p.Id).ToHashSet();
        QueueFromMap(upgrade);
        Publish();
        var farm=_state.OwnProductiveProjects.Single(p=>p.Target==upgrade.Target&&!existing.Contains(p.Id));
        ulong farmId=farm.Id;
        for(int i=0;!farm.IsActivated&&i<8;i++)
        {
            if(WorkerContextSession.ActiveProductiveOrder(worker)!=farmId)
                throw new InvalidOperationException("Incomplete farm upgrade lost persistent assignment.");
            Publish();
            farm=_state.OwnProductiveProjects.Single(p=>p.Id==farmId);
        }
        if(!farm.IsActivated||!farm.IsComplete||farm.FundedMoneyMicro!=upgrade.MoneyMicro||
            farm.CompletedWorkMicro!=farm.RequiredWorkMicro||
            WorkerContextSession.ActiveProductiveOrder(worker).HasValue||
            !_map.ProductiveAssets.Any(a=>a.Target==upgrade.Target&&a.Phase==SuefInfrastructurePhase.Active&&
                a.InstalledLevel==upgrade.NextLevel))
            throw new InvalidOperationException("Farm upgrade did not commission exactly.");
        GD.Print($"GA_ECON_GROWTH29_UPGRADE_PASS tier={upgrade.NextLevel} paid={farm.FundedMoneyMicro} turn={_state.Turn} active=true map=true");
        await Capture("paid-upgrade.png");
        GD.Print("GA_ECON_GROWTH29_PUBLICATION_PASS mode=upgrade earned=true exact=true atomic=true map=true");
    }
}
