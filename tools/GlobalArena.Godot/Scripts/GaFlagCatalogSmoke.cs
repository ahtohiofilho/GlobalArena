using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

namespace GlobalArena.Godot;

/// <summary>
/// Dedicated flag qualification scene: no world, save, economy or turn engine. A failed assertion fails the process and CI.
/// </summary>
public partial class GaFlagCatalogSmoke : Node
{
    public override void _Ready()
    {
        try
        {
            GaCivilizationVisualIdentity.ExerciseSiteColorContract();
            ExerciseCatalog();
            GD.Print($"GA_CIV_FLAG02_CATALOG_PASS version={GaFlagCatalog.Version} recipes={GaFlagCatalog.Recipes.Count} families=9 coverage=true slots=true canton=true");
            ExerciseGenerator();
            ExerciseRenderer();
            GetTree().Quit(0);
        }
        catch(Exception ex)
        {
            GD.PushError("GA_CIV_FLAG02_CATALOG_FAIL "+ex);
            GetTree().Quit(1);
        }
    }

    private static void Require(bool ok,string message)
    {
        if(!ok) throw new InvalidOperationException(message);
    }

    private static bool InBounds(GaFlagPoint p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Y) &&
        p.X>=-1e-8 && p.Y>=-1e-8 &&
        p.X<=GaFlagCatalog.Width+1e-8 && p.Y<=GaFlagCatalog.Height+1e-8;

    private static double Area(GaFlagLayer layer)
    {
        if(layer.IsDisk) return Math.PI*layer.Radius*layer.Radius;
        double sum=0;
        var p=layer.Vertices;
        for(int i=0;i<p.Count;i++)
        {
            var a=p[i]; var b=p[(i+1)%p.Count];
            sum+=a.X*b.Y-b.X*a.Y;
        }
        return Math.Abs(sum)/2;
    }

