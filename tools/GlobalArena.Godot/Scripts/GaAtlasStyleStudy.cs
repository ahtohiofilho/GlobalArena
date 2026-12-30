using Godot;

namespace GlobalArena.Godot;

// Art-direction study, not a production theme. Compare the SAME content,
// commands and states in three families before selecting shared tokens.
// No simulation references, external assets, shaders or per-frame work.
internal static class GaAtlasStyleStudy
{
    private sealed record Direction(string Id,string Title,string Description,string Background,
        string Surface,string Raised,string Rim,string Text,string Muted,string Accent,string Action,
        string ActionText,int WindowRadius,int ButtonRadius,int RimWidth,bool HeaderRule);
    private static readonly Direction[] Directions=
    {
        new("Atlas","CONTEMPORARY ATLAS","Editorial cartography / paper & ink",
            "#e2dfd0","#f4f1e6","#eae6d8","#a7ada2","#233b3c","#56696a","#426e67",
            "#315d58","#fffdf4",2,3,1,true),
        new("Ocean","PLANETARY INTELLIGENCE","Ocean blue / precise instruments",
            "#0c1924","#152a38","#203b4a","#395a6a","#e2eff0","#9db5c1","#79ced4",
            "#23515d","#eaffff",12,22,1,false),
        new("Stone","STRATEGIC TABLE","Mineral slate / restrained brass",
            "#191c20","#292e32","#353a3d","#877c65","#f1ebda","#bcb8aa","#d6bc83",
            "#544a36","#fff2ce",5,5,2,true)
    };
    private static Color C(string value)=>new(value);
    private static Texture2D? _map;
    private static Texture2D MapSample()
    {
        if(_map is not null)return _map;
        // Original abstract atlas fragment. Same geography in each study.
        const string svg="<svg xmlns='http://www.w3.org/2000/svg' width='320' height='136' viewBox='0 0 320 136'>"+
            "<rect width='320' height='136' fill='#304e5d'/>"+
            "<path d='M0 0H320V85L291 77L267 94L235 85L212 111L177 102L155 123L125 103L91 110L65 91L36 105L0 94Z' fill='#8c9c72' stroke='#d2d5b3'/>"+
            "<path d='M0 0H320V34L269 25L242 56L197 37L164 60L124 30L83 61L36 42L0 55Z' fill='#718761'/>"+
            "<g fill='none' stroke='#c7cba7' stroke-opacity='.55' stroke-width='.7'>"+
            "<path d='M0 15Q51 55 85 28T161 40T235 24T320 38'/><path d='M0 26Q51 66 85 39T161 51T235 35T320 49'/>"+
            "<path d='M0 37Q51 77 85 50T161 62T235 46T320 60'/><path d='M0 48Q51 88 85 61T161 73T235 57T320 71'/></g>"+
            "<path d='M121 -5Q149 19 132 39T157 77L155 123' fill='none' stroke='#729fb4' stroke-width='4'/>"+
            "<path d='M41 78L105 59L180 82L261 51' fill='none' stroke='#e2d5ac' stroke-width='2' stroke-dasharray='5 3'/>"+
            "<g fill='#203038' stroke='#f3e1b1' stroke-width='1.5'><circle cx='41' cy='78' r='5'/><circle cx='105' cy='59' r='5'/><circle cx='180' cy='82' r='8'/><circle cx='261' cy='51' r='5'/></g>"+
            "<circle cx='180' cy='82' r='3' fill='#f3e1b1'/><path d='M300 12L295 26L300 23L305 26Z' fill='#faf4e2'/></svg>";
        using var image=new Image();
        if(image.LoadSvgFromString(svg)!=Error.Ok||image.IsEmpty())
            throw new InvalidOperationException("Atlas study map could not be rasterized.");
        _map=ImageTexture.CreateFromImage(image);
        return _map;
    }

    private static StyleBoxFlat Box(Direction d,string fill,string border,int radius,int padding,int line)
        =>GaVisualFoundation.HudFlat(C(fill),C(border),radius,padding,line);

