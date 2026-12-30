using System;
using System.Collections.Generic;
using System.Linq;

namespace GlobalArena.Godot;

// Presentation data only. Coordinates are in a fixed 150 x 100 design
// space, independent of raster resolution, UI scale, or any world geometry.
internal enum GaFlagFamily
{
    SingleField, Bipartite, Tripartite, Compound, LargeGeometry,
    RepeatedBands, StripedCanton, UnequalBands, Extended
}

internal readonly record struct GaFlagPoint(double X, double Y);

internal sealed class GaFlagLayer
{
    internal int Slot { get; }
    internal IReadOnlyList<GaFlagPoint> Vertices { get; }
    internal GaFlagPoint Center { get; }
    internal double Radius { get; }
    internal bool IsDisk => Radius > 0;

    internal GaFlagLayer(int slot, params GaFlagPoint[] vertices)
    {
        Slot = slot;
        Vertices = Array.AsReadOnly(vertices.ToArray());
    }

    internal GaFlagLayer(int slot, GaFlagPoint center, double radius)
    {
        Slot = slot;
        Center = center;
        Radius = radius;
        Vertices = Array.Empty<GaFlagPoint>();
    }

    internal bool Contains(double x, double y)
    {
        if (IsDisk)
            return (x-Center.X)*(x-Center.X)+(y-Center.Y)*(y-Center.Y) <= Radius*Radius;
        bool inside = false;
        for (int i=0,j=Vertices.Count-1; i<Vertices.Count; j=i++)
        {
            var a=Vertices[i]; var b=Vertices[j];
            if ((a.Y>y)!=(b.Y>y) && x < (b.X-a.X)*(y-a.Y)/(b.Y-a.Y)+a.X)
                inside = !inside;
        }
        return inside;
    }
}

internal sealed class GaFlagRecipe
{
    internal string Id { get; }
    internal GaFlagFamily Family { get; }
    internal IReadOnlyList<GaFlagLayer> Layers { get; }
    // Reusing a slot means exactly the same ink; distinct slots will
    // require distinct palette entries in the future generator.
    internal int ColorCount { get; }

    internal GaFlagRecipe(string id, GaFlagFamily family, GaFlagLayer[] layers)
    {
        Id=id; Family=family; Layers=Array.AsReadOnly(layers.ToArray());
        ColorCount=Layers.Max(layer=>layer.Slot)+1;
    }

    internal int TopSlotAt(double x,double y)
    {
        for (int i=Layers.Count-1;i>=0;i--)
            if (Layers[i].Contains(x,y)) return Layers[i].Slot;
        return -1;
    }
}

/// <summary>
/// Versioned, deliberately curated recipe grammar. Reuse primitives and
/// parameter sets, never combine every possible overlay with every field.
/// Stable IDs are semantic keys; do not recycle them for changed geometry.
/// This is not a generator, renderer, save contract or gameplay authority.
/// </summary>
internal static class GaFlagCatalog
{
    internal const int Version = 1;
    internal const double Width = 150, Height = 100;
    internal static IReadOnlyList<GaFlagRecipe> Recipes { get; } = Build();

    private static GaFlagPoint P(double x,double y)=>new(x,y);
    private static GaFlagLayer Poly(int s,params GaFlagPoint[] p)=>new(s,p);
    private static GaFlagLayer Rect(int s,double x,double y,double w,double h)=>
        Poly(s,P(x,y),P(x+w,y),P(x+w,y+h),P(x,y+h));
    private static GaFlagLayer Field()=>Rect(0,0,0,Width,Height);
    private static GaFlagLayer Disk(int s,double x,double y,double r)=>new(s,P(x,y),r);
    private static GaFlagLayer Star(int s,double x,double y,double r,int points=5)
    {
        var vertices=new GaFlagPoint[points*2];
        for(int i=0;i<vertices.Length;i++)
        {
            double a=-Math.PI/2+i*Math.PI/points;
            double radius=i%2==0?r:r*(points==5?.40:.55);
            vertices[i]=P(x+Math.Cos(a)*radius,y+Math.Sin(a)*radius);
        }
        return Poly(s,vertices);
    }

    private static GaFlagLayer[] Join(GaFlagLayer[] prefix,params GaFlagLayer[] rest)=>
        prefix.Concat(rest).ToArray();

