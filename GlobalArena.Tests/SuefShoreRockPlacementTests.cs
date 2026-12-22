using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefShoreRockPlacementTests
{
    [Fact]
    public void OnlyExposedGroundCanReceiveAWholeRock()
    {
        var a=new Vector3(0,-1,0);
        var b=new Vector3(1,1,0);
        var c=new Vector3(0,1,1);
        Assert.Null(SuefShoreRockPlacement.Read(a,b,c,1));
        var site=SuefShoreRockPlacement.Read(a,b,c,0);
        Assert.True(site.HasValue);
        var s=site!.Value;
        Assert.True(s.Ground.Y>0);
        Assert.True(s.Radius>0);
        // All horizontal offsets within the sphere remain inside the
        // dry part x+z>0.5 and the full source triangle x+z<=1.
        Assert.True(s.Ground.X+s.Ground.Z-MathF.Sqrt(2)*s.Radius>0.5f);
        Assert.True(s.Ground.X+s.Ground.Z+MathF.Sqrt(2)*s.Radius<1);
        Assert.True(s.Ground.X>s.Radius&&s.Ground.Z>s.Radius);
        Assert.Null(SuefShoreRockPlacement.Read(a,b,c,0.9999f));
    }

    [Fact]
    public void RotationTranslationAndDatumDoNotChangeThePlacementScale()
    {
        var a=new Vector3(0,0,0);var b=new Vector3(0.5f,0.1f,0);var c=new Vector3(0,0.2f,0.5f);
        var first=SuefShoreRockPlacement.Read(a,b,c,-1)!.Value;
        Vector3 Shift(Vector3 p)=>new(-p.Z+3,p.Y+2,p.X-4);
        var rotated=SuefShoreRockPlacement.Read(Shift(a),Shift(b),Shift(c),1)!.Value;
        Assert.InRange(Vector3.Distance(Shift(first.Ground),rotated.Ground),0f,0.00001f);
        Assert.InRange(Math.Abs(first.Radius-rotated.Radius),0f,0.00001f);
        Assert.Null(SuefShoreRockPlacement.Read(a,a,a,-1));
    }
}
