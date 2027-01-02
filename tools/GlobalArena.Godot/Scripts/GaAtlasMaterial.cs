using Godot;

namespace GlobalArena.Godot;

// Meridian: a provisional synthesis of the atlas, planetary and table
// studies. Native, shared presentation resources; no simulation authority.
// Roles differ in silhouette and hierarchy, not just hue.
internal enum GaAtlasSurface { Instrument, Dock, Window, Tooltip, Marker, WorkerCommand }

internal static class GaAtlasMaterial
{
    internal static readonly Color Ink=new("#e9e9df");
    internal static readonly Color Muted=new("#a9bdc3");
    internal static readonly Color Brass=new("#c8b47e");
    internal static readonly Color Rim=new("#405e69");
    private static readonly Dictionary<GaAtlasSurface,StyleBoxFlat> Surfaces=new();

    private static Texture2D? _unknownCanvas;

    // Pure presentation-space cloud paper. No world coordinates, topology,
    // seed, hidden terrain or simulation RNG. One opaque cached texture;
    // the transparent relief viewport composites known terrain above it.
    // Intentionally fixed to the viewport for this provisional pass;
    // neither camera movement nor disclosure regenerates the cloud field.
    internal static Texture2D UnknownCanvas()
    {
        if(_unknownCanvas is not null)return _unknownCanvas;
        const int width=512,height=320;
        var shadow=new Color("#202c33");
        var mist=new Color("#64777e");
        using var image=Image.CreateEmpty(width,height,false,Image.Format.Rgb8);
        // Fixed integer hash of a decorative noise lattice only.
        static float Sample(int x,int y)
        {
            unchecked
            {
                uint h=(uint)x*374761393u+(uint)y*668265263u+1274126177u;
                h=(h^(h>>13))*1274126177u;
                return ((h^(h>>16))&65535u)/65535f;
            }
        }
        static float Smooth(float t)=>t*t*(3f-2f*t);
        static float Noise(float x,float y)
        {
            int ix=(int)MathF.Floor(x),iy=(int)MathF.Floor(y);
            float tx=Smooth(x-ix),ty=Smooth(y-iy);
            return Mathf.Lerp(Mathf.Lerp(Sample(ix,iy),Sample(ix+1,iy),tx),
                Mathf.Lerp(Sample(ix,iy+1),Sample(ix+1,iy+1),tx),ty);
        }
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            float u=(x+.5f)/height,v=(y+.5f)/height;
            float field=.58f*Noise(u*4f+3f,v*4f+7f)
                +.29f*Noise(u*9f+19f,v*9f+11f)
                +.13f*Noise(u*19f+31f,v*19f+23f);
            float density=Smooth(Mathf.Clamp((field-.24f)/.52f,0f,1f));
            image.SetPixel(x,y,shadow.Lerp(mist,density));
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
            GaAtlasSurface.WorkerCommand=>("#142229","#9b8864",4,6,5),
            GaAtlasSurface.Window=>("#172730","#8c856b",5,8,5),
            GaAtlasSurface.Tooltip=>("#20343d","#607d85",6,6,3),
            GaAtlasSurface.Marker=>("#182a32","#607d85",10,0,0),
            _=>throw new ArgumentOutOfRangeException(nameof(role))
        };
        var style=GaVisualFoundation.HudFlat(new Color(fill),new Color(edge),radius,padding,1);
        style.ShadowSize=shadow;
        style.ShadowColor=new Color(0,0,0,.30f);
        style.ShadowOffset=new Vector2(0,2);
        if(role is GaAtlasSurface.Window or GaAtlasSurface.WorkerCommand)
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

    // Atlas Vivo: semantic typography. Numeric readouts lead, context is
    // quieter, and section accents belong to information hierarchy.
    // Use native theme fonts; no new texture, shader or font dependency.
    internal const int IdentitySize=20, MetricSize=18, SectionSize=13, ReadingSize=14, CaptionSize=12;
    internal static readonly Color Recovery=new("#87c49a");
    internal static readonly Color Decline=new("#e6a29a");
    internal static void Type(Label label,int size,Color ink)
    {
        label.AddThemeColorOverride("font_color",ink);
        label.AddThemeFontSizeOverride("font_size",size);
    }
    internal static void Title(Label title)=>Type(title,17,Ink);
    internal static void Identity(Label label)=>Type(label,IdentitySize,Ink);
    internal static void MetricValue(Label label)=>Type(label,MetricSize,Ink);
    internal static void Reading(Label label)=>Type(label,ReadingSize,Ink);
    internal static void Caption(Label label)=>Type(label,CaptionSize,Muted);
    internal static void Section(Container parent,string text)
    {
        var heading=new Label{Text=text,ClipText=true};
        Type(heading,SectionSize,Brass);
        parent.AddChild(heading);
    }

    internal static void Rule(Container parent)
    {
        var separator=new ColorRect{Color=Rim,CustomMinimumSize=new Vector2(0,1),
            MouseFilter=Control.MouseFilterEnum.Ignore};
        parent.AddChild(separator);
    }
}
