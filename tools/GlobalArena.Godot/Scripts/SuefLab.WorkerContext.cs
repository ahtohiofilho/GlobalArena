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

    private PanelContainer? _preparedOrderPanel;
    private Label _preparedOrderText=null!;
    private Control _preparedOrderInstrument=null!;

    private void ComposePreparedOrderPanel(Control root)
    {
        _preparedOrderInstrument=(Control)_atlasPreparedCount!.GetParent();
        _preparedOrderInstrument.MouseDefaultCursorShape=Control.CursorShape.PointingHand;
        _preparedOrderInstrument.GuiInput+=input=>{
            if(input is not InputEventMouseButton{ButtonIndex:MouseButton.Left,Pressed:true})return;
            _preparedOrderInstrument.AcceptEvent();
            TogglePreparedOrderPanel();
        };
        _preparedOrderPanel=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop};
        _preparedOrderPanel.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Window));
        root.AddChild(_preparedOrderPanel);
        _preparedOrderPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        _preparedOrderPanel.GrowVertical=GrowDirection.Begin;
        _preparedOrderPanel.OffsetLeft=8;_preparedOrderPanel.OffsetRight=368;
        _preparedOrderPanel.OffsetTop=-76;_preparedOrderPanel.OffsetBottom=-76;
        var body=new VBoxContainer();_preparedOrderPanel.AddChild(body);
        var header=new HBoxContainer();body.AddChild(header);
        var title=new Label{Text="Prepared orders",SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Title(title);header.AddChild(title);
        var close=GaAtlasIconography.Action(GaAtlasGlyph.Close,"Close prepared orders (Esc)");
        header.AddChild(close);
        close.Pressed+=()=>_preparedOrderPanel.Hide();
        GaAtlasMaterial.Rule(body);
        var scroll=new ScrollContainer{CustomMinimumSize=new Vector2(344,220),
            HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        body.AddChild(scroll);
        _preparedOrderText=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _preparedOrderText.AddThemeColorOverride("font_color",GaAtlasMaterial.Ink);
        scroll.AddChild(_preparedOrderText);
    }

    private void TogglePreparedOrderPanel()
    {
        if(_preparedOrderPanel is null||_geographyReview)return;
        if(_preparedOrderPanel.Visible){_preparedOrderPanel.Hide();return;}
        _ownClosePanel?.Hide();
        _preparedOrderPanel.Show();
        RefreshPreparedOrderPanel();
    }

    // Read accepted own assignments and the actual replacement drafts.
    // This is NOT a forecast of output, food purchases or nutrition.
    // A newly assigned farmer is deliberately not counted as retained.
    private string FoodAssignmentImpact(SuefWorkerContextChoice? proposed=null)
    {
        int current=0,diverted=0;
        foreach(var worker in _state.Workers)
        {
            if(worker.Activity!=PhysicalWorkerActivity.Producing||
                worker.Occupation!=PhysicalWorkerOccupation.Agriculture)continue;
            current++;
            var choice=proposed?.Worker==worker.Worker?proposed:_contextDrafts.GetValueOrDefault(worker.Worker);
            if(choice is not null)
            {
                if(choice.Action!=SuefWorkerContextAction.Produce||
                    choice.Occupation!=PhysicalWorkerOccupation.Agriculture)diverted++;
            }
            else if(_contextMoves.ContainsKey(worker.Worker))diverted++;
        }
        if(diverted==0)return string.Empty;
        return $"Current farm assignments retained: {current-diverted}/{current}. "+
            (diverted==current?"Food supply at risk: all current farmers redirected.":
                "Some current farmers redirected; food output may fall.");
    }

    // Inspect local drafts only. No second command authority or engine
    // query. Build the reading on demand while the window is visible.
    private void RefreshPreparedOrderPanel()
    {
        if(_preparedOrderPanel?.Visible!=true)return;
        int count=ContextDraftCount;
        var names=_state.Workers.ToDictionary(w=>w.Worker,w=>w.DisplayName??$"Worker {w.Worker.Value}");
        string Name(PhysicalWorkerId id)=>names.TryGetValue(id,out var name)?name:$"Worker {id.Value}";
        var lines=new List<string>{
            $"Turn {_state.Turn} | {count} prepared order(s)",
            $"Reserved for E: {FormatMicro(ContextDraftMoney(null)+ContextPurchaseMoney())}",
            "",
            count==0?"No newly prepared orders.":"",
        };
        foreach(var id in _contextDrafts.Keys.Concat(_contextMoves.Keys).Distinct().OrderBy(id=>id.Value))
        {
            if(_contextDrafts.TryGetValue(id,out var choice))
                lines.Add($"{Name(id)} — {WorkerContextName(choice)} | Reserved {FormatMicro(choice.MoneyMicro)}");
            else if(_contextMoves.TryGetValue(id,out var move))
                lines.Add($"{Name(id)} — Move to tile {move.Target.FineStrategicCellId.Value}");
        }
        if(_civilianPurchase>0UL)
            lines.Add($"Purchase one worker | Reserved {FormatMicro(ContextPurchaseMoney())}");
        lines.Add("");
        var impact=FoodAssignmentImpact();
        if(impact.Length!=0){lines.Add(impact);lines.Add("");}
        lines.Add("E publishes all; X cancels all. Accepted ongoing activities are not listed.");
        _preparedOrderText.Text=string.Join("\n",lines);
    }

    private int ContextDraftCount=>_contextDrafts.Count+_contextMoves.Count+(_civilianPurchase>0UL?1:0);

    private void RefreshPreparedOrderHud(string draft)
    {
        if(_atlasPreparedCount is not { } value)return;
        int count=ContextDraftCount;
        value.Text=count>99?"99+":count.ToString();
        value.AddThemeColorOverride("font_color",count>0?GaAtlasMaterial.Brass:GaAtlasMaterial.Muted);
        string help=count==0?"No newly prepared orders. E still advances the turn.":
            $"Prepared orders: {count} | {draft}. E publishes; X cancels.";
        help+=" Accepted ongoing orders are not counted.";
        var impact=FoodAssignmentImpact();
        if(impact.Length!=0)help+="\n"+impact;
        ((Control)value.GetParent()).TooltipText=help+" Click to inspect all drafts.";
        _advance.TooltipText="End turn (E)\n"+help;
        RefreshPreparedOrderPanel();
    }

    private string ContextDraftReading()
    {
        int count=ContextDraftCount;
        if(count==0)return "None";
        string selected=_actorSelected&&_contextDrafts.TryGetValue(_selected,out var choice)?WorkerContextName(choice):
            _actorSelected&&_contextMoves.TryGetValue(_selected,out var move)?$"Move to {move.Target.FineStrategicCellId.Value}":"";
        return $"{count} order(s) | committed on E: {FormatMicro(ContextDraftMoney(null)+ContextPurchaseMoney())}"+
            (selected.Length==0?"":$" | Selected: {selected}");
    }
    private PanelContainer _workerContextDialog=null!;
    private GaAtlasWindowPlacement _workerPlacement=null!;
    private Label _workerContextSummary=null!,_workerDecisionSignal=null!;
    private Label _workerDockIdentity=null!,_workerDockEfficiency=null!,_workerDockStatus=null!,_workerCommandCaption=null!;
    private TextureRect _workerMiniature=null!;
    private PanelContainer _workerDockMarkFrame=null!;
    private TextureRect _workerDockMarkIcon=null!;
    private ScrollContainer _workerAdvanced=null!;
    private HBoxContainer _workerDetailTabs=null!;
    private VBoxContainer _workerConditionPage=null!,_workerOrdersPage=null!;
    private Button _workerConditionTab=null!,_workerOrdersTab=null!;
    private bool _workerOrdersSelected;
    private ScrollContainer _workerActionViewport=null!;
    private Label _workerNutritionState=null!,_workerNutritionTarget=null!,_workerNutritionDelta=null!;
    private Label _workerNutritionReceipt=null!;
    private readonly Dictionary<CommodityId,Label> _workerFoodValues=new();
    private const float WorkerDockWidth=400f,WorkerActionHeight=64f,WorkerDetailHeight=280f;
    private HBoxContainer _workerDockActions=null!;
    private Button _workerDockDetails=null!;
    private HBoxContainer _tileWorkerRow=null!;
    private Label _tileWorkerLabel=null!;
    private Button _tileWorkerPrevious=null!,_tileWorkerNext=null!;
    private PhysicalWorkerId[] _tileWorkerIds=Array.Empty<PhysicalWorkerId>();
    private PhysicalWorkerId? _workerDockDisplayed;
    private readonly Dictionary<SuefWorkerContextChoice,Button> _workerDockChoices=new();
    private OptionButton _workerContextOptions=null!;
    private Button _workerContextQueue=null!,_workerContextOpen=null!,_workerContextRemove=null!;
    private IReadOnlyList<SuefWorkerContextChoice> _workerContextQuotes=Array.Empty<SuefWorkerContextChoice>();
    private IReadOnlyList<SuefWorkerContextChoice> _workerContextChoices=Array.Empty<SuefWorkerContextChoice>();

    private SuefProvincePlayerSession WorkerContextSession=>_civilian as SuefProvincePlayerSession
        ??throw new InvalidOperationException("Worker context requires the provincial session.");

    private static string WorkerContextName(SuefWorkerContextChoice choice)
    {
        string action=choice.Action switch
        {
            SuefWorkerContextAction.Cultivate=>"Cultivate and operate",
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

    private string WorkerContextMenuName(SuefWorkerContextChoice choice)
    {
        if(!choice.RoadNeighbor.HasValue)return WorkerContextName(choice);
        string title=choice.Action==SuefWorkerContextAction.ContinueRoad?"Continue road":choice.NextLevel==1?"Build road":"Upgrade road";
        return title+(choice.NextLevel is { } tier?$" | Tier {tier}":"")+$" | {RoadPlacementChoices(choice).Count()} target(s)";
    }

    private void ComposeWorkerContext()
    {
        _workerContextDialog=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop};
        _workerContextDialog.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.WorkerCommand));
        _canvas.AddChild(_workerContextDialog);
        _workerContextDialog.CustomMinimumSize=new Vector2(WorkerDockWidth,0);
        // Text is content, not a layout authority. Fixed width and bounded
        // action/detail viewports keep every navigation hitbox stationary.
        _workerContextDialog.ClipContents=true;
        var dock=new VBoxContainer();
        // Recover vertical space for the stronger identity/efficiency type
        // from gaps, not from command hitboxes or the compact height budget.
        dock.AddThemeConstantOverride("separation",2);
        _workerContextDialog.AddChild(dock);
        var masthead=new PanelContainer{CustomMinimumSize=new Vector2(0,74),MouseFilter=MouseFilterEnum.Stop};
        masthead.AddThemeStyleboxOverride("panel",GaAtlasWorkerArt.Masthead());dock.AddChild(masthead);
        var header=new HBoxContainer();header.AddThemeConstantOverride("separation",6);masthead.AddChild(header);
        var miniatureFrame=new PanelContainer{CustomMinimumSize=new Vector2(64,64),SizeFlagsVertical=SizeFlags.ShrinkCenter};
        miniatureFrame.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(new Color("#17262b"),GaAtlasMaterial.Brass,3,2,1));
        header.AddChild(miniatureFrame);
        _workerMiniature=new TextureRect{Texture=GaAtlasWorkerArt.Miniature(),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter=MouseFilterEnum.Ignore,TooltipText="Civilian unit class · shared original GA miniature"};
        miniatureFrame.TooltipText=_workerMiniature.TooltipText;miniatureFrame.AddChild(_workerMiniature);
        var identity=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ShrinkCenter};
        identity.AddThemeConstantOverride("separation",1);header.AddChild(identity);
        var kind=new Label{Text="CIVILIAN UNIT",ClipText=true};
        GaAtlasMaterial.Type(kind,11,GaAtlasMaterial.Brass);identity.AddChild(kind);
        _workerDockIdentity=new Label{SizeFlagsHorizontal=SizeFlags.ExpandFill,ClipText=true,
            TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis,VerticalAlignment=VerticalAlignment.Center};
        GaAtlasMaterial.Type(_workerDockIdentity,22,GaAtlasWorkerArt.Ivory);identity.AddChild(_workerDockIdentity);
        _workerPlacement=new GaAtlasWindowPlacement(_workerContextDialog,_workerDockIdentity,ResetMapPointer);
        var stateRow=new HBoxContainer();stateRow.AddThemeConstantOverride("separation",4);identity.AddChild(stateRow);
        _workerDockMarkFrame=new PanelContainer{CustomMinimumSize=new Vector2(20,20),
            SizeFlagsVertical=SizeFlags.ShrinkCenter,MouseFilter=MouseFilterEnum.Stop};
        stateRow.AddChild(_workerDockMarkFrame);
        _workerDockMarkIcon=new TextureRect{CustomMinimumSize=new Vector2(14,14),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=MouseFilterEnum.Ignore};
        _workerDockMarkFrame.AddChild(_workerDockMarkIcon);
        _workerDockStatus=new Label{ClipText=true,SizeFlagsHorizontal=SizeFlags.ExpandFill,
            TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis,VerticalAlignment=VerticalAlignment.Center};
        GaAtlasMaterial.Caption(_workerDockStatus);stateRow.AddChild(_workerDockStatus);
        var utilities=new HBoxContainer{SizeFlagsVertical=SizeFlags.ShrinkBegin};
        utilities.AddThemeConstantOverride("separation",3);header.AddChild(utilities);
        _workerDockDetails=GaAtlasIconography.Action(GaAtlasGlyph.Info,"Detailed orders, costs and nutrition");
        GaAtlasWorkerArt.Utility(_workerDockDetails);_workerDockDetails.ToggleMode=true;utilities.AddChild(_workerDockDetails);
        var close=GaAtlasIconography.Action(GaAtlasGlyph.Close,"Close (Esc)");
        GaAtlasWorkerArt.Utility(close);utilities.AddChild(close);
        close.Pressed+=()=>_workerContextDialog.Hide();
        _tileWorkerRow=new HBoxContainer();dock.AddChild(_tileWorkerRow);
        _tileWorkerPrevious=GaAtlasIconography.Action(GaAtlasGlyph.Previous,"Previous worker on this tile");
        GaAtlasWorkerArt.Utility(_tileWorkerPrevious);_tileWorkerRow.AddChild(_tileWorkerPrevious);
        _tileWorkerLabel=new Label{SizeFlagsHorizontal=SizeFlags.ExpandFill,ClipText=true,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        GaAtlasMaterial.Type(_tileWorkerLabel,11,GaAtlasMaterial.Muted);_tileWorkerRow.AddChild(_tileWorkerLabel);
        var conditionSlot=new VBoxContainer{SizeFlagsVertical=SizeFlags.ShrinkCenter};
        conditionSlot.AddThemeConstantOverride("separation",0);_tileWorkerRow.AddChild(conditionSlot);
        var conditionCaption=new Label{Text="HUMAN EFFICIENCY",ClipText=true};
        GaAtlasMaterial.Type(conditionCaption,10,GaAtlasMaterial.Muted);conditionSlot.AddChild(conditionCaption);
        _workerDockEfficiency=GaAtlasIconography.Metric(conditionSlot,GaAtlasGlyph.Nutrition,"Nutrition efficiency");
        _workerDockEfficiency.ClipText=true;
        _workerDockEfficiency.CustomMinimumSize=new Vector2(150,0);
        GaAtlasMaterial.MetricValue(_workerDockEfficiency);
        _workerDockEfficiency.AddThemeFontSizeOverride("font_size",19);
        _tileWorkerNext=GaAtlasIconography.Action(GaAtlasGlyph.Next,"Next worker on this tile");
        GaAtlasWorkerArt.Utility(_tileWorkerNext);_tileWorkerRow.AddChild(_tileWorkerNext);
        _tileWorkerPrevious.Pressed+=()=>CycleTileWorker(-1);
        _tileWorkerNext.Pressed+=()=>CycleTileWorker(1);
        GaAtlasMaterial.Rule(dock);
        var commandHeading=new HBoxContainer();dock.AddChild(commandHeading);
        _workerCommandCaption=new Label{Text="COMMANDS",ClipText=true,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Type(_workerCommandCaption,11,GaAtlasMaterial.Brass);commandHeading.AddChild(_workerCommandCaption);
        var commandHint=new Label{Text="E publishes · X cancels",ClipText=true,SizeFlagsHorizontal=SizeFlags.ExpandFill,
            HorizontalAlignment=HorizontalAlignment.Right};
        GaAtlasMaterial.Type(commandHint,10,GaAtlasMaterial.Muted);commandHeading.AddChild(commandHint);
        // One fixed-height horizontal strip. More commands scroll rather
        // than expanding the panel or moving its navigation controls.
        _workerActionViewport=new ScrollContainer{CustomMinimumSize=new Vector2(0,WorkerActionHeight),
            HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode=ScrollContainer.ScrollMode.Disabled};
        dock.AddChild(_workerActionViewport);
        GaAtlasWorkerArt.ScrollRail(_workerActionViewport);
        _workerDockActions=new HBoxContainer();_workerActionViewport.AddChild(_workerDockActions);
        _workerDockActions.AddThemeConstantOverride("separation",4);
        // Preserve exact inspection and deliberate map placement in an
        // optional advanced view; the normal command path has no form.
        _workerDetailTabs=new HBoxContainer{Visible=false};
        _workerDetailTabs.AddThemeConstantOverride("separation",4);dock.AddChild(_workerDetailTabs);
        Button DetailTab(string caption)
        {
            var button=new Button{Text=caption,ToggleMode=true,FocusMode=FocusModeEnum.None,
                SizeFlagsHorizontal=SizeFlags.ExpandFill};
            GaAtlasWorkerArt.TextControl(button,tab:true);
            _workerDetailTabs.AddChild(button);return button;
        }
        _workerConditionTab=DetailTab("CONDITION");
        _workerOrdersTab=DetailTab("ORDERS");
        _workerConditionTab.Pressed+=()=>SelectWorkerDetailPage(false);
        _workerOrdersTab.Pressed+=()=>SelectWorkerDetailPage(true);
        _workerAdvanced=new ScrollContainer{Visible=false,CustomMinimumSize=new Vector2(0,WorkerDetailHeight),
            HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,VerticalScrollMode=ScrollContainer.ScrollMode.Auto};
        dock.AddChild(_workerAdvanced);
        GaAtlasWorkerArt.ScrollRail(_workerAdvanced);
        _workerDockDetails.Pressed+=()=>{
            _workerAdvanced.Visible=!_workerAdvanced.Visible;
            _workerDetailTabs.Visible=_workerAdvanced.Visible;
            _workerDockDetails.SetPressedNoSignal(_workerAdvanced.Visible);
            RefreshWorkerDecisionSignal();
            GaHudMotion.SetDisclosure(_workerAdvanced,_workerAdvanced.Visible);
            _workerContextDialog.ResetSize();RequestMapRedraw();
        };
        var pageHost=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _workerAdvanced.AddChild(pageHost);
        _workerConditionPage=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _workerConditionPage.AddThemeConstantOverride("separation",6);pageHost.AddChild(_workerConditionPage);
        _workerOrdersPage=new VBoxContainer{Visible=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _workerOrdersPage.AddThemeConstantOverride("separation",6);pageHost.AddChild(_workerOrdersPage);
        var body=_workerConditionPage;
        GaAtlasMaterial.Section(body,"HUMAN CONDITION");
        _workerNutritionState=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,ClipText=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Caption(_workerNutritionState);body.AddChild(_workerNutritionState);
        var conditionFrame=new PanelContainer();
        conditionFrame.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(
            new Color("#1f3238"),GaAtlasMaterial.Rim,3,7,1));
        body.AddChild(conditionFrame);
        var condition=new HBoxContainer();conditionFrame.AddChild(condition);
        Label Measure(string name)
        {
            var column=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
            condition.AddChild(column);
            var caption=new Label{Text=name,ClipText=true};GaAtlasMaterial.Caption(caption);column.AddChild(caption);
            var value=new Label{ClipText=true};GaAtlasMaterial.Type(value,21,GaAtlasWorkerArt.Ivory);column.AddChild(value);
            return value;
        }
        _workerNutritionTarget=Measure("Diet target");
        _workerNutritionDelta=Measure("Last change");
        GaAtlasMaterial.Section(body,"FOOD RECEIVED");
        var food=new GridContainer{Columns=2,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        food.AddThemeConstantOverride("h_separation",12);body.AddChild(food);
        for(uint id=3;id<=8;id++)
        {
            var item=new CommodityId(id);
            var row=new HBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
            food.AddChild(row);
            var glyph=new TextureRect{Texture=GaResourceIconography.Get(GaResourceGlyph.Crop),
                CustomMinimumSize=new Vector2(16,16),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,Modulate=GaResourceIconography.Ink(GaResourceGlyph.Crop),
                MouseFilter=MouseFilterEnum.Ignore};
            row.AddChild(glyph);
            var name=new Label{Text=ItemReading(item),ClipText=true,SizeFlagsHorizontal=SizeFlags.ExpandFill};
            GaAtlasMaterial.Caption(name);row.AddChild(name);
            var value=new Label{Text="—",ClipText=true,CustomMinimumSize=new Vector2(76,0),
                HorizontalAlignment=HorizontalAlignment.Right};
            GaAtlasMaterial.Reading(value);row.AddChild(value);_workerFoodValues.Add(item,value);
        }
        _workerNutritionReceipt=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,ClipText=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Caption(_workerNutritionReceipt);body.AddChild(_workerNutritionReceipt);
        body=_workerOrdersPage;
        GaAtlasMaterial.Section(body,"ASSIGNMENT & ORDERS");
        _workerContextSummary=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,ClipText=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Reading(_workerContextSummary);body.AddChild(_workerContextSummary);
        _workerDecisionSignal=new Label{Visible=false,AutowrapMode=TextServer.AutowrapMode.WordSmart,ClipText=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Caption(_workerDecisionSignal);body.AddChild(_workerDecisionSignal);
        _workerContextOptions=new OptionButton{FitToLongestItem=false,ClipText=true,FocusMode=FocusModeEnum.None};
        GaAtlasWorkerArt.TextControl(_workerContextOptions);body.AddChild(_workerContextOptions);
        _workerContextQueue=new Button{Text="Queue order",FocusMode=FocusModeEnum.None};GaAtlasWorkerArt.TextControl(_workerContextQueue,primary:true);body.AddChild(_workerContextQueue);
        _workerContextRemove=new Button{Text="Remove this worker's draft",FocusMode=FocusModeEnum.None};
        GaAtlasWorkerArt.TextControl(_workerContextRemove);
        body.AddChild(_workerContextRemove);
        _workerContextRemove.Pressed+=()=>{
            Execute(()=>{
                _contextDrafts.Remove(_selected);
                _contextMoves.Remove(_selected);
                _moveArmed=false;
            });
            _workerContextDialog.Hide();
        };
        // The outer scroll viewport clips content; wrapping labels must
        // contribute their full line height to the VBox's minimum size.
        // ClipText on a wrapping Label can collapse the allotted height.
        var hint=new Label{Text="E publishes · X cancels · One draft per worker",
            AutowrapMode=TextServer.AutowrapMode.WordSmart,ClipText=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Caption(hint);body.AddChild(hint);
        SelectWorkerDetailPage(false);
        _workerContextOptions.ItemSelected+=_=>{RefreshWorkerContextDetails();RefreshWorkerDecisionSignal();_workerContextDialog.ResetSize();};
        _workerContextQueue.Pressed+=()=>{
            int index=_workerContextOptions.Selected;
            if(index>=0&&index<_workerContextChoices.Count&&IsPlacementChoice(_workerContextChoices[index]))
            {
                BeginConstructionPlacement(_workerContextChoices[index]);return;
            }
            Execute(QueueWorkerContext);
            if(_contextDrafts.TryGetValue(_selected,out var queued)&&
                _workerContextOptions.Selected>=0&&queued==_workerContextChoices[_workerContextOptions.Selected])
                _workerContextDialog.Hide();
        };
    }

    private void SelectWorkerDetailPage(bool orders)
    {
        _workerOrdersSelected=orders;
        _workerConditionPage.Visible=!orders;
        _workerOrdersPage.Visible=orders;
        _workerConditionTab.SetPressedNoSignal(!orders);
        _workerOrdersTab.SetPressedNoSignal(orders);
        _workerAdvanced.ScrollVertical=0;
    }

    private void CycleTileWorker(int direction)
    {
        if(!_workerContextDialog.Visible||_atlas||_geographyReview||!_actorSelected||
            _tileWorkerIds.Length<2||(direction!=-1&&direction!=1))return;
        int index=Array.IndexOf(_tileWorkerIds,_selected);
        if(index<0)return;
        var id=_tileWorkerIds[(index+direction+_tileWorkerIds.Length)%_tileWorkerIds.Length];
        var current=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        var next=_state.Workers.FirstOrDefault(w=>w.Worker==id);
        if(current is null||next is null||next.Tile!=current.Tile||id==_selected)return;
        bool expanded=_workerAdvanced.Visible;
        _selected=id;_selectedTile=next.Tile;_moveArmed=false;
        SyncRecomposedWorkerSelection();
        RefreshRecomposedSelection();
        RebuildWorkerContext(expanded);
    }

    private void OpenWorkerContext()
    {
        SelectWorkerDetailPage(false);
        RebuildWorkerContext(false);
    }

    private void RefreshOpenWorkerContext()
        =>RebuildWorkerContext(_workerDockDisplayed==_selected&&_workerAdvanced.Visible);

    private void RebuildWorkerContext(bool expanded)
    {
        // Keep inspection state, not an old authorization. Re-read quotes
        // and the accepted nutrition record on each refresh.
        SuefWorkerContextChoice? prior=null;
        if(expanded&&_workerDockDisplayed==_selected&&_workerContextOptions.Selected>=0&&
            _workerContextOptions.Selected<_workerContextChoices.Count)
            prior=_workerContextChoices[_workerContextOptions.Selected];
        CancelConstructionPlacement();
        CancelPrimaryProspecting();
        if(!_workerContextEnabled||_atlas||_geographyReview||!_actorSelected)
            throw new InvalidOperationException("Select an owned worker in tactical view.");
        _workerContextQuotes=WorkerContextSession.WorkerContextChoices(_selected);
        // Keep economic quotes separate from the menu projection. One row
        // per road action/tier, with an affordable representative if possible.
        var menu=new List<SuefWorkerContextChoice>();
        foreach(var quote in _workerContextQuotes)
        {
            int existing=quote.RoadNeighbor.HasValue?menu.FindIndex(c=>SameRoadPlacement(c,quote)):-1;
            if(existing<0)menu.Add(quote);
            else if(!CanQueueContextChoice(menu[existing])&&CanQueueContextChoice(quote))menu[existing]=quote;
        }
        _workerContextChoices=menu.AsReadOnly();
        _workerContextOptions.Clear();
        foreach(var choice in _workerContextChoices)
        {
            bool allowed=CanQueueContextChoice(choice);
            _workerContextOptions.AddItem(WorkerContextMenuName(choice)+(allowed?"":" | unavailable in draft"));
            _workerContextOptions.SetItemDisabled(_workerContextOptions.ItemCount-1,!allowed);
        }
        int first=Enumerable.Range(0,_workerContextChoices.Count)
            .Where(i=>CanQueueContextChoice(_workerContextChoices[i])).DefaultIfEmpty(-1).First();
        if(prior is not null)
        {
            int match=menu.FindIndex(q=>CanQueueContextChoice(q)&&
                (prior.RoadNeighbor.HasValue?SameRoadPlacement(q,prior):
                    q.Action==prior.Action&&q.Target==prior.Target&&q.Commodity==prior.Commodity&&q.NextLevel==prior.NextLevel));
            if(match>=0)first=match;
        }
        _workerContextOptions.Select(first);
        if(_workerDockDisplayed!=_selected)
        {
            _workerAdvanced.ScrollVertical=0;
            _workerActionViewport.ScrollHorizontal=0;
        }
        _workerDockDisplayed=_selected;
        _workerAdvanced.Visible=expanded;_workerDetailTabs.Visible=expanded;
        _workerDockDetails.SetPressedNoSignal(expanded);
        RefreshWorkerContextDetails();
        RefreshWorkerDock();
        RefreshWorkerDecisionSignal();
        ClearTerrainHover();
        _workerContextDialog.Show();
        _workerContextDialog.ResetSize();
        RequestMapRedraw();
    }

    // Called only when the map redraws; never queries the economic engine.
    private void PositionWorkerContext(Vector2? point)
    {
        if(_workerContextDialog is null||!_workerContextDialog.Visible)return;
        if(_atlas||_geographyReview||!_actorSelected||point is not { } anchor||
            !new Rect2(Vector2.Zero,_canvas.Size).HasPoint(anchor))
        { _workerContextDialog.Hide();return; }
        if(_workerPlacement.HasPlacement)
        {
            _workerPlacement.Apply();return;
        }
        var size=_workerContextDialog.Size;
        // A stable bottom-center command dock, not a panel over the
        // selected sprite or its neighboring land.
        _workerContextDialog.Position=new Vector2(
            Mathf.Max(8,(_canvas.Size.X-size.X)*.5f),
            Mathf.Max(8,_canvas.Size.Y-size.Y-76));
    }

    // Read-only presentation of the accepted nutrition record. A
    // positive but tiny coefficient must never be displayed as zero.
    // The only cutoffs are exact zero and the existing unit multiplier.
    private static string NutritionStatus(System.Numerics.BigInteger? efficiency)
        =>efficiency is null?"—":efficiency.Value.IsZero?"Zero":
            efficiency.Value<1_000_000?"Reduced":efficiency.Value==1_000_000?"Normal":"Above normal";

    private static string NutritionDetail(SuefOwnNutritionEvidence? nutrition)
    {
        if(nutrition is null)return "Nutrition: not yet observed. End a turn to see accepted evidence.";
        string detail=$"Nutrition: {NutritionStatus(nutrition.EfficiencyMicro)} | exact efficiency {FormatMicro(nutrition.EfficiencyMicro)}x (turn {nutrition.Cycle})";
        if(nutrition.PriorConditionMicro is { } prior&&nutrition.DietTargetMicro is { } target)
        {
            var change=nutrition.EfficiencyMicro-prior;
            detail+=$"\nDiet target {FormatMicro(target)}x | last change {(change.Sign>0?"+":"")}{FormatMicro(change)}x";
        }
        if(nutrition.EfficiencyMicro.IsZero)
            detail+="\nNutrition efficiency is zero; assigning production alone cannot restore this multiplier.";
        else if(nutrition.EfficiencyMicro<1_000_000)
            detail+="\nNutrition reduces productive efficiency.";
        if(nutrition.Inherited)
            return detail+"\nInherited efficiency; no individual food receipt for this close.";
        return detail+(nutrition.Food.Count==0?"\nNo food recorded in this close.":
            "\nFood consumed: "+string.Join(", ",nutrition.Food.Select(f=>$"{ItemReading(f.Commodity)} {FormatMicro(f.ConsumedMicro)}")));
    }

    private static string NutritionTargetReading(SuefOwnNutritionEvidence? nutrition)
        =>nutrition?.DietTargetMicro is { } target?$"{FormatMicro(target)}x":"—";
    private static string NutritionDeltaReading(SuefOwnNutritionEvidence? nutrition)
    {
        if(nutrition?.PriorConditionMicro is not { } prior)return "—";
        var delta=nutrition.EfficiencyMicro-prior;
        return $"{(delta.Sign>0?"+":"")}{FormatMicro(delta)}x";
    }
    private static string NutritionFoodReading(SuefOwnNutritionEvidence? nutrition,CommodityId item)
    {
        if(nutrition is null||nutrition.Inherited)return "—";
        foreach(var food in nutrition.Food)
            if(food.Commodity==item)return FormatMicro(food.ConsumedMicro);
        return "—";
    }
    private static string NutritionStateReading(SuefOwnNutritionEvidence? nutrition)
        =>nutrition is null?"Not yet observed":$"{NutritionStatus(nutrition.EfficiencyMicro)} · Turn {nutrition.Cycle}";
    private static string NutritionReceiptReading(SuefOwnNutritionEvidence? nutrition)
        =>nutrition is null?"End a turn to see accepted evidence.":
            nutrition.Inherited?"Inherited efficiency; no individual food receipt for this close.":
            nutrition.Food.Count==0?"No food recorded in this close.":
            nutrition.EfficiencyMicro.IsZero?"Zero efficiency: assigning production alone cannot restore it.":
            nutrition.EfficiencyMicro<1_000_000?"Nutrition reduces productive efficiency.":"Accepted food receipts · exact quantities";
    private void RefreshWorkerNutrition(SuefOwnNutritionEvidence? nutrition)
    {
        _workerNutritionState.Text=NutritionStateReading(nutrition);
        _workerNutritionState.TooltipText=NutritionDetail(nutrition);
        _workerNutritionTarget.Text=NutritionTargetReading(nutrition);
        _workerNutritionTarget.TooltipText=_workerNutritionTarget.Text;
        _workerNutritionDelta.Text=NutritionDeltaReading(nutrition);
        _workerNutritionDelta.TooltipText=_workerNutritionDelta.Text;
        int sign=nutrition?.PriorConditionMicro is { } prior?(nutrition.EfficiencyMicro-prior).Sign:0;
        _workerNutritionDelta.AddThemeColorOverride("font_color",sign>0?GaAtlasMaterial.Recovery:
            sign<0?GaAtlasMaterial.Decline:GaAtlasMaterial.Muted);
        foreach(var (item,value) in _workerFoodValues)
        {
            value.Text=NutritionFoodReading(nutrition,item);
            value.TooltipText=value.Text;
            value.AddThemeColorOverride("font_color",value.Text is "0" or "—"?GaAtlasMaterial.Muted:GaAtlasMaterial.Ink);
        }
        _workerNutritionReceipt.Text=NutritionReceiptReading(nutrition);
    }

    // Smoke reads every independent visible field against the exact scoped
    // evidence instead of asserting a single concatenated label.
    private bool WorkerNutritionMatches(SuefOwnNutritionEvidence? nutrition)
        =>_workerNutritionState.Text==NutritionStateReading(nutrition)&&
            _workerNutritionState.TooltipText==NutritionDetail(nutrition)&&
            _workerNutritionTarget.Text==NutritionTargetReading(nutrition)&&
            _workerNutritionDelta.Text==NutritionDeltaReading(nutrition)&&
            _workerNutritionReceipt.Text==NutritionReceiptReading(nutrition)&&
            _workerFoodValues.Count==6&&_workerFoodValues.All(p=>p.Value.Text==NutritionFoodReading(nutrition,p.Key));

    private void RefreshWorkerContextDetails()
    {
        var w=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        int i=_workerContextOptions.Selected;
        bool valid=i>=0&&i<_workerContextChoices.Count;
        _workerContextSummary.Text=w is null?"No selected worker":
            $"{w.Activity} | {ItemReading(w.Commodity)}\nTile {w.Tile.FineStrategicCellId.Value}";
        RefreshWorkerNutrition(w is null?null:WorkerContextSession.ReadOwnNutritionEvidence(_selected));
        if(WorkerContextSession.ActiveProductiveOrder(_selected) is { } projectId&&
            _state.OwnProductiveProjects.SingleOrDefault(p=>p.Id==projectId) is { } active)
            _workerContextSummary.Text+=$"\nAssigned: {ProductiveName(active.Target)} | work {FormatMicro(active.CompletedWorkMicro)}/{FormatMicro(active.RequiredWorkMicro)} (continues on E)";
        if(WorkerContextSession.PendingProductionFollowup(_selected) is { } automatic)
            _workerContextSummary.Text+=$"\nAccepted: produce {ItemReading(automatic.Commodity)} on next E (new orders override).";
        if(WorkerContextSession.ActiveRoadOrder(_selected) is { } roadId&&
            _state.OwnGroundProjects.SingleOrDefault(p=>p.Id==roadId) is { } road)
            _workerContextSummary.Text+=$"\nAssigned: road | work {FormatMicro(road.CompletedWorkMicro)}/{FormatMicro(road.RequiredWorkMicro)} (continues on E)";
        if(valid)
        {
            var choice=_workerContextChoices[i];
            if(choice.RoadNeighbor.HasValue)
            {
                var targets=RoadPlacementChoices(choice).ToArray();
                _workerContextSummary.Text+=$"\n{targets.Length} available road endpoint(s). Hover over the map for exact cash and work.";
            }
            else _workerContextSummary.Text+=$"\nCash required: {FormatMicro(choice.MoneyMicro)}\nRequired work: {FormatMicro(choice.WorkMicro)} worker-turns";
            var impact=FoodAssignmentImpact(choice);
            if(impact.Length!=0)_workerContextSummary.Text+="\n"+impact;
        }
        else _workerContextSummary.Text+="\nNo affordable local order.";
        _workerContextSummary.Text+=$"\nDraft total: {FormatMicro(ContextDraftMoney(null)+ContextPurchaseMoney())}";
        _workerContextQueue.Text=valid&&IsPlacementChoice(_workerContextChoices[i])?"Place on map":"Queue order";
        _workerContextQueue.Disabled=!valid||!CanQueueContextChoice(_workerContextChoices[i]);
        _workerContextRemove.Disabled=!_contextDrafts.ContainsKey(_selected)&&!_contextMoves.ContainsKey(_selected);
    }

    private void RefreshWorkerDock()
    {
        var w=_state.Workers.Single(w=>w.Worker==_selected);
        _workerDockIdentity.Text=w.DisplayName??$"Worker {w.Worker.Value}";
        _workerDockIdentity.TooltipText=_workerDockIdentity.Text+"\nDrag name to move window";
        // Owner-scoped snapshot only; never infer workers in hidden tiles
        // or rescan the market. Stable local IDs, independent of global row.
        var local=_state.Workers.Where(other=>other.Tile==w.Tile).OrderBy(other=>other.Worker.Value).ToArray();
        _tileWorkerIds=local.Select(other=>other.Worker).ToArray();
        int localIndex=Array.IndexOf(_tileWorkerIds,_selected);
        _tileWorkerLabel.Text=$"Tile {w.Tile.FineStrategicCellId.Value} · {localIndex+1}/{local.Length}";
        _tileWorkerPrevious.Disabled=_tileWorkerNext.Disabled=local.Length<2;
        // Reserve both arrow slots even for a singleton; transparent and
        // disabled buttons cannot receive commands and do not move the row.
        _tileWorkerPrevious.Modulate=_tileWorkerNext.Modulate=local.Length>1?Colors.White:new Color(1,1,1,0);
        var mark=ReadWorkerMark(w);
        _workerDockMarkIcon.Texture=mark.Icon;_workerDockMarkIcon.Modulate=mark.Ink;
        _workerDockMarkFrame.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(
            new Color("#20282c"),mark.Draft?WorkerDraftInk:new Color("#657176"),5,3,1));
        _workerDockMarkFrame.TooltipText=_contextDrafts.TryGetValue(w.Worker,out var prepared)?
            $"Prepared: {WorkerContextName(prepared)} | E publishes":
            _contextMoves.TryGetValue(w.Worker,out var moveIntent)?
                $"Prepared: move to tile {moveIntent.Target.FineStrategicCellId.Value} | E publishes":
                WorkerContextSession.PendingProductionFollowup(w.Worker) is { } automatic?
                    $"Accepted follow-up: produce {ItemReading(automatic.Commodity)} on next E; new orders override.":
                    $"Accepted activity: {WorkerBadge(w)}";
        _workerDockStatus.Text=mark.Draft?"Order prepared":WorkerBadge(w) switch
        {
            "Idle"=>"Awaiting orders","Move"=>"Traveling","Road"=>"Building road","Build"=>"Construction",
            "Farm"=>"Producing · "+ItemReading(w.Commodity),"Log"=>"Producing · Wood",
            "Mine"=>"Producing · Stone",_=>"Working"
        };
        _workerDockStatus.TooltipText=_workerDockMarkFrame.TooltipText;
        _workerDockStatus.AddThemeColorOverride("font_color",mark.Draft?WorkerDraftInk:GaAtlasMaterial.Muted);
        var nutrition=WorkerContextSession.ReadOwnNutritionEvidence(_selected);
        _workerDockEfficiency.Text=NutritionStatus(nutrition?.EfficiencyMicro);
        if(_humanConditionInertia&&nutrition is not null)
        {
            var change=nutrition.PriorConditionMicro is { } prior?(nutrition.EfficiencyMicro-prior).Sign:0;
            _workerDockEfficiency.Text=$"{FormatMicro(nutrition.EfficiencyMicro)}x"+(nutrition.PriorConditionMicro is null?"":change<0?" ↓":change>0?" ↑":" →");
        }
        _workerDockEfficiency.AddThemeColorOverride("font_color",nutrition is null?GaAtlasMaterial.Muted:
            nutrition.EfficiencyMicro.IsZero?new Color("#e6a29a"):
            nutrition.EfficiencyMicro<1_000_000?GaAtlasMaterial.Brass:GaAtlasMaterial.Ink);
        ((Control)_workerDockEfficiency.GetParent()).TooltipText=NutritionDetail(nutrition);
        foreach(var child in _workerDockActions.GetChildren())
        {
            _workerDockActions.RemoveChild(child);child.QueueFree();
        }
        _workerDockChoices.Clear();
        var move=GaAtlasIconography.Action(GaAtlasGlyph.Move,"Move (G) — right-click a known adjacent destination");
        move.Disabled=_civilian.MoveChoices(_selected).Count==0;
        GaAtlasWorkerArt.Command(move,"Move",GaAtlasIconography.Neutral,false);
        _workerDockActions.AddChild(move);
        move.Pressed+=()=>{Execute(ArmRecomposedMove);_workerContextDialog.Hide();};
        // Exploration is a primary decision, not an advanced form.
        var prospect=GaAtlasIconography.Action(GaAtlasGlyph.Terrain,
            "Compare local natural resources | green = highest positive crop yield among disclosed sites");
        prospect.Name="PrimaryProspecting";
        GaAtlasWorkerArt.Command(prospect,"Survey",GaAtlasIconography.Neutral,false);
        _workerDockActions.AddChild(prospect);
        prospect.Pressed+=BeginPrimaryProspecting;
        foreach(var choice in _workerContextChoices.Where(CanQueueContextChoice))
        {
            var glyph=choice.Occupation switch
            {
                PhysicalWorkerOccupation.Forestry=>GaResourceGlyph.Wood,
                PhysicalWorkerOccupation.Mining=>GaResourceGlyph.Stone,
                _=>GaResourceGlyph.Crop
            };
            var button=new Button{FocusMode=FocusModeEnum.None};
            if(choice.RoadNeighbor.HasValue)
                GaResourceIconography.StyleIconButton(button,GaAtlasIconography.Get(GaAtlasGlyph.Road),GaAtlasIconography.Neutral);
            else if(choice.Action==SuefWorkerContextAction.Produce)
                GaResourceIconography.StyleIconButton(button,GaAtlasIconography.Get(GaAtlasGlyph.Produce),GaResourceIconography.Ink(glyph));
            else if(choice.Action==SuefWorkerContextAction.ContinueConstruction)
                GaResourceIconography.StyleIconButton(button,GaAtlasIconography.Get(GaAtlasGlyph.Build),GaResourceIconography.Ink(glyph));
            else
                GaResourceIconography.StyleIconButton(button,GaResourceIconography.Get(glyph),GaResourceIconography.Ink(glyph));
            string key=WorkerShortcut(choice.Action);
            button.TooltipText=WorkerContextMenuName(choice)+(key.Length==0?"":$" ({key})")+(choice.RoadNeighbor.HasValue?
                "\nChoose a highlighted endpoint for exact cost and work.":
                $"\nCash: {FormatMicro(choice.MoneyMicro)} | Work: {FormatMicro(choice.WorkMicro)} worker-turns")+
                "\nClick to prepare order; E publishes."+
                (choice.Action==SuefWorkerContextAction.Cultivate?
                    "\nAfter commissioning, production starts on the next turn automatically.":
                    w.Activity==PhysicalWorkerActivity.Producing&&
                    (choice.Action is SuefWorkerContextAction.Upgrade or SuefWorkerContextAction.BuildRoad or SuefWorkerContextAction.ContinueRoad or SuefWorkerContextAction.ContinueConstruction)?
                    "\nAfter completion, prior production resumes next turn if still admitted.":string.Empty);
            var impact=FoodAssignmentImpact(choice);
            if(impact.Length!=0)button.TooltipText+="\n"+impact;
            string family=glyph switch{GaResourceGlyph.Wood=>"Wood",GaResourceGlyph.Stone=>"Stone",_=>"Farm"};
            string caption=choice.Action switch
            {
                SuefWorkerContextAction.Cultivate=>"Cultivate",
                SuefWorkerContextAction.Produce=>family,
                SuefWorkerContextAction.ContinueConstruction=>"Continue",
                SuefWorkerContextAction.ContinueRoad=>"Continue",
                SuefWorkerContextAction.BuildRoad=>choice.NextLevel is { } roadLevel?$"Road L{roadLevel}":"Road",
                SuefWorkerContextAction.Upgrade=>choice.NextLevel is { } level?$"{family} L{level}":family,
                _=>"Work"
            };
            GaAtlasWorkerArt.Command(button,caption,choice.RoadNeighbor.HasValue?
                GaAtlasIconography.Neutral:GaResourceIconography.Ink(glyph),!choice.RoadNeighbor.HasValue);
            button.Pressed+=()=>QueueWorkerDockChoice(choice);
            _workerDockActions.AddChild(button);_workerDockChoices.Add(choice,button);
        }
        if(_contextDrafts.ContainsKey(_selected)||_contextMoves.ContainsKey(_selected))
        {
            var remove=GaAtlasIconography.Action(GaAtlasGlyph.Cancel,"Cancel this worker's prepared order");
            GaAtlasWorkerArt.Command(remove,"Cancel",GaAtlasIconography.Neutral,false);
            _workerDockActions.AddChild(remove);
            remove.Pressed+=()=>_workerContextRemove.EmitSignal(Button.SignalName.Pressed);
        }
        _workerCommandCaption.Text=_workerDockActions.GetChildCount()>6?"COMMANDS · SCROLL →":"COMMANDS";
    }

    private void QueueWorkerDockChoice(SuefWorkerContextChoice choice)
    {
        // Local productive orders already have an exact tile quote.
        // Only a genuine spatial choice needs a second map interaction.
        if(choice.RoadNeighbor.HasValue)
        {
            var targets=RoadPlacementChoices(choice).ToArray();
            if(targets.Length>1){BeginConstructionPlacement(choice);return;}
            if(targets.Length!=1)return;
            choice=targets[0];
        }
        Execute(()=>CommitWorkerContextChoice(choice));
        if(_contextDrafts.TryGetValue(choice.Worker,out var queued)&&queued==choice)
            _workerContextDialog.Hide();
    }

    private void QueueWorkerContext()
    {
        int i=_workerContextOptions.Selected;
        if(_atlas||!_actorSelected||i<0||i>=_workerContextChoices.Count)
            throw new InvalidOperationException("Select a current worker order.");
        var choice=_workerContextChoices[i];
        if(choice.Worker!=_selected)throw new InvalidOperationException("Worker selection changed.");
        CommitWorkerContextChoice(choice);
    }

    private void CommitWorkerContextChoice(SuefWorkerContextChoice choice)
    {
        if(_atlas||!_actorSelected||choice.Worker!=_selected)
            throw new InvalidOperationException("Select the current worker in tactical view.");
        WorkerContextSession.ValidateWorkerContext(_civilianView.OpeningHash,choice);
        if(!CanQueueContextChoice(choice))throw new InvalidOperationException("Choice exceeds draft budget or duplicates a new site.");
        _contextMoves.Remove(choice.Worker);
        _contextDrafts[choice.Worker]=choice;_moveArmed=false;
    }

    private bool ShowEconomicIndicators=>_workerContextEnabled&&!_atlas&&!_geographyReview&&_tacticalZoom>=.65f;

    // Accepted activity only. A continuing assignment can still have the
    // worker's previous occupation. A queued replacement is just a draft.
    private string WorkerBadge(SuefPlayerWorker worker)
    {
        if(worker.TravelDestination.HasValue||worker.Activity==PhysicalWorkerActivity.Traveling)return "Move";
        if(WorkerContextSession.ActiveRoadOrder(worker.Worker).HasValue)return "Road";
        if(WorkerContextSession.ActiveProductiveOrder(worker.Worker).HasValue)return "Build";
        if(worker.Activity!=PhysicalWorkerActivity.Producing)return "Idle";
        return worker.Occupation switch
        {
            PhysicalWorkerOccupation.Agriculture=>"Farm",
            PhysicalWorkerOccupation.Forestry=>"Log",
            PhysicalWorkerOccupation.Mining=>"Mine",
            _=>"Work"
        };
    }

    private void DrawEconomicIndicator(Vector2 at,string text,Color color)
    {
        var origin=at.Round()-new Vector2(20,0);
        _canvas.DrawStringOutline(ThemeDB.FallbackFont,origin,text,HorizontalAlignment.Center,40,12,4,Colors.Black);
        _canvas.DrawString(ThemeDB.FallbackFont,origin,text,HorizontalAlignment.Center,40,12,color);
    }

    private async System.Threading.Tasks.Task RunWorkerContextSmoke()
    {
        if(_state.Turn!=0UL||_state.OwnProductiveProjects.Count!=0||_state.Workers.Count!=1||
            _civilianInspector.Visible||_state.CashScaled!=0||_civilianView.CanPurchaseWorker||_map.Turn!=0UL)
            throw new InvalidOperationException("Expected genuine revision-zero provincial opening without capital or cash.");
        var opening=_civilianView.OpeningHash;
        var initialFlagTexture=_civilianFlagTexture;
        // Pure display boundary fixtures, never mutate the accepted treasury.
        var treasuryCent=GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*10_000;
        var treasuryLarge=System.Numerics.BigInteger.Pow(10,30);
        var treasuryCases=new (System.Numerics.BigInteger Cash,string Expected)[]{
            (0,"0.00"),(161*treasuryCent,"1.61"),(-161*treasuryCent,"-1.61"),
            (-61*treasuryCent,"-0.61"),(-100*treasuryCent,"-1.00"),
            (161*treasuryCent+treasuryCent/2,"1.62"),(-161*treasuryCent-treasuryCent/2,"-1.62"),
            (161*treasuryCent+treasuryCent/2-1,"1.61"),(-161*treasuryCent-treasuryCent/2+1,"-1.61"),
            (199*treasuryCent+treasuryCent/2,"2.00"),(-199*treasuryCent-treasuryCent/2,"-2.00"),
            (1,"<0.01"),(-1,"-<0.01"),(treasuryCent-1,"<0.01"),(1-treasuryCent,"-<0.01"),
            (treasuryCent,"0.01"),(-treasuryCent,"-0.01"),
            (-(treasuryLarge*100+61)*treasuryCent,"-"+treasuryLarge.ToString(System.Globalization.CultureInfo.InvariantCulture)+".61")
        };
        foreach(var treasuryCase in treasuryCases)
            if(CompactTreasuryReading(treasuryCase.Cash)!=treasuryCase.Expected)
                throw new InvalidOperationException($"Signed treasury reading mismatch: {treasuryCase.Cash} -> {CompactTreasuryReading(treasuryCase.Cash)}; expected {treasuryCase.Expected}.");
        if(_treasury.Text!="0.00"||_civilian.Read().OpeningHash!=opening||_state.CashScaled!=0||HasRecomposedDraft)
            throw new InvalidOperationException("Treasury presentation changed accepted opening.");
        GD.Print("GA_PLAYABILITY07_TREASURY_PASS sign=true rounding=true subcent=true large=true readonly=true");
        if(!SupportsFlagRoster(new[]{1UL,7UL}) ||
            SupportsFlagRoster(Enumerable.Range(1,24).Select(i=>(ulong)i).ToArray()) ||
            SupportsFlagRoster(new[]{1UL,1UL}) ||
            SupportsFlagRoster(new[]{0UL,1UL}))
            throw new InvalidOperationException("Flag roster support contract failed.");
        void TraceHash()
        {
            VerifyCivilianFlagHud();
            if(_treasury.Text!=CompactTreasuryReading(_state.CashScaled)||
                ((Control)_treasury.GetParent()).TooltipText!=$"Treasury: {MoneyReading(_state.CashScaled)}")
                throw new InvalidOperationException("Treasury HUD does not match accepted cash.");
            if(!ReferenceEquals(initialFlagTexture,_civilianFlagTexture))
                throw new InvalidOperationException("Flag changed during accepted turns.");
            GD.Print($"GA_ECON_GROWTH24_HASH turn={_state.Turn} hash={_civilian.Read().OpeningHash.HexDigest}");
        }
        TraceHash();
        VerifyOwnClosePanel();
        _ownCloseToggle.EmitSignal(Button.SignalName.Pressed);
        if(_ownClosePanel!.Visible)throw new InvalidOperationException("Genesis close report did not close.");
        GD.Print("GA_ECON_GROWTH35_GENESIS_PASS unobserved=true readonly=true");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        var hudButtons=new[]{_mapMode,_civilianInspectorToggle,_advance,_workerContextOpen,_ownCloseToggle};
        var hudRects=hudButtons.Select(b=>b.GetGlobalRect()).ToArray();
        var hudViewport=_canvas.Size;
        var preparedMetric=_atlasPreparedCount??throw new InvalidOperationException("Missing prepared-order HUD.");
        var preparedRect=((Control)preparedMetric.GetParent()).GetGlobalRect();
        var advanceRect=_advance.GetGlobalRect();
        void CheckPreparedHud(int expected)
        {
            if(!preparedMetric.IsVisibleInTree()||preparedMetric.Text!=expected.ToString()||
                ContextDraftCount!=expected||
                preparedMetric.GetThemeColor("font_color")!=(expected>0?GaAtlasMaterial.Brass:GaAtlasMaterial.Muted)||
                !((Control)preparedMetric.GetParent()).TooltipText.Contains(expected==0?"No newly prepared orders":$"Prepared orders: {expected}")||
                !_advance.TooltipText.Contains(expected==0?"No newly prepared orders":$"Prepared orders: {expected}"))
                throw new InvalidOperationException("Prepared-order HUD does not reflect actual unpublished orders.");
        }
        CheckPreparedHud(0);
        void ClickPreparedOrders()=>_preparedOrderInstrument.EmitSignal(Control.SignalName.GuiInput,
            new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left});
        ClickPreparedOrders();
        if(_preparedOrderPanel?.Visible!=true||!_preparedOrderText.Text.Contains("No newly prepared orders.")||
            _civilian.Read().OpeningHash!=opening||HasRecomposedDraft)
            throw new InvalidOperationException("Prepared order inspection changed the opening.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
        if(_preparedOrderPanel.Visible)throw new InvalidOperationException("Escape did not close prepared order inspection.");
        void CheckAtlasControls()
        {
            if(hudButtons.Where((b,i)=>b.Text.Length!=0||b.Icon is null||
                b.GetGlobalRect()!=hudRects[i]||b.TooltipText.Length==0).Any()||
                _canvas.Size!=hudViewport||_civilian.Read().OpeningHash!=opening||HasRecomposedDraft)
                throw new InvalidOperationException("Atlas controls changed hitboxes or accepted authority.");
        }
        if(_treasury.Text!="0.00"||_population.Text!="1"||_turn.Text!="0"||
            !ReferenceEquals(_mapMode.Icon,GaAtlasIconography.Get(GaAtlasGlyph.Globe)))
            throw new InvalidOperationException("Atlas opening metrics mismatch.");
        CheckAtlasControls();
        _civilianInspectorToggle.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(!_civilianInspector.Visible||!_civilianInspectorToggle.ButtonPressed)
            throw new InvalidOperationException("Atlas tools did not open.");
        CheckAtlasControls();
        _civilianInspectorToggle.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(_civilianInspector.Visible||_civilianInspectorToggle.ButtonPressed)
            throw new InvalidOperationException("Atlas tools did not close.");
        CheckAtlasControls();
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } atlasFolder)
        {
            System.IO.Directory.CreateDirectory(atlasFolder);
            RequestMapRedraw();
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var atlasImage=GetViewport().GetTexture().GetImage();
            if(atlasImage.SavePng(System.IO.Path.Combine(atlasFolder,"atlas-hud.png"))!=Error.Ok)
                throw new InvalidOperationException("Atlas HUD capture failed.");
        }
        GD.Print("GA_UI_PRODUCTION02_HUD_PASS icons=5 metrics=3 stable=true tools=true readonly=true");
        // Verify actual live controls, not just detached sample cards.
        var liveSurfaces=new[]{
            ((PanelContainer)_advance.GetParent().GetParent(),GaAtlasSurface.Instrument),
            (_workerContextDialog,GaAtlasSurface.WorkerCommand),
            (_ownClosePanel!,GaAtlasSurface.Window),
            (_terrainHoverPanel!,GaAtlasSurface.Tooltip),
            (_terrainLensBar!,GaAtlasSurface.Instrument)
        };
        foreach(var (panel,role) in liveSurfaces)
            if(!ReferenceEquals(panel.GetThemeStylebox("panel"),GaAtlasMaterial.Surface(role)))
                throw new InvalidOperationException("Live atlas component missed Meridian surface role "+role);
        var primary=(StyleBoxFlat)_advance.GetThemeStylebox("normal");
        var instrument=(StyleBoxFlat)_mapMode.GetThemeStylebox("normal");
        if(primary.BgColor==instrument.BgColor||
            primary.CornerRadiusTopLeft==instrument.CornerRadiusTopLeft||
            primary.GetMinimumSize()!=instrument.GetMinimumSize())
            throw new InvalidOperationException("Primary turn action lost its distinct visual hierarchy.");
        foreach(var button in hudButtons.Concat(_terrainLensButtons.Values))
        {
            var minimum=button.GetThemeStylebox("normal").GetMinimumSize();
            foreach(var state in new[]{"hover","pressed","hover_pressed","disabled"})
                if(button.GetThemeStylebox(state).GetMinimumSize()!=minimum)
                    throw new InvalidOperationException("Meridian control geometry changed with state.");
        }
        VerifyOwnClosePanel();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } meridianFolder)
        {
            System.IO.Directory.CreateDirectory(meridianFolder);
            using var meridianImage=GetViewport().GetTexture().GetImage();
            if(meridianImage.SavePng(System.IO.Path.Combine(meridianFolder,"meridian-window.png"))!=Error.Ok)
                throw new InvalidOperationException("Meridian report capture failed.");
        }
        _ownCloseToggle.EmitSignal(Button.SignalName.Pressed);
        if(_ownClosePanel!.Visible||_civilian.Read().OpeningHash!=opening||HasRecomposedDraft||
            _canvas.Size!=hudViewport)
            throw new InvalidOperationException("Meridian window affected accepted authority or viewport.");
        GD.Print("GA_UI_VISUAL_FOUNDATION02_PASS roles=4 live=true primary=true stable=true readonly=true");
        if(_atlasScaleIndicator is null||_atlasScaleIndicator.Text!="G"+_map.Physical.M||
            _strategicAtlasRail is null||_strategicAtlasRail.Visible||!_terrainLensBar!.Visible)
            throw new InvalidOperationException("Local opening must expose tactical, not strategic, instruments.");
        ProvinceRow ClickOwnProvince()
        {
            var source=StrategicSource();
            var id=source.Membership[_state.Workers.Single().Tile];
            var target=ProjectStrategic().Provinces.Single(p=>p.Row.Region.Id==id);
            if(HitProvince(target.Center)?.Row.Region.Id!=id)
                throw new InvalidOperationException("Known province center cannot be selected.");
            OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=target.Center});
            OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=target.Center});
            if(_strategicSelected!=id||_provinceCard?.Visible!=true||
                _provinceMetrics["known"].Text!=target.Row.Disclosed.ToString()||
                _provinceMetrics["workers"].Text!=target.Row.OwnWorkers.ToString()||
                _provinceMetrics["producing"].Text!=target.Row.Producing.ToString()||
                !ReferenceEquals(_provinceCard.GetThemeStylebox("panel"),GaAtlasMaterial.Surface(GaAtlasSurface.Window)))
                throw new InvalidOperationException("Province click did not expose disclosed native presence.");
            return target.Row;
        }
        if(_map.Physical.M==96)
        {
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(_provinceCard!.Visible)throw new InvalidOperationException("Province window opened without selection.");
            ClickOwnProvince();
            if(_provinceSalesGrid.Visible||_provinceCloseCaption.Text!="No accepted economic close"||
                _civilian.Read().OpeningHash!=opening||HasRecomposedDraft)
                throw new InvalidOperationException("Genesis province inspection invented a financial close.");
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
            if(_provinceCard.Visible||_strategicSelected.HasValue)
                throw new InvalidOperationException("Escape did not close province selection.");
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            FocusSelected();RequestMapRedraw();
            GD.Print("GA_UI_VISUAL_FOUNDATION04_GENESIS_PASS disclosed=true unobserved=true readonly=true");
        }
        if(_atlasStyleStudy is not null)throw new InvalidOperationException("Style lab must be lazy.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.F6});
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        var study=_atlasStyleStudy??throw new InvalidOperationException("F6 did not open study.");
        var materials=new List<StyleBoxFlat>();
        foreach(var id in new[]{"Atlas","Ocean","Stone"})
        {
            var card=study.FindChild("Study"+id,true,false) as PanelContainer
                ??throw new InvalidOperationException("Missing study direction "+id);
            var window=card.FindChild("SampleWindow",true,false) as PanelContainer
                ??throw new InvalidOperationException("Missing study window.");
            var action=card.FindChild("SampleAction",true,false) as Button
                ??throw new InvalidOperationException("Missing study action.");
            var reading=card.FindChild("SampleStatus",true,false) as Label
                ??throw new InvalidOperationException("Missing sample status.");
            if(!card.IsVisibleInTree()||card.Size.X<290||!action.IsVisibleInTree()||reading.Text!="Ready")
                throw new InvalidOperationException("Invalid study sample layout.");
            materials.Add((StyleBoxFlat)window.GetThemeStylebox("panel"));
            var minimum=action.GetThemeStylebox("normal").GetMinimumSize();
            foreach(var state in new[]{"hover","pressed","hover_pressed","disabled"})
                if(action.GetThemeStylebox(state).GetMinimumSize()!=minimum)
                    throw new InvalidOperationException("Study button geometry changed by state.");
            action.SetPressedNoSignal(true);action.EmitSignal(Button.SignalName.Pressed);
            if(reading.Text!="Prepared")throw new InvalidOperationException("Sample control did not react.");
            action.SetPressedNoSignal(false);action.EmitSignal(Button.SignalName.Pressed);
        }
        if(materials.Select(m=>m.BgColor).Distinct().Count()!=3||
            materials.Select(m=>m.CornerRadiusTopLeft).Distinct().Count()!=3||
            !study.Visible||_canvas.Size!=hudViewport)
            throw new InvalidOperationException("Study directions must have distinct materials and unchanged viewport.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.E});
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.C});
        if(_civilian.Read().OpeningHash!=opening||HasRecomposedDraft||_state.Turn!=0)
            throw new InvalidOperationException("Game input escaped the style study.");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } studyFolder)
        {
            System.IO.Directory.CreateDirectory(studyFolder);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var studyImage=GetViewport().GetTexture().GetImage();
            if(studyImage.SavePng(System.IO.Path.Combine(studyFolder,"atlas-style-study.png"))!=Error.Ok)
                throw new InvalidOperationException("Style study capture failed.");
        }
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
        if(study.Visible)throw new InvalidOperationException("Escape did not close study.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.F6});
        if(!ReferenceEquals(study,_atlasStyleStudy)||!study.Visible)
            throw new InvalidOperationException("Style study was not reused.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.F6});
        if(study.Visible||_civilian.Read().OpeningHash!=opening||HasRecomposedDraft)
            throw new InvalidOperationException("Study affected accepted game.");
        GD.Print("GA_UI_VISUAL_FOUNDATION01_PASS directions=3 materials=true states=true lazy=true isolated=true");
        var cash=_state.CashScaled;
        void ShowAdvanced()
        {
            if(!_workerAdvanced.Visible)_workerDockDetails.EmitSignal(Button.SignalName.Pressed);
            if(!_workerAdvanced.Visible||!_workerDockDetails.ButtonPressed)
                throw new InvalidOperationException("Explicit advanced worker inspection failed.");
            // Exercise the visible order page, not signals on hidden controls.
            _workerOrdersTab.EmitSignal(Button.SignalName.Pressed);
            if(!_workerOrdersPage.IsVisibleInTree()||!_workerContextQueue.IsVisibleInTree())
                throw new InvalidOperationException("Explicit order page not reachable.");
        }
        void Open()
        {
            _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
            if(!_workerContextDialog.Visible||_civilianInspector.Visible||_workerAdvanced.Visible)
                throw new InvalidOperationException("Worker context must open compactly and independently of inspector.");
            ShowAdvanced();
        }
        void Queue(SuefWorkerContextAction action)
        {
            int i=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>_workerContextChoices[i].Action==action);
            _workerContextOptions.Select(i);RefreshWorkerContextDetails();
            if(_workerContextQueue.Disabled)throw new InvalidOperationException("Expected enabled worker action.");
            var selectedChoice=_workerContextChoices[i];
            _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
            if(IsPlacementChoice(selectedChoice))
            {
                if(!ConstructionPlacementActive||_workerContextDialog.Visible)
                    throw new InvalidOperationException("Construction did not enter placement mode.");
                var target=selectedChoice.RoadNeighbor??selectedChoice.Target.Node;
                var tile=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==target);
                OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=tile.Center});
                OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=tile.Center});
                if(ConstructionPlacementActive)throw new InvalidOperationException("Placement did not commit a draft.");
            }
            if(!_contextDrafts.TryGetValue(_selected,out var choice)||choice.Action!=action||_workerContextDialog.Visible)
                throw new InvalidOperationException("Context draft not queued.");
        }
        var worker=_state.Workers.Single();
        if(worker.Activity!=PhysicalWorkerActivity.Other||worker.Occupation!=PhysicalWorkerOccupation.Unassigned)
            throw new InvalidOperationException("Founder must start without an ordinary productive assignment.");
        var point=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==worker.Tile).Center;
        if(_map.Physical.M==96)
        {
            // Verify the actual rendered composition, not just a flag.
            // Both probes lie outside the seven disclosed founder tiles.
            var blank=new Vector2(_canvas.Size.X*.12f,_canvas.Size.Y*.44f);
            var before=ReliefPresentation().Tiles.Select(t=>t.Tile.State.Tile).ToArray();
            var underlay=GaAtlasMaterial.UnknownCanvas();
            if(!AtlasUnknownCanvasActive||_playerRelief?.AtlasUnderlay!=true||
                !ReferenceEquals(underlay,GaAtlasMaterial.UnknownCanvas())||
                Hit(blank) is not null||Hit(point)?.Tile.State.Tile!=worker.Tile)
                throw new InvalidOperationException("Atlas underlay affected scope or hit testing.");
            ResetMapPointer();
            RequestMapRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var raw=_playerRelief.Texture.GetImage();
            using var composite=GetViewport().GetTexture().GetImage();
            using var paper=underlay.GetImage();
            Color At(Image image,Vector2 canvasPoint)
            {
                int x=Math.Clamp((int)(canvasPoint.X/_canvas.Size.X*image.GetWidth()),0,image.GetWidth()-1);
                int y=Math.Clamp((int)(canvasPoint.Y/_canvas.Size.Y*image.GetHeight()),0,image.GetHeight()-1);
                return image.GetPixel(x,y);
            }
            // Confirm an opaque, nonuniform cloud texture, not a solid fill.
            // The existing actual-frame witness below still verifies the
            // unknown background, opaque disclosed terrain and scope.
            float cloudMin=1f,cloudMax=0f;
            for(int y=0;y<paper.GetHeight();y+=8)
            for(int x=0;x<paper.GetWidth();x+=8)
            {
                var pixel=paper.GetPixel(x,y);
                if(pixel.A<.99f)throw new InvalidOperationException("Cloud underlay must be opaque.");
                cloudMin=Math.Min(cloudMin,pixel.G);
                cloudMax=Math.Max(cloudMax,pixel.G);
            }
            if(cloudMax-cloudMin<.08f)
                throw new InvalidOperationException("Cloud underlay lacks tonal variation.");
            var expected=At(paper,blank);
            var actual=At(composite,blank);
            if(At(raw,blank).A>.10f||At(raw,point).A<.90f||
                Math.Abs(actual.R-expected.R)>.045f||Math.Abs(actual.G-expected.G)>.045f||
                Math.Abs(actual.B-expected.B)>.045f||
                !before.SequenceEqual(ReliefPresentation().Tiles.Select(t=>t.Tile.State.Tile))||
                _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash||HasRecomposedDraft)
                throw new InvalidOperationException($"Atlas underlay compositing or scope mismatch: raw={At(raw,blank)} ground={At(raw,point)} actual={actual} expected={expected}.");
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } unknownFolder)
            {
                System.IO.Directory.CreateDirectory(unknownFolder);
                if(composite.SavePng(System.IO.Path.Combine(unknownFolder,"meridian-unknown-atlas.png"))!=Error.Ok)
                    throw new InvalidOperationException("Unknown atlas capture failed.");
            }
            GD.Print($"GA_UI_PRODUCTION06_ATLAS_PASS transparent=true opaque_ground=true composited=true sites={before.Length} cache=true readonly=true");
            GD.Print("GA_UI_PRODUCTION08_CLOUD_PASS opaque=true variation=true composited=true cache=true readonly=true");
        }
        // Read the world without selecting any worker, then preview a
        // different resource over a pinned lens. No commands or closes.
        bool selectedBeforeTerrain=_actorSelected;
        _actorSelected=false;
        _workerContextDialog.Hide();ResetMapPointer();
        OnMapGuiInput(new InputEventMouseMotion{Position=point});
        if(_terrainHoverTarget!=worker.Tile||_terrainHoverTimer.IsStopped())
            throw new InvalidOperationException("Ordinary tile hover did not schedule a terrain reading.");
        await ToSignal(_terrainHoverTimer,global::Godot.Timer.SignalName.Timeout);
        var terrain=WorkerContextSession.ReadPrimaryTerrain(worker.Tile)!;
        if(!_terrainHoverPanel!.Visible||_actorSelected||_terrainCropName.Text!=ItemReading(terrain.BestCrop)||
            Enum.GetValues<TerrainLens>().Any(lens=>_terrainHoverValues[lens].Text!=NaturalReading(LensValue(terrain,lens))||
                Math.Abs(_terrainHoverBars[lens].Value-Math.Min(TerrainFullReference,LensValue(terrain,lens)/1_000_000d))>1e-6))
            throw new InvalidOperationException("Selection-independent terrain tooltip did not reflect native reference.");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } tooltipFolder)
        {
            System.IO.Directory.CreateDirectory(tooltipFolder);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var tooltipImage=GetViewport().GetTexture().GetImage();
            if(tooltipImage.SavePng(System.IO.Path.Combine(tooltipFolder,"terrain-resource-tooltip.png"))!=Error.Ok)
                throw new InvalidOperationException("Resource tooltip capture failed.");
        }
        ResetMapPointer();
        var stoneLens=_terrainLensButtons[TerrainLens.Stone];
        var woodLens=_terrainLensButtons[TerrainLens.Wood];
        // Verify actual hit rectangles across each layout pass, not
        // just signals: the old dynamic legend moved the right-anchored
        // buttons out from beneath the pointer.
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        var lensRect=_terrainLensBar!.GetGlobalRect();
        var buttonRects=_terrainLensButtons.ToDictionary(p=>p.Key,p=>p.Value.GetGlobalRect());
        void AssertLensGeometry()
        {
            if(_terrainLensBar.GetGlobalRect()!=lensRect||
                _terrainLensButtons.Any(p=>p.Value.GetGlobalRect()!=buttonRects[p.Key]||
                    p.Value.Text.Length!=0||p.Value.Icon is null||p.Value.Size.X<46||p.Value.Size.Y<46||
                    p.Value.ButtonPressed!=(_fixedLens==p.Key)))
                throw new InvalidOperationException("Resource strip moved or changed its hit areas.");
        }
        AssertLensGeometry();
        stoneLens.EmitSignal(Control.SignalName.MouseEntered);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        AssertLensGeometry();
        if(ActiveTerrainLens!=TerrainLens.Stone||_fixedLens.HasValue)
            throw new InvalidOperationException("Resource hover did not create a transient lens.");
        stoneLens.EmitSignal(Button.SignalName.Pressed);
        stoneLens.EmitSignal(Control.SignalName.MouseExited);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        AssertLensGeometry();
        if(ActiveTerrainLens!=TerrainLens.Stone||_fixedLens!=TerrainLens.Stone)
            throw new InvalidOperationException("Pinned resource did not survive mouse exit.");
        woodLens.EmitSignal(Control.SignalName.MouseEntered);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        AssertLensGeometry();
        if(ActiveTerrainLens!=TerrainLens.Wood)throw new InvalidOperationException("Resource preview did not override pin.");
        woodLens.EmitSignal(Control.SignalName.MouseExited);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        AssertLensGeometry();
        if(ActiveTerrainLens!=TerrainLens.Stone)throw new InvalidOperationException("Resource preview did not restore pin.");
        var visibleTerrain=ReliefPresentation().Tiles.Where(t=>new Rect2(Vector2.Zero,_canvas.Size).HasPoint(t.Center))
            .Select(t=>t.Tile.State.Tile).ToArray();
        for(int i=0;i<8&&visibleTerrain.Any(t=>!_terrainInformation.ContainsKey(t));i++)
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        }
        if(visibleTerrain.Length==0||visibleTerrain.Any(t=>!_terrainInformation.ContainsKey(t))||
            _terrainInformation[worker.Tile]!=terrain||_civilian.Read().OpeningHash!=opening||
            HasRecomposedDraft||_state.CashScaled!=cash||_terrainHoverPanel.Visible)
            throw new InvalidOperationException("Terrain lens did not populate its visible cache without changing authority.");
        RequestMapRedraw();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        int nearMarkers=_terrainMarkerDraws;
        int nearTints=_terrainTintDraws;
        if(nearMarkers==0||nearMarkers+nearTints>visibleTerrain.Length)
            throw new InvalidOperationException("Near resource lens did not draw readable tile markers.");
        var terrainFolder=System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE");
        if(terrainFolder is not null)
        {
            System.IO.Directory.CreateDirectory(terrainFolder);
            using var lensImage=GetViewport().GetTexture().GetImage();
            if(lensImage.SavePng(System.IO.Path.Combine(terrainFolder,"terrain-stone-lens.png"))!=Error.Ok)
                throw new InvalidOperationException("Resource lens capture failed.");
        }
        // Zoom out and back within the same accepted opening. The stone
        // fixture has nonzero resources; wide view must not draw labels.
        float savedZoom=_tacticalZoom;
        _tacticalZoom=.45f;RequestMapRedraw();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        int wideTints=_terrainTintDraws;
        if(_terrainMarkerDraws!=0||wideTints==0||
            _civilian.Read().OpeningHash!=opening||HasRecomposedDraft||_state.CashScaled!=cash)
            throw new InvalidOperationException("Wide resource lens did not switch to tint-only presentation.");
        if(terrainFolder is not null)
        {
            using var wideImage=GetViewport().GetTexture().GetImage();
            if(wideImage.SavePng(System.IO.Path.Combine(terrainFolder,"terrain-wide-lens.png"))!=Error.Ok)
                throw new InvalidOperationException("Wide resource lens capture failed.");
        }
        _tacticalZoom=savedZoom;RequestMapRedraw();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        if(_terrainMarkerDraws==0||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Near lens was not restored.");
        GD.Print($"GA_UI_PRODUCTION05_MARKERS_PASS near={nearMarkers} near_tints={nearTints} wide_tints={wideTints} restored=true readonly=true");
        stoneLens.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        AssertLensGeometry();
        if(ActiveTerrainLens.HasValue)throw new InvalidOperationException("Resource pin did not toggle off.");
        _actorSelected=selectedBeforeTerrain;
        GD.Print("GA_UI_PRODUCTION01B_PASS icons=3 stable_hitboxes=true compact_tooltip=true fixed_scale=true");
        GD.Print($"GA_UI_PRODUCTION01A_PASS sites={visibleTerrain.Length} hover=true independent=true preview=true pin=true readonly=true");
        if(!ShowEconomicIndicators||WorkerBadge(worker)!="Idle"||_playerRelief is null||
            _playerRelief.CropTileCount!=0||_playerRelief.CropPatchCount!=0||_playerRelief.CropCardCount!=0)
            throw new InvalidOperationException("Uncapitalized genesis must not display crops.");
        var relief=_playerRelief;
        void CheckPlantation(string activity)
        {
            var hash=_civilian.Read().OpeningHash;
            var view=ReliefPresentation();
            relief.VerifyInfrastructureContract(_map,view);
            relief.VerifyCropFigures(_state);
            if(!ShowEconomicIndicators||WorkerBadge(_state.Workers.Single())!=activity||
                !_map.ProductiveAssets.Any(a=>a.Target.Node==worker.Tile&&a.Phase==SuefInfrastructurePhase.Active&&
                    a.Target.Activity==FoundationProductiveActivity.Agriculture&&a.InstalledLevel==1)||
                !relief.HasProductiveFigure(worker.Tile,FoundationProductiveActivity.Agriculture)||
                relief.CropTileCount!=1||relief.CropCardCount==0||hash!=_civilian.Read().OpeningHash)
                throw new InvalidOperationException($"Lost installed plantation or worker activity at turn {_state.Turn}.");
            GD.Print($"GA_ECON_GROWTH24_FIELD turn={_state.Turn} level=1 activity={activity} patches={relief.CropPatchCount} cards={relief.CropCardCount}");
        }
        _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
        if(!_workerContextDialog.Visible||_workerAdvanced.Visible)
            throw new InvalidOperationException("Prospecting requires direct compact access.");
        var prospectRows=WorkerContextSession.ReadPrimaryProspects(worker.Worker);
        var prospectButton=_workerContextDialog.FindChild("PrimaryProspecting",true,false) as Button
            ??throw new InvalidOperationException("Missing prospecting action.");
        if(!prospectButton.IsVisibleInTree()||prospectButton.Icon is null||prospectButton.Text.Length!=0||
            prospectButton.GetParent()!=_workerDockActions)
            throw new InvalidOperationException("Prospecting is not a compact primary action.");
        prospectButton.EmitSignal(Button.SignalName.Pressed);
        if(!PrimaryProspectingActive||_workerContextDialog.Visible||_primaryProspects.Count!=prospectRows.Count||
            prospectRows.Count<1||!_primaryProspects.ContainsKey(worker.Tile)||
            prospectRows.Any(row=>row.Tile!=worker.Tile&&!_civilian.MoveChoices(worker.Worker).Contains(row.Tile))||
            HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Prospecting changed authority or exceeded disclosed scope.");
        var localProspect=_primaryProspects[worker.Tile];
        OnMapGuiInput(new InputEventMouseMotion{Position=point});
        if(_hoverTile!=worker.Tile||_status.Text!=PrimaryProspectReading(worker.Tile)||
            !_status.Text.Contains("Wood "+FormatMicro(localProspect.WoodMicro))||
            !_status.Text.Contains("Stone "+FormatMicro(localProspect.StoneMicro)))
            throw new InvalidOperationException("Prospecting reference mismatch.");
        if(ProspectComparison(ulong.MaxValue,0)!="higher"||
            ProspectComparison(0,ulong.MaxValue)!="lower"||ProspectComparison(1,1)!="same"||
            BestLocalCrop(0,0)||!BestLocalCrop(1,1)||BestLocalCrop(1,2)||
            _prospectingOrigin!=localProspect||!_status.Text.Contains("Current site")||
            _prospectingBestCrop!=prospectRows.Max(r=>r.CropMicro))
            throw new InvalidOperationException("Natural prospect comparison lost exact baseline.");
        foreach(var row in prospectRows)
        {
            var reading=PrimaryProspectReading(row.Tile);
            bool best=row.CropMicro>0&&row.CropMicro==prospectRows.Max(r=>r.CropMicro);
            if(BestLocalCropSite(row.Tile)!=best||reading.Contains("Best local crop")!=best||
                !reading.Contains("Wood "+FormatMicro(row.WoodMicro))||
                !reading.Contains("Stone "+FormatMicro(row.StoneMicro)))
                throw new InvalidOperationException("Prospecting must retain exact disclosed natural evidence.");
            if(row.Tile!=worker.Tile&&(!reading.Contains("vs current site")||
                !reading.Contains($"{FormatMicro(row.CropMicro)} ({ProspectComparison(row.CropMicro,localProspect.CropMicro)})")||
                !reading.Contains($"Wood {FormatMicro(row.WoodMicro)} ({ProspectComparison(row.WoodMicro,localProspect.WoodMicro)})")||
                !reading.Contains($"Stone {FormatMicro(row.StoneMicro)} ({ProspectComparison(row.StoneMicro,localProspect.StoneMicro)})")))
                throw new InvalidOperationException("Prospecting comparison is not relative to the worker origin.");
        }
        // Test the exact ordering consumed by the renderer, including
        // adversarial best-first input, ties and an all-zero neighbourhood.
        var ordered=ProspectOutlineOrder(prospectRows,_prospectingBestCrop).ToArray();
        var expectedProspectOrder=prospectRows.Where(r=>!BestLocalCropSite(r.Tile)).OrderBy(r=>r.Tile.FineStrategicCellId.Value)
            .Concat(prospectRows.Where(r=>BestLocalCropSite(r.Tile)).OrderBy(r=>r.Tile.FineStrategicCellId.Value)).ToArray();
        if(!ordered.SequenceEqual(expectedProspectOrder)||
            !ordered.SequenceEqual(ProspectOutlineOrder(prospectRows.Reverse(),_prospectingBestCrop)))
            throw new InvalidOperationException("Prospecting overlay priority depends on tile enumeration.");
        var sample=prospectRows.Take(3).Select((r,i)=>r with {CropMicro=i==1?1UL:2UL}).ToArray();
        if(!ProspectOutlineOrder(sample,2UL).SequenceEqual(sample.OrderBy(r=>r.CropMicro).ThenBy(r=>r.Tile.FineStrategicCellId.Value))||
            !ProspectOutlineOrder(sample.Select(r=>r with {CropMicro=0UL}),0UL).Select(r=>r.Tile)
                .SequenceEqual(sample.Select(r=>r.Tile).OrderBy(id=>id.FineStrategicCellId.Value)))
            throw new InvalidOperationException("Tied or zero prospect outlines have incorrect priority.");
        RequestMapRedraw();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } prospectFolder)
        {
            System.IO.Directory.CreateDirectory(prospectFolder);
            using var prospectImage=GetViewport().GetTexture().GetImage();
            if(prospectImage.SavePng(System.IO.Path.Combine(prospectFolder,"prospect-outline-priority.png"))!=Error.Ok)
                throw new InvalidOperationException("Prospect outline capture failed.");
        }
        GD.Print("GA_PLAYABILITY06_OUTLINE_PASS gold_first=true green_last=true ties=true readonly=true");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
        if(PrimaryProspectingActive||_prospectingOrigin is not null||_prospectingBestCrop!=0||
            HasRecomposedDraft||!_actorSelected||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Prospecting cancellation altered accepted state.");
        GD.Print($"GA_ECON_GROWTH33_PROSPECT_PASS sites={prospectRows.Count} scope=true native=true readonly=true cancel=true");
        GD.Print("GA_PLAYABILITY03_PROSPECT_PASS compact=true origin=true ties=true exact=true readonly=true");
        GD.Print("GA_ECON_GROWTH23_GENESIS_PASS unassigned=true crop=false capital=false cash=0");
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=point});
        OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=point});
        if(!_workerContextDialog.Visible||_workerAdvanced.Visible)
            throw new InvalidOperationException("Direct map selection did not open compact worker HUD.");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        var dockRect=_workerContextDialog.GetRect();
        var cultivateIcon=_workerDockChoices.Single(p=>p.Key.Action==SuefWorkerContextAction.Cultivate);
        if(!cultivateIcon.Value.IsVisibleInTree()||cultivateIcon.Value.Icon is null||
            cultivateIcon.Value.Text.Length!=0||dockRect.HasPoint(point)||
            _workerContextDialog.Size.Y>230||_workerDockEfficiency.Text!="—"||
            _workerMiniature.Texture is null||_workerDockStatus.Text!="Awaiting orders"||
            cultivateIcon.Value.GetNodeOrNull<Label>("CommandCaption")?.Text!="Cultivate"||
            _workerActionViewport.Size.Y>WorkerActionHeight+1||
            _workerDockChoices.Keys.Any(q=>!CanQueueContextChoice(q)))
            throw new InvalidOperationException("Worker command dock obstructed the map or offered incorrect commands.");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } workerDockFolder)
        {
            System.IO.Directory.CreateDirectory(workerDockFolder);
            using var dockImage=GetViewport().GetTexture().GetImage();
            if(dockImage.SavePng(System.IO.Path.Combine(workerDockFolder,"worker-command-dock.png"))!=Error.Ok)
                throw new InvalidOperationException("Worker dock capture failed.");
        }
        if(ReadWorkerMark(worker)!=AtlasMark(GaAtlasGlyph.Idle)||
            !ReferenceEquals(_workerDockMarkIcon.Texture,GaAtlasIconography.Get(GaAtlasGlyph.Idle))||
            _workerDockIdentity.Text.Contains("Idle")||!cultivateIcon.Value.TooltipText.Contains("(C)"))
            throw new InvalidOperationException("Idle worker mark or cultivate shortcut missing.");
        cultivateIcon.Value.EmitSignal(Button.SignalName.Pressed);
        if(ReadWorkerMark(worker)!=ResourceMark(PhysicalWorkerOccupation.Agriculture,true)||
            WorkerBadge(worker)!="Idle"||ConstructionPlacementActive||_workerContextDialog.Visible||
            !_contextDrafts.TryGetValue(worker.Worker,out var directDraft)||directDraft!=cultivateIcon.Key||
            _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash)
            throw new InvalidOperationException("Direct local cultivation failed to prepare exact unpublished order.");
        CheckPreparedHud(1);
        ClickPreparedOrders();
        if(_preparedOrderPanel?.Visible!=true||
            !_preparedOrderText.Text.Contains(WorkerContextName(directDraft))||
            !_preparedOrderText.Text.Contains($"Reserved for E: {FormatMicro(directDraft.MoneyMicro)}")||
            _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash)
            throw new InvalidOperationException("Prepared ledger does not reflect the real cultivation draft.");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } preparedFolder)
        {
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var preparedImage=GetViewport().GetTexture().GetImage();
            if(preparedImage.SavePng(System.IO.Path.Combine(preparedFolder,"meridian-prepared-orders.png"))!=Error.Ok)
                throw new InvalidOperationException("Prepared ledger capture failed.");
        }
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
        if(_preparedOrderPanel.Visible||!HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Closing prepared ledger discarded a draft.");
        ClickPreparedOrders();
        if(((Control)preparedMetric.GetParent()).GetGlobalRect()!=preparedRect||
            _advance.GetGlobalRect()!=advanceRect||_canvas.Size!=hudViewport)
            throw new InvalidOperationException("Prepared order count shifted the HUD or map.");
        _workerContextOpen.EmitSignal(Button.SignalName.Pressed);
        if(!ReferenceEquals(_workerDockMarkIcon.Texture,GaResourceIconography.Get(GaResourceGlyph.Crop))||
            !_workerDockMarkFrame.TooltipText.StartsWith("Prepared:"))
            throw new InvalidOperationException("Dock does not show pending cultivation.");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } intentFolder)
        {
            System.IO.Directory.CreateDirectory(intentFolder);
            RequestMapRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var intentImage=GetViewport().GetTexture().GetImage();
            if(intentImage.SavePng(System.IO.Path.Combine(intentFolder,"worker-prepared-cultivation.png"))!=Error.Ok)
                throw new InvalidOperationException("Prepared worker mark capture failed.");
        }
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
        if(HasRecomposedDraft||ReadWorkerMark(worker)!=AtlasMark(GaAtlasGlyph.Idle)||
            _civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Direct worker draft could not be cancelled.");
        CheckPreparedHud(0);
        if(_preparedOrderPanel?.Visible!=true||!_preparedOrderText.Text.Contains("No newly prepared orders."))
            throw new InvalidOperationException("Prepared ledger did not refresh on X.");
        ClickPreparedOrders();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(((Control)preparedMetric.GetParent()).GetGlobalRect()!=preparedRect||_advance.GetGlobalRect()!=advanceRect)
            throw new InvalidOperationException("Cancelling an order shifted the HUD.");
        GD.Print("GA_UI_PRODUCTION03_DOCK_PASS compact=true direct=true cancel=true readonly=true");
        Open();
        int cultivate=Enumerable.Range(0,_workerContextChoices.Count)
            .Single(i=>_workerContextChoices[i].Action==SuefWorkerContextAction.Cultivate);
        _workerContextOptions.Select(cultivate);RefreshWorkerContextDetails();
        _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
        if(!ConstructionPlacementActive||HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Arming construction changed draft or authority.");
        ConfirmConstructionPlacement(null);
        if(!ConstructionPlacementActive||HasRecomposedDraft)
            throw new InvalidOperationException("Invalid placement changed draft.");
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=point});
        if(ConstructionPlacementActive||HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Right-click did not cancel placement only.");
        Open();
        Queue(SuefWorkerContextAction.Cultivate);
        ReliefPresentation();
        if(relief.CropTileCount!=0||WorkerBadge(_state.Workers.Single())!="Idle"||
            _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash)
            throw new InvalidOperationException("Draft changed authority.");
        var originalDraft=_contextDrafts[_selected];
        Open();
        cultivate=Enumerable.Range(0,_workerContextChoices.Count)
            .Single(i=>_workerContextChoices[i].Action==SuefWorkerContextAction.Cultivate);
        _workerContextOptions.Select(cultivate);RefreshWorkerContextDetails();
        _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
        if(ConstructionPlacementActive||_contextDrafts[_selected]!=originalDraft||
            !_actorSelected||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Escape placement discarded an existing draft or worker selection.");
        Open();
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.Escape});
        if(_workerContextDialog.Visible||!HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Escape must preserve draft authority.");
        _actorSelected=true;
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
        if(HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Cancel changed authority.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.C});
        if(ReadWorkerMark(worker)!=ResourceMark(PhysicalWorkerOccupation.Agriculture,true)||
            _civilian.Read().OpeningHash!=opening||ConstructionPlacementActive||
            !_contextDrafts.ContainsKey(_selected)||_workerContextDialog.Visible)
            throw new InvalidOperationException("Compact cultivate order did not queue directly.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=1UL||HasRecomposedDraft||!_state.OwnProductiveProjects.Single().IsActivated||
            _civilian.Read().OpeningHash==opening)
            throw new InvalidOperationException("Cultivation did not commission through contextual order.");
        CheckPreparedHud(0);
        var built=_civilian.Read().OpeningHash;
        TraceHash();
        CheckPlantation("Idle");
        if(WorkerContextSession.PendingProductionFollowup(_selected) is null||
            ReadWorkerMark(_state.Workers.Single())!=ResourceMark(PhysicalWorkerOccupation.Agriculture,true)||
            _state.Workers.Single().Activity==PhysicalWorkerActivity.Producing)
            throw new InvalidOperationException("Commissioned cultivation requires a pending next-turn follow-up, not current production.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.F});
        if(ReadWorkerMark(_state.Workers.Single())!=ResourceMark(PhysicalWorkerOccupation.Agriculture,true)||
            ConstructionPlacementActive||!_contextDrafts.TryGetValue(_selected,out var produceDraft)||
            produceDraft.Action!=SuefWorkerContextAction.Produce||_workerContextDialog.Visible||
            _civilian.Read().OpeningHash!=built||WorkerBadge(_state.Workers.Single())!="Idle")
            throw new InvalidOperationException("Production draft changed authority.");
        // F remains available as an explicit replacement. Cancel the
        // draft and prove that E alone consumes the accepted follow-up.
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
        if(HasRecomposedDraft||WorkerContextSession.PendingProductionFollowup(_selected) is null||
            _civilian.Read().OpeningHash!=built)
            throw new InvalidOperationException("Draft cancellation must preserve accepted cultivation follow-up.");
        _advance.EmitSignal(Button.SignalName.Pressed);
        if(_state.Turn!=2UL||HasRecomposedDraft||_state.Workers.Single().Activity!=PhysicalWorkerActivity.Producing||
            WorkerContextSession.PendingProductionFollowup(_selected) is not null)
            throw new InvalidOperationException("Automatic next-turn production did not reach worker.");
        GD.Print("GA_PLAYABILITY01_GODOT_PASS cultivate=true next_E=true no_extra_click=true cancel_draft=true");
        // Distinguish true zero, positive sub-hundredth, unit baseline,
        // above-unit and absent evidence without rounding the source.
        if(NutritionStatus(null)!="—"||NutritionStatus(0)!="Zero"||
            NutritionStatus(1)!="Reduced"||NutritionStatus(999999)!="Reduced"||
            NutritionStatus(1000000)!="Normal"||NutritionStatus(1000001)!="Above normal"||
            NutritionStatus(System.Numerics.BigInteger.Pow(10,30))!="Above normal")
            throw new InvalidOperationException("Nutrition presentation boundaries are not exact.");
        var tiny=new SuefOwnNutritionEvidence(2,1,false,Array.Empty<SuefOwnFoodReceipt>());
        var inherited=new SuefOwnNutritionEvidence(2,0,true,Array.Empty<SuefOwnFoodReceipt>());
        if(!NutritionDetail(tiny).Contains("0.000001x")||
            !NutritionDetail(inherited).Contains("Inherited efficiency")||
            NutritionDetail(inherited).Contains("No food recorded")||
            !NutritionDetail(null).Contains("not yet observed"))
            throw new InvalidOperationException("Nutrition evidence detail lost precision or provenance.");
        var nutritionHash=_civilian.Read().OpeningHash;
        var actualNutrition=WorkerContextSession.ReadOwnNutritionEvidence(_selected);
        RefreshWorkerContextDetails();RefreshWorkerDock();
        if(actualNutrition is null||
            _workerDockEfficiency.Text!=NutritionStatus(actualNutrition.EfficiencyMicro)||
            ((Control)_workerDockEfficiency.GetParent()).TooltipText!=NutritionDetail(actualNutrition)||
            !WorkerNutritionMatches(actualNutrition)||
            _civilian.Read().OpeningHash!=nutritionHash||HasRecomposedDraft)
            throw new InvalidOperationException("Nutrition HUD must use the accepted owner evidence without changing authority.");
        GD.Print("GA_PLAYABILITY02_NUTRITION_PASS zero=true positive=true baseline=true inherited=true exact=true readonly=true");
        if(ReadWorkerMark(_state.Workers.Single())!=ResourceMark(PhysicalWorkerOccupation.Agriculture))
            throw new InvalidOperationException("Published production must lose the pending mark.");
        CheckPreparedHud(0);
        GD.Print("GA_UI_PRODUCTION04_INTENT_PASS pending=true cancel=true shortcuts=C,F accepted=true readonly=true");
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
            async System.Threading.Tasks.Task CapturePlantation()
            {
                if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is not { } capture)return;
                System.IO.Directory.CreateDirectory(capture);
                RequestMapRedraw();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                using var image=GetViewport().GetTexture().GetImage();
                if(image.SavePng(System.IO.Path.Combine(capture,$"plantation-{_state.Turn}.png"))!=Error.Ok)
                    throw new InvalidOperationException("Could not capture plantation.");
            }
            var accepted=_civilian.Read().OpeningHash;
            TraceHash();
            CheckPlantation("Farm");
            int patches=relief.CropPatchCount,cards=relief.CropCardCount;
            long updates=relief.CropUpdates;
            await CapturePlantation();
            ReliefPresentation();
            if(relief.CropUpdates!=updates)throw new InvalidOperationException("Unchanged plantation rebuilt.");
            relief.SyncCropFigures(.5f);
            relief.VerifyCropFigures(_state);
            if(relief.CropPatchCount!=patches||relief.CropCardCount!=0)
                throw new InvalidOperationException("Wide view must retain soil only.");
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            ulong started=Time.GetTicksUsec();
            relief.SyncCropFigures(_tacticalZoom);
            ulong elapsed=Time.GetTicksUsec()-started;
            bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            GD.Print($"GA_ECON_GROWTH24_NEAR_REBUILD us={elapsed} alloc={bytes}");
            if(relief.CropCardCount!=cards||_civilian.Read().OpeningHash!=accepted)
                throw new InvalidOperationException("Near crop presentation or authority failed.");
            var acceptedMap=_map;
            var acceptedCash=_state.CashScaled;
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(!_atlas||_civilian.Read().OpeningHash!=accepted||_geographyReview||
                _mapMode.Text.Length!=0||!ReferenceEquals(_mapMode.Icon,GaAtlasIconography.Get(GaAtlasGlyph.Tactical)))
                throw new InvalidOperationException("Strategic view changed economic authority or atlas command.");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            VerifyCivilianFlagHud();
            if(!ReferenceEquals(initialFlagTexture,_civilianFlagTexture))
                throw new InvalidOperationException("Strategic view replaced flag texture.");
            if(_atlasScaleIndicator!.Text!="G12"||!_strategicAtlasRail!.IsVisibleInTree()||
                _terrainLensBar!.Visible||_workerContextDialog.Visible||!_workerContextOpen.Disabled||
                !ReferenceEquals(_strategicAtlasRail.GetThemeStylebox("panel"),
                    GaAtlasMaterial.Surface(GaAtlasSurface.Instrument)))
                throw new InvalidOperationException("Strategic workspace failed to replace local instruments.");
            var workspaceCenter=_navigation.Center(NorthAxis);
            var workspaceView=ProjectStrategic();
            var workspaceSource=StrategicSource();
            var workspaceRects=_strategicAtlasButtons.Select(b=>b.GetGlobalRect()).ToArray();
            int initialTheme=_strategicTheme;
            void VerifyStrategicRail(int theme)
            {
                if(_strategicTheme!=theme||_strategicThemeButton!.Selected!=theme||
                    _strategicAtlasButtons.Where((b,i)=>b.ButtonPressed!=(i==theme)||
                        b.Text.Length!=0||b.Icon is null||b.GetGlobalRect()!=workspaceRects[i]).Any()||
                    !ReferenceEquals(workspaceView,ProjectStrategic())||
                    !ReferenceEquals(workspaceSource,StrategicSource())||
                    _navigation.Center(NorthAxis)!=workspaceCenter||
                    _civilian.Read().OpeningHash!=accepted||_state.CashScaled!=acceptedCash||
                    _state.Turn!=2UL||HasRecomposedDraft||_canvas.Size!=hudViewport)
                    throw new InvalidOperationException("Strategic lens changed geometry, authority or instrument state.");
            }
            VerifyStrategicRail(initialTheme);
            for(int theme=0;theme<4;theme++)
            {
                _strategicAtlasButtons[theme].EmitSignal(Button.SignalName.Pressed);
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                VerifyStrategicRail(theme);
            }
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.P});
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            VerifyStrategicRail(0);
            _strategicAtlasButtons[3].EmitSignal(Button.SignalName.Pressed);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            VerifyStrategicRail(3);
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } atlasWorkspaceFolder)
            {
                System.IO.Directory.CreateDirectory(atlasWorkspaceFolder);
                using var workspaceImage=GetViewport().GetTexture().GetImage();
                if(workspaceImage.SavePng(System.IO.Path.Combine(atlasWorkspaceFolder,"meridian-strategic-workspace.png"))!=Error.Ok)
                    throw new InvalidOperationException("Strategic workspace capture failed.");
            }
            SetStrategicTheme(initialTheme);
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(_atlas||_civilian.Read().OpeningHash!=accepted||!ReferenceEquals(acceptedMap,_map)||
                _state.CashScaled!=acceptedCash||_state.Turn!=2UL||_turn.Text!="2"||
                _mapMode.Text.Length!=0||!ReferenceEquals(_mapMode.Icon,GaAtlasIconography.Get(GaAtlasGlyph.Globe)))
                throw new InvalidOperationException("Tactical return changed accepted economy.");
            if(_atlasScaleIndicator.Text!="G96"||_strategicAtlasRail.Visible||
                !_terrainLensBar.Visible||_workerContextOpen.Disabled||_strategicTheme!=initialTheme||
                _navigation.Center(NorthAxis)!=workspaceCenter)
                throw new InvalidOperationException("Tactical workspace did not restore local instruments and focus.");
            GD.Print("GA_UI_VISUAL_FOUNDATION03_PASS modes=2 lenses=4 shared=true stable=true geometry=true readonly=true");
            // Inspect a genuinely producing province with an accepted close.
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            var province=ClickOwnProvince();
            var provinceId=province.Region.Id;
            var settled=_state.ProvincialSales.Where(s=>s.Origin==provinceId).ToArray();
            var gross=settled.Aggregate(System.Numerics.BigInteger.Zero,(sum,s)=>sum+s.GrossScaled);
            var net=settled.Aggregate(System.Numerics.BigInteger.Zero,(sum,s)=>sum+s.NetScaled);
            var unit=(System.Numerics.BigInteger)GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*1_000_000;
            if(!_provinceSalesGrid.Visible||_provinceCloseCaption.Text!="Settled commerce · Turn 2"||
                _provinceMetrics["gross"].Text!=ProvinceCompact(gross,unit)||
                _provinceMetrics["net"].Text!=ProvinceCompact(net,unit)||
                !((Control)_provinceMetrics["gross"].GetParent()).TooltipText.Contains(CommerceMoney(gross))||
                !((Control)_provinceMetrics["net"].GetParent()).TooltipText.Contains(CommerceMoney(net))||
                _provinceMetrics["workers"].Text!="1"||_provinceMetrics["producing"].Text!="1")
                throw new InvalidOperationException("Province card does not match accepted own sales and worker state.");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var provinceRect=_provinceCard!.GetGlobalRect();
            var provinceCenter=_navigation.Center(NorthAxis);
            SetStrategicTheme(3);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_provinceCard.Visible||_provinceCard.GetGlobalRect()!=provinceRect||
                _strategicSelected!=provinceId||_canvas.Size!=hudViewport)
                throw new InvalidOperationException("Province inspection shifted when switching lenses.");
            _civilianInspectorToggle.EmitSignal(Button.SignalName.Pressed);
            if(_provinceCard.Visible||_strategicSelected!=provinceId)
                throw new InvalidOperationException("Tools must temporarily take precedence without clearing selection.");
            _civilianInspectorToggle.EmitSignal(Button.SignalName.Pressed);
            if(!_provinceCard.Visible)throw new InvalidOperationException("Province inspection did not restore.");
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } provinceFolder)
            {
                System.IO.Directory.CreateDirectory(provinceFolder);
                RequestMapRedraw();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                using var provinceImage=GetViewport().GetTexture().GetImage();
                if(provinceImage.SavePng(System.IO.Path.Combine(provinceFolder,"meridian-province-inspection.png"))!=Error.Ok)
                    throw new InvalidOperationException("Province inspection capture failed.");
            }
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(_provinceCard.Visible||_navigation.Center(NorthAxis)!=provinceCenter||
                _civilian.Read().OpeningHash!=accepted||_state.CashScaled!=acceptedCash||HasRecomposedDraft)
                throw new InvalidOperationException("Tactical drill-down changed accepted state or selected geographic focus.");
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(!_provinceCard.Visible||_strategicSelected!=provinceId)
                throw new InvalidOperationException("Strategic return lost inspected province.");
            _provinceCardClose.EmitSignal(Button.SignalName.Pressed);
            if(_provinceCard.Visible||_strategicSelected.HasValue)
                throw new InvalidOperationException("Province close did not clear selection.");
            SetStrategicTheme(initialTheme);
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.M});
            FocusSelected();RequestMapRedraw();
            if(_civilian.Read().OpeningHash!=accepted||_state.CashScaled!=acceptedCash||HasRecomposedDraft)
                throw new InvalidOperationException("Province inspection changed accepted economy.");
            GD.Print("GA_UI_VISUAL_FOUNDATION04_PASS selection=true own_sales=true tools=true drilldown=true readonly=true");
            var g96Destination=_civilian.MoveChoices(worker.Worker).First();
            Execute(()=>QueueRecomposedMove(g96Destination));
            if(ReadWorkerMark(_state.Workers.Single())!=AtlasMark(GaAtlasGlyph.Move,true)||
                WorkerBadge(_state.Workers.Single())!="Farm"||_contextMoves.Count!=1||
                _state.PendingMoves.Count!=1||_civilian.Read().OpeningHash!=accepted)
                throw new InvalidOperationException("G96 movement draft modified authority.");
            CheckPreparedHud(1);
            ClickPreparedOrders();
            if(_preparedOrderPanel?.Visible!=true||
                !_preparedOrderText.Text.Contains($"Move to tile {g96Destination.FineStrategicCellId.Value}")||
                !FoodAssignmentImpact().Contains("Current farm assignments retained: 0/1.")||
                !_preparedOrderText.Text.Contains(FoodAssignmentImpact())||
                !_advance.TooltipText.Contains(FoodAssignmentImpact())||
                _civilian.Read().OpeningHash!=accepted)
                throw new InvalidOperationException("Prepared ledger missed the real movement draft.");
            RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
            CheckPreparedHud(0);
            if(HasRecomposedDraft||_state.PendingMoves.Count!=0||_civilian.Read().OpeningHash!=accepted||
                FoodAssignmentImpact().Length!=0||_advance.TooltipText.Contains("Food supply at risk"))
                throw new InvalidOperationException("G96 cancellation modified authority or retained a stale food warning.");
            GD.Print("GA_PLAYABILITY04_MOVEMENT_PASS sole=true draft=true cancel=true readonly=true");
            Execute(()=>QueueRecomposedMove(g96Destination));
            _advance.EmitSignal(Button.SignalName.Pressed);
            var movedFounder=_state.Workers.Single();
            TraceHash();
            if(_state.Turn!=3UL||_map.Turn!=3UL||HasRecomposedDraft||_civilian.Read().OpeningHash==accepted||
                (movedFounder.Tile!=g96Destination&&movedFounder.TravelDestination!=g96Destination))
                throw new InvalidOperationException("G96 movement close did not publish.");
            CheckPreparedHud(0);
            if(_preparedOrderPanel?.Visible!=true||!_preparedOrderText.Text.Contains("No newly prepared orders."))
                throw new InvalidOperationException("Prepared ledger did not refresh on publication.");
            ClickPreparedOrders();
            GD.Print("GA_UI_PRODUCTION10_LEDGER_PASS inspect=true costs=true move=true cancel=true publish=true readonly=true");
            GD.Print("GA_UI_PRODUCTION09_ORDERS_PASS count=true stable=true cancel=true publish=true move=true readonly=true");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            CheckPlantation(movedFounder.TravelDestination.HasValue?"Move":"Idle");
            await CapturePlantation();
            VerifyCivilianFlagHud();
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_MANUAL_CIVS")=="7")
            {
                if(_civilianFlag is null||initialFlagTexture is null||
                    !ReferenceEquals(initialFlagTexture,_civilianFlagTexture))
                    throw new InvalidOperationException("Seven-owner G96 flag missing or changed.");
                GD.Print("GA_CIV_FLAG07_HUD_PASS owner=true seed_roster=true turns=0-3 modes=true reuse=true map=true");
            }
            GD.Print("GA_ECON_GROWTH27_PLACEMENT_PASS arm=true invalid=true cancel=true map=true authority=true");
            GD.Print("GA_ECON_GROWTH24_GODOT_PASS commissioned=true persistent=true level=true activity=true lod=true reuse=true");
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
        // At an earned opening (no grants), exercise the paid choices
        // without publishing them; keep the existing growth witness intact.
        var paidOpening=_civilian.Read().OpeningHash;
        var paidCash=_state.CashScaled;
        Open();
        var roadQuotes=_workerContextQuotes.Where(q=>q.Action==SuefWorkerContextAction.BuildRoad&&
            q.NextLevel==1&&q.RoadNeighbor.HasValue&&CanQueueContextChoice(q)).ToArray();
        if(roadQuotes.Length==0)throw new InvalidOperationException("Earned opening has no affordable road endpoint.");
        int roadIndex=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
            _workerContextChoices[i].Action==SuefWorkerContextAction.BuildRoad&&_workerContextChoices[i].NextLevel==1);
        var representative=_workerContextChoices[roadIndex];
        _workerContextOptions.Select(roadIndex);RefreshWorkerContextDetails();
        _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
        if(!ConstructionPlacementActive||_placementTargets.Count!=roadQuotes.Length||
            roadQuotes.Any(q=>!_placementTargets.TryGetValue(q.RoadNeighbor!.Value,out var actual)||actual!=q)||
            HasRecomposedDraft||_civilian.Read().OpeningHash!=paidOpening)
            throw new InvalidOperationException("Grouped road placement lost exact admitted quotes.");
        var projected=ReliefPresentation();
        var visibleRoads=roadQuotes.Where(q=>projected.Tiles.Any(t=>t.Tile.State.Tile==q.RoadNeighbor!.Value)).ToArray();
        var chosenRoad=visibleRoads.FirstOrDefault(q=>q!=representative)??visibleRoads.First();
        var roadPoint=projected.Tiles.Single(t=>t.Tile.State.Tile==chosenRoad.RoadNeighbor!.Value).Center;
        var quoteReading=PlacementQuoteReading(chosenRoad.RoadNeighbor);
        if(!quoteReading.Contains("cash "+FormatMicro(chosenRoad.MoneyMicro))||
            !quoteReading.Contains("work "+FormatMicro(chosenRoad.WorkMicro)))
            throw new InvalidOperationException("Road hover did not preserve endpoint quote.");
        OnMapGuiInput(new InputEventMouseMotion{Position=roadPoint});
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=roadPoint});
        OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=roadPoint});
        if(ConstructionPlacementActive||!_contextDrafts.TryGetValue(_selected,out var queuedRoad)||
            queuedRoad!=chosenRoad||_civilian.Read().OpeningHash!=paidOpening||_state.CashScaled!=paidCash)
            throw new InvalidOperationException("Road map confirmation did not preserve exact edge quote.");
        Open();
        int upgradeIndex=Enumerable.Range(0,_workerContextChoices.Count).Single(i=>
            _workerContextChoices[i].Action==SuefWorkerContextAction.Upgrade&&
            _workerContextChoices[i].Target.Activity==FoundationProductiveActivity.Agriculture);
        var upgrade=_workerContextChoices[upgradeIndex];
        _workerContextOptions.Select(upgradeIndex);RefreshWorkerContextDetails();
        if(_workerContextQueue.Disabled)throw new InvalidOperationException("Earned farm upgrade unavailable.");
        _workerContextQueue.EmitSignal(Button.SignalName.Pressed);
        if(!ConstructionPlacementActive||_placementTargets.Count!=1||
            !_placementTargets.TryGetValue(upgrade.Target.Node,out var local)||local!=upgrade||
            _contextDrafts[_selected]!=chosenRoad)
            throw new InvalidOperationException("Paid upgrade placement replaced draft before confirmation.");
        var upgradePoint=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==upgrade.Target.Node).Center;
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=upgradePoint});
        OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=upgradePoint});
        if(ConstructionPlacementActive||_contextDrafts[_selected]!=upgrade||
            _civilian.Read().OpeningHash!=paidOpening||_state.CashScaled!=paidCash)
            throw new InvalidOperationException("Paid upgrade did not replace exact road draft.");
        RecomposedKey(new InputEventKey{Pressed=true,Keycode=Key.X});
        if(HasRecomposedDraft||_civilian.Read().OpeningHash!=paidOpening||_state.CashScaled!=paidCash)
            throw new InvalidOperationException("Paid placement probe changed accepted economy.");
        GD.Print($"GA_ECON_GROWTH28_PAID_PLACEMENT_PASS roads={roadQuotes.Length} exact=true hover=true upgrade=true authority=true");
        // The sole-founder diversion is a negative control, not a normal
        // investment qualification. Positive scenarios purchase a worker.
        string? paidMode=System.Environment.GetEnvironmentVariable("GA_SUEF_PAID_PUBLICATION_SMOKE");
        string? primaryMode=paidMode is "team-wood" or "team-stone"?paidMode:null;
        // Reuse the qualified two-worker farm-upgrade and recovery
        // opening before committing the second worker to a new sector.
        if(primaryMode is not null)paidMode="team-upgrade";
        if(paidMode is not (null or "road" or "team-road" or "team-upgrade"))
            throw new ArgumentException("Select a supported paid publication witness.");
        if(paidMode=="road")
        {
            await ExercisePaidConstructionPublication(worker.Worker,chosenRoad,paidMode);
            GetTree().Quit();
            return;
        }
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
        if(paidMode is "team-road" or "team-upgrade")
        {
            // Both workers first farm the established crop to accumulate
            // the next investment. The founder is never diverted.
            SelectWorker(child.Worker);Open();Queue(SuefWorkerContextAction.Produce);
            ulong firstWork=_state.Turn;
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=firstWork+1||HasRecomposedDraft)
                throw new InvalidOperationException("Second worker did not enter production.");
            SuefWorkerContextChoice? investment=null;
            for(int i=0;i<=60;i++)
            {
                var farmer=_state.Workers.Single(w=>w.Worker==parent.Worker);
                var builder=_state.Workers.Single(w=>w.Worker==child.Worker);
                var nutrition=WorkerContextSession.ReadOwnNutritionEvidence(parent.Worker);
                var builderNutrition=WorkerContextSession.ReadOwnNutritionEvidence(child.Worker);
                if(farmer.Activity!=PhysicalWorkerActivity.Producing||farmer.Occupation!=PhysicalWorkerOccupation.Agriculture||
                    builder.Activity!=PhysicalWorkerActivity.Producing||builder.Occupation!=PhysicalWorkerOccupation.Agriculture||
                    nutrition is null||builderNutrition is null||nutrition.EfficiencyMicro.Sign<=0||builderNutrition.EfficiencyMicro.Sign<=0)
                    throw new InvalidOperationException($"Team accumulation lacks viable food production at turn {_state.Turn}.");
                var projectedTeam=ReliefPresentation();
                var eligible=WorkerContextSession.WorkerContextChoices(child.Worker).Where(q=>CanQueueContextChoice(q)&&
                    q.MoneyMicro>0&&(paidMode=="team-road"?
                        q.Action==SuefWorkerContextAction.BuildRoad&&q.NextLevel==1&&q.RoadNeighbor.HasValue:
                        q.Action==SuefWorkerContextAction.Upgrade&&q.NextLevel==2&&q.Target.Activity==FoundationProductiveActivity.Agriculture))
                    .Where(q=>projectedTeam.Tiles.Any(t=>t.Tile.State.Tile==(q.RoadNeighbor??q.Target.Node))).ToArray();
                investment=eligible.FirstOrDefault();
                GD.Print($"GA_ECON_GROWTH31_SAVINGS mode={paidMode} turn={_state.Turn} cash={FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)} farmer_efficiency={nutrition.EfficiencyMicro} builder_efficiency={builderNutrition.EfficiencyMicro} eligible={eligible.Length}");
                if(investment is not null)break;
                if(i==60)throw new InvalidOperationException("Two-worker fixture did not earn construction within the diagnostic budget.");
                ulong priorTurn=_state.Turn;
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=priorTurn+1||HasRecomposedDraft)
                    throw new InvalidOperationException("Team savings close failed.");
            }
            if(investment is null)throw new InvalidOperationException("Missing earned investment.");
            await ExercisePaidConstructionPublication(child.Worker,investment,paidMode,parent.Worker);
            if(primaryMode is not null)
                await ExercisePrimaryDiversification(parent.Worker,child.Worker,primaryMode);
            GetTree().Quit();
            return;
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
