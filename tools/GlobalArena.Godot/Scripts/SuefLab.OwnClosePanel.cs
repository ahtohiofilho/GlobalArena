using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using BigInteger = System.Numerics.BigInteger;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private PanelContainer? _ownClosePanel;
    private GaAtlasWindowPlacement _economyPlacement=null!;
    private Label _closeTitle=null!;
    private Button _ownCloseToggle=null!,_ownCloseDismiss=null!;
    private Label _closeCycle=null!,_closeTreasury=null!,_closeResult=null!,_closeSalesEmpty=null!;
    private GridContainer _closeSalesGrid=null!;
    private readonly Dictionary<string,Label> _closeLedger=new();
    private readonly Dictionary<CommodityId,(Label Name,Label Quantity,Label Gross,Label Net)> _closeSaleRows=new();
    private const float ClosePanelWidth=384f;
    private const string UnobservedClose="No accepted economic close yet.";

    private static string CloseMoney(BigInteger scaled)
        =>FormatMicro(scaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);

    private static string SignedCloseMoney(BigInteger scaled)
        =>(scaled.Sign>0?"+":"")+CloseMoney(scaled);

    // Keep exact values accessible even when a late-game number outgrows
    // the fixed visual slot. No text can resize the window or its controls.
    private static void SetCloseValue(Label label,string value)
    {
        label.Text=value;
        label.TooltipText=value;
    }

    private static Label CloseLabel(string text,bool metric=false)
    {
        var label=new Label{Text=text,ClipText=true,
            TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal=SizeFlags.ExpandFill};
        if(metric)GaAtlasMaterial.MetricValue(label);
        else GaAtlasMaterial.Reading(label);
        return label;
    }

    private void ComposeOwnClosePanel(Control root,Button toggle)
    {
        _ownCloseToggle=toggle;
        _ownClosePanel=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop,
            CustomMinimumSize=new Vector2(ClosePanelWidth,0),ClipContents=true};
        _ownClosePanel.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Window));
        root.AddChild(_ownClosePanel);
        _ownClosePanel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        _ownClosePanel.GrowVertical=GrowDirection.Begin;
        _ownClosePanel.OffsetLeft=8;_ownClosePanel.OffsetRight=8+ClosePanelWidth;
        _ownClosePanel.OffsetTop=-76;_ownClosePanel.OffsetBottom=-76;
        var body=new VBoxContainer();body.AddThemeConstantOverride("separation",6);
        _ownClosePanel.AddChild(body);
        var header=new HBoxContainer();body.AddChild(header);
        _closeTitle=CloseLabel("Economy");
        GaAtlasMaterial.Identity(_closeTitle);header.AddChild(_closeTitle);
        _closeTitle.TooltipText="Drag title to move window";
        _economyPlacement=new GaAtlasWindowPlacement(_ownClosePanel,_closeTitle,ResetMapPointer);
        _ownCloseDismiss=GaAtlasIconography.Action(GaAtlasGlyph.Close,"Close report");
        header.AddChild(_ownCloseDismiss);
        _ownCloseDismiss.Pressed+=()=>_ownClosePanel.Hide();
        _closeCycle=CloseLabel(UnobservedClose);
        GaAtlasMaterial.Caption(_closeCycle);body.AddChild(_closeCycle);
        GaAtlasMaterial.Rule(body);

        var hero=new HBoxContainer();hero.AddThemeConstantOverride("separation",12);body.AddChild(hero);
        Label Metric(string name)
        {
            var column=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
            hero.AddChild(column);
            var caption=CloseLabel(name);GaAtlasMaterial.Caption(caption);column.AddChild(caption);
            var value=CloseLabel("—",true);column.AddChild(value);return value;
        }
        _closeTreasury=Metric("TREASURY");
        _closeResult=Metric("OPERATING RESULT");
        var scope=new Label{Text="Excludes investment and population purchases.",
            AutowrapMode=TextServer.AutowrapMode.WordSmart,ClipText=true};
        GaAtlasMaterial.Caption(scope);body.AddChild(scope);
        GaAtlasMaterial.Rule(body);

        var scroll=new ScrollContainer{CustomMinimumSize=new Vector2(0,304),
            HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode=ScrollContainer.ScrollMode.Auto};
        body.AddChild(scroll);
        var content=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
        content.AddThemeConstantOverride("separation",6);scroll.AddChild(content);
        GaAtlasMaterial.Section(content,"OPERATING ACCOUNT");
        void Ledger(string key,string name)
        {
            var row=new HBoxContainer();content.AddChild(row);
            var caption=CloseLabel(name);GaAtlasMaterial.Caption(caption);row.AddChild(caption);
            var value=CloseLabel("—");
            value.CustomMinimumSize=new Vector2(112,0);
            value.HorizontalAlignment=HorizontalAlignment.Right;
            row.AddChild(value);_closeLedger.Add(key,value);
        }
        Ledger("credit","Revenue credits");
        Ledger("booked","Booked maintenance");
        Ledger("realized","Realized maintenance");
        GaAtlasMaterial.Rule(content);
        GaAtlasMaterial.Section(content,"SETTLED SALES");
        var salesHint=CloseLabel("Quantity in goods · gross and net in money");
        GaAtlasMaterial.Caption(salesHint);content.AddChild(salesHint);
        _closeSalesGrid=new GridContainer{Columns=4,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _closeSalesGrid.AddThemeConstantOverride("h_separation",6);
        _closeSalesGrid.AddThemeConstantOverride("v_separation",4);
        content.AddChild(_closeSalesGrid);
        _closeSalesEmpty=CloseLabel("—");GaAtlasMaterial.Caption(_closeSalesEmpty);content.AddChild(_closeSalesEmpty);
        GaAtlasMaterial.Rule(content);
        GaAtlasMaterial.Section(content,"TRADE & LOGISTICS");
        Ledger("gross","Gross sales");
        Ledger("net","Producer net");
        Ledger("freight","Freight and toll costs");
        Ledger("tax","Tax income");
        Ledger("toll","Toll income");
        toggle.Pressed+=ToggleOwnClosePanel;
    }

    private void ToggleOwnClosePanel()
    {
        if(_ownClosePanel is null)return;
        if(_ownClosePanel.Visible){_ownClosePanel.Hide();return;}
        _ownClosePanel.Show();
        RefreshOwnClosePanel();
        _economyPlacement.Apply();
        GaHudMotion.SetDisclosure(_ownClosePanel,true);
    }

    private void BuildCloseSales()
    {
        foreach(var child in _closeSalesGrid.GetChildren())
        {
            _closeSalesGrid.RemoveChild(child);child.QueueFree();
        }
        _closeSaleRows.Clear();
        foreach(var heading in new[]{"Commodity","Quantity","Gross","Net"})
        {
            var label=CloseLabel(heading);
            GaAtlasMaterial.Caption(label);
            if(heading!="Commodity")
            {
                label.CustomMinimumSize=new Vector2(76,0);
                label.HorizontalAlignment=HorizontalAlignment.Right;
            }
            _closeSalesGrid.AddChild(label);
        }
    }

    private void AddCloseSale(CommodityId item,string quantity,string gross,string net)
    {
        var cell=new HBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _closeSalesGrid.AddChild(cell);
        var resource=item.Value==1U?GaResourceGlyph.Wood:
            item.Value==2U?GaResourceGlyph.Stone:GaResourceGlyph.Crop;
        bool primary=item.Value>=1U&&item.Value<=8U;
        var glyph=new TextureRect{Texture=primary?GaResourceIconography.Get(resource):GaAtlasIconography.Get(GaAtlasGlyph.Terrain),
            Modulate=primary?GaResourceIconography.Ink(resource):GaAtlasMaterial.Muted,
            CustomMinimumSize=new Vector2(16,16),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=MouseFilterEnum.Ignore};
        cell.AddChild(glyph);
        var name=CloseLabel(ItemReading(item));name.TooltipText=name.Text;cell.AddChild(name);
        Label Number(string reading)
        {
            var label=CloseLabel(reading);
            label.CustomMinimumSize=new Vector2(76,0);
            label.HorizontalAlignment=HorizontalAlignment.Right;
            label.TooltipText=reading;
            label.AddThemeFontSizeOverride("font_size",13);
            _closeSalesGrid.AddChild(label);return label;
        }
        _closeSaleRows.Add(item,(name,Number(quantity),Number(gross),Number(net)));
    }

    private void RefreshOwnClosePanel()
    {
        if(_ownClosePanel?.Visible!=true)return;
        var report=WorkerContextSession.ReadOwnCloseReport();
        if(report is null)
        {
            SetCloseValue(_closeCycle,UnobservedClose);
            SetCloseValue(_closeTreasury,"—");SetCloseValue(_closeResult,"—");
            _closeTreasury.AddThemeColorOverride("font_color",GaAtlasMaterial.Muted);
            _closeResult.AddThemeColorOverride("font_color",GaAtlasMaterial.Muted);
            foreach(var value in _closeLedger.Values)SetCloseValue(value,"—");
            BuildCloseSales();
            _closeSalesEmpty.Text="Not yet observed";
            _closeSalesEmpty.Show();
            return;
        }
        var close=report.Close;
        SetCloseValue(_closeCycle,$"Accepted close · Turn {close.Turn}");
        SetCloseValue(_closeTreasury,CloseMoney(close.CashScaled));
        SetCloseValue(_closeResult,SignedCloseMoney(report.OperatingResultScaled));
        _closeTreasury.AddThemeColorOverride("font_color",GaAtlasMaterial.Brass);
        _closeResult.AddThemeColorOverride("font_color",report.OperatingResultScaled.Sign>0?GaAtlasMaterial.Recovery:
            report.OperatingResultScaled.Sign<0?GaAtlasMaterial.Decline:GaAtlasMaterial.Ink);
        void Ledger(string key,BigInteger value)=>SetCloseValue(_closeLedger[key],CloseMoney(value));
        Ledger("credit",close.CreditScaled);
        Ledger("booked",report.BookedMaintenanceScaled);
        Ledger("realized",report.RealizedMaintenanceScaled);
        _closeLedger["realized"].TooltipText=CloseMoney(report.RealizedMaintenanceScaled)+
            (report.RealizedMaintenanceScaled!=report.BookedMaintenanceScaled?" · Not fully booked":" · Equals booked maintenance");
        Ledger("gross",close.GrossScaled);
        Ledger("net",close.ProducerNetScaled);
        Ledger("freight",close.FreightAndTollScaled);
        Ledger("tax",close.TaxScaled);
        Ledger("toll",close.TollIncomeScaled);
        // Rebuild only the bounded sales content on a UI refresh, never a
        // market lookup or a per-frame computation. Keep the scroll shell.
        BuildCloseSales();
        foreach(var sale in report.Sales)
            AddCloseSale(sale.Commodity,FormatMicro(sale.SoldMicro),CloseMoney(sale.GrossScaled),CloseMoney(sale.NetScaled));
        _closeSalesEmpty.Text="No settled sales";
        _closeSalesEmpty.Visible=report.Sales.Count==0;
    }

    // Smoke reads live independent fields and rows. No data can be supplied
    // from an unaccepted order, nor can reading the panel change authority.
    private void VerifyOwnClosePanel()
    {
        var opening=_civilian.Read().OpeningHash;
        var cash=_state.CashScaled;
        var draft=HasRecomposedDraft;
        if(_ownClosePanel?.Visible!=true)_ownCloseToggle.EmitSignal(Button.SignalName.Pressed);
        var report=WorkerContextSession.ReadOwnCloseReport();
        bool Matches(Label field,string value)=>field.Text==value&&field.TooltipText.StartsWith(value,StringComparison.Ordinal);
        bool valid;
        if(report is null)
            valid=Matches(_closeCycle,UnobservedClose)&&Matches(_closeTreasury,"—")&&Matches(_closeResult,"—")&&
                _closeLedger.Values.All(v=>Matches(v,"—"))&&_closeSaleRows.Count==0&&_closeSalesEmpty.Visible;
        else
        {
            var close=report.Close;
            valid=Matches(_closeCycle,$"Accepted close · Turn {close.Turn}")&&
                Matches(_closeTreasury,CloseMoney(close.CashScaled))&&
                Matches(_closeResult,SignedCloseMoney(report.OperatingResultScaled))&&
                Matches(_closeLedger["credit"],CloseMoney(close.CreditScaled))&&
                Matches(_closeLedger["booked"],CloseMoney(report.BookedMaintenanceScaled))&&
                Matches(_closeLedger["realized"],CloseMoney(report.RealizedMaintenanceScaled))&&
                Matches(_closeLedger["gross"],CloseMoney(close.GrossScaled))&&
                Matches(_closeLedger["net"],CloseMoney(close.ProducerNetScaled))&&
                Matches(_closeLedger["freight"],CloseMoney(close.FreightAndTollScaled))&&
                Matches(_closeLedger["tax"],CloseMoney(close.TaxScaled))&&
                Matches(_closeLedger["toll"],CloseMoney(close.TollIncomeScaled))&&
                _closeSaleRows.Count==report.Sales.Count&&_closeSalesEmpty.Visible==(report.Sales.Count==0)&&
                report.Sales.All(s=>_closeSaleRows.TryGetValue(s.Commodity,out var row)&&
                    Matches(row.Name,ItemReading(s.Commodity))&&Matches(row.Quantity,FormatMicro(s.SoldMicro))&&
                    Matches(row.Gross,CloseMoney(s.GrossScaled))&&Matches(row.Net,CloseMoney(s.NetScaled)));
        }
        if(_ownClosePanel?.Visible!=true||!valid||_civilian.Read().OpeningHash!=opening||
            _state.CashScaled!=cash||HasRecomposedDraft!=draft)
            throw new InvalidOperationException("Accepted close panel does not reflect owner evidence.");
    }
}
