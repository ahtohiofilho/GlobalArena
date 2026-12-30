using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GlobalArena.Godot;

/// <summary>Immutable presentation descriptor. Palette indices refer to the
/// versioned ink order, not civilization ownership. Save integration and
/// cross-version replay are deliberately not implemented here.</summary>
internal sealed class GaFlagDescriptor
{
    internal ulong Owner { get; }
    internal int CatalogVersion => GaFlagCatalog.Version;
    internal int GeneratorVersion => GaFlagGenerator.Version;
    internal GaFlagRecipe Recipe { get; }
    internal IReadOnlyList<int> Inks { get; }

    internal GaFlagDescriptor(ulong owner,GaFlagRecipe recipe,int[] inks)
    {
        Owner=owner; Recipe=recipe; Inks=Array.AsReadOnly((int[])inks.Clone());
    }

    internal string Signature => Recipe.Id+":"+string.Join(",",Inks);
    internal Color ColorForSlot(int slot) => GaCivilizationVisualIdentity.FlagPalette[Inks[slot]];
}

/// <summary>
/// Deterministic presentation-only roster generator. A separate random stream
/// per owner avoids consumption of any world/game RNG. Geometric visibility
/// and adjacency are sampled once, then reused for cheap bounded selection.
/// All aesthetic thresholds and weights are calibration candidates.
/// </summary>
internal static class GaFlagGenerator
{
    internal const int Version=1;
    internal const int SampleWidth=60, SampleHeight=40;
    private const int Samples=SampleWidth*SampleHeight;
    private const int MaxAttempts=96;
    private const double IdentityArea=.02;
    private const double SmallArea=.08;
    private const double DifferentInk=.12;
    private const int MinDifferentSamples=Samples*12/100;

    private sealed class Profile
    {
        internal GaFlagRecipe Recipe { get; }
        internal byte[] Mask { get; }=new byte[Samples];
        internal int[] Counts { get; }
        internal bool[,] Adjacent { get; }
        internal Profile(GaFlagRecipe recipe)
        {
            Recipe=recipe;
            Counts=new int[recipe.ColorCount];
            Adjacent=new bool[recipe.ColorCount,recipe.ColorCount];
            for(int y=0;y<SampleHeight;y++)
                for(int x=0;x<SampleWidth;x++)
                {
                    int i=y*SampleWidth+x;
                    int s=recipe.TopSlotAt((x+.5)*GaFlagCatalog.Width/SampleWidth,
                        (y+.5)*GaFlagCatalog.Height/SampleHeight);
                    if(s<0 || s>=Counts.Length) throw new InvalidOperationException("Invalid flag sample: "+recipe.Id);
                    Mask[i]=(byte)s; Counts[s]++;
                    if(x>0) Link(s,Mask[i-1]);
                    if(y>0) Link(s,Mask[i-SampleWidth]);
                }
        }
        private void Link(int a,int b)
        {
            if(a!=b) Adjacent[a,b]=Adjacent[b,a]=true;
        }
    }

    private readonly record struct Lab(double L,double A,double B);
    private readonly record struct Pair(double Ratio,double Delta);
    private static readonly IReadOnlyList<Color> Palette=GaCivilizationVisualIdentity.FlagPalette;
    private static readonly Pair[,] Pairs=BuildPairs();
    private static readonly Profile[] Profiles=GaFlagCatalog.Recipes.Select(r=>new Profile(r)).ToArray();
    private static readonly Dictionary<string,Profile> ById=Profiles.ToDictionary(p=>p.Recipe.Id,StringComparer.Ordinal);
    private static readonly Profile[][][] Buckets=Enumerable.Range(0,5).Select(n=>
        Enum.GetValues<GaFlagFamily>().Select(f=>
            Profiles.Where(p=>p.Recipe.ColorCount==n && p.Recipe.Family==f).ToArray()).ToArray()).ToArray();
    private static readonly int[][] FamiliesByCount=Buckets.Select(bucket=>
        Enumerable.Range(0,bucket.Length).Where(i=>bucket[i].Length!=0).ToArray()).ToArray();

    private static double Linear(double v)=>v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
    private static (Lab Lab,double Y) Measure(Color ink)
    {
        double r=Linear(ink.R),g=Linear(ink.G),b=Linear(ink.B);
        double l=Math.Cbrt(.4122214708*r+.5363325363*g+.0514459929*b);
        double m=Math.Cbrt(.2119034982*r+.6806995451*g+.1073969566*b);
        double s=Math.Cbrt(.0883024619*r+.2817188376*g+.6299787005*b);
        return (new Lab(.2104542553*l+.793617785*m-.0040720468*s,
            1.9779984951*l-2.428592205*m+.4505937099*s,
            .0259040371*l+.7827717662*m-.808675766*s),
            .2126*r+.7152*g+.0722*b);
    }

