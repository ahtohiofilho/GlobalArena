namespace GlobalArena.Simulation.Foundation;

// Stable laboratory opening choices, not transport prices or worldgen models.
// Seeded selects among the four calibrated representatives only.
internal enum SuefFounderOpeningStyle
{
    Seeded=0,
    Continental=25,
    Dispersed=250,
    Mixed=500,
    Maritime=1000
}

internal static class SuefFounderOpeningCatalogue
{
    internal static IReadOnlyList<SuefFounderOpeningStyle> Styles {get;}=Array.AsReadOnly(new[]{
        SuefFounderOpeningStyle.Continental,SuefFounderOpeningStyle.Dispersed,
        SuefFounderOpeningStyle.Mixed,SuefFounderOpeningStyle.Maritime});

    internal static SuefFounderOpeningStyle Resolve(SuefFounderOpeningStyle style,ulong seed)
    {
        if(style!=SuefFounderOpeningStyle.Seeded)
        {
            if(!Styles.Contains(style))throw new ArgumentOutOfRangeException(nameof(style));
            return style;
        }
        // Separate deterministic stream from the terrestrial reference draw.
        ulong x;
        unchecked
        {
            x=seed^0xB17D6A4C23E895F1UL;
            x=(x^(x>>30))*0xBF58476D1CE4E5B9UL;
            x=(x^(x>>27))*0x94D049BB133111EBUL;
            x^=x>>31;
        }
        return Styles[(int)(x%(ulong)Styles.Count)];
    }

    internal static SuefFounderDistributionProfile Profile(SuefFounderOpeningStyle style,ulong seed)
        =>new((int)Resolve(style,seed),0);
}
