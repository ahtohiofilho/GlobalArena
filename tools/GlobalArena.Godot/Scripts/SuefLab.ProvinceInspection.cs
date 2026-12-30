using Godot;
using System.Numerics;
using Vector2=Godot.Vector2;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private PanelContainer? _provinceCard;
    private Label _provinceCardTitle=null!,_provinceCardCaption=null!,_provinceCloseCaption=null!;
    private GridContainer _provinceSalesGrid=null!;
    private readonly Dictionary<string,Label> _provinceMetrics=new();
    private Button _provinceCardClose=null!;

    private void ComposeProvinceCard(Control root)
    {
        _provinceCard=new PanelContainer{Name="ProvinceInspection",Visible=false,
            MouseFilter=MouseFilterEnum.Stop};
        _provinceCard.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Window));
        root.AddChild(_provinceCard);
        _provinceCard.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _provinceCard.GrowHorizontal=GrowDirection.Begin;
        _provinceCard.OffsetLeft=-316;_provinceCard.OffsetRight=-8;
        _provinceCard.OffsetTop=_provinceCard.OffsetBottom=80;
        var body=new VBoxContainer();
        body.AddThemeConstantOverride("separation",7);
        _provinceCard.AddChild(body);
        var header=new HBoxContainer();body.AddChild(header);
        var names=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};header.AddChild(names);
        _provinceCardTitle=new Label{ClipText=true};GaAtlasMaterial.Title(_provinceCardTitle);
        names.AddChild(_provinceCardTitle);
        _provinceCardCaption=ProvinceCaption(names,"");
        _provinceCardClose=GaAtlasIconography.Action(GaAtlasGlyph.Close,"Close province (Esc)");
        header.AddChild(_provinceCardClose);_provinceCardClose.Pressed+=CloseProvinceCard;
        GaAtlasMaterial.Rule(body);

        GridContainer Grid()
        {
            var grid=new GridContainer{Columns=2};
            grid.AddThemeConstantOverride("h_separation",14);
            grid.AddThemeConstantOverride("v_separation",8);
            body.AddChild(grid);return grid;
        }
        var presence=Grid();
        AddProvinceMetric(presence,"known","Known tiles",GaAtlasGlyph.Terrain,
            "Only disclosed fine tiles attributed to this province.");
        AddProvinceMetric(presence,"workers","Own workers",GaAtlasGlyph.Population,
            "Own workers at their accepted physical positions; not all inhabitants.");
        AddProvinceMetric(presence,"land","Land / water",null,"Disclosed fine tiles by surface.");
        AddProvinceMetric(presence,"producing","Producing",GaAtlasGlyph.Produce,
            "Own stationary workers in accepted producing activity; not output.");
        GaAtlasMaterial.Rule(body);
        _provinceCloseCaption=ProvinceCaption(body,"");
        _provinceSalesGrid=Grid();
        AddProvinceMetric(_provinceSalesGrid,"gross","Gross sales",GaAtlasGlyph.Treasury,"Own settled sales originating here.");
        AddProvinceMetric(_provinceSalesGrid,"net","Seller net",GaAtlasGlyph.Treasury,"Own settled seller net, not provincial profit.");
        AddProvinceMetric(_provinceSalesGrid,"freight","Freight",GaAtlasGlyph.Road,"Freight attributed to own sales originating here.");
        AddProvinceMetric(_provinceSalesGrid,"tolls","Tolls",null,"Tolls attributed to own sales originating here.");
        AddProvinceMetric(_provinceSalesGrid,"tax","Tax",null,"Tax attributed to own sales originating here.");
        AddProvinceMetric(_provinceSalesGrid,"out","Outgoing cargo",GaAtlasGlyph.Commerce,"Interprovincial own-sale cargo from this province; not all exports or routes.");
        AddProvinceMetric(_provinceSalesGrid,"in","Incoming cargo",GaAtlasGlyph.Commerce,"Interprovincial own-sale cargo to this province; not all imports.");
        var foot=ProvinceCaption(body,"Own observations · not total provincial economy");
        foot.AutowrapMode=TextServer.AutowrapMode.WordSmart;
    }

    private static Label ProvinceCaption(Container parent,string text)
    {
        var label=new Label{Text=text,MouseFilter=MouseFilterEnum.Ignore};
        label.AddThemeColorOverride("font_color",GaAtlasMaterial.Muted);
        label.AddThemeFontSizeOverride("font_size",12);
        parent.AddChild(label);return label;
    }

    private void AddProvinceMetric(GridContainer grid,string key,string name,GaAtlasGlyph? glyph,string help)
    {
        var box=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
        box.AddThemeConstantOverride("separation",2);grid.AddChild(box);
        ProvinceCaption(box,name);
        Label value;
        if(glyph is { } icon)value=GaAtlasIconography.Metric(box,icon,help);
        else
        {
            var hit=new HBoxContainer{MouseFilter=MouseFilterEnum.Stop,TooltipText=help};
            box.AddChild(hit);
            value=new Label{MouseFilter=MouseFilterEnum.Ignore};hit.AddChild(value);
            value.AddThemeColorOverride("font_color",GaAtlasMaterial.Ink);
            value.AddThemeFontSizeOverride("font_size",16);
        }
        _provinceMetrics.Add(key,value);
    }

    private static string ProvinceCompact(BigInteger scaled,BigInteger perUnit)
    {
        var abs=BigInteger.Abs(scaled);
        if(abs>0&&abs*100<perUnit)return scaled.Sign<0?">-0.01":"<0.01";
        var hundredths=BigInteger.DivRem(abs*100,perUnit,out var remainder);
        if(remainder*2>=perUnit)hundredths++;
        return (scaled.Sign<0?"−":"")+$"{hundredths/100}.{hundredths%100:D2}";
    }

    private void RefreshProvinceCard()
    {
        if(_provinceCard is null)return;
        // No lookup when closed or in the tactical / diagnostic workspace.
        // The legacy inspector has priority if deliberately opened.
        if(!IndependentStrategic||_geographyReview||_civilianInspector.Visible||
            _strategicSelected is not { } selected)
        {_provinceCard.Hide();return;}
        var row=StrategicSource().Rows.FirstOrDefault(r=>r.Region.Id==selected);
        if(row is null){_provinceCard.Hide();return;}
        _provinceCardTitle.Text=row.Name??"Province";
        _provinceCardTitle.TooltipText=_provinceCardTitle.Text;
        _provinceCardCaption.Text=$"G12 · {row.Region.Id.Value}";
        _provinceMetrics["known"].Text=row.Disclosed.ToString();
        _provinceMetrics["workers"].Text=row.OwnWorkers.ToString();
        _provinceMetrics["land"].Text=$"{row.Land} / {row.Water}";
        _provinceMetrics["producing"].Text=row.Producing.ToString();
        _provinceSalesGrid.Visible=_state.Turn>0;
        _provinceCloseCaption.Text=_state.Turn==0?"No accepted economic close":
            $"Settled commerce · Turn {_state.Turn}";
        var moneyUnit=(BigInteger)GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*1_000_000;
        foreach(var (key,value) in new[]{("gross",row.Gross),("net",row.Net),
            ("freight",row.Freight),("tolls",row.Tolls),("tax",row.Tax)})
        {
            _provinceMetrics[key].Text=ProvinceCompact(value,moneyUnit);
            ((Control)_provinceMetrics[key].GetParent()).TooltipText=
                $"{key switch {"gross"=>"Own gross sales","net"=>"Own seller net","freight"=>"Freight on own sales","tolls"=>"Tolls on own sales",_=>"Tax on own sales"}}: {CommerceMoney(value)} | origin province";
        }
        foreach(var (key,value) in new[]{("out",row.ExportCargo),("in",row.ImportCargo)})
        {
            _provinceMetrics[key].Text=ProvinceCompact(value,1_000_000);
            ((Control)_provinceMetrics[key].GetParent()).TooltipText=
                $"{(key=="out"?"Outgoing":"Incoming")} interprovincial own-sale cargo: {FormatMicro(value)} | not total trade or routes";
        }
        _provinceCard.Show();
    }

    private void CloseProvinceCard()
    {
        _strategicSelected=null;
        RefreshStrategicControls();
        RequestMapRedraw();
    }
}
