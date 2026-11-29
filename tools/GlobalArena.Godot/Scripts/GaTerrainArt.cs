using Godot;
using GlobalArena.World;
using System.Text;
using System.Security.Cryptography;
using Altitude = GlobalArena.Godot.GaTerrainVisualContract.Altitude;
using Humidity = GlobalArena.Godot.GaTerrainVisualContract.Humidity;
using Key = GlobalArena.Godot.GaTerrainVisualContract.Key;

namespace GlobalArena.Godot;

/// <summary>One compositional isometric terrain illustration system. Only nine
/// land textures, independent of tile ID, world seed, ownership and simulation RNG.
/// Water and ice still use their existing imported assets.</summary>
internal static class GaTerrainArt
{
    private static readonly Dictionary<Key, Texture2D> Cache = new();
    private readonly record struct Palette(string Light, string Mid, string Dark,
        string Soil, string Rim, string Detail, string Rock, string RockShade);

    private static Palette ColorsFor(Humidity humidity) => humidity switch
    {
        Humidity.Arid => new("#d9bb81", "#b69a62", "#8f784e", "#84704e",
            "#e5ca97", "#e8c88e", "#c3ab83", "#80705a"),
        Humidity.Fertile => new("#bac88b", "#819e61", "#506e48", "#6d6750",
            "#cbd6a0", "#c6c88e", "#a4ad89", "#687662"),
        Humidity.Humid => new("#8eaf79", "#527d57", "#31583f", "#4e6150",
            "#b1c79b", "#a6c28b", "#8b9b86", "#526a60"),
        _ => throw new ArgumentOutOfRangeException(nameof(humidity))
    };

    internal static Texture2D Read(Key key)
    {
        if (key.Surface == FoundationFineSurfaceKind.OpenWater) return GaEntityArt.Read("water");
        if (key.Surface == FoundationFineSurfaceKind.FirmSeaIce) return GaEntityArt.Read("ice");
        if (key.Surface != FoundationFineSurfaceKind.Land || !key.Relief.HasValue || !key.Moisture.HasValue)
            throw new ArgumentException("Land artwork requires both visual bands.", nameof(key));
        if (Cache.TryGetValue(key, out var cached)) return cached;
        using var image = new Image();
        if (image.LoadSvgFromString(Compose(key.Relief.Value, key.Moisture.Value), 1f) != Error.Ok ||
            image.GetWidth() != 144 || image.GetHeight() != 144)
            throw new InvalidOperationException($"Terrain artwork rasterization failed: {key}");
        var texture = ImageTexture.CreateFromImage(image);
        Cache.Add(key, texture);
        return texture;
    }

    internal static string Compose(Altitude relief, Humidity moisture)
    {
        var p = ColorsFor(moisture);
        var s = new StringBuilder(5000);
        s.Append($"""
            <svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>
            <defs>
              <linearGradient id='back' x1='0' y1='0' x2='1' y2='1'><stop stop-color='#29373b'/><stop offset='1' stop-color='#10191e'/></linearGradient>
              <linearGradient id='surface' x1='0' y1='0' x2='1' y2='1'><stop stop-color='{p.Light}'/><stop offset='.48' stop-color='{p.Mid}'/><stop offset='1' stop-color='{p.Dark}'/></linearGradient>
              <linearGradient id='soil' x1='0' y1='0' x2='0' y2='1'><stop stop-color='{p.Soil}'/><stop offset='1' stop-color='#333c36'/></linearGradient>
            </defs>
            <rect width='144' height='144' fill='url(#back)'/>
            <ellipse cx='72' cy='116' rx='55' ry='14' fill='#080e12' opacity='.66'/>
            <path d='M10 74 72 107 134 74V89L72 124 10 89Z' fill='url(#soil)'/>
            <path d='M72 107 134 74V89L72 124Z' fill='#101e22' opacity='.27'/>
            <path d='M10 74 72 39 134 74 72 107Z' fill='url(#surface)' stroke='{p.Rim}' stroke-opacity='.45'/>
            <path d='M18 74 38 63 56 65 70 53 88 59 105 67 126 74 72 103Z' fill='{p.Light}' opacity='.18'/>
            <path d='M30 79 47 69 62 75 83 63 104 74 88 83 70 80 55 90Z' fill='{p.Dark}' opacity='.28'/>
            """);

        // Relief is a reusable geometry layer, moisture is independently
        // expressed by the palette and foreground motifs. No slope claim.
        switch (relief)
        {
            case Altitude.Flat:
                s.Append($"<path d='M27 75Q43 68 59 73T91 69 M45 88Q61 81 78 85T106 78' stroke='{p.Detail}' stroke-width='1.2' fill='none' opacity='.55'/>");
                break;
            case Altitude.Highland:
                s.Append($"""
                    <path d='M29 70Q41 47 59 46Q76 49 86 68L59 85Z' fill='{p.Dark}' opacity='.75'/>
                    <path d='M29 70Q41 47 59 46Q65 55 64 65L59 85Z' fill='{p.Light}'/>
                    <path d='M59 76Q74 49 91 50Q108 54 117 74L88 91Z' fill='{p.Mid}'/>
                    <path d='M59 76Q74 49 91 50Q89 62 95 70L88 91Z' fill='{p.Light}' opacity='.85'/>
                    <path d='M91 50Q108 54 117 74L88 91 95 70Z' fill='{p.Dark}' opacity='.7'/>
                    <path d='M43 67Q51 57 59 55 M74 73Q82 61 90 59' fill='none' stroke='{p.Rim}' opacity='.7' stroke-width='1.1'/>
                    """);
                break;
            case Altitude.Mountain:
                s.Append($"""
                    <path d='M22 74 49 32 72 69 60 88Z' fill='{p.Rock}'/>
                    <path d='M49 32 72 69 60 88 46 68Z' fill='{p.RockShade}'/>
                    <path d='M50 77 78 16 116 73 88 94Z' fill='{p.Rock}'/>
                    <path d='M78 16 116 73 88 94 82 66Z' fill='{p.RockShade}'/>
                    <path d='M78 16 64 47 76 42 82 53 92 40Z' fill='{p.Rim}' opacity='.68'/>
                    <path d='M22 74 40 67 46 68 60 88 88 94 116 73 127 75 72 103Z' fill='{p.Mid}' opacity='.8'/>
                    <path d='M49 32 43 52 46 68 M78 16 73 52 62 66' stroke='{p.Light}' fill='none' stroke-width='1.2' opacity='.8'/>
                    """);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(relief));
        }