    private static Pair[,] BuildPairs()
    {
        var measured=Palette.Select(Measure).ToArray();
        var pairs=new Pair[Palette.Count,Palette.Count];
        for(int i=0;i<Palette.Count;i++)
            for(int j=0;j<Palette.Count;j++)
            {
                var a=measured[i];var b=measured[j];
                double dl=a.Lab.L-b.Lab.L,da=a.Lab.A-b.Lab.A,db=a.Lab.B-b.Lab.B;
                pairs[i,j]=new Pair((Math.Max(a.Y,b.Y)+.05)/(Math.Min(a.Y,b.Y)+.05),
                    Math.Sqrt(dl*dl+da*da+db*db));
            }
        return pairs;
    }

    private static int IdentityInk(ulong owner)
    {
        Color ink=GaCivilizationVisualIdentity.FlagColorFor(owner);
        for(int i=0;i<Palette.Count;i++) if(Palette[i]==ink) return i;
        throw new InvalidOperationException("Identity is missing from flag palette.");
    }

    private static bool Contrast(Pair p,bool small) => small
        ? (p.Ratio>=2.0 && p.Delta>=.18) || (p.Ratio>=1.45 && p.Delta>=.26)
        : (p.Ratio>=1.55 && p.Delta>=.14) || p.Delta>=.24;

    private static bool Qualifies(Profile profile,IReadOnlyList<int> inks,int identity)
    {
        if(inks.Count!=profile.Recipe.ColorCount) return false;
        int used=0,identitySlot=-1;
        for(int i=0;i<inks.Count;i++)
        {
            int ink=inks[i];
            if(ink<0 || ink>=Palette.Count || (used&(1<<ink))!=0 || profile.Counts[i]==0) return false;
            used|=1<<ink;
            if(ink==identity) identitySlot=i;
        }
        if(identitySlot<0 || profile.Counts[identitySlot]<Samples*IdentityArea) return false;
        for(int a=0;a<inks.Count;a++)
            for(int b=a+1;b<inks.Count;b++)
                if(profile.Adjacent[a,b] && !Contrast(Pairs[inks[a],inks[b]],
                    Math.Min(profile.Counts[a],profile.Counts[b])<Samples*SmallArea)) return false;
        return true;
    }

    internal static bool Qualifies(GaFlagRecipe recipe,IReadOnlyList<int> inks,ulong owner)=>
        ById.TryGetValue(recipe.Id,out var p) && ReferenceEquals(p.Recipe,recipe) &&
        Qualifies(p,inks,IdentityInk(owner));

    private static bool DistinctEnough(Profile a,IReadOnlyList<int> ai,Profile b,IReadOnlyList<int> bi)
    {
        int different=0;
        for(int i=0;i<Samples;i++)
            if(Pairs[ai[a.Mask[i]],bi[b.Mask[i]]].Delta>=DifferentInk &&
                ++different>=MinDifferentSamples) return true;
        return false;
    }

    internal static bool DistinctEnough(GaFlagDescriptor a,GaFlagDescriptor b)=>
        DistinctEnough(ById[a.Recipe.Id],a.Inks,ById[b.Recipe.Id],b.Inks);

    private static bool NewEnough(Profile profile,int[] inks,List<GaFlagDescriptor> previous)
    {
        foreach(var flag in previous)
            if(!DistinctEnough(profile,inks,ById[flag.Recipe.Id],flag.Inks)) return false;
        return true;
    }

    // Explicit SplitMix64: no System.Random implementation dependency or
    // process-randomized string hash. Fixed domain constant separates flags.
    private struct Stream
    {
        private ulong state;
        internal Stream(ulong seed,ulong owner)
        {
            state=unchecked(seed^0x4741464C41473031UL^(owner*0xD6E8FEB86659FD93UL));
        }
        private ulong Next()
        {
            unchecked
            {
                ulong z=(state+=0x9E3779B97F4A7C15UL);
                z=(z^(z>>30))*0xBF58476D1CE4E5B9UL;
                z=(z^(z>>27))*0x94D049BB133111EBUL;
                return z^(z>>31);
            }
        }
        internal int Pick(int count)=>(int)(Next()%(ulong)count);
    }

