using Godot;

namespace GlobalArena.Godot;

// First production-art candidate: cartographic engraving, a unit-class
// miniature and distinct control families. Presentation resources only.
internal static class GaAtlasWorkerArt
{
    private static Texture2D? _miniature;
    private static StyleBoxTexture? _masthead;
    internal static readonly Color Ivory=new("#f2e7ce");
    internal static Texture2D Miniature()=>_miniature??=
        GD.Load<Texture2D>("res://Assets/Art/Entities/worker.svg")??
        throw new InvalidOperationException("Missing original GA worker miniature.");

    internal static StyleBoxTexture Masthead()
    {
        if(_masthead is not null)return _masthead;
        var texture=GD.Load<Texture2D>("res://Assets/Art/atlas-worker-masthead.svg")??
            throw new InvalidOperationException("Missing Atlas Vivo cartographic masthead.");
        var style=new StyleBoxTexture{Texture=texture};
        style.ContentMarginLeft=6;style.ContentMarginRight=6;
        style.ContentMarginTop=5;style.ContentMarginBottom=5;
        return _masthead=style;
    }

    internal static void Utility(Button button)
    {
        button.CustomMinimumSize=new Vector2(32,32);
        button.AddThemeConstantOverride("icon_max_width",20);
        button.SizeFlagsVertical=Control.SizeFlags.ShrinkCenter;
        StyleBoxFlat State(string fill,Color border)=>GaVisualFoundation.HudFlat(new Color(fill),border,4,3,1);
        button.AddThemeStyleboxOverride("normal",State("#213139",GaAtlasMaterial.Rim));
        button.AddThemeStyleboxOverride("hover",State("#354a4d",GaAtlasMaterial.Brass));
        var active=State("#3e4942",GaAtlasMaterial.Brass);
        button.AddThemeStyleboxOverride("pressed",active);
        button.AddThemeStyleboxOverride("hover_pressed",active);
        button.AddThemeStyleboxOverride("disabled",State("#18262d",GaAtlasMaterial.Rim));
        button.AddThemeStyleboxOverride("focus",State("#354a4d",GaAtlasMaterial.Brass));
    }

    internal static void Command(Button button,string caption,Color ink,bool productive)
    {
        // Commands have a larger, labeled rectangular surface, not the
        // same silhouette as small utility controls. Native button owns
        // all clicks; the caption is purely decorative and mouse-passive.
        button.CustomMinimumSize=new Vector2(60,52);
        button.AddThemeConstantOverride("icon_max_width",26);
        StyleBoxFlat State(string fill,Color rim)
        {
            var style=GaVisualFoundation.HudFlat(new Color(fill),rim,4,3,1);
            style.ContentMarginBottom=17;
            return style;
        }
        button.AddThemeStyleboxOverride("normal",State(productive?"#293c3b":"#22323a",
            productive?ink.Lerp(GaAtlasMaterial.Rim,.52f):GaAtlasMaterial.Rim));
        button.AddThemeStyleboxOverride("hover",State("#394b49",ink));
        var active=State("#4a5042",GaAtlasMaterial.Brass);
        button.AddThemeStyleboxOverride("pressed",active);
        button.AddThemeStyleboxOverride("hover_pressed",active);
        button.AddThemeStyleboxOverride("disabled",State("#18262d",GaAtlasMaterial.Rim));
        button.AddThemeStyleboxOverride("focus",State("#394b49",GaAtlasMaterial.Brass));
        var label=new Label{Name="CommandCaption",Text=caption,ClipText=true,
            TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            MouseFilter=Control.MouseFilterEnum.Ignore};
        GaAtlasMaterial.Type(label,11,button.Disabled?GaAtlasMaterial.Muted:ink);
        button.AddChild(label);
        label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        label.OffsetTop=-17;label.OffsetBottom=-2;label.OffsetLeft=2;label.OffsetRight=-2;
    }
}
