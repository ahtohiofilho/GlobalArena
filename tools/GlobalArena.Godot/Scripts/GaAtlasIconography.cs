using Godot;

namespace GlobalArena.Godot;

// Original map-instrument symbols, using the same rasterizer and stable
// button material as the terrain lenses. No font glyph or external assets.
internal enum GaAtlasGlyph { Treasury, Population, Turn, Globe, Tactical, Tools, Advance, Worker, Report, Move, Produce, Build, Road, Info, Close, Cancel, Nutrition, Idle, Mixed, Terrain, Commerce, Orders, Previous, Next }

internal static class GaAtlasIconography
{
    private static readonly Dictionary<GaAtlasGlyph,Texture2D> Cache=new();
    internal static readonly Color Neutral=new("#d4dfe2");
    internal static Color Ink(GaAtlasGlyph glyph)=>glyph switch
    {
        GaAtlasGlyph.Treasury=>new Color("#e3cc76"),
        GaAtlasGlyph.Population or GaAtlasGlyph.Worker=>new Color("#b9c7de"),
        GaAtlasGlyph.Advance=>new Color("#87c49a"),
        _=>Neutral
    };

    internal static Texture2D Get(GaAtlasGlyph glyph)
    {
        if(Cache.TryGetValue(glyph,out var icon))return icon;
        var path=glyph switch
        {
            GaAtlasGlyph.Treasury=>"<ellipse cx='16' cy='8' rx='11' ry='4'/><path d='M5 8V16C5 21 27 21 27 16V8M5 16V24C5 29 27 29 27 24V16'/>",
            GaAtlasGlyph.Population=>"<circle cx='12' cy='9' r='5'/><path d='M3 27V23C3 17 21 17 21 23V27Z M21 5C27 4 29 13 23 15M24 19C29 20 30 23 30 27H25'/>",
            GaAtlasGlyph.Turn=>"<path d='M8 3H24M8 29H24M10 3V8C10 12 13 14 16 16C19 18 22 20 22 24V29M22 3V8C22 12 19 14 16 16C13 18 10 20 10 24V29'/>",
            GaAtlasGlyph.Terrain=>"<path d='M3 24L12 8L18 18L23 10L30 24Z M8 15L12 8L16 15 M3 29H29'/>",
            GaAtlasGlyph.Commerce=>"<path d='M4 10H27M21 4L27 10L21 16M28 22H5M11 16L5 22L11 28'/>",
            GaAtlasGlyph.Globe=>"<circle cx='16' cy='16' r='12'/><ellipse cx='16' cy='16' rx='5.5' ry='12'/><path d='M4 16H28M7 9H25M7 23H25'/>",
            GaAtlasGlyph.Tactical=>"<path d='M16 3L27 9V23L16 29L5 23V9Z M5 9L16 16L27 9M16 16V29'/>",
            GaAtlasGlyph.Tools=>"<path d='M5 7H12M18 7H27M5 16H20M26 16H27M5 25H8M14 25H27'/><circle cx='15' cy='7' r='3'/><circle cx='23' cy='16' r='3'/><circle cx='11' cy='25' r='3'/>",
            GaAtlasGlyph.Advance=>"<path d='M5 6L18 16L5 26Z M19 6L28 16L19 26'/>",
            GaAtlasGlyph.Worker=>"<circle cx='16' cy='8' r='5'/><path d='M7 29V23C7 17 25 17 25 23V29M3 13H29M8 11C8 2 24 2 24 11'/>",
            GaAtlasGlyph.Previous=>"<path d='M21 6L11 16L21 26'/>",
            GaAtlasGlyph.Next=>"<path d='M11 6L21 16L11 26'/>",
            GaAtlasGlyph.Move=>"<path d='M5 16H27M20 9L27 16L20 23M5 16L12 9M5 16L12 23'/>",
            GaAtlasGlyph.Produce=>"<path d='M8 5L27 16L8 27Z'/>",
            GaAtlasGlyph.Build=>"<path d='M5 26L19 12M16 5L22 3L29 10L25 16L21 12L18 15L13 10Z'/>",
            GaAtlasGlyph.Road=>"<path d='M8 29L12 3M24 29L20 3M16 5V9M16 14V18M16 23V27'/>",
            GaAtlasGlyph.Idle=>"<path d='M11 8V24M21 8V24' stroke-width='4'/>",
            GaAtlasGlyph.Mixed=>"<rect x='4' y='4' width='9' height='9' rx='2'/><rect x='19' y='4' width='9' height='9' rx='2'/><rect x='4' y='19' width='9' height='9' rx='2'/><rect x='19' y='19' width='9' height='9' rx='2'/>",
            GaAtlasGlyph.Nutrition=>"<path d='M16 28L5 17C-1 9 9 2 16 10C23 2 33 9 27 17Z M7 17H12L15 12L19 20L22 17H27'/>",
            GaAtlasGlyph.Info=>"<circle cx='16' cy='16' r='12'/><path d='M16 14V23M16 9V10'/>",
            GaAtlasGlyph.Close=>"<path d='M8 8L24 24M24 8L8 24'/>",
            GaAtlasGlyph.Cancel=>"<path d='M5 15L12 8M5 15L12 22M5 15H20C29 15 29 27 20 27H15'/>",
            GaAtlasGlyph.Orders=>"<path d='M5 7L8 10L13 4 M16 8H28 M5 17L8 20L13 14 M16 18H28 M5 27H12 M16 27H28'/>",
            GaAtlasGlyph.Report=>"<path d='M7 3H22L26 7V29H7Z M22 3V8H26M11 14H22M11 19H22M11 24H18'/>",
            _=>throw new ArgumentOutOfRangeException(nameof(glyph))
        };
        icon=GaResourceIconography.Rasterize(path);
        Cache.Add(glyph,icon);
        return icon;
    }

    internal static Button Action(GaAtlasGlyph glyph,string help)
    {
        var button=new Button{FocusMode=Control.FocusModeEnum.None,TooltipText=help};
        GaResourceIconography.StyleIconButton(button,Get(glyph),Ink(glyph));
        return button;
    }

    internal static Label Metric(Container parent,GaAtlasGlyph glyph,string help)
    {
        var row=new HBoxContainer{MouseFilter=Control.MouseFilterEnum.Stop,TooltipText=help,
            SizeFlagsVertical=Control.SizeFlags.ShrinkCenter};
        row.AddThemeConstantOverride("separation",5);
        parent.AddChild(row);
        var icon=new TextureRect{Texture=Get(glyph),CustomMinimumSize=new Vector2(24,24),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate=Ink(glyph),MouseFilter=Control.MouseFilterEnum.Ignore};
        row.AddChild(icon);
        var value=new Label{MouseFilter=Control.MouseFilterEnum.Ignore,
            VerticalAlignment=VerticalAlignment.Center};
        value.AddThemeFontSizeOverride("font_size",16);
        value.AddThemeColorOverride("font_color",GaAtlasMaterial.Ink);
        row.AddChild(value);
        return value;
    }
}
