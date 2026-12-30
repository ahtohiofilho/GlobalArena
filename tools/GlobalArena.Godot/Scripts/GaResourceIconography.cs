using Godot;

namespace GlobalArena.Godot;

// Original lightweight vector glyphs. Rasterized once per process,
// independent of theme state, viewport zoom and simulation RNG.
internal enum GaResourceGlyph { Crop, Wood, Stone }

internal static class GaResourceIconography
{
    private static readonly Dictionary<GaResourceGlyph,Texture2D> Textures=new();
    internal static Color Ink(GaResourceGlyph glyph)=>glyph switch
    {
        GaResourceGlyph.Crop=>new Color("#e3cc76"),
        GaResourceGlyph.Wood=>new Color("#87c49a"),
        _=>new Color("#b9c7de")
    };
    internal static Texture2D Get(GaResourceGlyph glyph)
    {
        if(Textures.TryGetValue(glyph,out var cached))return cached;
        string paths=glyph switch
        {
            GaResourceGlyph.Crop=>"<path d='M8 25L22 8M14 18C5 18 4 13 5 10C11 10 15 13 14 18ZM18 14C10 13 11 6 12 4C17 5 20 9 18 14ZM14 18C14 24 21 25 25 21C23 17 19 16 14 18ZM18 14C24 16 28 12 28 8C23 7 20 9 18 14Z'/>",
            GaResourceGlyph.Wood=>"<path d='M16 29V22M16 3L7 14H11L4 23H28L21 14H25Z'/>",
            GaResourceGlyph.Stone=>"<path d='M3 25L9 11L18 5L28 15L30 25Z M9 11L17 18L18 5M17 18L28 15M17 18L13 25'/>",
            _=>throw new ArgumentOutOfRangeException(nameof(glyph))
        };
        var texture=Rasterize(paths);
        Textures.Add(glyph,texture);
        return texture;
    }

    internal static Texture2D Rasterize(string paths)
    {
        string svg="<svg xmlns='http://www.w3.org/2000/svg' width='32' height='32' viewBox='0 0 32 32'>"+
            "<g fill='none' stroke='#ffffff' stroke-width='2.5' stroke-linecap='round' stroke-linejoin='round'>"+
            paths+"</g></svg>";
        using var image=new Image();
        if(image.LoadSvgFromString(svg)!=Error.Ok||image.IsEmpty())
            throw new InvalidOperationException("HUD icon could not be rasterized.");
        return ImageTexture.CreateFromImage(image);
    }

    // In every state the exact same margins and icon dimensions are used.
    // Pin/hover changes paint only, never geometry or text.
    internal static void StyleLensButton(Button button,GaResourceGlyph glyph)
        =>StyleIconButton(button,Get(glyph),Ink(glyph),true);

    internal static void StyleIconButton(Button button,Texture2D icon,Color ink,bool toggle=false)
    {
        button.Text="";
        button.Icon=icon;
        button.IconAlignment=HorizontalAlignment.Center;
        button.CustomMinimumSize=new Vector2(46,46);
        button.ToggleMode=toggle;
        button.AddThemeColorOverride("icon_normal_color",ink);
        button.AddThemeColorOverride("icon_hover_color",ink);
        button.AddThemeColorOverride("icon_pressed_color",ink);
        button.AddThemeColorOverride("icon_hover_pressed_color",ink);
        button.AddThemeColorOverride("icon_focus_color",ink);
        button.AddThemeStyleboxOverride("normal",GaVisualFoundation.HudFlat(new Color("#232a2d"),new Color("#465055"),7,5,1));
        button.AddThemeStyleboxOverride("hover",GaVisualFoundation.HudFlat(new Color("#364147"),ink,7,5,1));
        // Constant rim width as well as padding: no minimum-size drift
        // when a previously disabled command becomes available.
        button.AddThemeStyleboxOverride("pressed",GaVisualFoundation.HudFlat(new Color("#414b4e"),ink,7,5,1));
        button.AddThemeStyleboxOverride("hover_pressed",GaVisualFoundation.HudFlat(new Color("#414b4e"),ink,7,5,1));
        button.AddThemeStyleboxOverride("disabled",GaVisualFoundation.HudFlat(new Color("#202528"),new Color("#343d40"),7,5,1));
        button.AddThemeColorOverride("icon_disabled_color",new Color("#657176"));
        button.AddThemeStyleboxOverride("focus",GaVisualFoundation.HudFlat(Colors.Transparent,ink,7,5,1));
    }
}
