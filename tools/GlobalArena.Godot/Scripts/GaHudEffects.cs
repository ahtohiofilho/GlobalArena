using Godot;

namespace GlobalArena.Godot;

/// <summary>Cached, local directional light and elevation. No screen capture,
/// viewport blur, shader sampling, particle systems or per-frame processing.
/// Panel drawing is behind its native child controls and never receives input.</summary>
internal static class GaHudEffects
{
    private const string SurfaceMeta = "ga_hud_light_plane";
    private const string GrainMeta = "ga_hud_matte_grain";
    private static ImageTexture? _grainCache;
    private static readonly Dictionary<GaHudPlane, ImageTexture> LightCache = new();
    private static readonly Dictionary<string, StyleBoxFlat> ActionStyles = new();

    internal static StyleBoxFlat Surface(GaHudPlane plane, int padding)
    {
        var (fill, border, radius, line, shadow) = plane switch
        {
            GaHudPlane.Atmosphere => (GaHudVisualTokens.Canvas, GaHudVisualTokens.Canvas, GaHudVisualTokens.RadiusSmall, 0, 0),
            GaHudPlane.Structure => (GaHudVisualTokens.Structure, GaHudVisualTokens.Structure, 0, 0, 0),
            GaHudPlane.Portrait => (GaHudVisualTokens.Portrait, GaHudVisualTokens.RecessRim, GaHudVisualTokens.RadiusSmall, GaHudVisualTokens.RimWidth, 0),
            GaHudPlane.Footer => (GaHudVisualTokens.Footer, GaHudVisualTokens.Rim, GaHudVisualTokens.RadiusMedium, GaHudVisualTokens.RimWidth, GaHudVisualTokens.FooterShadow),
            _ => (GaHudVisualTokens.Object, GaHudVisualTokens.Rim, GaHudVisualTokens.RadiusMedium, GaHudVisualTokens.RimWidth, GaHudVisualTokens.ObjectShadow)
        };
        var style = GaVisualFoundation.HudFlat(fill, border, radius, padding, line);
        style.ShadowColor = GaHudVisualTokens.Shadow;
        style.ShadowSize = shadow;
        style.ShadowOffset = new Vector2(0, shadow > 0 ? 2 : 0);
        return style;
    }

