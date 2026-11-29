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

    private const int WorkerSize = 144;

    // Work on the imported RGBA8 bytes explicitly. Keep the mask and alpha
    // comparisons in the same integer color space as the actual PNG.
    private static bool IsWorkerCloth(int x, int y, byte[] rgba, int i) =>
        x >= 40 && x <= 95 && y >= 26 && y <= 100 && rgba[i + 3] > 0 &&
        rgba[i + 2] - rgba[i] > 12 && rgba[i + 2] - rgba[i + 1] > 12;

    private static byte[] ReadWorkerRgba()
    {
        using var pixels = Read("worker").GetImage();
        pixels.Convert(Image.Format.Rgba8);
        if (pixels.GetWidth() != WorkerSize || pixels.GetHeight() != WorkerSize)
            throw new InvalidOperationException("Worker sprite dimensions failed.");
        var rgba = pixels.GetData();
        if (rgba.Length != WorkerSize * WorkerSize * 4)
            throw new InvalidOperationException("Worker RGBA8 byte length failed.");
        return rgba;
    }

    private static byte ToChannel(float value) =>
        (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);

    internal static Texture2D WorkerFor(ulong civilizationId)
    {
        var identity = GaCivilizationVisualIdentity.ColorFor(civilizationId);
        if (WorkerColors.TryGetValue(identity, out var cached)) return cached;
        var rgba = ReadWorkerRgba();
        var highlight = identity.Lerp(Colors.White, .16f);
        int maskCount = 0;
        for (int y = 26; y <= 100; y++)
        for (int x = 40; x <= 95; x++)
        {
            int i = (y * WorkerSize + x) * 4;
            if (!IsWorkerCloth(x, y, rgba, i)) continue;
            maskCount++;
            float light = .26f + .74f * Mathf.Clamp(rgba[i + 2] / 204f, 0f, 1f);
            rgba[i] = ToChannel(highlight.R * light);
            rgba[i + 1] = ToChannel(highlight.G * light);
            rgba[i + 2] = ToChannel(highlight.B * light);
        }
        if (maskCount < 100)
            throw new InvalidOperationException($"Worker imported cloth mask is missing: owner={civilizationId} eligible={maskCount}.");
        using var pixels = Image.CreateFromData(WorkerSize, WorkerSize, false, Image.Format.Rgba8, rgba);
        var texture = ImageTexture.CreateFromImage(pixels);
        WorkerColors.Add(identity, texture);
        return texture;
    }

    internal static void AssertWorkerSprite()
    {
        var source = Read("worker");
        var original = ReadWorkerRgba();
        if (source.ResourcePath != "res://Assets/Art/Entities/worker.png" ||
            original[3] != 0)
            throw new InvalidOperationException("Worker sprite source/alpha contract failed.");
        int eligible = 0;
        for (int y = 0; y < WorkerSize; y++)
        for (int x = 0; x < WorkerSize; x++)
            if (IsWorkerCloth(x, y, original, (y * WorkerSize + x) * 4)) eligible++;
        if (eligible < 100)
            throw new InvalidOperationException($"Worker imported cloth mask is missing: eligible={eligible}.");
        var colors = new HashSet<Texture2D>();
        foreach (ulong owner in new ulong[] { 1, 2, 3 })
        {
            var texture = WorkerFor(owner);
            using var variant = texture.GetImage();
            variant.Convert(Image.Format.Rgba8);
            if (!ReferenceEquals(texture, WorkerFor(owner)) || !colors.Add(texture) ||
                variant.GetWidth() != WorkerSize || variant.GetHeight() != WorkerSize)
                throw new InvalidOperationException("Worker civilization texture cache failed.");
            var actual = variant.GetData();
            if (actual.Length != original.Length)
                throw new InvalidOperationException("Worker recolor RGBA8 byte length failed.");
            int changed = 0;
            for (int y = 0; y < WorkerSize; y++)
            for (int x = 0; x < WorkerSize; x++)
            {
                int i = (y * WorkerSize + x) * 4;
                bool rgbChanged = original[i] != actual[i] ||
                    original[i + 1] != actual[i + 1] || original[i + 2] != actual[i + 2];
                if (original[i + 3] != actual[i + 3] ||
                    (!IsWorkerCloth(x, y, original, i) && rgbChanged))
                    throw new InvalidOperationException($"Worker recolor changed non-cloth pixels or alpha: owner={owner} x={x} y={y}.");
                if (rgbChanged) changed++;
            }
            if (changed < 100)
                throw new InvalidOperationException($"Worker texture readback failed: owner={owner} eligible={eligible} changed={changed}.");
            // Opaque blue cloth on the revised grip artwork, not skin or the handle.
            int vest = (55 * WorkerSize + 65) * 4;
            if (!IsWorkerCloth(65, 55, original, vest) ||
                (owner == 1 && actual[vest] <= actual[vest + 2]) ||
                (owner == 2 && actual[vest + 2] <= actual[vest]) ||
                (owner == 3 && actual[vest + 1] <= actual[vest]))
                throw new InvalidOperationException($"Worker civilization accent not readable: owner={owner}.");
            GD.Print($"GA_NEXT_R2372G1A_SPRITE_DETAIL owner={owner} eligible={eligible} changed={changed}");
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
