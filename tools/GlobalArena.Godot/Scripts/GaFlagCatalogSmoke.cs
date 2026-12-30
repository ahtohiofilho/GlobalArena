using System;
using System.Linq;
using Godot;

namespace GlobalArena.Godot;

/// <summary>
/// Dedicated catalog qualification scene: no world, save, economy, textures
/// or turn engine. A failed assertion fails the process and CI.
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
}
