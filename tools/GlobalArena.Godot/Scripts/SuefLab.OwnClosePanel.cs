using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private PanelContainer? _ownClosePanel;
    private Label _ownCloseText=null!;
    private Button _ownCloseToggle=null!;

    private static string CloseMoney(System.Numerics.BigInteger scaled)
        =>FormatMicro(scaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);

    private void ComposeOwnClosePanel(Control root,Button toggle)
    {
        _ownCloseToggle=toggle;
        _ownClosePanel=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop};
        _ownClosePanel.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Window));
        root.AddChild(_ownClosePanel);
        _ownClosePanel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        _ownClosePanel.GrowVertical=GrowDirection.Begin;
        _ownClosePanel.OffsetLeft=8;_ownClosePanel.OffsetRight=368;
        _ownClosePanel.OffsetTop=-76;_ownClosePanel.OffsetBottom=-76;
        var body=new VBoxContainer();_ownClosePanel.AddChild(body);
        var header=new HBoxContainer();body.AddChild(header);
        var title=new Label{Text="Last accepted economic close",SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaAtlasMaterial.Title(title);header.AddChild(title);
        var close=GaAtlasIconography.Action(GaAtlasGlyph.Close,"Close report");
        header.AddChild(close);
        close.Pressed+=()=>_ownClosePanel.Hide();
        GaAtlasMaterial.Rule(body);
        var scroll=new ScrollContainer{CustomMinimumSize=new Vector2(344,260),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        body.AddChild(scroll);
        _ownCloseText=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _ownCloseText.AddThemeColorOverride("font_color",GaAtlasMaterial.Ink);
        scroll.AddChild(_ownCloseText);
        toggle.Pressed+=ToggleOwnClosePanel;
    }

    private void ToggleOwnClosePanel()
    {
        if(_ownClosePanel is null)return;
        if(_ownClosePanel.Visible){_ownClosePanel.Hide();return;}
        _ownClosePanel.Show();
        RefreshOwnClosePanel();
    }

    private void RefreshOwnClosePanel()
    {
        if(_ownClosePanel?.Visible!=true)return;
        var report=WorkerContextSession.ReadOwnCloseReport();
        if(report is null)
        {
            _ownCloseText.Text="No accepted economic close yet.";
            return;
        }
        var close=report.Close;
        _ownCloseText.Text=$"Turn {close.Turn} | Treasury {CloseMoney(close.CashScaled)}\n"+
            $"Revenue credits: {CloseMoney(close.CreditScaled)}\n"+
            $"Booked maintenance: {CloseMoney(report.BookedMaintenanceScaled)}\n"+
            $"Operating result: {CloseMoney(report.OperatingResultScaled)}\n"+
            (report.RealizedMaintenanceScaled!=report.BookedMaintenanceScaled?
                $"Realized maintenance (not fully booked): {CloseMoney(report.RealizedMaintenanceScaled)}\n":"")+
            "Operating result excludes investment and population purchases.\n\n"+
            $"Sales gross: {CloseMoney(close.GrossScaled)}\n"+
            $"Producer net: {CloseMoney(close.ProducerNetScaled)}\n"+
            $"Freight and toll costs: {CloseMoney(close.FreightAndTollScaled)}\n"+
            $"Tax / toll income: {CloseMoney(close.TaxScaled)} / {CloseMoney(close.TollIncomeScaled)}\n\n"+
            "Own settled sales (quantity | gross | net)\n"+
            (report.Sales.Count==0?"None":string.Join("\n",report.Sales.Select(s=>
                $"{ItemReading(s.Commodity)}: {FormatMicro(s.SoldMicro)} | {CloseMoney(s.GrossScaled)} | {CloseMoney(s.NetScaled)}")));
    }

    // Only smoke witnesses invoke this method; the panel itself is a
    // passive read of the accepted close and does not publish commands.
    private void VerifyOwnClosePanel()
    {
        var opening=_civilian.Read().OpeningHash;
        var cash=_state.CashScaled;
        var draft=HasRecomposedDraft;
        if(_ownClosePanel?.Visible!=true)_ownCloseToggle.EmitSignal(Button.SignalName.Pressed);
        var report=WorkerContextSession.ReadOwnCloseReport();
        if(_ownClosePanel?.Visible!=true||
            (report is null?_ownCloseText.Text!="No accepted economic close yet.":
                !_ownCloseText.Text.Contains($"Turn {report.Close.Turn} | Treasury {CloseMoney(report.Close.CashScaled)}")||
                !_ownCloseText.Text.Contains($"Operating result: {CloseMoney(report.OperatingResultScaled)}")||
                report.Sales.Any(s=>!_ownCloseText.Text.Contains(
                    $"{ItemReading(s.Commodity)}: {FormatMicro(s.SoldMicro)} | {CloseMoney(s.GrossScaled)} | {CloseMoney(s.NetScaled)}")))||
            _civilian.Read().OpeningHash!=opening||_state.CashScaled!=cash||HasRecomposedDraft!=draft)
            throw new InvalidOperationException("Accepted close panel does not reflect owner evidence.");
    }
}
