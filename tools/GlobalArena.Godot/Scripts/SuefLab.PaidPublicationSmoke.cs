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
        PhysicalWorkerId worker,SuefWorkerContextChoice road)
    {
        if(_state.Workers.Count!=1||_selected!=worker||!_actorSelected||HasRecomposedDraft||
            road.Action!=SuefWorkerContextAction.BuildRoad||road.RoadEdge is not { } edge||
            road.NextLevel!=1||road.MoneyMicro==0||_state.OwnGroundProjects.Count!=0)
            throw new InvalidOperationException("Expected earned single-worker paid publication fixture.");

        void Publish()
        {
            ulong turn=_state.Turn;
            var before=_civilian.Read().OpeningHash;
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=turn+1||_civilian.Read().OpeningHash==before||HasRecomposedDraft||
                ConstructionPlacementActive||_map.Turn!=_state.Turn)
                throw new InvalidOperationException("Expected one accepted economic close.");
            VerifyCivilianFlagHud();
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

        // If the first investment consumed the available budget, resume
        // ordinary work and earn the next investment. No synthetic grant.
        SuefWorkerContextChoice? upgrade=null;
        for(int i=0;i<=40;i++)
        {
            var quotes=WorkerContextSession.WorkerContextChoices(worker);
            upgrade=quotes.SingleOrDefault(c=>c.Action==SuefWorkerContextAction.Upgrade&&
                c.Target.Activity==FoundationProductiveActivity.Agriculture&&c.NextLevel==2&&CanQueueContextChoice(c));
            if(upgrade is not null)break;
            if(i==40)throw new InvalidOperationException("Founder did not earn the next upgrade in the bounded fixture.");
            if(_state.Workers.Single().Activity!=PhysicalWorkerActivity.Producing)
            {
                _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
                int produce=Enumerable.Range(0,_workerContextChoices.Count).Single(index=>
                    _workerContextChoices[index].Action==SuefWorkerContextAction.Produce);
                _workerContextOptions.Select(produce);
                RefreshWorkerContextDetails();
                _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
                if(!_contextDrafts.TryGetValue(worker,out var work)||work.Action!=SuefWorkerContextAction.Produce)
                    throw new InvalidOperationException("Could not resume earned production.");
            }
            Publish();
        }
        if(upgrade is null||upgrade.MoneyMicro==0)
            throw new InvalidOperationException("Missing paid tier-two agricultural quote.");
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
                a.InstalledLevel==upgrade.NextLevel)||
            !_map.EdgeAssets.Any(a=>a.Edge==edge&&!a.RiverBank.HasValue&&a.Phase==SuefInfrastructurePhase.Active))
            throw new InvalidOperationException("Farm upgrade or previously commissioned road missing.");
        GD.Print($"GA_ECON_GROWTH29_UPGRADE_PASS tier={upgrade.NextLevel} paid={farm.FundedMoneyMicro} turn={_state.Turn} active=true map=true road_preserved=true");
        await Capture("paid-upgrade.png");
        GD.Print("GA_ECON_GROWTH29_PUBLICATION_PASS earned=true exact=true atomic=true persistent=true map=true");
    }
}
