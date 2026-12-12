using Godot;
using GlobalArena.World;
using Altitude=GlobalArena.Godot.GaTerrainVisualContract.Altitude;
using Humidity=GlobalArena.Godot.GaTerrainVisualContract.Humidity;
using Key=GlobalArena.Godot.GaTerrainVisualContract.Key;

namespace GlobalArena.Godot;

/// <summary>Only artwork mapping from the already discrete SUEF terrain.
/// No reclassification from physical fields and no gameplay inference.
/// Reuse the original nine land illustrations and water/ice assets.
/// Map glyphs distinguish relief, forest and frozen classes without color.</summary>
internal static class GaSuefTerrainArt
{
    private static readonly IReadOnlyList<string> None=Array.Empty<string>();
    private static readonly IReadOnlyList<string> Forest=Array.AsReadOnly(new[]{"wood"});
    private static readonly IReadOnlyList<string> Hill=Array.AsReadOnly(new[]{"slope"});
    private static readonly IReadOnlyList<string> Highland=Array.AsReadOnly(new[]{"elevation"});
    private static readonly IReadOnlyList<string> Mountain=Array.AsReadOnly(new[]{"terrain"});
    private static readonly IReadOnlyList<string> Ice=Array.AsReadOnly(new[]{"ice"});
    private static readonly IReadOnlyList<string> Wet=Array.AsReadOnly(new[]{"moisture"});
    private static readonly IReadOnlyList<string> ForestHill=Array.AsReadOnly(new[]{"slope","wood"});
    private static readonly IReadOnlyList<string> FrozenHill=Array.AsReadOnly(new[]{"slope","ice"});
    private static readonly IReadOnlyList<string> FrozenHighland=Array.AsReadOnly(new[]{"elevation","ice"});
    private static readonly IReadOnlyList<string> FrozenMountain=Array.AsReadOnly(new[]{"terrain","ice"});

    internal static Key ArtKey(SuefTerrainKind terrain)=>terrain switch
    {
        SuefTerrainKind.OpenWater=>new(FoundationFineSurfaceKind.OpenWater,null,null),
        SuefTerrainKind.FrozenWater=>new(FoundationFineSurfaceKind.FirmSeaIce,null,null),
        SuefTerrainKind.AridPlain=>Land(Altitude.Flat,Humidity.Arid),
        SuefTerrainKind.GrasslandPlain=>Land(Altitude.Flat,Humidity.Fertile),
        SuefTerrainKind.ForestPlain=>Land(Altitude.Flat,Humidity.Humid),
        SuefTerrainKind.FrozenPlain=>Land(Altitude.Flat,Humidity.Fertile),
        SuefTerrainKind.AridHill or SuefTerrainKind.AridHighland=>Land(Altitude.Highland,Humidity.Arid),
        SuefTerrainKind.GrasslandHill or SuefTerrainKind.VegetatedHighland or
            SuefTerrainKind.FrozenHill or SuefTerrainKind.FrozenHighland=>Land(Altitude.Highland,Humidity.Fertile),
        SuefTerrainKind.ForestHill=>Land(Altitude.Highland,Humidity.Humid),
        SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain=>Land(Altitude.Mountain,Humidity.Fertile),
        SuefTerrainKind.Wetland=>Land(Altitude.Flat,Humidity.Humid),
        _=>throw new ArgumentOutOfRangeException(nameof(terrain))
    };
    private static Key Land(Altitude altitude,Humidity humidity)=>new(FoundationFineSurfaceKind.Land,altitude,humidity);
    internal static Texture2D Read(SuefTerrainKind terrain)=>GaTerrainArt.Read(ArtKey(terrain));

    internal static IReadOnlyList<string> Glyphs(SuefTerrainKind terrain)=>terrain switch
    {
        SuefTerrainKind.AridPlain or SuefTerrainKind.GrasslandPlain or SuefTerrainKind.OpenWater=>None,
        SuefTerrainKind.ForestPlain=>Forest,
        SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill=>Hill,
        SuefTerrainKind.ForestHill=>ForestHill,
        SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland=>Highland,
        SuefTerrainKind.RockyMountain=>Mountain,
        SuefTerrainKind.FrozenPlain or SuefTerrainKind.FrozenWater=>Ice,
        SuefTerrainKind.FrozenHill=>FrozenHill,
        SuefTerrainKind.FrozenHighland=>FrozenHighland,
        SuefTerrainKind.FrozenMountain=>FrozenMountain,
        SuefTerrainKind.Wetland=>Wet,
        _=>throw new ArgumentOutOfRangeException(nameof(terrain))
    };

    internal static void AssertCatalog()
    {
        foreach(var terrain in Enum.GetValues<SuefTerrainKind>())
        {
            var art=Read(terrain);
            if(!ReferenceEquals(art,Read(terrain)) || art.GetWidth()!=144 || art.GetHeight()!=144 ||
                Glyphs(terrain).Any(g=>GaHudWidgets.Icon(g).GetWidth()<=0))
                throw new InvalidOperationException("SUEF terrain artwork/cache failed: "+terrain);
        }
        if(Read(SuefTerrainKind.OpenWater)!=GaEntityArt.Read("water") ||
            Read(SuefTerrainKind.FrozenWater)!=GaEntityArt.Read("ice") ||
            !Glyphs(SuefTerrainKind.ForestHill).SequenceEqual(new[]{"slope","wood"}) ||
            !Glyphs(SuefTerrainKind.FrozenMountain).SequenceEqual(new[]{"terrain","ice"}) ||
            Glyphs(SuefTerrainKind.GrasslandHill).SequenceEqual(Glyphs(SuefTerrainKind.RockyMountain)) ||
            Glyphs(SuefTerrainKind.GrasslandPlain).Count!=0)
            throw new InvalidOperationException("SUEF discrete terrain glyph/surface contract failed.");
    }
}