    private static void ExerciseCatalog()
    {
        var all=GaFlagCatalog.Recipes;
        Require(GaFlagCatalog.Version==1,"Unreviewed catalog version");
        Require(all.Count==94 && all.Select(r=>r.Id).Distinct(StringComparer.Ordinal).Count()==all.Count,
            "Catalog recipe IDs/count");
        Require(all.Select(r=>r.Family).Distinct().Count()==9,"Missing geometry family");
        Require(all.Count(r=>r.ColorCount==1)==1 && all.Any(r=>r.ColorCount==4),
            "Expected plain field and four-color candidates");

        foreach(var r in all)
        {
            Require(r.ColorCount>=1 && r.ColorCount<=4,r.Id+": invalid ink count");
            Require(r.Layers.Count>0 && r.Layers[0].Slot==0 &&
                Math.Abs(Area(r.Layers[0])-GaFlagCatalog.Width*GaFlagCatalog.Height)<1e-6,
                r.Id+": missing full background");
            foreach(var layer in r.Layers)
            {
                Require(layer.Slot>=0 && layer.Slot<r.ColorCount && Area(layer)>0.01,
                    r.Id+": invalid layer");
                if(layer.IsDisk)
                {
                    Require(double.IsFinite(layer.Radius) &&
                        InBounds(new(layer.Center.X-layer.Radius,layer.Center.Y-layer.Radius)) &&
                        InBounds(new(layer.Center.X+layer.Radius,layer.Center.Y+layer.Radius)),
                        r.Id+": disk spills beyond field");
                }
                else Require(layer.Vertices.Count>=3 && layer.Vertices.All(InBounds),
                    r.Id+": invalid polygon");
            }

            // Sample at 2-unit spacing. This catches missing coverage and
            // hidden/unused color slots. It is not a contrast or pixel-level
            // renderer test; those are future generator/renderer gates.
            int[] visible=new int[r.ColorCount];
            for(int y=1;y<GaFlagCatalog.Height;y+=2)
                for(int x=1;x<GaFlagCatalog.Width;x+=2)
                {
                    int slot=r.TopSlotAt(x,y);
                    Require(slot>=0 && slot<visible.Length,r.Id+": uncovered field");
                    visible[slot]++;
                }
            Require(visible.All(n=>n>=12),r.Id+": hidden or negligible ink slot");
        }

        foreach(int n in new[]{5,7,9})
        {
            double stripe=GaFlagCatalog.Height/n, side=stripe*((n+1)/2);
            var variants=all.Where(r=>r.Id.StartsWith("striped-canton-"+n+"-",StringComparison.Ordinal)).ToArray();
            Require(variants.Length==6 && variants.All(r=>r.Family==GaFlagFamily.StripedCanton),
                "Unified canton variants");
            foreach(var r in variants)
            {
                var layer=r.Layers[(n+1)/2];
                var p=layer.Vertices;
                Require(p.Count==4 && p[0]==new GaFlagPoint(0,0) &&
                    Math.Abs(p[2].X-side)<1e-8 && Math.Abs(p[2].Y-side)<1e-8,
                    r.Id+": canton not square/aligned");
                for(int i=0;i<n;i++)
                    Require(r.TopSlotAt(145,(i+.5)*stripe)==i%2,r.Id+": stripe cadence");
            }
            var cross=variants.Single(r=>r.Id.EndsWith("-cross",StringComparison.Ordinal));
            Require(cross.TopSlotAt(side/2,side/2)==1 && cross.TopSlotAt(2,2)==0,
                cross.Id+": misplaced cross");
        }
        Require(all.Count(r=>r.Family==GaFlagFamily.StripedCanton)==18,
            "Unexpected separate national canton template");
        Require(all.Single(r=>r.Id=="center-wide").TopSlotAt(75,50)==1 &&
            all.Single(r=>r.Id=="center-wide").TopSlotAt(75,15)==0,
            "Spain-like central band");
        var inset=all.Single(r=>r.Id=="inset-stripes-star");
        Require(inset.TopSlotAt(5,5)==0 && inset.TopSlotAt(5,17)==1 &&
            inset.TopSlotAt(5,50)==0 && inset.TopSlotAt(75,50)==1,
            "Israel-like inset bands and center symbol");
        var counter=all.Single(r=>r.Id=="counterchanged-disk");
        Require(counter.TopSlotAt(60,35)==1 && counter.TopSlotAt(60,65)==0 &&
            counter.TopSlotAt(130,35)==0 && counter.TopSlotAt(130,65)==1,
            "Counterchanged disk");
    }
    private static void ExerciseGenerator()
    {
        var owners=Enumerable.Range(1,7).Select(i=>(ulong)i).ToArray();
        var familySeen=new HashSet<GaFlagFamily>();
        var recipesSeen=new HashSet<string>(StringComparer.Ordinal);
        int secondary=0,total=0;
        var countHistogram=new int[5];
        void CheckRoster(IReadOnlyList<GaFlagDescriptor> flags,IReadOnlyList<ulong> expected)
        {
            Require(flags.Select(f=>f.Owner).SequenceEqual(expected),"Roster IDs/order");
            Require(flags.Select(f=>f.Signature).Distinct(StringComparer.Ordinal).Count()==flags.Count,
                "Duplicate flag signatures");
            for(int i=0;i<flags.Count;i++)
            {
                var f=flags[i];
                Require(f.CatalogVersion==1 && f.GeneratorVersion==1,"Descriptor versions");
                Require(f.Inks.Count==f.Recipe.ColorCount && f.Inks.Distinct().Count()==f.Inks.Count &&
                    f.Inks.All(ink=>ink>=0 && ink<GaCivilizationVisualIdentity.FlagPalette.Count),
                    "Invalid palette assignment");
                Require(Enumerable.Range(0,f.Inks.Count).Any(s=>
                    f.ColorForSlot(s)==GaCivilizationVisualIdentity.FlagColorFor(f.Owner)),
                    "Missing civilization ink");
                Require(GaFlagGenerator.Qualifies(f.Recipe,f.Inks,f.Owner),"Unqualified flag");
                for(int j=0;j<i;j++)
                    Require(GaFlagGenerator.DistinctEnough(f,flags[j]),"Indistinguishable flags");
            }
        }

        const int seedCount=256;
        for(ulong seed=0;seed<seedCount;seed++)
        {
            var flags=GaFlagGenerator.GenerateRoster(seed,owners);
            CheckRoster(flags,owners);
            var reversed=GaFlagGenerator.GenerateRoster(seed,owners.Reverse());
            Require(flags.Select(f=>f.Signature).SequenceEqual(reversed.Select(f=>f.Signature)),
                "Repeatability/roster permutation");
            foreach(var f in flags)
            {
                familySeen.Add(f.Recipe.Family);recipesSeen.Add(f.Recipe.Id);
                countHistogram[f.Inks.Count]++;total++;
                if(f.ColorForSlot(0)!=GaCivilizationVisualIdentity.FlagColorFor(f.Owner)) secondary++;
            }
        }
        Require(familySeen.Count==9 && recipesSeen.Count>=30,"Catalog diversity collapsed");
        Require(secondary>total/5,"Identity restricted excessively to the background");
        Require(countHistogram.Skip(1).All(n=>n>0),"Color-count diversity collapsed");

        var max=GaFlagGenerator.GenerateRoster(ulong.MaxValue,owners);
        CheckRoster(max,owners);
        Require(!max.Select(f=>f.Signature).SequenceEqual(
            GaFlagGenerator.GenerateRoster(0,owners).Select(f=>f.Signature)),"Seed ignored");
        var subset=new[]{2UL,5UL,7UL};
        CheckRoster(GaFlagGenerator.GenerateRoster(920218352,subset.Reverse()),subset);
        CheckRoster(GaFlagGenerator.GenerateRoster(555555555,new[]{4UL}),new[]{4UL});

        // Force exhaustion of random attempts. Fallback must not relax
        // identity, contrast or visual separation.
        var fallback=GaFlagGenerator.GenerateRoster(42,owners,0);
        CheckRoster(fallback,owners);
        Require(fallback.Select(f=>f.Signature).SequenceEqual(
            GaFlagGenerator.GenerateRoster(42,owners.Reverse(),0).Select(f=>f.Signature)),
            "Nondeterministic fallback");

        var star=GaFlagCatalog.Recipes.Single(r=>r.Id=="center-star");
        Require(GaFlagGenerator.Qualifies(star,new[]{1,7},2),"Strong contrast rejected");
        Require(!GaFlagGenerator.Qualifies(star,new[]{1,3},2),"Low contrast accepted");
        Require(!GaFlagGenerator.Qualifies(star,new[]{1,7},1),"Absent identity accepted");
        Require(!GaFlagGenerator.Qualifies(star,new[]{1,1},2),"Repeated slot ink accepted");
        Require(!GaFlagGenerator.Qualifies(star,new[]{1,99},2),"Unknown ink accepted");
        var plain=GaFlagCatalog.Recipes.Single(r=>r.Id=="plain");
        var solid=new GaFlagDescriptor(2,plain,new[]{1});
        var identical=new GaFlagDescriptor(2,plain,new[]{1});
        Require(!GaFlagGenerator.DistinctEnough(solid,identical),"Duplicate accepted");
        var ring=GaFlagCatalog.Recipes.Single(r=>r.Id=="striped-canton-9-contrast-ring");
        Require(!GaFlagGenerator.Qualifies(ring,new[]{7,1,4,2},3),
            "Tiny identity/poor contrast accepted");

        void Reject(Action action)
        {
            try { action(); }
            catch(ArgumentException) { return; }
            throw new InvalidOperationException("Invalid roster accepted");
        }
        Reject(()=>GaFlagGenerator.GenerateRoster(0,Array.Empty<ulong>()));
        Reject(()=>GaFlagGenerator.GenerateRoster(0,new[]{1UL,1UL}));
        Reject(()=>GaFlagGenerator.GenerateRoster(0,new[]{8UL}));
        Reject(()=>GaFlagGenerator.GenerateRoster(0,new[]{0UL}));
        Reject(()=>GaFlagGenerator.GenerateRoster(0,owners,-1));
        GD.Print($"GA_CIV_FLAG03_GENERATOR_STATS seeds={seedCount} flags={total} recipes={recipesSeen.Count} families={familySeen.Count} secondary={secondary} colors={string.Join(",",countHistogram.Skip(1))}");
        GD.Print("GA_CIV_FLAG03_GENERATOR_PASS deterministic=true identity=true contrast=true distinct=true fallback=true");
    }