    private static Profile PickProfile(ref Stream rng)
    {
        // Proposed 3/52/40/5 color-count weights. Choose family before
        // recipe so large families (e.g. the canton variants) do not dominate.
        // Rejected candidates change the accepted distribution.
        int roll=rng.Pick(100);
        int n=roll<3?1:roll<55?2:roll<95?3:4;
        int[] families=FamiliesByCount[n];
        var options=Buckets[n][families[rng.Pick(families.Length)]];
        return options[rng.Pick(options.Length)];
    }

    private static int[] PickInks(Profile p,int identity,ref Stream rng)
    {
        int n=p.Recipe.ColorCount;
        // Uniform over eligible visible slots, not just the background.
        var eligible=Enumerable.Range(0,n).Where(i=>p.Counts[i]>=Samples*IdentityArea).ToArray();
        int slot=eligible[rng.Pick(eligible.Length)];
        int[] inks=new int[n];
        inks[slot]=identity;
        int used=1<<identity;
        for(int i=0;i<n;i++)
        {
            if(i==slot) continue;
            int pick=rng.Pick(Palette.Count-i-(i<slot?1:0));
            int ink=-1;
            for(int j=0;j<Palette.Count;j++)
                if((used&(1<<j))==0 && pick--==0) { ink=j; break; }
            if(ink<0) throw new InvalidOperationException("No unused flag ink.");
            inks[i]=ink;used|=1<<ink;
        }
        return inks;
    }

    private static GaFlagDescriptor? TryOwner(ulong seed,ulong owner,List<GaFlagDescriptor> previous,int attempts)
    {
        int identity=IdentityInk(owner);
        var rng=new Stream(seed,owner);
        for(int i=0;i<attempts;i++)
        {
            var p=PickProfile(ref rng);
            var inks=PickInks(p,identity,ref rng);
            if(Qualifies(p,inks,identity) && NewEnough(p,inks,previous))
                return new GaFlagDescriptor(owner,p.Recipe,inks);
        }

        // Bounded deterministic fallback searches curated simple recipes.
        // Do not relax contrast, identity or roster separation on failure.
        foreach(string id in new[]{"horizontal-two","vertical-two","center-disk","center-star",
            "cross-offset","diamond","diagonal-rising","horizontal-repeat"})
        {
            var p=ById[id];
            for(int j=0;j<Palette.Count;j++)
            {
                if(j==identity) continue;
                foreach(var inks in new[]{new[]{identity,j},new[]{j,identity}})
                    if(Qualifies(p,inks,identity) && NewEnough(p,inks,previous))
                        return new GaFlagDescriptor(owner,p.Recipe,inks);
            }
        }
        var plain=ById["plain"];
        var solid=new[]{identity};
        return Qualifies(plain,solid,identity) && NewEnough(plain,solid,previous)
            ? new GaFlagDescriptor(owner,plain.Recipe,solid) : null;
    }

    internal static IReadOnlyList<GaFlagDescriptor> GenerateRoster(ulong seed,IEnumerable<ulong> owners)=>
        GenerateRoster(seed,owners,MaxAttempts);

    // Internal overload allows the smoke to force fallback without chance.
    internal static IReadOnlyList<GaFlagDescriptor> GenerateRoster(ulong seed,IEnumerable<ulong> owners,int attempts)
    {
        if(attempts<0 || attempts>MaxAttempts) throw new ArgumentOutOfRangeException(nameof(attempts));
        ulong[] ordered=owners.OrderBy(id=>id).ToArray();
        if(ordered.Length==0 || ordered.Distinct().Count()!=ordered.Length)
            throw new ArgumentException("A flag roster requires distinct registered owners.",nameof(owners));
        foreach(ulong owner in ordered) _=IdentityInk(owner);
        var result=new List<GaFlagDescriptor>(ordered.Length);
        foreach(ulong owner in ordered)
        {
            var flag=TryOwner(seed,owner,result,attempts);
            if(flag is null)
            {
                // Last resort: the current seven distinct identity inks
                // support a separated all-solid roster. Validate rather than
                // silently accepting a future incompatible palette.
                result.Clear();
                var p=ById["plain"];
                foreach(ulong fallbackOwner in ordered)
                {
                    var inks=new[]{IdentityInk(fallbackOwner)};
                    if(!Qualifies(p,inks,inks[0]) || !NewEnough(p,inks,result))
                        throw new InvalidOperationException("No separated fallback roster for this palette.");
                    result.Add(new GaFlagDescriptor(fallbackOwner,p.Recipe,inks));
                }
                return result.AsReadOnly();
            }
            result.Add(flag);
        }
        return result.AsReadOnly();
    }
}
