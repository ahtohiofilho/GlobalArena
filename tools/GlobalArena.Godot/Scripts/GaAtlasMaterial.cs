using Godot;

namespace GlobalArena.Godot;

// Meridian: a provisional synthesis of the atlas, planetary and table
// studies. Native, shared presentation resources; no simulation authority.
// Roles differ in silhouette and hierarchy, not just hue.
internal enum GaAtlasSurface { Instrument, Dock, Window, Tooltip, Marker }

internal static class GaAtlasMaterial
{
    internal static readonly Color Ink=new("#e9e9df");
    internal static readonly Color Muted=new("#a9bdc3");
    internal static readonly Color Brass=new("#c8b47e");
    internal static readonly Color Rim=new("#405e69");
    private static readonly Dictionary<GaAtlasSurface,StyleBoxFlat> Surfaces=new();

    private static Texture2D? _unknownCanvas;

    // Pure screen-space atlas paper: deliberately contains no tile IDs,
    // positions, terrain data, seed, exploration or world coordinates.
    // One small opaque texture shared across all turns and camera changes.
    internal static Texture2D UnknownCanvas()
    {
        if(_unknownCanvas is not null)return _unknownCanvas;
        const int width=512,height=320;
        var edge=new Color("#101c24");
        var center=new Color("#293c45");
        var ink=new Color("#42606a");
        using var image=Image.CreateEmpty(width,height,false,Image.Format.Rgb8);
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            float u=(x+.5f)/width*2f-1f,v=(y+.5f)/height*2f-1f;
            float light=Mathf.Clamp(1f-(u*u+v*v)*.72f,0f,1f);
            var color=edge.Lerp(center,light);
            // Delicate registration dots on a regular presentation grid.
            // Not a geographic graticule, and never projected as tiles.
            int gx=x%32-16,gy=y%32-16;
            if(gx*gx+gy*gy<=2)color=color.Lerp(ink,.23f);
            // Deterministic fine paper grain, unrelated to simulation RNG.
            int grain=((x*37+y*73+x*y*3)%11)-5;
            float delta=grain*.0009f;
            image.SetPixel(x,y,new Color(color.R+delta,color.G+delta,color.B+delta));
        }
        _unknownCanvas=ImageTexture.CreateFromImage(image);
        return _unknownCanvas;
    }

    internal static StyleBoxFlat Surface(GaAtlasSurface role)
    {
        if(Surfaces.TryGetValue(role,out var cached))return cached;
        var (fill,edge,radius,padding,shadow)=role switch
        {
            GaAtlasSurface.Instrument=>("#142832","#52727a",9,5,3),
            GaAtlasSurface.Dock=>("#192e38","#70858a",12,6,4),
            GaAtlasSurface.Window=>("#172730","#8c856b",5,8,5),
            GaAtlasSurface.Tooltip=>("#20343d","#607d85",6,6,3),
            GaAtlasSurface.Marker=>("#182a32","#607d85",10,0,0),
            _=>throw new ArgumentOutOfRangeException(nameof(role))
        };
        var style=GaVisualFoundation.HudFlat(new Color(fill),new Color(edge),radius,padding,1);
        style.ShadowSize=shadow;
        style.ShadowColor=new Color(0,0,0,.30f);
        style.ShadowOffset=new Vector2(0,2);
        if(role==GaAtlasSurface.Window)
        {
            style.BorderWidthTop=2;
            style.BorderWidthBottom=2;
        }
        Surfaces.Add(role,style);
        return style;
    }

    // Equal minimum metrics in every interaction state. Circular map
    // instruments and a distinct rounded-square primary turn command.
    internal static void PaintButton(Button button,Color ink,bool primary=false)
    {
        int radius=primary?8:23;
        StyleBoxFlat State(string fill,Color edge)=>
            GaVisualFoundation.HudFlat(new Color(fill),edge,radius,5,1);
        var normal=State(primary?"#345b57":"#213a45",primary?Brass:Rim);
        var hover=State(primary?"#416e65":"#304e59",primary?Brass:ink);
        var pressed=State(primary?"#284840":"#40514d",Brass);
        var disabled=State("#1b2a31",new Color("#344850"));
        button.AddThemeStyleboxOverride("normal",normal);
        button.AddThemeStyleboxOverride("hover",hover);
        button.AddThemeStyleboxOverride("pressed",pressed);
        button.AddThemeStyleboxOverride("hover_pressed",pressed);
        button.AddThemeStyleboxOverride("disabled",disabled);
        button.AddThemeStyleboxOverride("focus",
            GaVisualFoundation.HudFlat(Colors.Transparent,Brass,radius,5,1));
        var foreground=primary?new Color("#f1e2b4"):ink;
        foreach(var name in new[]{"icon_normal_color","icon_hover_color","icon_pressed_color",
            "icon_hover_pressed_color","icon_focus_color"})
            button.AddThemeColorOverride(name,foreground);
        button.AddThemeColorOverride("icon_disabled_color",new Color("#667b83"));
    }

    internal static void Title(Label title)
    {
        title.AddThemeColorOverride("font_color",Ink);
        title.AddThemeFontSizeOverride("font_size",17);
    }

    internal static void Rule(Container parent)
    {
        var separator=new ColorRect{Color=Rim,CustomMinimumSize=new Vector2(0,1),
            MouseFilter=Control.MouseFilterEnum.Ignore};
        parent.AddChild(separator);
    }
}