    private static GaFlagLayer[] Bands(bool vertical,params (double Weight,int Slot)[] bands)
    {
        double total=bands.Sum(b=>b.Weight), length=vertical?Width:Height, offset=0;
        var layers=new List<GaFlagLayer>{Field()};
        foreach(var band in bands)
        {
            double size=band.Weight/total*length;
            if(band.Slot!=0)
                layers.Add(vertical?Rect(band.Slot,offset,0,size,Height):
                    Rect(band.Slot,0,offset,Width,size));
            offset+=size;
        }
        return layers.ToArray();
    }

    private static GaFlagLayer[] Stripes(int n)=>
        Bands(false,Enumerable.Range(0,n).Select(i=>(1.0,i%2)).ToArray());

    private static GaFlagLayer Triangle(int s,double reach=66)=>
        Poly(s,P(0,0),P(reach,Height/2),P(0,Height));
    private static GaFlagLayer Diamond(int s)=>
        Poly(s,P(75,8),P(140,50),P(75,92),P(10,50));
    private static GaFlagLayer Diagonal(int s,double halfWidth,bool rising)
    {
        // Clip a diagonal ribbon analytically against the rectangle.
        double dy=halfWidth*Height/Width;
        var p=new[]{P(0,0),P(halfWidth,0),P(Width,Height-dy),
            P(Width,Height),P(Width-halfWidth,Height),P(0,dy)};
        return Poly(s,rising?p.Select(q=>P(q.X,Height-q.Y)).ToArray():p);
    }
    private static GaFlagLayer[] Cross(int s,double x,double y,double thickness,
        double w=Width,double h=Height)=>
        new[]{Rect(s,x-thickness/2,0,thickness,h),Rect(s,0,y-thickness/2,w,thickness)};
    private static GaFlagLayer[] Ring(int s,double x,double y,double orbit,double size,int n)=>
        Enumerable.Range(0,n).Select(i=>
        {
            double a=-Math.PI/2+i*2*Math.PI/n;
            return Star(s,x+Math.Cos(a)*orbit,y+Math.Sin(a)*orbit,size);
        }).ToArray();
    private static GaFlagLayer Semidisk(int s,double x,double y,double r,bool upper)=>
        Poly(s,Enumerable.Range(0,33).Select(i=>
        {
            double a=(upper?Math.PI:0)+i*Math.PI/32;
            return P(x+r*Math.Cos(a),y+r*Math.Sin(a));
        }).ToArray());

