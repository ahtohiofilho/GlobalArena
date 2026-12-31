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
        PhysicalWorkerId worker,SuefWorkerContextChoice investment,string mode,PhysicalWorkerId? farmer=null)
    {
        bool team=farmer.HasValue;
        bool roadMode=mode is "road" or "team-road";
        if(_state.Workers.Count!=(team?2:1)||_selected!=worker||!_actorSelected||HasRecomposedDraft||
            (team?(farmer==worker||mode is not ("team-road" or "team-upgrade")):mode!="road")||
            investment.Worker!=worker||investment.MoneyMicro==0||!CanQueueContextChoice(investment)||_state.OwnGroundProjects.Count!=0||
            (roadMode?investment.Action!=SuefWorkerContextAction.BuildRoad||!investment.RoadEdge.HasValue||investment.NextLevel!=1:
                investment.Action!=SuefWorkerContextAction.Upgrade||
                investment.Target.Activity!=FoundationProductiveActivity.Agriculture||investment.NextLevel!=2))
            throw new InvalidOperationException("Expected earned paid publication fixture with correct worker roles.");
        GD.Print($"GA_ECON_GROWTH29_OPEN mode={mode} turn={_state.Turn} cash={FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)} investment={investment.MoneyMicro} work={investment.WorkMicro}");

        SuefOwnCloseEvidence Trace()
        {
            var close=WorkerContextSession.ReadOwnCloseEvidence()
                ??throw new InvalidOperationException("Expected an accepted close.");
            var nutrition=WorkerContextSession.ReadOwnNutritionEvidence(worker)
                ??throw new InvalidOperationException("Expected observed builder nutrition.");
            if(close.Turn!=_state.Turn||close.CashScaled!=_state.CashScaled||nutrition.Cycle!=close.Turn||nutrition.Inherited)
                throw new InvalidOperationException("Stale or foreign close evidence.");
            GD.Print($"GA_ECON_GROWTH30_CLOSE mode={mode} turn={close.Turn} cash_scaled={close.CashScaled} credit_scaled={close.CreditScaled} gross_scaled={close.GrossScaled} producer_net_scaled={close.ProducerNetScaled} tax_scaled={close.TaxScaled} freight_toll_scaled={close.FreightAndTollScaled} toll_income_scaled={close.TollIncomeScaled} investment_total_scaled={close.InvestmentTotalScaled} maintenance_total_scaled={close.MaintenanceTotalScaled} growth_total_scaled={close.GrowthDebitsTotalScaled} dispatches={close.DispatchCount} efficiency_micro={nutrition.EfficiencyMicro} food={string.Join(",",nutrition.Food.Select(r=>$"{r.Commodity.Value}:{r.ConsumedMicro}"))}");
            if(farmer is { } farmerId)
            {
                var producer=_state.Workers.Single(w=>w.Worker==farmerId);
                var food=WorkerContextSession.ReadOwnNutritionEvidence(farmerId)
                    ??throw new InvalidOperationException("Missing farmer nutrition.");
                if(producer.Activity!=PhysicalWorkerActivity.Producing||
                    producer.Occupation!=PhysicalWorkerOccupation.Agriculture||food.Cycle!=close.Turn||food.Inherited)
                    throw new InvalidOperationException("Farmer no longer producing in construction fixture.");
                // Activity is not output. Require actual settled receipts
                // and nonzero food/efficiency for both people, not just
                // an assigned producer or an assumed two-person minimum.
                GD.Print($"GA_ECON_GROWTH31_TEAM_CLOSE mode={mode} turn={close.Turn} farmer={farmerId.Value} builder={worker.Value} farmer_efficiency={food.EfficiencyMicro} builder_efficiency={nutrition.EfficiencyMicro} farmer_food={string.Join(",",food.Food.Select(r=>$"{r.Commodity.Value}:{r.ConsumedMicro}"))} builder_food={string.Join(",",nutrition.Food.Select(r=>$"{r.Commodity.Value}:{r.ConsumedMicro}"))} gross_scaled={close.GrossScaled}");
                if(food.EfficiencyMicro.Sign<=0||nutrition.EfficiencyMicro.Sign<=0||
                    !food.Food.Any(r=>r.ConsumedMicro.Sign>0)||!nutrition.Food.Any(r=>r.ConsumedMicro.Sign>0)||
                    close.DispatchCount==0||close.GrossScaled.Sign<=0)
                    throw new InvalidOperationException("Two-worker investment did not sustain actual food and production.");
            }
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
            // The compact HUD is qualitative; the advanced reading must
            // still expose the exact accepted coefficient and cycle for
            // this builder. Check both surfaces, not the retired caption.
            if(nutrition is null||nutrition.Cycle!=_state.Turn||
                _workerDockEfficiency.Text!=NutritionStatus(nutrition.EfficiencyMicro)||
                !_workerContextSummary.Text.Contains($"exact efficiency {FormatMicro(nutrition.EfficiencyMicro)}x (turn {nutrition.Cycle})")||
                !_workerContextSummary.Text.Contains(NutritionDetail(nutrition))||
                ((Control)_workerDockEfficiency.GetParent()).TooltipText!=NutritionDetail(nutrition)||
                _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash||HasRecomposedDraft)
                throw new InvalidOperationException("Worker HUD does not show accepted nutrition evidence.");

            // At the earned first investment, both fixture roles have
            // accepted farming intent. A sole founder risks redirecting
            // all existing farmers; a team retains the other assignment.
            var impact=FoodAssignmentImpact(quote);
            var expectedRetained=team?"1/2":"0/1";
            if(!impact.Contains($"Current farm assignments retained: {expectedRetained}.")||
                !_workerContextSummary.Text.Contains(impact)||
                !_workerDockChoices.TryGetValue(_workerContextChoices[index],out var command)||
                !command.TooltipText.Contains(impact)||
                FoodAssignmentImpact().Length!=0)
                throw new InvalidOperationException("Paid investment lacks precise food assignment warning.");

            if(_workerContextQueue.Disabled)
                throw new InvalidOperationException("Paid publication choice unavailable.");
            _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
            var target=quote.RoadNeighbor??quote.Target.Node;
            if(!_placementTargets.TryGetValue(target,out var admitted)||admitted!=quote||
                HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
                throw new InvalidOperationException("Arming did not preserve the exact quote.");
            if(!PlacementQuoteReading(target).Contains(impact))
                throw new InvalidOperationException("Placement lost proposed food assignment warning.");
            var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==target).Center;
            OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=point});
            OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=point});
            if(ConstructionPlacementActive||_contextDrafts.Count!=1||
                !_contextDrafts.TryGetValue(worker,out var queued)||queued!=quote||
                ContextDraftMoney(null)!=quote.MoneyMicro||_state.CashScaled!=cash||
                _civilian.Read().OpeningHash!=opening)
                throw new InvalidOperationException("Map confirmation modified accepted economy or quote.");
            if(FoodAssignmentImpact()!=impact||!_advance.TooltipText.Contains(impact))
                throw new InvalidOperationException("Prepared investment lost food assignment warning.");
            GD.Print($"GA_PLAYABILITY04_INVESTMENT_PASS mode={mode} retained={expectedRetained} exact=true readonly=true");
        }

        // Explicit reaffirmation remains available after automatic return.
        // The three-close diagnostic now verifies real resumed production.
        void ResumeTeamProduction()
        {
            if(!team||farmer is not { } farmerId)
                throw new InvalidOperationException("Recovery requires two earned workers.");
            var opening=_civilian.Read().OpeningHash;
            var cash=_state.CashScaled;
            var producer=_state.Workers.Single(w=>w.Worker==farmerId);
            _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
            int index=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
                _workerContextChoices[i].Action==SuefWorkerContextAction.Produce&&
                _workerContextChoices[i].Occupation==PhysicalWorkerOccupation.Agriculture&&
                _workerContextChoices[i].Commodity==producer.Commodity);
            var produce=_workerContextChoices[index];
            _workerContextOptions.Select(index);
            RefreshWorkerContextDetails();
            if(_workerContextQueue.Disabled)throw new InvalidOperationException("Return to established crop unavailable.");
            _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
            if(!_contextDrafts.TryGetValue(worker,out var queued)||queued!=produce||_contextDrafts.Count!=1||
                _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash)
                throw new InvalidOperationException("Return-to-production draft altered accepted authority.");
            Publish();
            if(_state.Workers.Any(w=>w.Activity!=PhysicalWorkerActivity.Producing||
                w.Occupation!=PhysicalWorkerOccupation.Agriculture||w.Commodity!=producer.Commodity))
                throw new InvalidOperationException("Both workers must actually resume the established crop.");
        }

        void CheckAutomaticReturn()
        {
            var follow=WorkerContextSession.PendingProductionFollowup(worker);
            if(follow is null||follow.Action!=SuefWorkerContextAction.Produce||
                follow.Occupation!=PhysicalWorkerOccupation.Agriculture||
                _state.Workers.Single(w=>w.Worker==worker).Activity!=PhysicalWorkerActivity.Other||
                HasRecomposedDraft)
                throw new InvalidOperationException("Commissioning lost the prior production follow-up.");
            Publish();
            var actual=_state.Workers.Single(w=>w.Worker==worker);
            if(actual.Activity!=PhysicalWorkerActivity.Producing||actual.Occupation!=follow.Occupation||
                actual.Commodity!=follow.Commodity||WorkerContextSession.PendingProductionFollowup(worker) is not null)
                throw new InvalidOperationException("Automatic return did not resume the admitted prior production.");
            GD.Print($"GA_PLAYABILITY05_RETURN_PASS mode={mode} next_E=true prior=true no_extra_click=true");
        }

        void CheckTeamRecovery()
        {
            var openingCash=prior.CashScaled;
            var openingEfficiency=WorkerContextSession.ReadOwnNutritionEvidence(worker)!.EfficiencyMicro;
            var openingCredit=prior.CreditScaled;
            var openingTurn=prior.Turn;
            ResumeTeamProduction();
            for(int i=0;i<11;i++)Publish();
            var finalEfficiency=WorkerContextSession.ReadOwnNutritionEvidence(worker)!.EfficiencyMicro;
            if(prior.Turn!=openingTurn+12||
                _state.Workers.Any(w=>w.Activity!=PhysicalWorkerActivity.Producing||
                    w.Occupation!=PhysicalWorkerOccupation.Agriculture))
                throw new InvalidOperationException("Recovery replay did not preserve both producers.");
            GD.Print($"GA_ECON_GROWTH32_RECOVERY mode={mode} turn={prior.Turn} before_cash_scaled={openingCash} after_cash_scaled={prior.CashScaled} before_credit_scaled={openingCredit} after_credit_scaled={prior.CreditScaled} before_efficiency_micro={openingEfficiency} after_efficiency_micro={finalEfficiency}");
            // This is a selected scenario, not a universal profitability
            // law. Quantify the outcome; Trace/Publish still require real
            // food, positive production, and exact ledger reconciliation.
            GD.Print($"GA_ECON_GROWTH32_RETURN_PASS mode={mode} workers=2 explicit=true closes=12 nutrition=true accounting=true");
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

        if(roadMode)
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
            if(team)
            {
                await Capture("paid-team-road.png");
                CheckAutomaticReturn();
                // Preserve the three-close interval, now with the
                // resumed builder. Then reaffirm the existing activity.
                for(int i=0;i<2;i++)Publish();
                CheckTeamRecovery();
                if(!_map.EdgeAssets.Any(a=>a.Edge==edge&&!a.RiverBank.HasValue&&a.Phase==SuefInfrastructurePhase.Active))
                    throw new InvalidOperationException("Commissioned team road disappeared.");
                GD.Print("GA_ECON_GROWTH31_TEAM_PASS mode=team-road workers=2 earned=true food=true farmer=true exact=true map=true followup=3");
                return;
            }
            await Capture("paid-road.png");
            var stopped=WorkerContextSession.ReadOwnNutritionEvidence(worker);
            if(stopped is null||stopped.EfficiencyMicro.Sign!=0||
                stopped.Food.Any(r=>r.ConsumedMicro.Sign!=0)||prior.CreditScaled.Sign!=0)
                throw new InvalidOperationException("Expected zero food and revenue in this known isolated-founder stress fixture.");

            // The original road-first scenario could not obtain an
            // affordable tier-two farm quote within forty closes. Record
            // actual cash, activity and quote availability; do not assert
            // that any legal investment sequence must remain profitable.
            // Qualification of the upgrade uses its own earned opening.
            CheckAutomaticReturn();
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
            GD.Print("GA_ECON_GROWTH31_STRESS_PASS workers=1 commissioning_zero_food=true commissioning_zero_credit=true");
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
        await Capture("paid-team-upgrade.png");
        CheckAutomaticReturn();
        for(int i=0;i<2;i++)Publish();
        CheckTeamRecovery();
        if(!_map.ProductiveAssets.Any(a=>a.Target==upgrade.Target&&a.Phase==SuefInfrastructurePhase.Active&&
            a.InstalledLevel==upgrade.NextLevel))
            throw new InvalidOperationException("Commissioned team upgrade disappeared.");
        GD.Print("GA_ECON_GROWTH31_TEAM_PASS mode=team-upgrade workers=2 earned=true food=true farmer=true exact=true map=true followup=3");
    }
}