        // Stable foreground coordinates are inside the common footprint,
        // so the overlay never erases the relief silhouette. No random state.
        if (moisture == Humidity.Humid)
        {
            var trees = relief == Altitude.Flat
                ? new (int X,int Y,int H)[] { (39,68,12),(55,60,13),(76,58,14),(95,65,12),(111,76,12),
                    (35,80,11),(55,86,14),(78,81,13),(96,86,11),(72,96,10) }
                : new (int X,int Y,int H)[] { (30,76,11),(42,82,12),(55,88,13),
                    (106,77,12),(95,87,11),(72,99,10),(84,92,12) };
            foreach (var (x,y,h) in trees.OrderBy(t => t.Y))
            {
                int r = h/2;
                s.Append($"<ellipse cx='{x+2}' cy='{y+1}' rx='{r+2}' ry='3' fill='#142e26' opacity='.55'/>");
                s.Append($"<path d='M{x} {y}v-{h-2}' stroke='#6b6047' stroke-width='2'/>");
                s.Append($"<ellipse cx='{x}' cy='{y-h+4}' rx='{r}' ry='{r+1}' fill='{p.Dark}' stroke='#284737' stroke-width='.8'/>");
                s.Append($"<ellipse cx='{x-2}' cy='{y-h+2}' rx='{r-2}' ry='{r-1}' fill='{p.Light}' opacity='.82'/>");
            }
        }
        else if (moisture == Humidity.Arid)
        {
            s.Append($"<path d='M21 76q8-3 14 0 M40 86q9-3 16 0 M61 96q8-3 15 0 M91 86q8-3 14-2 M109 76l9-2' fill='none' stroke='{p.Detail}' stroke-width='1.8' opacity='.85'/>");
            s.Append($"<path d='M43 81l4 3-3 4 M67 88l5 3-3 5 M100 79l-3 4 3 3' fill='none' stroke='{p.Dark}' stroke-width='1.1'/>");
        }
        else
        {
            // Sparse grass strokes, not cultivated fields or specific crops.
            foreach (var (x,y) in new (int,int)[] { (29,76),(43,82),(54,88),(69,94),(82,88),(98,84),(113,76) })
                s.Append($"<path d='M{x-3} {y}l3-4 1 4 3-3' fill='none' stroke='{p.Detail}' stroke-width='1.2' opacity='.85'/>");
        }
        s.Append("</svg>");
        return s.ToString();
    }

    internal static void AssertCatalog()
    {
        var fingerprints = new HashSet<string>();
        foreach (var altitude in Enum.GetValues<Altitude>())
        foreach (var humidity in Enum.GetValues<Humidity>())
        {
            var key = new Key(FoundationFineSurfaceKind.Land, altitude, humidity);
            var first = Read(key);
            using var image = first.GetImage();
            if (!ReferenceEquals(first, Read(key)) || image.IsEmpty() ||
                image.GetWidth() != 144 || image.GetHeight() != 144 ||
                Compose(altitude, humidity) != Compose(altitude, humidity) ||
                !fingerprints.Add(Convert.ToHexString(SHA256.HashData(image.GetData()))))
                throw new InvalidOperationException($"Terrain artwork cache/distinctness failed: {key}");
        }
        if (Cache.Count != 9 || fingerprints.Count != 9 ||
            Read(new Key(FoundationFineSurfaceKind.OpenWater, null, null)) != GaEntityArt.Read("water") ||
            Read(new Key(FoundationFineSurfaceKind.FirmSeaIce, null, null)) != GaEntityArt.Read("ice"))
            throw new InvalidOperationException("Terrain art catalog surface precedence/cache budget failed.");
        GD.Print("GA_NEXT_R2372F2_ART_PASS nine_variants=true cached=true water_ice_preserved=true distinct_pixels=true");
    }
}
