using Godot;

namespace GlobalArena.Godot;

/// <summary>Original, illustrative category art, never a claim of a
/// particular building, technology, culture or local biome.</summary>
internal static class GaEntityArt
{
    private static readonly Dictionary<string, Texture2D> Cache = new();
    internal static Texture2D Read(string key)
    {
        if (Cache.TryGetValue(key, out var texture)) return texture;
        string extension = key == "worker" ? "png" : "svg";
        texture = GD.Load<Texture2D>($"res://Assets/Art/Entities/{key}.{extension}") ??
            throw new InvalidOperationException($"Missing entity art: {key}");
        Cache.Add(key, texture);
        return texture;
    }

    // One cached variant per distinct canonical civilization color, not per
    // worker. Only the blue cloth region of this exact sprite may be tinted.
    private static readonly Dictionary<Color, Texture2D> WorkerColors = new();

    private static bool IsWorkerCloth(int x, int y, Color c) =>
        x >= 40 && x <= 95 && y >= 27 && y <= 100 && c.A > 0f &&
        c.B - c.R > 12f / 255f && c.B - c.G > 12f / 255f;

    internal static Texture2D WorkerFor(ulong civilizationId)
    {
        var identity = GaCivilizationVisualIdentity.ColorFor(civilizationId);
        if (WorkerColors.TryGetValue(identity, out var cached)) return cached;
        using var pixels = Read("worker").GetImage();
        pixels.Convert(Image.Format.Rgba8);
        var highlight = identity.Lerp(Colors.White, .16f);
        for (int y = 27; y <= 100; y++)
        for (int x = 40; x <= 95; x++)
        {
            var c = pixels.GetPixel(x, y);
            if (!IsWorkerCloth(x, y, c)) continue;
            float light = .26f + .74f * Mathf.Clamp(c.B / .80f, 0f, 1f);
            pixels.SetPixel(x, y, new Color(highlight.R * light,
                highlight.G * light, highlight.B * light, c.A));
        }
        var texture = ImageTexture.CreateFromImage(pixels);
        WorkerColors.Add(identity, texture);
        return texture;
    }

    internal static void AssertWorkerSprite()
    {
        var source = Read("worker");
        using var original = source.GetImage();
        original.Convert(Image.Format.Rgba8);
        if (source.ResourcePath != "res://Assets/Art/Entities/worker.png" ||
            original.GetWidth() != 144 || original.GetHeight() != 144 ||
            original.GetPixel(0, 0).A != 0f)
            throw new InvalidOperationException("Worker sprite source/alpha contract failed.");
        var colors = new HashSet<Texture2D>();
        foreach (ulong owner in new ulong[] { 1, 2, 3 })
        {
            var texture = WorkerFor(owner);
            using var variant = texture.GetImage();
            variant.Convert(Image.Format.Rgba8);
            if (!ReferenceEquals(texture, WorkerFor(owner)) || !colors.Add(texture) ||
                variant.GetWidth() != 144 || variant.GetHeight() != 144)
                throw new InvalidOperationException("Worker civilization texture cache failed.");
            int changed = 0;
            for (int y = 0; y < 144; y++)
            for (int x = 0; x < 144; x++)
            {
                var a = original.GetPixel(x, y);
                var b = variant.GetPixel(x, y);
                if (a.A != b.A || (!IsWorkerCloth(x, y, a) && a != b))
                    throw new InvalidOperationException("Worker recolor changed non-cloth pixels or alpha.");
                if (a != b) changed++;
            }
            if (changed < 100)
                throw new InvalidOperationException("Worker cloth mask is missing.");
            var vest = variant.GetPixel(72, 74);
            if ((owner == 1 && vest.R <= vest.B) || (owner == 2 && vest.B <= vest.R) ||
                (owner == 3 && vest.G <= vest.R))
                throw new InvalidOperationException("Worker civilization accent not readable.");
        }
        GD.Print("GA_NEXT_R2372G1A_SPRITE_PASS png=true alpha=true cloth_only=true cached=true");
    }

    internal static Texture2D Connection(string kind) => kind switch
    {
        "Land connection" => Read("connection-land"),
        "Coastal connection" => Read("connection-coastal"),
        "Sea connection" => Read("connection-sea"),
        "Blocked ice–sea boundary" => Read("connection-blocked"),
        _ => GaHudWidgets.Picture("connection")
    };

    internal static void AssertCatalog()
    {
        var keys = new[] { "land", "water", "ice", "city", "worker", "connection-land",
            "connection-coastal", "connection-sea", "connection-blocked" };
        var textures = keys.Select(Read).ToArray();
        if (textures.Distinct().Count() != keys.Length ||
            textures.Any(x => x.GetWidth() != 144 || x.GetHeight() != 144))
            throw new InvalidOperationException("Entity artwork catalog dimensions/identity failed.");
        foreach (var key in keys)
        {
            var texture = Read(key);
            using var image = texture.GetImage();
            if (!ReferenceEquals(texture, Read(key)) || image.IsEmpty() ||
                image.GetPixel(72, 74) == image.GetPixel(0, 0))
                throw new InvalidOperationException($"Entity artwork import/cache failed: {key}");
        }
        if (Connection("Land connection") != Read("connection-land") ||
            Connection("Coastal connection") != Read("connection-coastal") ||
            Connection("Sea connection") != Read("connection-sea") ||
            Connection("Blocked ice–sea boundary") != Read("connection-blocked") ||
            Connection("Connection") != GaHudWidgets.Picture("connection"))
            throw new InvalidOperationException("Connection category art mapping failed.");
        AssertWorkerSprite();
        GD.Print("GA_NEXT_R2372D3_CATALOG_PASS original_art=true cached=true crossing_roles=true");
    }
}
