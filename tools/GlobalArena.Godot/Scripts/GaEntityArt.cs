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
        texture = GD.Load<Texture2D>($"res://Assets/Art/Entities/{key}.svg") ??
            throw new InvalidOperationException($"Missing entity art: {key}");
        Cache.Add(key, texture);
        return texture;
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
        GD.Print("GA_NEXT_R2372D3_CATALOG_PASS original_svg=true cached=true crossing_roles=true");
    }
}
