using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationTerritorialFootprintProxyTests
{
    private const ulong U=1_000_000UL;
    private static FoundationTerritorialFootprintProxy.Footprint Read(ulong capital,int workers,uint extent)
        =>FoundationTerritorialFootprintProxy.Read(100,capital,U,(BigInteger)workers*U,extent);

    [Fact]
    public void TechnicalOptimumSeparatesExtensiveAndIntensiveUpgradeHypotheses()
    {
        Assert.Equal(new BigInteger(100),Read(3*U,0,0).InstalledArea);
        Assert.Equal(new BigInteger(150),Read(3*U,0,500_000).InstalledArea);
        Assert.Equal(new BigInteger(200),Read(3*U,0,1_000_000).InstalledArea);
        Assert.Equal(new BigInteger(400),Read(15*U,0,1_000_000).InstalledArea);
        Assert.Equal(BigInteger.Zero,Read(0,0,1_000_000).InstalledArea);
        Assert.Equal(new BigInteger(300),Read(0,3,1_000_000).AdditionalOperatingArea);
    }

    [Fact]
    public void WorkInsideInstalledFootprintIsNotCountedTwice()
    {
        for(int workers=0;workers<=10;workers++)
        {
            var r=Read(3*U,workers,1_000_000);
            Assert.Equal(new BigInteger(200),r.InstalledArea);
            Assert.Equal(new BigInteger(Math.Max(0,workers*100-200)),r.AdditionalOperatingArea);
            Assert.Equal(new BigInteger(Math.Max(200,workers*100)),r.TotalRequestedArea);
        }
        var fractional=FoundationTerritorialFootprintProxy.Read(100,0,U,333_333,0);
        Assert.Equal(new BigInteger(34),fractional.AdditionalOperatingArea);
    }

    [Fact]
    public void CapitalDegradationAndNutritionDoNotFabricateFreedSurface()
    {
        var healthy=FoundationTerritorialFootprintProxy.Project(1,100,3*U,3*U,U,2*U,
            (BigInteger)2*U*U,U,1_000_000);
        var weak=FoundationTerritorialFootprintProxy.Project(1,100,3*U,0,U,2*U,0,U,1_000_000);
        Assert.Equal(healthy.InstalledArea,weak.InstalledArea);
        Assert.Equal(healthy.AdditionalOperatingArea,weak.AdditionalOperatingArea);
        var idle=FoundationTerritorialFootprintProxy.Project(1,100,3*U,0,U,0,0,U,1_000_000);
        Assert.Equal(healthy.InstalledArea,idle.InstalledArea);
        Assert.Equal(BigInteger.Zero,idle.AdditionalOperatingArea);
        var a=FoundationSharedSurfaceProductivity.Evaluate(1000,new[]{healthy});
        var b=FoundationSharedSurfaceProductivity.Evaluate(1000,new[]{weak});
        Assert.Equal(a.UnusedNumerator,b.UnusedNumerator);
        Assert.True(a.Sites[0].OutputMicro>0);
        Assert.Equal(BigInteger.Zero,b.Sites[0].OutputMicro);
    }

    [Fact]
    public void ExtentUsesExactRootAndACommonSpatialScaleNotLocalArea()
    {
        foreach(uint extent in new uint[]{0,1,333333,1000000})
        foreach(ulong investment in new[]{1UL,U,3*U,15*U,ulong.MaxValue})
        {
            var a=BigInteger.Pow(10,35)+17;
            const ulong reference=13;
            var f=FoundationTerritorialFootprintProxy.Read(a,investment,reference,7654321,extent);
            BigInteger b=a*extent,x=(f.InstalledArea-a)*U+b,r=reference;
            BigInteger num=b*b*(r+investment);
            Assert.True(x*x*r<=num&&(x+U)*(x+U)*r>num);
            Assert.True(f.TotalRequestedArea>=f.InstalledArea);
            Assert.True(f.TotalRequestedArea*U>=a*7654321);
        }
        var small=FoundationTerritorialFootprintProxy.ReferenceWorkerArea(1000,8);
        Assert.Equal(new BigInteger(125),small);
        var claim=FoundationTerritorialFootprintProxy.Project(1,small,3*U,3*U,U,U,(BigInteger)U*U,U,1_000_000);
        Assert.Equal(new BigInteger(250),claim.InstalledArea);
        Assert.Throws<ArgumentException>(()=>FoundationSharedSurfaceProductivity.Evaluate(200,new[]{claim}));
        Assert.Equal(new BigInteger(250),FoundationSharedSurfaceProductivity.Evaluate(1000,new[]{claim}).Sites[0].OccupiedNumerator/
            FoundationSharedSurfaceProductivity.Evaluate(1000,new[]{claim}).AreaDenominator);
    }

    [Fact]
    public void NoImplicitDefaultsOrSurvivingCapitalBeyondCommissioned()
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialFootprintProxy.Read(0,U,U,U,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialFootprintProxy.Read(100,U,0,U,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialFootprintProxy.Read(100,U,U,-1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialFootprintProxy.Read(100,U,U,U,1_000_001));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialFootprintProxy.ReferenceWorkerArea(1000,0));
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialFootprintProxy.Project(1,100,U,2*U,U,U,(BigInteger)U*U,U,0));
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialFootprintProxy.Project(1,100,U,U,U,0,1,U,0));
    }
}