    private static bool SameInk(Color a,Color b)=>
        Math.Abs(a.R-b.R)<.0021 && Math.Abs(a.G-b.G)<.0021 &&
        Math.Abs(a.B-b.B)<.0021 && Math.Abs(a.A-1)<.0021;

    private static void ExerciseRenderer()
    {
        var plain=GaFlagCatalog.Recipes.Single(r=>r.Id=="plain");
        var disk=GaFlagCatalog.Recipes.Single(r=>r.Id=="center-disk");
        var star=GaFlagCatalog.Recipes.Single(r=>r.Id=="center-star");
        var blue=new GaFlagDescriptor(2,plain,new[]{1});
        var whiteDisk=new GaFlagDescriptor(2,disk,new[]{1,7});
        var whiteStar=new GaFlagDescriptor(2,star,new[]{1,7});
        using(var image=GaFlagRenderer.Render(blue))
        {
            Require(image.GetWidth()==180 && image.GetHeight()==120 &&
                image.GetFormat()==Image.Format.Rgb8 && !image.HasMipmaps(),"Canonical RGB raster");
            Require(SameInk(image.GetPixel(0,0),blue.ColorForSlot(0)) &&
                SameInk(image.GetPixel(179,119),blue.ColorForSlot(0)),"Solid field pixels");
        }
        using(var a=GaFlagRenderer.Render(whiteDisk))
        using(var b=GaFlagRenderer.Render(whiteDisk))
        {
            Require(a.GetData().SequenceEqual(b.GetData()),"Nondeterministic raster");
            Require(SameInk(a.GetPixel(90,60),whiteDisk.ColorForSlot(1)) &&
                SameInk(a.GetPixel(0,0),whiteDisk.ColorForSlot(0)),"Disk geometry/color");
            bool blended=false;
            for(int y=0;y<a.GetHeight()&&!blended;y++)
                for(int x=0;x<a.GetWidth();x++)
                {
                    Color p=a.GetPixel(x,y);
                    if(!SameInk(p,whiteDisk.ColorForSlot(0))&&!SameInk(p,whiteDisk.ColorForSlot(1)))
                    { blended=true;break; }
                }
            Require(blended,"Disk edge antialiasing absent");
        }

        var smallCache=new GaFlagTextureCache(2);
        var aTex=smallCache.Get(blue);
        var bTex=smallCache.Get(whiteDisk);
        Require(ReferenceEquals(aTex,smallCache.Get(new GaFlagDescriptor(2,plain,new[]{1}))) &&
            smallCache.RenderCount==2 && smallCache.Count==2,"Texture reuse by content");
        _=smallCache.Get(whiteStar);
        Require(smallCache.Count==2 && smallCache.RenderCount==3 &&
            ReferenceEquals(aTex,smallCache.Get(blue)),"LRU did not retain recently used texture");
        Require(!ReferenceEquals(bTex,smallCache.Get(whiteDisk)) &&
            smallCache.Count==2 && smallCache.RenderCount==4,"LRU did not evict older texture");
        // Eviction must not invalidate a resource still held by a consumer.
        using(var readback=bTex.GetImage())
            Require(SameInk(readback.GetPixel(90,60),whiteDisk.ColorForSlot(1)),
                "Eviction invalidated an active consumer texture");
        smallCache.Clear();
        Require(smallCache.Count==0 && !ReferenceEquals(aTex,smallCache.Get(blue)) &&
            smallCache.RenderCount==5,"Cache reset contract");
        try
        {
            _=smallCache.Get(new GaFlagDescriptor(1,plain,new[]{1}));
            throw new InvalidOperationException("Unqualified descriptor used cache hit");
        }
        catch(ArgumentException) { }

        // Evidence uses real native texture readback, not reconstructed
        // illustrations. Rows are seeds, columns are sorted owner IDs.
        ulong[] seeds={0,42,920218352,555555555};
        ulong[] owners=Enumerable.Range(1,7).Select(n=>(ulong)n).ToArray();
        const int gap=8,thumbW=60,thumbH=40,thumbGap=4;
        int w=GaFlagRenderer.Width,h=GaFlagRenderer.Height;
        using var sheet=Image.CreateEmpty(owners.Length*w+(owners.Length+1)*gap,
            seeds.Length*h+(seeds.Length+1)*gap,false,Image.Format.Rgb8);
        using var thumbs=Image.CreateEmpty(owners.Length*thumbW+(owners.Length+1)*thumbGap,
            seeds.Length*thumbH+(seeds.Length+1)*thumbGap,false,Image.Format.Rgb8);
        sheet.Fill(new Color("#909399"));
        thumbs.Fill(new Color("#909399"));
        var cache=new GaFlagTextureCache();
        var manifest=new List<string>{"row\tcolumn\tseed\towner\trecipe\tpalette_indices_zero_based"};
        int count=0;
        for(int row=0;row<seeds.Length;row++)
        {
            var flags=GaFlagGenerator.GenerateRoster(seeds[row],owners);
            for(int col=0;col<flags.Count;col++)
            {
                var flag=flags[col];
                var texture=cache.Get(flag);
                Require(ReferenceEquals(texture,cache.Get(flag)),"Roster texture miss on repeat");
                using var image=texture.GetImage();
                Require(image.GetWidth()==w && image.GetHeight()==h,"Native texture readback size");
                image.Convert(Image.Format.Rgb8);
                using(var expected=GaFlagRenderer.Render(flag))
                    Require(image.GetData().SequenceEqual(expected.GetData()),"Native texture pixel mismatch");
                int[] exact=new int[flag.Inks.Count];
                for(int y=0;y<h;y++)
                    for(int x=0;x<w;x++)
                    {
                        Color p=image.GetPixel(x,y);
                        for(int slot=0;slot<exact.Length;slot++)
                            if(SameInk(p,flag.ColorForSlot(slot))) exact[slot]++;
                    }
                Require(exact.All(n=>n>=20),"Visible raster lost an ink");
                sheet.BlitRect(image,new Rect2I(0,0,w,h),
                    new Vector2I(gap+col*(w+gap),gap+row*(h+gap)));
                image.Resize(thumbW,thumbH,Image.Interpolation.Lanczos);
                thumbs.BlitRect(image,new Rect2I(0,0,thumbW,thumbH),
                    new Vector2I(thumbGap+col*(thumbW+thumbGap),thumbGap+row*(thumbH+thumbGap)));
                manifest.Add($"{row+1}\t{col+1}\t{seeds[row]}\t{flag.Owner}\t{flag.Recipe.Id}\t{string.Join(",",flag.Inks)}");
                count++;
            }
        }
        Require(count==28 && cache.Count==cache.RenderCount && cache.Count<=28,
            "Roster cache rendered repeated descriptors");

        string? output=System.Environment.GetEnvironmentVariable("GA_CIV_FLAG_CAPTURE_DIR");
        if(!string.IsNullOrWhiteSpace(output))
        {
            System.IO.Directory.CreateDirectory(output);
            Require(sheet.SavePng(System.IO.Path.Combine(output,"flags-180x120.png"))==Error.Ok,
                "Full-size flag evidence write");
            Require(thumbs.SavePng(System.IO.Path.Combine(output,"flags-60x40.png"))==Error.Ok,
                "Thumbnail evidence write");
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output,"flags.tsv"),manifest);
        }
        GD.Print($"GA_CIV_FLAG04_RENDER_PASS flags={count} textures={cache.RenderCount} pixels=true antialias=true reuse=true lru=true");
    }

}
