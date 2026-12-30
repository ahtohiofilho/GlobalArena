using Godot;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private Label? _atlasScaleIndicator;
    private PanelContainer? _strategicAtlasRail;
    private readonly List<Button> _strategicAtlasButtons=new();

    // Global metrics and turn publication remain shared. The instrument
    // rail is specific to the independent G12 view, not a second game.
    private void ComposeStrategicAtlasRail(Control root)
    {
        _strategicAtlasRail=new PanelContainer{Name="StrategicAtlasRail",Visible=false,
            MouseFilter=MouseFilterEnum.Stop};
        _strategicAtlasRail.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Instrument));
        root.AddChild(_strategicAtlasRail);
        _strategicAtlasRail.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        _strategicAtlasRail.OffsetLeft=_strategicAtlasRail.OffsetRight=8;
        _strategicAtlasRail.OffsetTop=_strategicAtlasRail.OffsetBottom=80;
        var column=new VBoxContainer();
        column.AddThemeConstantOverride("separation",4);
        _strategicAtlasRail.AddChild(column);
        var heading=new Label{Text="LAYERS",HorizontalAlignment=HorizontalAlignment.Center,
            MouseFilter=MouseFilterEnum.Ignore};
        heading.AddThemeColorOverride("font_color",GaAtlasMaterial.Muted);
        heading.AddThemeFontSizeOverride("font_size",12);
        column.AddChild(heading);
        GaAtlasMaterial.Rule(column);
        var lenses=new[]{
            (GaAtlasGlyph.Terrain,"Physical terrain and rivers | disclosed geography"),
            (GaAtlasGlyph.Population,"Own civilian presence | not sovereignty"),
            (GaAtlasGlyph.Produce,"Economic workforce | workers producing, not GDP"),
            (GaAtlasGlyph.Commerce,"Settled commerce | own gross sales and cargo connections, not routes")
        };
        for(int i=0;i<lenses.Length;i++)
        {
            int theme=i;
            var button=GaAtlasIconography.Action(lenses[i].Item1,lenses[i].Item2+"\nP cycles lenses");
            button.ToggleMode=true;
            column.AddChild(button);
            _strategicAtlasButtons.Add(button);
            button.Pressed+=()=>SetStrategicTheme(theme);
        }
    }

    private void RefreshAtlasWorkspace()
    {
        if(_atlasScaleIndicator is not null)
        {
            _atlasScaleIndicator.Text="G"+(_atlas?_map.Regional.M:_map.Physical.M);
            ((Control)_atlasScaleIndicator.GetParent()).TooltipText=_atlas?
                "Strategic workspace | regional management":"Tactical workspace | local operations";
        }
        if(_strategicAtlasRail is null)return;
        _strategicAtlasRail.Visible=IndependentStrategic&&!_geographyReview;
        for(int i=0;i<_strategicAtlasButtons.Count;i++)
            _strategicAtlasButtons[i].SetPressedNoSignal(i==_strategicTheme);
    }
}
