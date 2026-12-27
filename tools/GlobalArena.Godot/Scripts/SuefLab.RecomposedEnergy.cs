using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private bool _civilianEnergyEnabled;
    private sealed record CivilianEnergyIntent(PhysicalWorkerId Worker,SuefPlayerElectricalChoice Choice,ulong Money);
    private CivilianEnergyIntent? _civilianEnergyDraft;
    private AcceptDialog _civilianEnergyDialog=null!;
    private Label _civilianEnergyReadout=null!;
    private OptionButton _civilianEnergyChoicesBox=null!;
    private LineEdit _civilianEnergyAmount=null!;
    private Button _civilianEnergyQueue=null!,_civilianEnergyCancel=null!;
    private IReadOnlyList<SuefPlayerElectricalChoice> _civilianEnergyChoices=Array.Empty<SuefPlayerElectricalChoice>();

    private static string RecomposedEnergyTotals(SuefPlayerElectricalTotals totals)
    {
        var e=totals.Energy;
        return $"Available / injected: {FormatMicro(e.Available)} / {FormatMicro(e.Injected)}\n"+
            $"Delivered by own plants / loss: {FormatMicro(e.DeliveredByOwnPlants)} / {FormatMicro(e.OwnPlantLoss)}\n"+
            $"Demand / received / unmet: {FormatMicro(e.Demand)} / {FormatMicro(e.Received)} / {FormatMicro(e.Unmet)}\n"+
            $"Gross receipts / purchases: {CommerceMoney(totals.RevenueScaled)} / {CommerceMoney(totals.PurchaseBurdenScaled)}";
    }

    private void ComposeRecomposedEnergy()
    {
        _civilianEnergyDialog=new AcceptDialog{Title="Electricity — accepted close and local construction",Exclusive=true};
        AddChild(_civilianEnergyDialog);
        var body=ComposeConstructionBody(_civilianEnergyDialog);
        _civilianEnergyReadout=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};body.AddChild(_civilianEnergyReadout);
        _civilianEnergyChoicesBox=new OptionButton{FitToLongestItem=false};body.AddChild(_civilianEnergyChoicesBox);
        _civilianEnergyAmount=new LineEdit{Text="0.1",PlaceholderText="Funding (money)"};body.AddChild(_civilianEnergyAmount);
        _civilianEnergyQueue=new Button{Text="Queue local construction"};body.AddChild(_civilianEnergyQueue);
        _civilianEnergyCancel=new Button{Text="Cancel electrical draft"};body.AddChild(_civilianEnergyCancel);
        body.AddChild(new Label{Text="One draft per turn. E publishes, X cancels. New assets operate next turn. Technical sizing and demand are provisional; no fuel or productivity law yet.",
            AutowrapMode=TextServer.AutowrapMode.WordSmart});
        _civilianEnergyChoicesBox.ItemSelected+=_=>RefreshRecomposedEnergyButtons();
        _civilianEnergyQueue.Pressed+=()=>{
            Execute(QueueRecomposedEnergy);
            if(_civilianEnergyDraft is not null)_civilianEnergyDialog.Hide();
        };
        _civilianEnergyCancel.Pressed+=()=>{
            Execute(()=>{if(_civilianEnergyDraft is not null)ClearRecomposedDraft();});
            RefreshRecomposedEnergy();
        };
    }

    private void OpenRecomposedEnergy()
    {
        if(!_civilianEnergyEnabled||_geographyReview)return;
        RefreshRecomposedEnergy();
        OpenConstructionDialog(_civilianEnergyDialog,620);
    }

    private void RefreshRecomposedEnergy()
    {
        var report=_state.ElectricalReport;
        var worker=_actorSelected?_state.Workers.FirstOrDefault(w=>w.Worker==_selected):null;
        var site=worker is null||_atlas?null:_civilian.ElectricalSite(worker.Worker);
        _civilianEnergyChoices=worker is null||_atlas||HasRecomposedDraft?
            Array.Empty<SuefPlayerElectricalChoice>():_civilian.ElectricalChoices(worker.Worker);
        _civilianEnergyChoicesBox.Clear();
        foreach(var c in _civilianEnergyChoices)_civilianEnergyChoicesBox.AddItem(ElectricalChoiceName(c));
        if(_civilianEnergyChoices.Count>0)_civilianEnergyChoicesBox.Select(0);
        var text=report is null?"No accepted electrical operation.":
            $"Civilization | close {report.SourceCycle}\n"+RecomposedEnergyTotals(report.Totals);
        if(worker is not null&&!_atlas)
        {
            var local=report?.Nodes.FirstOrDefault(r=>r.Node==worker.Tile);
            text+=$"\n\nLocal tile {worker.Tile.FineStrategicCellId.Value}";
            if(local is not null)text+="\n"+RecomposedEnergyTotals(local.Totals)+
                $"\nPurchase price: {(local.LocalPurchasePriceMicro.HasValue?FormatMicro(local.LocalPurchasePriceMicro.Value):"—")}";
            if(site is not null)
            {
                text+=$"\nSolar {site.Natural.SolarMicro/10000.0:F1}% | Wind {site.Natural.WindMicro/10000.0:F1}% | Geothermal {(site.Natural.GeothermalMicro.HasValue?$"{site.Natural.GeothermalMicro.Value/10000.0:F1}%":"—")}";
                foreach(var river in site.KnownRivers)
                    text+=$"\nHydro edge {river.Edge.Value}: {river.PotentialMicro/10000.0:F1}%";
            }
        }
        else if(_atlas&&_strategicSelected is { } selected&&report?.Provinces.FirstOrDefault(p=>p.Province==selected) is { } province)
            text+=$"\n\nProvince {selected.Value}\n"+RecomposedEnergyTotals(province.Totals);
        text+=$"\n\nOwn projects: {_state.OwnElectricalProjects.Count}";
        foreach(var p in _state.OwnElectricalProjects)
        {
            string name=p.GeneratorId>0UL?$"{(FoundationGeneratorFamily)p.Family} #{p.GeneratorId} @ {p.Node!.Value.FineStrategicCellId.Value}":
                $"Line {p.Edge!.Value.FineStrategicEdgeId.Value}";
            text+=$"\n{name} | {(p.Activated?"commissioned":$"work {FormatMicro(p.CompletedWorkMicro)}/{FormatMicro(p.RequiredWorkMicro)}")}";
        }
        if(report is not null)
            foreach(var line in report.Lines)
                text+=$"\nOperating line {line.Edge.FineStrategicEdgeId.Value}: {FormatMicro(line.UsedMicro)} / {FormatMicro(line.CapacityMicro)}";
        if(_civilianEnergyDraft is { } draft)text+="\nDraft: "+ElectricalChoiceName(draft.Choice);
        if(_atlas)text+="\nSelect a worker in tactical view for construction.";
        _civilianEnergyReadout.Text=text;
        RefreshRecomposedEnergyButtons();
    }

    private void RefreshRecomposedEnergyButtons()
    {
        int i=_civilianEnergyChoicesBox.Selected;
        bool valid=!_geographyReview&&!_atlas&&!HasRecomposedDraft&&i>=0&&i<_civilianEnergyChoices.Count;
        _civilianEnergyQueue.Disabled=!valid;
        _civilianEnergyAmount.Editable=valid&&_civilianEnergyChoices[i].NewFunding;
        _civilianEnergyCancel.Disabled=_civilianEnergyDraft is null;
    }

    private void QueueRecomposedEnergy()
    {
        RequireEmptyRecomposedDraft();
        int i=_civilianEnergyChoicesBox.Selected;
        if(_atlas||!_actorSelected||i<0||i>=_civilianEnergyChoices.Count)
            throw new InvalidOperationException("Select a local electrical project.");
        var choice=_civilianEnergyChoices[i];ulong money=0;
        if(choice.NewFunding&&!TryReadFundingMoney(_civilianEnergyAmount.Text,out money))
            throw new ArgumentException("Enter positive funding with at most six decimal places.");
        _civilian.ValidateElectricalConstruction(_civilianView.OpeningHash,_selected,choice,money);
        _civilianEnergyDraft=new(_selected,choice,money);_moveArmed=false;
    }

    private async System.Threading.Tasks.Task RunRecomposedEnergySmoke()
    {
        if(_state.ElectricalReport is null||_state.OwnElectricalProjects.Count!=0||_map.Regional!=new GoldbergParameters(12,0))
            throw new InvalidOperationException("Missing clean accepted G12 electrical opening.");
        for(int i=0;i<12&&_state.CashScaled<GlobalArenaMoneyScale.FromMoneyMicro(200_000UL);i++)
            _advance.EmitSignal(Button.SignalName.Pressed);
        var worker=_state.Workers.Single();
        var initial=_civilianView.OpeningHash;
        var cash=_state.CashScaled;
        var turn=_state.Turn;
        if(cash<GlobalArenaMoneyScale.FromMoneyMicro(200_000UL))throw new InvalidOperationException("Insufficient earned cash for smoke.");
        void Open()
        {
            RecomposedKey(new InputEventKey{Keycode=Key.I,Pressed=true});
            if(!_civilianEnergyDialog.Visible)throw new InvalidOperationException("Energy dialog did not open.");
        }
        void Queue(Func<SuefPlayerElectricalChoice,bool> predicate)
        {
            int index=Enumerable.Range(0,_civilianEnergyChoices.Count).First(i=>predicate(_civilianEnergyChoices[i]));
            _civilianEnergyChoicesBox.Select(index);RefreshRecomposedEnergyButtons();
            _civilianEnergyAmount.Text="0.1";
            _civilianEnergyQueue.EmitSignal(Button.SignalName.Pressed);
            if(_civilianEnergyDraft is null||_civilianEnergyDialog.Visible)
                throw new InvalidOperationException("Electrical GUI did not queue.");
        }
        // Open via actual map context; keyboard remains an alternative.
        var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==worker.Tile).Center;
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=point});
        if(!_civilianEnergyDialog.Visible)throw new InvalidOperationException("Contextual energy dialog missing.");
        Queue(c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
        if(_civilianView.OpeningHash!=initial||_state.CashScaled!=cash||_state.OwnElectricalProjects.Count!=0)
            throw new InvalidOperationException("Draft changed authority.");
        RecomposedKey(new InputEventKey{Keycode=Key.X,Pressed=true});
        if(HasRecomposedDraft||_civilianView.OpeningHash!=initial)throw new InvalidOperationException("Cancel changed authority.");
        Open();Queue(c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=turn+1||!_state.OwnElectricalProjects.Single().Activated||_state.ElectricalReport!.Totals.Energy.Available!=0)
            throw new InvalidOperationException("Plant commission or opening boundary failed.");
        var view=ReliefPresentation();
        _playerRelief!.VerifyInfrastructureContract(_map,view);
        if(!_playerRelief.HasGeneratorFigure(worker.Tile))throw new InvalidOperationException("Plant mesh absent.");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_INFRA_CAPTURE") is { } capture)
        {
            System.IO.Directory.CreateDirectory(capture);
            _playerRelief.VerifyCivilianFigures(_state);
            _playerRelief.VerifyCropFigures(_state);
            RequestMapRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            var image=GetViewport().GetTexture().GetImage();
            if(image.IsEmpty()||image.SavePng(System.IO.Path.Combine(capture,"solar-commissioned.png"))!=Error.Ok)
                throw new InvalidOperationException("Could not capture commissioned solar scene.");
            GD.Print("GA_SUEF_VISUAL_INFRA01_PASS solar=true commissioned=true capture=true");
        }
        Open();
        var edge=_civilianEnergyChoices.First(c=>c.NewFunding&&c.Node is null).Edge!.Value;
        Queue(c=>c.NewFunding&&c.Node is null&&c.Edge==edge);
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=turn+2||_state.OwnElectricalProjects.Count!=2||
            _state.OwnElectricalProjects.Any(p=>!p.Activated)||_state.ElectricalReport!.Totals.Energy.Injected<=0||
            _state.ElectricalReport.Lines.Count!=0)
            throw new InvalidOperationException("Line commission or actual plant operation failed.");
        _playerRelief.VerifyInfrastructureContract(_map,ReliefPresentation());
        if(!_playerRelief.HasElectricalLineFigure(edge))throw new InvalidOperationException("Line mesh absent.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=turn+3||_state.ElectricalReport!.Lines.Single().Edge!=edge)
            throw new InvalidOperationException("Commissioned line not operational at next close.");
        var accepted=_civilianView.OpeningHash;
        ToggleMap();
        var province=_state.ElectricalReport.Provinces.Single(p=>p.Totals.Energy.Available>0).Province;
        var hit=ProjectStrategic().Provinces.Single(p=>p.Row.Region.Id==province);
        SelectStrategicProvince(hit.Center);
        if(!_strategicInfo!.Text.Contains("Own provincial electricity")||_civilian.Read().OpeningHash!=accepted)
            throw new InvalidOperationException("Missing accepted provincial energy report.");
        ToggleMap();
        ToggleRecomposedReview();
        RecomposedKey(new InputEventKey{Keycode=Key.I,Pressed=true});
        RecomposedKey(new InputEventKey{Keycode=Key.E,Pressed=true});
        if(_civilianEnergyDialog.Visible||_civilian.Read().OpeningHash!=accepted)throw new InvalidOperationException("Review admitted energy action.");
        ToggleRecomposedReview();
        if(_civilian.Read().OpeningHash!=accepted)throw new InvalidOperationException("Review changed accepted energy.");
        GD.Print("GA_SUEF_RECOMPOSED_ENERGY_PASS draft=true cancel=true plant=true line=true operation=true province=true review=true");
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetTree().Quit();
    }
}
