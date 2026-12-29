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
        void Queue(SuefWorkerContextAction action)
        {
            int i=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>_workerContextChoices[i].Action==action);
            _workerContextOptions.Select(i);RefreshWorkerContextDetails();
            if(_workerContextQueue.Disabled)throw new InvalidOperationException("Expected enabled worker action.");
            _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
            if(!_contextDrafts.TryGetValue(_selected,out var choice)||choice.Action!=action||_workerContextDialog.Visible)
                throw new InvalidOperationException("Context draft not queued.");
        }
        var worker=_state.Workers.Single();
        var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==worker.Tile).Center;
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
        Open();Queue(SuefWorkerContextAction.Produce);
        if(_civilian.Read().OpeningHash!=built)
            throw new InvalidOperationException("Production draft changed authority.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=2UL||HasRecomposedDraft||_state.Workers.Single().Activity!=PhysicalWorkerActivity.Producing)
            throw new InvalidOperationException("Explicit production did not reach worker.");
        GD.Print("GA_ECON_GROWTH15_GODOT_PASS genesis=0 cultivation=1 production=2");
        GD.Print("GA_ECON_GROWTH13_GODOT_PASS context=true draft=true cancel=true cultivation=true production=true inspector=false");
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetTree().Quit();
    }
}