    private static IReadOnlyList<GaFlagRecipe> Build()
    {
        var rows=new List<GaFlagRecipe>();
        void Add(string id,GaFlagFamily f,params GaFlagLayer[] layers)=>rows.Add(new(id,f,layers));

        var a=GaFlagFamily.SingleField;
        Add("plain",a,Field());
        Add("center-star",a,Field(),Star(1,75,50,30));
        Add("offset-star",a,Field(),Star(1,52,50,27));
        Add("eight-point-star",a,Field(),Star(1,75,50,28,8));
        Add("center-disk",a,Field(),Disk(1,75,50,27));
        Add("offset-disk",a,Field(),Disk(1,60,50,29));
        Add("three-stars",a,Field(),Star(1,40,50,13),Star(1,75,50,13),Star(1,110,50,13));
        Add("star-ring",a,Join(new[]{Field()},Ring(1,75,50,29,8,6)));
        Add("star-constellation",a,Field(),Star(1,72,22,9),Star(1,50,49,9),
            Star(1,100,42,8),Star(1,84,77,9));
        Add("star-satellites",a,Field(),Star(1,75,50,21),Star(1,32,24,9),
            Star(1,118,24,9),Star(1,32,76,9),Star(1,118,76,9));

        var b=GaFlagFamily.Bipartite;
        Add("horizontal-two",b,Bands(false,(1,0),(1,1)));
        Add("vertical-two",b,Bands(true,(1,0),(1,1)));
        Add("horizontal-offset",b,Bands(false,(1,0),(2,1)));
        Add("vertical-offset",b,Bands(true,(2,0),(3,1)));
        Add("diagonal-rising",b,Field(),Poly(1,P(0,100),P(150,0),P(150,100)));
        Add("diagonal-falling",b,Field(),Poly(1,P(0,0),P(150,0),P(150,100)));
        Add("horizontal-two-star",b,Join(Bands(false,(1,0),(1,1)),Star(2,75,50,24)));
        Add("vertical-two-star",b,Join(Bands(true,(1,0),(1,1)),Star(2,75,50,24)));
        Add("diagonal-rising-star",b,Field(),Poly(1,P(0,100),P(150,0),P(150,100)),Star(2,34,27,18));
        Add("diagonal-falling-star",b,Field(),Poly(1,P(0,0),P(150,0),P(150,100)),Star(2,116,27,18));
        Add("vertical-offset-star",b,Join(Bands(true,(2,0),(3,1)),Star(1,30,50,22)));
        Add("horizontal-offset-disk",b,Join(Bands(false,(1,0),(2,1)),Disk(0,75,65,22)));

        var c=GaFlagFamily.Tripartite;
        Add("horizontal-three",c,Bands(false,(1,0),(1,1),(1,2)));
        Add("vertical-three",c,Bands(true,(1,0),(1,1),(1,2)));
        Add("horizontal-repeat",c,Bands(false,(1,0),(1,1),(1,0)));
        Add("vertical-repeat",c,Bands(true,(1,0),(1,1),(1,0)));
        Add("horizontal-dominant",c,Bands(false,(2,0),(1,1),(1,2)));
        Add("horizontal-three-stars",c,Join(Bands(false,(1,0),(1,1),(1,2)),
            Star(3,35,50,12),Star(3,75,50,12),Star(3,115,50,12)));
        Add("vertical-repeat-disk",c,Join(Bands(true,(1,0),(1,1),(1,0)),Disk(0,75,50,17)));
        Add("vertical-three-star",c,Join(Bands(true,(1,0),(1,1),(1,2)),Star(3,75,50,20)));

        var d=GaFlagFamily.Compound;
        Add("hoist-two-bands",d,Join(Bands(false,(1,0),(1,1)),Rect(2,0,0,50,100)));
        Add("hoist-three-bands",d,Join(Bands(false,(1,0),(1,1),(1,2)),Rect(3,0,0,38,100)));
        Add("hoist-three-repeat",d,Join(Bands(false,(1,0),(1,1),(1,0)),Rect(2,0,0,38,100)));
        Add("hoist-triangle",d,Join(Bands(false,(1,0),(1,1)),Triangle(2)));
        Add("hoist-triangle-star",d,Join(Bands(false,(1,0),(1,1)),Triangle(2),Star(1,22,50,15)));
        Add("field-canton-star",d,Field(),Rect(1,0,0,58,50),Star(2,29,25,17));
        Add("field-canton-disk",d,Field(),Rect(1,0,0,50,50),Disk(0,25,25,16));
        Add("diagonal-band",d,Field(),Diagonal(1,30,false));
        Add("diagonal-band-rising",d,Field(),Diagonal(1,30,true));
        Add("quarters",d,Field(),Rect(1,75,0,75,50),Rect(1,0,50,75,50));
        Add("quarters-stars",d,Field(),Rect(1,75,0,75,50),Rect(1,0,50,75,50),
            Star(1,37.5,25,13),Star(1,112.5,75,13));

        var e=GaFlagFamily.LargeGeometry;
        Add("diamond",e,Field(),Diamond(1));
        Add("diamond-disk",e,Field(),Diamond(1),Disk(2,75,50,22));
        Add("diamond-star",e,Field(),Diamond(1),Star(0,75,50,23));
        Add("cross-center",e,Join(new[]{Field()},Cross(1,75,50,20)));
        Add("cross-offset",e,Join(new[]{Field()},Cross(1,53,50,19)));
        Add("saltire",e,Field(),Diagonal(1,27,false),Diagonal(1,27,true));
        Add("bordered-field",e,Field(),Rect(1,12,12,126,76));
        Add("bordered-field-disk",e,Field(),Rect(1,12,12,126,76),Disk(2,75,50,23));

        foreach(int n in new[]{5,7,9})
        {
            var stripes=Stripes(n);
            Add("stripes-"+n,GaFlagFamily.RepeatedBands,stripes);
            Add("stripes-triangle-"+n,GaFlagFamily.RepeatedBands,Join(stripes,Triangle(2)));
            Add("stripes-triangle-star-"+n,GaFlagFamily.RepeatedBands,
                Join(stripes,Triangle(2),Star(1,22,50,15)));

            // One Greece-like structural family. Same square canton aligned
            // to stripe boundaries for cross, star, disk and star group.
            var f=GaFlagFamily.StripedCanton;
            double stripe=Height/n, side=stripe*((n+1)/2), center=side/2;
            var canton=Join(stripes,Rect(0,0,0,side,side));
            var contrast=Join(stripes,Rect(2,0,0,side,side));
            string id="striped-canton-"+n+"-";
            Add(id+"cross",f,Join(canton,Cross(1,center,center,stripe,side,side)));
            Add(id+"star",f,Join(canton,Star(1,center,center,side*.34)));
            Add(id+"disk",f,Join(canton,Disk(1,center,center,side*.30)));
            Add(id+"ring",f,Join(canton,Ring(1,center,center,side*.28,side*.085,6)));
            Add(id+"contrast-star",f,Join(contrast,Star(1,center,center,side*.34)));
            Add(id+"contrast-ring",f,Join(contrast,Ring(3,center,center,side*.28,side*.085,6)));
        }

        var g=GaFlagFamily.UnequalBands;
        Add("center-wide",g,Bands(false,(1,0),(2,1),(1,0)));
        Add("center-narrow",g,Bands(false,(2,0),(1,1),(2,0)));
        Add("center-wide-vertical",g,Bands(true,(1,0),(2,1),(1,0)));
        Add("five-symmetric",g,Bands(false,(1,0),(1,1),(2,2),(1,1),(1,0)));
        Add("inset-stripes",g,Field(),Rect(1,0,12,150,10),Rect(1,0,78,150,10));
        Add("inset-stripes-star",g,Field(),Rect(1,0,12,150,10),Rect(1,0,78,150,10),Star(1,75,50,22));
        Add("inset-stripes-disk",g,Field(),Rect(1,0,12,150,10),Rect(1,0,78,150,10),Disk(2,75,50,20));
        Add("bordered-band",g,Field(),Rect(1,0,36,150,28),Rect(2,0,41,150,18));
        Add("separated-bands",g,Field(),Rect(1,0,0,150,32),Rect(2,0,38,150,24),Rect(3,0,68,150,32));
        Add("center-wide-vertical-star",g,Join(Bands(true,(1,0),(2,1),(1,0)),Star(0,75,50,27)));

        var h=GaFlagFamily.Extended;
        Add("opposing-triangles",h,Field(),Triangle(1,57),Poly(2,P(150,0),P(93,50),P(150,100)));
        Add("counterchanged-disk",h,Join(Bands(false,(1,0),(1,1)),
            Semidisk(1,60,50,31,true),Semidisk(0,60,50,31,false)));
        Add("layered-saltire",h,Field(),Diagonal(1,36,false),Diagonal(1,36,true),
            Diagonal(2,14,false),Diagonal(2,14,true));
        Add("layered-cross-offset",h,Join(Join(new[]{Field()},Cross(1,53,50,28)),Cross(2,53,50,14)));
        Add("radial-fields",h,Field(),Poly(1,P(0,100),P(0,0),P(42,0)),
            Poly(2,P(0,100),P(42,0),P(108,0)),Poly(3,P(0,100),P(150,42),P(150,100)));
        Add("saltire-disk",h,Field(),Poly(1,P(0,0),P(75,50),P(0,100)),
            Poly(1,P(150,0),P(75,50),P(150,100)),Diagonal(2,17,false),Diagonal(2,17,true),Disk(3,75,50,18));
        Add("bordered-triangle",h,Field(),Triangle(1,78),Triangle(2,59));
        // Y: each branch is defined by a closed polygon, no stroke clipping.
        Add("horizontal-y",h,Join(Bands(false,(1,0),(1,1)),
            Poly(2,P(0,0),P(15,0),P(72,39),P(150,39),P(150,61),
                P(72,61),P(15,100),P(0,100),P(0,82),P(48,50),P(0,18))));
        return Array.AsReadOnly(rows.ToArray());
    }
}