    // The same upper-left key light and weaker lower-right reflected light
    // are shared by every material. Signed luminance, not random glow.
    private static ImageTexture Light(GaHudPlane plane)
    {
        if (LightCache.TryGetValue(plane, out var cached)) return cached;
        int w = GaHudVisualTokens.LightTextureWidth, h = GaHudVisualTokens.LightTextureHeight;
        var data = new byte[w * h * 4];
        // Raised objects face the key light. Recessed portraits receive
        // a softer key, an inset upper occlusion and a reflected lower lip.
        // Footer is heavier and calmer than the primary objects.
        var (keyStrength, bounceStrength, vertical, occlusion, edgeStrength) = plane switch
        {
            GaHudPlane.Portrait => (0.012, 0.016, 0.003, 0.028, -0.065),
            GaHudPlane.Footer => (0.024, 0.016, 0.007, 0.040, 0.012),
            GaHudPlane.Atmosphere => (0.018, 0.009, 0.005, 0.025, 0.004),
            GaHudPlane.Structure => (0.010, 0.006, 0.003, 0.018, 0.003),
            _ => (0.043, 0.014, 0.010, 0.055, 0.020)
        };
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double u = x / (double)(w - 1), v = y / (double)(h - 1);
            double key = keyStrength * Math.Exp(-((u - 0.15)*(u - 0.15)*3.5 + (v - 0.04)*(v - 0.04)*5.5));
            double bounce = bounceStrength * Math.Exp(-((u - 0.90)*(u - 0.90)*8 + (v - 0.86)*(v - 0.86)*10));
            double directional = vertical * (1 - v);
            double edge = edgeStrength * Math.Exp(-v * 22);
            double lowerLip = plane == GaHudPlane.Portrait ? 0.045 * Math.Exp(-(1-v)*22) : 0;
            double signed = key + bounce + directional + edge + lowerLip - occlusion * v * v;
            int i = (y * w + x) * 4;
            data[i] = data[i+1] = data[i+2] = signed >= 0 ? (byte)255 : (byte)0;
            data[i+3] = (byte)Math.Round(Math.Clamp(Math.Abs(signed), 0d, 1d) * 255d);
        }
        var texture = ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgba8, data));
        LightCache.Add(plane, texture);
        return texture;
    }

    // R237.2D.2: a tiny, neutral, repeatable surface grain. It is tiled
    // at logical pixel scale rather than stretched across different panels.
    // Do not use Godot/global simulation RNG or allocate textures per control.
    private static ImageTexture Grain()
    {
        if (_grainCache is not null) return _grainCache;
        const int side = GaHudVisualTokens.GrainSize;
        var rgba = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            uint h = unchecked((uint)(x + y * side + 1) * 0x9E3779B9u);
            h ^= h >> 16;
            h = unchecked(h * 0x85EBCA6Bu);
            h ^= h >> 13;
            h = unchecked(h * 0xC2B2AE35u);
            h ^= h >> 16;
            int i = (y * side + x) * 4;
            byte tone = (h & 1u) == 0u ? (byte)0 : (byte)255;
            rgba[i] = rgba[i + 1] = rgba[i + 2] = tone;
            rgba[i + 3] = (byte)((h >> 1) % (GaHudVisualTokens.GrainMaxAlphaByte + 1u));
        }
        _grainCache = ImageTexture.CreateFromImage(
            Image.CreateFromData(side, side, false, Image.Format.Rgba8, rgba));
        return _grainCache;
    }

    internal static void AttachSurface(PanelContainer panel, GaHudPlane plane)
    {
        if (panel.HasMeta(SurfaceMeta)) return;
        var texture = Light(plane);
        var grain = Grain();
        panel.SetMeta(SurfaceMeta, (int)plane);
        panel.SetMeta(GrainMeta, true);
        panel.Draw += () =>
        {
            float inset = GaHudVisualTokens.LightInset;
            var size = panel.Size - new Vector2(inset * 2, inset * 2);
            if (size.X > 0 && size.Y > 0)
            {
                var bounds = new Rect2(new Vector2(inset, inset), size);
                panel.DrawTextureRect(texture, bounds, false);
                panel.DrawTextureRect(grain, bounds, true);
            }
        };
        panel.Resized += panel.QueueRedraw;
        panel.QueueRedraw();
    }

    internal static void StyleAction(Button button)
    {
        if (ActionStyles.Count == 0)
        {
            var t = GaHudVisualTokens.ActionPadding;
            var r = GaHudVisualTokens.RadiusMedium;
            var rim = GaHudVisualTokens.RimWidth;
            ActionStyles["normal"] = GaVisualFoundation.HudFlat(GaHudVisualTokens.Action, GaHudVisualTokens.Rim, r, t, rim);
            ActionStyles["normal"].ShadowSize = GaHudVisualTokens.ContactShadow;
            ActionStyles["normal"].ShadowColor = GaHudVisualTokens.Shadow;
            ActionStyles["normal"].ShadowOffset = new Vector2(0, 1);
            ActionStyles["hover"] = GaVisualFoundation.HudFlat(GaHudVisualTokens.Hover, GaHudVisualTokens.Focus, r, t, rim);
            ActionStyles["pressed"] = GaVisualFoundation.HudFlat(GaHudVisualTokens.Pressed, GaHudVisualTokens.Focus, r, t, rim);
            ActionStyles["hover_pressed"] = ActionStyles["pressed"];
            ActionStyles["disabled"] = GaVisualFoundation.HudFlat(GaHudVisualTokens.Disabled, GaHudVisualTokens.RecessRim, r, t, rim);
            ActionStyles["focus"] = GaVisualFoundation.HudFlat(Colors.Transparent, GaHudVisualTokens.Focus, r, 0, rim);
        }
        foreach (var pair in ActionStyles) button.AddThemeStyleboxOverride(pair.Key, pair.Value);
    }

    internal static void ExerciseContract(IReadOnlyList<PanelContainer> portraits, IReadOnlyList<PanelContainer> objects,
        PanelContainer footer, IReadOnlyList<Button> actions)
    {
        if (portraits.Count != 3 || objects.Count != 3 ||
            portraits.Any(p => !p.HasMeta(SurfaceMeta)) || objects.Any(p => !p.HasMeta(SurfaceMeta)) ||
            !footer.HasMeta(SurfaceMeta))
            throw new InvalidOperationException("Material layers were not attached.");
        var image = Light(GaHudPlane.Object).GetImage();
        if (image.GetPixel(0, 0).A <= image.GetPixel(image.GetWidth()/2, image.GetHeight()/2).A ||
            !ReferenceEquals(Light(GaHudPlane.Object), Light(GaHudPlane.Object)))
            throw new InvalidOperationException("Directional light/cache contract failed.");
        // Sample the actual cached texture, including the sign of the light.
        // A raised upper lip and recessed upper lip must face opposite ways.
        static float Signed(Color pixel) => pixel.R >= 0.5f ? pixel.A : -pixel.A;
        var portrait = Light(GaHudPlane.Portrait).GetImage();
        var footerImage = Light(GaHudPlane.Footer).GetImage();
        float objectTop = Signed(image.GetPixel(image.GetWidth()/4, 0));
        float portraitTop = Signed(portrait.GetPixel(portrait.GetWidth()/4, 0));
        float footerTop = Signed(footerImage.GetPixel(footerImage.GetWidth()/4, 0));
        if (!(objectTop > footerTop && footerTop > 0 && portraitTop < 0) ||
            Signed(portrait.GetPixel(portrait.GetWidth()*3/4, portrait.GetHeight()-1)) <= 0 ||
            Signed(image.GetPixel(image.GetWidth()/2, image.GetHeight()-1)) >= 0 ||
            !ReferenceEquals(Light(GaHudPlane.Portrait), Light(GaHudPlane.Portrait)) ||
            !ReferenceEquals(Light(GaHudPlane.Footer), Light(GaHudPlane.Footer)) ||
            portraits.Any(p => p.GetThemeStylebox("panel") is not StyleBoxFlat style || style.ShadowSize != 0) ||
            objects.Any(p => p.GetThemeStylebox("panel") is not StyleBoxFlat style || style.ShadowSize != GaHudVisualTokens.ObjectShadow) ||
            footer.GetThemeStylebox("panel") is not StyleBoxFlat footerStyle ||
            footerStyle.ShadowSize != GaHudVisualTokens.FooterShadow ||
            footerStyle.ShadowSize <= GaHudVisualTokens.ObjectShadow)
            throw new InvalidOperationException("Raised and recessed material depth contract failed.");
        GD.Print("GA_NEXT_VISUAL02C_DEPTH_PASS raised_key=true recessed_lip=true footer_depth=true cached=true");
        AssertMatteMaterial(portraits, objects, footer);
        foreach (var action in actions)
        {
            if (!GaHudMotion.IsAttached(action) ||
                action.GetThemeStylebox("normal") is not StyleBoxFlat normal ||
                action.GetThemeStylebox("hover") is not StyleBoxFlat hover ||
                action.GetThemeStylebox("pressed") is not StyleBoxFlat pressed ||
                action.GetThemeStylebox("disabled") is not StyleBoxFlat disabled ||
                normal.BgColor == hover.BgColor || hover.BgColor == pressed.BgColor ||
                pressed.BgColor == disabled.BgColor)
                throw new InvalidOperationException("Action material/motion states missing.");
        }
    }

    private static void AssertMatteMaterial(IReadOnlyList<PanelContainer> portraits,
        IReadOnlyList<PanelContainer> objects, PanelContainer footer)
    {
        var grain = Grain();
        using var pixels = grain.GetImage();
        const int side = GaHudVisualTokens.GrainSize;
        if (!ReferenceEquals(grain, Grain()) || pixels.GetWidth() != side ||
            pixels.GetHeight() != side ||
            portraits.Concat(objects).Append(footer).Any(p => !p.HasMeta(GrainMeta)))
            throw new InvalidOperationException("Shared matte grain is missing from native panels.");
        int light = 0, dark = 0;
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            var pixel = pixels.GetPixel(x, y);
            if (pixel.R != pixel.G || pixel.G != pixel.B ||
                pixel.A > (GaHudVisualTokens.GrainMaxAlphaByte + 0.1f) / 255f)
                throw new InvalidOperationException("Matte grain exceeds neutral contrast budget.");
            if (pixel.A > 0 && pixel.R == 1) light++;
            if (pixel.A > 0 && pixel.R == 0) dark++;
        }
        if (light < side * side / 4 || dark < side * side / 4)
            throw new InvalidOperationException("Matte grain lacks balanced luminance variation.");
        foreach (GaHudPlane plane in Enum.GetValues<GaHudPlane>())
        {
            using var img = Light(plane).GetImage();
            for (int y = 0; y < img.GetHeight(); y++)
            for (int x = 0; x < img.GetWidth(); x++)
                if (img.GetPixel(x, y).A > (GaHudVisualTokens.MatteMaxLightAlphaByte + 0.1f) / 255f)
                    throw new InvalidOperationException($"Excessive gloss contrast on {plane}.");
        }
        if (GaHudVisualTokens.Shadow.A > 0.35f ||
            GaHudVisualTokens.ObjectShadow > 2 ||
            GaHudVisualTokens.FooterShadow > 3 ||
            GaHudVisualTokens.HoverTint > 1.04f ||
            GaHudVisualTokens.PressTint < 0.93f)
            throw new InvalidOperationException("Matte shadow or motion budget exceeded.");
        GD.Print("GA_NEXT_R2372D2_MATTE_PASS shared_grain=true neutral=true light_budget=true soft_shadows=true");
    }
}
