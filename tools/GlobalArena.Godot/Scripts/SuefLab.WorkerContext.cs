using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private bool _workerContextEnabled;
    private readonly Dictionary<PhysicalWorkerId,SuefWorkerContextChoice> _contextDrafts=new();
    private readonly Dictionary<PhysicalWorkerId,SuefFounderStep> _contextMoves=new();

    private System.Numerics.BigInteger ContextDraftMoney(PhysicalWorkerId? except)
        =>_contextDrafts.Values.Where(c=>c.Worker!=except)
            .Aggregate(System.Numerics.BigInteger.Zero,(sum,c)=>sum+c.MoneyMicro);
    private System.Numerics.BigInteger ContextPurchaseMoney()
        =>_civilianPurchase==0UL?System.Numerics.BigInteger.Zero:
            _civilianView.NextWorkerPriceMoneyMicro!.Value;
    private bool CanQueueContextPurchase()
        =>_civilianPurchase==0UL&&_civilianView.CanPurchaseWorker&&
            ContextDraftMoney(null)+_civilianView.NextWorkerPriceMoneyMicro!.Value<=
                _state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;

    private bool CanQueueContextChoice(SuefWorkerContextChoice choice)
        =>choice.Affordable&&ContextDraftMoney(choice.Worker)+ContextPurchaseMoney()+choice.MoneyMicro<=
            _state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro&&
            !_contextDrafts.Values.Any(c=>c.Worker!=choice.Worker&&
                ((c.Action==SuefWorkerContextAction.BuildRoad&&choice.Action==SuefWorkerContextAction.BuildRoad&&c.RoadEdge==choice.RoadEdge)||
                ((c.Action is SuefWorkerContextAction.Cultivate or SuefWorkerContextAction.Upgrade)&&
                 (choice.Action is SuefWorkerContextAction.Cultivate or SuefWorkerContextAction.Upgrade)&&c.Target.Node==choice.Target.Node)));

    private string ContextDraftReading()
    {
        int count=_contextDrafts.Count+_contextMoves.Count+(_civilianPurchase>0UL?1:0);
        if(count==0)return "None";
        string selected=_actorSelected&&_contextDrafts.TryGetValue(_selected,out var choice)?WorkerContextName(choice):
            _actorSelected&&_contextMoves.TryGetValue(_selected,out var move)?$"Move to {move.Target.FineStrategicCellId.Value}":"";
        return $"{count} order(s) | committed on E: {FormatMicro(ContextDraftMoney(null)+ContextPurchaseMoney())}"+
            (selected.Length==0?"":$" | Selected: {selected}");
    }
    private AcceptDialog _workerContextDialog=null!;
    private Label _workerContextSummary=null!;
    private OptionButton _workerContextOptions=null!;
    private Button _workerContextQueue=null!,_workerContextOpen=null!,_workerContextRemove=null!;
    private IReadOnlyList<SuefWorkerContextChoice> _workerContextChoices=Array.Empty<SuefWorkerContextChoice>();

    private SuefProvincePlayerSession WorkerContextSession=>_civilian as SuefProvincePlayerSession
        ??throw new InvalidOperationException("Worker context requires the provincial session.");

    private static string WorkerContextName(SuefWorkerContextChoice choice)
    {
        string action=choice.Action switch
        {
            SuefWorkerContextAction.Cultivate=>"Start cultivation",
            SuefWorkerContextAction.ContinueConstruction=>"Continue construction",
            SuefWorkerContextAction.Upgrade=>choice.NextLevel==1?"Build":"Upgrade",
            SuefWorkerContextAction.Produce=>"Produce",
            SuefWorkerContextAction.BuildRoad=>choice.NextLevel==1?"Build road":"Upgrade road",
            SuefWorkerContextAction.ContinueRoad=>"Continue road",
            _=>throw new ArgumentOutOfRangeException()
        };
        if(choice.RoadEdge.HasValue)
            return $"{action} → tile {choice.RoadNeighbor!.Value.FineStrategicCellId.Value}"+
                (choice.NextLevel is { } tier?$" | Tier {tier}":"");
        if(choice.Target.Activity==FoundationProductiveActivity.Agriculture)
        {
            string label=choice.Action switch
            {
                SuefWorkerContextAction.Cultivate=>"Prepare farmland",
                SuefWorkerContextAction.ContinueConstruction=>"Continue farmland construction",
                SuefWorkerContextAction.Upgrade=>"Upgrade farmland",
                SuefWorkerContextAction.Produce=>$"Cultivate {ItemReading(choice.Commodity)}",
                _=>throw new ArgumentOutOfRangeException()
            };
            return label+(choice.NextLevel is { } farmLevel?$" | Level {farmLevel}":"")+
                (choice.NaturalOutputMicro is { } output?$" | Natural: {FormatMicro(output)}/turn":"");
        }
        return $"{action}: {ProductiveName(choice.Target)}"+
            (choice.Action==SuefWorkerContextAction.Produce?$" / {ItemReading(choice.Commodity)}":"")+
            (choice.NextLevel is { } level?$" | Tier {level}":"");
    }

    private void ComposeWorkerContext()
    {
        _workerContextDialog=new AcceptDialog{Title="Worker — local economic orders",Exclusive=true};
        AddChild(_workerContextDialog);
        var body=ComposeConstructionBody(_workerContextDialog);
        _workerContextSummary=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};
        body.AddChild(_workerContextSummary);
        _workerContextOptions=new OptionButton{FitToLongestItem=false};body.AddChild(_workerContextOptions);
        _workerContextQueue=new Button{Text="Queue order"};body.AddChild(_workerContextQueue);
        _workerContextRemove=new Button{Text="Remove this worker's draft"};
        body.AddChild(_workerContextRemove);
        _workerContextRemove.Pressed+=()=>{
            Execute(()=>{
                _contextDrafts.Remove(_selected);
                _contextMoves.Remove(_selected);
                _moveArmed=false;
            });
            _workerContextDialog.Hide();
        };
        body.AddChild(new Label{Text="One draft per worker; a new choice replaces it. E publishes all; X cancels all.",
            AutowrapMode=TextServer.AutowrapMode.WordSmart});
        _workerContextOptions.ItemSelected+=_=>RefreshWorkerContextDetails();
        _workerContextQueue.Pressed+=()=>{
            Execute(QueueWorkerContext);
            if(_contextDrafts.TryGetValue(_selected,out var queued)&&
                _workerContextOptions.Selected>=0&&queued==_workerContextChoices[_workerContextOptions.Selected])
                _workerContextDialog.Hide();
        };
    }

    private void OpenWorkerContext()
    {
        if(!_workerContextEnabled||_atlas||_geographyReview||!_actorSelected)
            throw new InvalidOperationException("Select an owned worker in tactical view.");
        _workerContextChoices=WorkerContextSession.WorkerContextChoices(_selected);
        _workerContextOptions.Clear();
        foreach(var choice in _workerContextChoices)
        {
            bool allowed=CanQueueContextChoice(choice);
            _workerContextOptions.AddItem(WorkerContextName(choice)+(allowed?"":" | unavailable in draft"));
            _workerContextOptions.SetItemDisabled(_workerContextOptions.ItemCount-1,!allowed);
        }
        int first=Enumerable.Range(0,_workerContextChoices.Count)
            .Where(i=>CanQueueContextChoice(_workerContextChoices[i])).DefaultIfEmpty(-1).First();
        _workerContextOptions.Select(first);
        RefreshWorkerContextDetails();
        OpenConstructionDialog(_workerContextDialog,460);
    }

    private void RefreshWorkerContextDetails()
    {
        var w=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        int i=_workerContextOptions.Selected;
        bool valid=i>=0&&i<_workerContextChoices.Count;
        _workerContextSummary.Text=w is null?"No selected worker":
            $"{w.DisplayName??$"Worker {w.Worker.Value}"} | {w.Activity}\nTile {w.Tile.FineStrategicCellId.Value}";
        if(WorkerContextSession.ActiveProductiveOrder(_selected) is { } projectId&&
            _state.OwnProductiveProjects.SingleOrDefault(p=>p.Id==projectId) is { } active)
            _workerContextSummary.Text+=$"\nAssigned: {ProductiveName(active.Target)} | work {FormatMicro(active.CompletedWorkMicro)}/{FormatMicro(active.RequiredWorkMicro)} (continues on E)";
        if(WorkerContextSession.ActiveRoadOrder(_selected) is { } roadId&&
            _state.OwnGroundProjects.SingleOrDefault(p=>p.Id==roadId) is { } road)
            _workerContextSummary.Text+=$"\nAssigned: road | work {FormatMicro(road.CompletedWorkMicro)}/{FormatMicro(road.RequiredWorkMicro)} (continues on E)";
        if(valid)
        {
            var choice=_workerContextChoices[i];
            _workerContextSummary.Text+=$"\nCash required: {FormatMicro(choice.MoneyMicro)}\nRequired work: {FormatMicro(choice.WorkMicro)} worker-turns";
        }
        else _workerContextSummary.Text+="\nNo affordable local order.";
        _workerContextSummary.Text+=$"\nDraft total: {FormatMicro(ContextDraftMoney(null)+ContextPurchaseMoney())}";
        _workerContextQueue.Disabled=!valid||!CanQueueContextChoice(_workerContextChoices[i]);
        _workerContextRemove.Disabled=!_contextDrafts.ContainsKey(_selected)&&!_contextMoves.ContainsKey(_selected);
    }

    private void QueueWorkerContext()
    {
        int i=_workerContextOptions.Selected;
        if(_atlas||!_actorSelected||i<0||i>=_workerContextChoices.Count)
            throw new InvalidOperationException("Select a current worker order.");
        var choice=_workerContextChoices[i];
        if(choice.Worker!=_selected)throw new InvalidOperationException("Worker selection changed.");
        WorkerContextSession.ValidateWorkerContext(_civilianView.OpeningHash,choice);
        if(!CanQueueContextChoice(choice))throw new InvalidOperationException("Choice exceeds draft budget or duplicates a new site.");
        _contextMoves.Remove(choice.Worker);
        _contextDrafts[choice.Worker]=choice;_moveArmed=false;
    }

    private async System.Threading.Tasks.Task RunWorkerContextSmoke()
    {
        if(_state.Turn!=0UL||_state.OwnProductiveProjects.Count!=0||_state.Workers.Count!=1||
            _civilianInspector.Visible||_state.CashScaled!=0||_civilianView.CanPurchaseWorker||_map.Turn!=0UL)
            throw new InvalidOperationException("Expected genuine revision-zero provincial opening without capital or cash.");
        var opening=_civilianView.OpeningHash;
        var cash=_state.CashScaled;
        void Open()
        {
            _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
            if(!_workerContextDialog.Visible||_civilianInspector.Visible)
                throw new InvalidOperationException("Worker context must open independently of inspector.");
        }
        void Queue(SuefWorkerContextAction action,CommodityId? item=null)
        {
            int i=Enumerable.Range(0,_workerContextChoices.Count).First(i=>_workerContextChoices[i].Action==action&&
                (!item.HasValue||_workerContextChoices[i].Commodity==item.Value));
            _workerContextOptions.Select(i);RefreshWorkerContextDetails();
            if(_workerContextQueue.Disabled)throw new InvalidOperationException("Expected enabled worker action.");
            _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
            if(!_contextDrafts.TryGetValue(_selected,out var choice)||choice.Action!=action||_workerContextDialog.Visible)
                throw new InvalidOperationException("Context draft not queued.");
        }
        var worker=_state.Workers.Single();
        if(worker.Activity!=PhysicalWorkerActivity.Other||worker.Occupation!=PhysicalWorkerOccupation.Unassigned)
            throw new InvalidOperationException("Founder must start without an ordinary productive assignment.");
        var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==worker.Tile).Center;
        if(_playerRelief is null||_playerRelief.CropTileCount!=0||_playerRelief.CropPatchCount!=0||
            _playerRelief.CropCardCount!=0)
            throw new InvalidOperationException("Uncapitalized genesis must not display crops.");
        GD.Print("GA_ECON_GROWTH23_GENESIS_PASS unassigned=true crop=false capital=false cash=0");
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=point});
        if(!_workerContextDialog.Visible)throw new InvalidOperationException("Map context did not open worker window.");
        Queue(SuefWorkerContextAction.Cultivate);
        if(_civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash)
            throw new InvalidOperationException("Draft changed authority.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
        if(HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Cancel changed authority.");
        Open();Queue(SuefWorkerContextAction.Cultivate);
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=1UL||HasRecomposedDraft||!_state.OwnProductiveProjects.Single().IsActivated||
            _civilian.Read().OpeningHash==opening)
            throw new InvalidOperationException("Cultivation did not commission through contextual order.");
        var built=_civilian.Read().OpeningHash;
        Open();
        var alternatives=_workerContextChoices.Where(c=>c.Action==SuefWorkerContextAction.Produce&&
            c.Target.Activity==FoundationProductiveActivity.Agriculture).ToArray();
        if(alternatives.Length==0||alternatives.Any(c=>c.NaturalOutputMicro is null or 0UL)||
            alternatives.Select(c=>c.Target).Distinct().Count()!=1||
            alternatives.Select(c=>c.Commodity).Distinct().Count()!=alternatives.Length)
            throw new InvalidOperationException("Require distinct viable crops on one farmland target.");
        // G96 manual recipe uses a non-default option when viable.
        // Preserve G48 growth fixture's original best crop.
        var selectedCrop=(_map.Physical.M==96?alternatives.Last():alternatives.First()).Commodity;
        Queue(SuefWorkerContextAction.Produce,selectedCrop);
        if(_civilian.Read().OpeningHash!=built)
            throw new InvalidOperationException("Production draft changed authority.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=2UL||HasRecomposedDraft||_state.Workers.Single().Activity!=PhysicalWorkerActivity.Producing)
            throw new InvalidOperationException("Explicit production did not reach worker.");
        if(_state.Workers.Single().Commodity!=selectedCrop)
            throw new InvalidOperationException("Published crop differs from selected crop.");
        GD.Print($"GA_ECON_GROWTH24_CROPS_PASS alternatives={alternatives.Length} chosen={selectedCrop.Value} shared=true");
        GD.Print("GA_ECON_GROWTH15_GODOT_PASS genesis=0 cultivation=1 production=2");
        GD.Print("GA_ECON_GROWTH13_GODOT_PASS context=true draft=true cancel=true cultivation=true production=true inspector=false");
        // The full-resolution manual-lab recipe has its own bounded
        // smoke. The G48 fixture below remains the growth/batch witness.
        // Do not require a particular founder's income or buy turn at G96.
        if(_map.Physical.M==96)
        {
            if(_map.Regional!=new GoldbergParameters(12,0)||!_map.CalibratedRelief||
                _map.GeographyReview||_geographyReview||_civilian.Capabilities.GeographyReview||_atlas||
                _initialFounders.Length!=0||_map.FaultReview is not null)
                throw new InvalidOperationException("Require scoped calibrated G96/G12 economic opening.");
            var accepted=_civilian.Read().OpeningHash;
            var acceptedMap=_map;
            var acceptedCash=_state.CashScaled;
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(!_atlas||_civilian.Read().OpeningHash!=accepted||_geographyReview)
                throw new InvalidOperationException("Strategic view changed economic authority.");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(_atlas||_civilian.Read().OpeningHash!=accepted||!ReferenceEquals(acceptedMap,_map)||
                _state.CashScaled!=acceptedCash||_state.Turn!=2UL)
                throw new InvalidOperationException("Tactical return changed accepted economy.");
            var g96Destination=_civilian.MoveChoices(worker.Worker).First();
            Execute(()=>QueueRecomposedMove(g96Destination));
            if(_contextMoves.Count!=1||_state.PendingMoves.Count!=1||_civilian.Read().OpeningHash!=accepted)
                throw new InvalidOperationException("G96 movement draft modified authority.");
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
            if(HasRecomposedDraft||_state.PendingMoves.Count!=0||_civilian.Read().OpeningHash!=accepted)
                throw new InvalidOperationException("G96 cancellation modified authority.");
            Execute(()=>QueueRecomposedMove(g96Destination));
            _advance.EmitSignal(Button.SignalName.Pressed);
            var movedFounder=_state.Workers.Single();
            if(_state.Turn!=3UL||_map.Turn!=3UL||HasRecomposedDraft||_civilian.Read().OpeningHash==accepted||
                (movedFounder.Tile!=g96Destination&&movedFounder.TravelDestination!=g96Destination))
                throw new InvalidOperationException("G96 movement close did not publish.");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GD.Print("GA_ECON_GROWTH21_GODOT_PASS physical=96 regional=12 genesis=0 cultivation=1 production=2 movement=3 scoped=true modes=true cancel=true");
            GetTree().Quit();
            return;
        }
        // Earn the purchase from actual production, without changing
        // the scenario's cash, prices or founding population.
        for(int t=0;t<40&&!_civilianView.CanPurchaseWorker;t++)
        {
            ulong prior=_state.Turn;
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=prior+1UL)throw new InvalidOperationException("Savings close failed.");
        }
        if(!_civilianView.CanPurchaseWorker)throw new InvalidOperationException("Founder did not earn a worker within the fixture budget.");
        ulong buyTurn=_state.Turn;
        ToggleRecomposedInspector();
        _buy.EmitSignal(Button.SignalName.Pressed);
        if(_civilianPurchase!=1UL)throw new InvalidOperationException("Purchase draft not queued.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        ToggleRecomposedInspector();
        if(_state.Turn!=buyTurn+1UL||_state.Workers.Count!=2||HasRecomposedDraft)
            throw new InvalidOperationException("Earned purchase did not publish.");
        var parent=_state.Workers.Single(w=>w.Worker==worker.Worker);
        var child=_state.Workers.Single(w=>w.Worker!=worker.Worker);
        void SelectWorker(PhysicalWorkerId id)
        {
            int index=Enumerable.Range(0,_state.Workers.Count).Single(i=>_state.Workers[i].Worker==id);
            _workers.Select(index);
            _workers.EmitSignal(OptionButton.SignalName.ItemSelected,(long)index);
            if(!_actorSelected||_selected!=id)throw new InvalidOperationException("Worker selection failed.");
        }
        var batchOpening=_civilian.Read().OpeningHash;
        var batchCash=_state.CashScaled;
        ulong batchTurn=_state.Turn;
        SelectWorker(parent.Worker);Open();Queue(SuefWorkerContextAction.Produce);
        SelectWorker(child.Worker);
        var destination=_civilian.MoveChoices(child.Worker).First();
        Execute(()=>QueueRecomposedMove(destination));
        if(_contextDrafts.Count!=1||_contextMoves.Count!=1||_state.PendingMoves.Count!=1)
            throw new InvalidOperationException("Independent drafts did not coexist.");
        Open();
        _workerContextRemove.EmitSignal(Button.SignalName.Pressed);
        if(_contextDrafts.Count!=1||_contextMoves.Count!=0||_state.PendingMoves.Count!=0)
            throw new InvalidOperationException("Individual cancellation discarded another worker's order.");
        Execute(()=>QueueRecomposedMove(destination));
        if(_civilian.Read().OpeningHash!=batchOpening||_state.CashScaled!=batchCash||_state.Turn!=batchTurn)
            throw new InvalidOperationException("Multiple drafts modified accepted authority.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        var moved=_state.Workers.Single(w=>w.Worker==child.Worker);
        if(_state.Turn!=batchTurn+1UL||HasRecomposedDraft||_civilian.Read().OpeningHash==batchOpening||
            _state.Workers.Single(w=>w.Worker==parent.Worker).Activity!=PhysicalWorkerActivity.Producing||
            (moved.Tile!=destination&&moved.TravelDestination!=destination))
            throw new InvalidOperationException("Mixed production and movement did not publish together.");
        GD.Print("GA_ECON_GROWTH20_GODOT_PASS batch=true earned=true individual_cancel=true single_close=true");
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetTree().Quit();
    }
}