    private static Label Text(string value,Direction d,int size,bool muted=false)
    {
        var label=new Label{Text=value,MouseFilter=Control.MouseFilterEnum.Ignore};
        label.AddThemeFontSizeOverride("font_size",size);
        label.AddThemeColorOverride("font_color",C(muted?d.Muted:d.Text));
        return label;
    }
    private static VBoxContainer Stack(Container parent,int spacing)
    {
        var box=new VBoxContainer();box.AddThemeConstantOverride("separation",spacing);
        parent.AddChild(box);return box;
    }
    private static HBoxContainer Row(Container parent,int spacing)
    {
        var box=new HBoxContainer();box.AddThemeConstantOverride("separation",spacing);
        parent.AddChild(box);return box;
    }
    private static PanelContainer Surface(Container parent,Direction d,string fill,int padding,int radius,int line=1)
    {
        var panel=new PanelContainer();
        panel.AddThemeStyleboxOverride("panel",Box(d,fill,d.Rim,radius,padding,line));
        parent.AddChild(panel);return panel;
    }
    private static void Rule(Container parent,Direction d)
    {
        var rule=new ColorRect{Color=C(d.Accent),CustomMinimumSize=new Vector2(0,1),
            MouseFilter=Control.MouseFilterEnum.Ignore};
        parent.AddChild(rule);
    }
    private static void StyleButton(Button button,Direction d,bool primary=false,bool icon=false)
    {
        int radius=icon?d.ButtonRadius:Math.Min(d.ButtonRadius,8);
        var normal=Box(d,primary?d.Action:d.Raised,primary?d.Accent:d.Rim,radius,6,d.RimWidth);
        var hover=Box(d,primary?d.Action:d.Surface,d.Accent,radius,6,d.RimWidth);
        var pressed=Box(d,primary?d.Action:d.Background,d.Accent,radius,6,d.RimWidth);
        var disabled=Box(d,d.Background,d.Rim,radius,6,d.RimWidth);
        foreach(var state in new[]{("normal",normal),("hover",hover),("pressed",pressed),
            ("hover_pressed",pressed),("disabled",disabled)})
            button.AddThemeStyleboxOverride(state.Item1,state.Item2);
        button.AddThemeStyleboxOverride("focus",Box(d,d.Surface,d.Accent,radius,6,d.RimWidth));
        var ink=C(primary?d.ActionText:d.Text);
        foreach(var state in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color",
            "icon_normal_color","icon_hover_color","icon_pressed_color","icon_hover_pressed_color","icon_focus_color"})
            button.AddThemeColorOverride(state,ink);
        button.AddThemeColorOverride("font_disabled_color",C(d.Muted));
        button.AddThemeColorOverride("icon_disabled_color",C(d.Muted));
        button.AddThemeFontSizeOverride("font_size",14);
    }

    private static void BuildCard(Container parent,Direction d)
    {
        var frame=Surface(parent,d,d.Background,12,d.WindowRadius,d.RimWidth);
        frame.Name="Study"+d.Id;
        frame.CustomMinimumSize=new Vector2(290,0);
        frame.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        frame.SizeFlagsVertical=Control.SizeFlags.ShrinkBegin;
        var body=Stack(frame,10);
        body.AddChild(Text(d.Title,d,17));
        body.AddChild(Text(d.Description,d,12,true));
        Rule(body,d);
        var map=Surface(body,d,d.Surface,2,d.WindowRadius,1);
        var terrain=new TextureRect{Texture=MapSample(),CustomMinimumSize=new Vector2(0,128),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter=Control.MouseFilterEnum.Ignore};
        map.AddChild(terrain);
        var hud=Surface(body,d,d.Surface,6,d.WindowRadius,1);
        var instruments=Row(hud,7);
        var coin=new TextureRect{Texture=GaAtlasIconography.Get(GaAtlasGlyph.Treasury),
            Modulate=C(d.Accent),CustomMinimumSize=new Vector2(24,24),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered};
        instruments.AddChild(coin);instruments.AddChild(Text("12.48",d,16));
        var spacer=new Control{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};instruments.AddChild(spacer);
        instruments.AddChild(Text("TURN  03",d,12,true));
        var actions=Row(body,6);
        var choices=new List<Button>();
        foreach(var pair in new[]{(GaAtlasGlyph.Move,"Move"),(GaAtlasGlyph.Build,"Build"),(GaAtlasGlyph.Globe,"Map"),(GaAtlasGlyph.Road,"Unavailable")})
        {
            var button=new Button{Icon=GaAtlasIconography.Get(pair.Item1),IconAlignment=HorizontalAlignment.Center,
                FocusMode=Control.FocusModeEnum.None,CustomMinimumSize=new Vector2(46,46),
                ToggleMode=true,TooltipText=pair.Item2,Disabled=pair.Item1==GaAtlasGlyph.Road};
            StyleButton(button,d,icon:true);actions.AddChild(button);choices.Add(button);
            button.Pressed+=()=>{foreach(var other in choices)other.SetPressedNoSignal(other==button);};
        }
        choices[1].SetPressedNoSignal(true);
        var window=Surface(body,d,d.Surface,12,d.WindowRadius,d.RimWidth);
        window.Name="SampleWindow";
        // Material is a separate choice from information architecture:
        // crisp paper, low-relief ocean surface, or a raised slate frame.
        var material=Box(d,d.Surface,d.Rim,d.WindowRadius,12,d.RimWidth);
        if(d.Id!="Atlas")
        {
            material.ShadowColor=new Color(0,0,0,.28f);
            material.ShadowSize=d.Id=="Stone"?5:2;
            material.ShadowOffset=new Vector2(0,2);
        }
        window.AddThemeStyleboxOverride("panel",material);
        var content=Stack(window,8);
        var heading=Row(content,5);
        var title=Text("Territory",d,22);title.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        heading.AddChild(title);
        heading.AddChild(Text("02 / 07",d,12,true));
        content.AddChild(Text("NATURAL POTENTIAL",d,11,true));
        if(d.HeaderRule)Rule(content,d);
        foreach(var r in new[]{(GaResourceGlyph.Crop,"Soybean",1.48,"#b88c36"),
            (GaResourceGlyph.Wood,"Wood",1.23,"#538c62"),(GaResourceGlyph.Stone,"Stone",.63,"#7794ae")})
        {
            var line=Row(content,8);
            var ink=C(d.Id=="Atlas"?r.Item4:r.Item1 switch
                {GaResourceGlyph.Crop=>"#e5c47f",GaResourceGlyph.Wood=>"#92c59a",_=>"#b5c9de"});
            line.AddChild(new TextureRect{Texture=GaResourceIconography.Get(r.Item1),Modulate=ink,
                CustomMinimumSize=new Vector2(26,26),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=Control.MouseFilterEnum.Ignore});
            var col=Stack(line,3);col.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
            var reading=Row(col,4);
            var name=Text(r.Item2,d,12);name.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;reading.AddChild(name);
            reading.AddChild(Text(r.Item3.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture),d,14));
            var bar=new ProgressBar{MinValue=0,MaxValue=2,Step=0,Value=r.Item3,ShowPercentage=false,
                CustomMinimumSize=new Vector2(0,5),MouseFilter=Control.MouseFilterEnum.Ignore};
            bar.AddThemeStyleboxOverride("background",Box(d,d.Background,d.Rim,2,0,0));
            var fill=GaVisualFoundation.HudFlat(ink,Colors.Transparent,2,0);
            bar.AddThemeStyleboxOverride("fill",fill);col.AddChild(bar);
        }
        content.AddChild(Text("Units / worker-turn",d,11,true));
        var footer=Row(body,8);
        var indicator=Text("Ready",d,12,true);indicator.Name="SampleStatus";
        indicator.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        footer.AddChild(indicator);
        var primary=new Button{Name="SampleAction",Text="Prepare  [C]",ToggleMode=true,
            FocusMode=Control.FocusModeEnum.None,CustomMinimumSize=new Vector2(124,40),
            TooltipText="Sample only — no game order"};
        StyleButton(primary,d,primary:true);footer.AddChild(primary);
        primary.Pressed+=()=>indicator.Text=primary.ButtonPressed?"Prepared":"Ready";
    }

    internal static PanelContainer Build(Action close)
    {
        var overlay=new PanelContainer{Name="AtlasStyleStudy",MouseFilter=Control.MouseFilterEnum.Stop};
        overlay.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(
            C("#111b22"),C("#41545f"),0,18,1));
        var body=Stack(overlay,12);
        var header=Row(body,12);
        var titles=Stack(header,2);titles.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        var main=new Label{Text="GLOBAL ARENA  /  VISUAL FOUNDATION"};
        main.AddThemeColorOverride("font_color",C("#e4ebe7"));main.AddThemeFontSizeOverride("font_size",23);
        titles.AddChild(main);
        var subtitle=new Label{Text="Three style studies | identical sample data | F6 / Esc to return"};
        subtitle.AddThemeColorOverride("font_color",C("#a5b8c0"));titles.AddChild(subtitle);
        var exit=GaAtlasIconography.Action(GaAtlasGlyph.Close,"Close study (F6 / Esc)");
        header.AddChild(exit);exit.Pressed+=close;
        var scroll=new ScrollContainer{SizeFlagsVertical=Control.SizeFlags.ExpandFill};
        body.AddChild(scroll);
        var cards=new HBoxContainer{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        cards.AddThemeConstantOverride("separation",12);scroll.AddChild(cards);
        foreach(var d in Directions)BuildCard(cards,d);
        return overlay;
    }
}
