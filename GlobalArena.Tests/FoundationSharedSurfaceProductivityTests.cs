using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationSharedSurfaceProductivityTests
{
    private const ulong U=1_000_000UL;
    private static FoundationSharedSurfaceProductivity.Claim Use(ulong id,int fixedArea,int operating,
        int workers,ulong capital=U,ulong natural=U,ulong h=U)
        =>new(id,fixedArea,operating,(BigInteger)workers*U,(BigInteger)workers*U*h,natural,capital,U);
    private static FoundationSharedSurfaceProductivity.Reading Read(params FoundationSharedSurfaceProductivity.Claim[] rows)
        =>FoundationSharedSurfaceProductivity.Evaluate(100,rows);
    private static BigInteger Native(FoundationSharedSurfaceProductivity.Claim c)
        =>FoundationTileProductivityLaw.EffectiveOutputMicro(c.NaturalOutputMicro,c.EffortMicro,
            c.SurvivingCapitalMoneyMicro,c.CapitalReferenceMoneyMicro,c.WorkNumerator);
    private static void Conserves(BigInteger area,FoundationSharedSurfaceProductivity.Reading reading)
    {
        var total=area*reading.AreaDenominator;
        Assert.Equal(total,reading.UnusedNumerator+reading.Sites.Aggregate(BigInteger.Zero,(s,r)=>s+r.OccupiedNumerator));
        Assert.All(reading.Sites,r=>{
            Assert.Equal(r.OccupiedNumerator+reading.UnusedNumerator,r.AvailableNumerator);
            Assert.InRange(r.AvailableNumerator,BigInteger.Zero,total);
        });
    }

    [Fact]
    public void SingleActivityExactlyMatchesActiveLawIncludingFractionalAndWideWork()
    {
        foreach(var c in new[]{Use(1,0,0,0),Use(1,20,12,1),Use(1,60,200,4,15*U),
            Use(1,100,200,3,0),Use(1,1,1,1,0,0),
            Use(1,20,30,1) with {EffortMicro=333333,WorkNumerator=(BigInteger)333333*7654321},
            Use(1,50,1,1,ulong.MaxValue,ulong.MaxValue) with {EffortMicro=(BigInteger)ulong.MaxValue*2,WorkNumerator=BigInteger.Pow(10,40)}})
        {
            var actual=Read(c);
            Conserves(100,actual);
            Assert.Equal(100*actual.AreaDenominator,Assert.Single(actual.Sites).AvailableNumerator);
            Assert.Equal(Native(c),Assert.Single(actual.Sites).OutputMicro);
        }
        Conserves(100,Read());
    }

    [Fact]
    public void FixedFootprintsPersistAtZeroWorkAndDoNotDeriveFromMonetaryCapital()
    {
        var farm=Use(1,30,30,3,3*U);
        var idle=Use(2,40,0,0,0);
        var alone=Read(farm);
        var mixed=Read(farm,idle);
        Conserves(100,mixed);
        Assert.Equal(40*mixed.AreaDenominator,mixed.Sites[1].OccupiedNumerator);
        Assert.Equal(60*mixed.AreaDenominator,mixed.Sites[0].AvailableNumerator);
        Assert.Equal(BigInteger.Zero,mixed.Sites[1].OutputMicro);
        Assert.True(mixed.Sites[0].OutputMicro<alone.Sites[0].OutputMicro);
        var richIdle=Read(farm,idle with {SurvivingCapitalMoneyMicro=ulong.MaxValue});
        Assert.Equal(mixed.Sites.ToArray(),richIdle.Sites.ToArray());
        var upgraded=Read(farm with {SurvivingCapitalMoneyMicro=15*U},idle);
        Assert.Equal(mixed.Sites[0].OccupiedNumerator,upgraded.Sites[0].OccupiedNumerator);
        Assert.True(upgraded.Sites[0].OutputMicro>mixed.Sites[0].OutputMicro);
    }

    [Fact]
    public void SharedRemainderFitsOrApportionsWithoutRoundingAndIsOrderIndependent()
    {
        var a=Use(1,20,10,2);var b=Use(2,10,20,1);
        var fit=Read(a,b);
        Conserves(100,fit);
        Assert.Equal(40*fit.AreaDenominator,fit.UnusedNumerator);
        Assert.All(fit.Sites,s=>Assert.Equal(70*fit.AreaDenominator,s.AvailableNumerator));
        var crowded=Read(a with {AdditionalOperatingArea=100},b with {AdditionalOperatingArea=200});
        Conserves(100,crowded);
        Assert.Equal(BigInteger.Zero,crowded.UnusedNumerator);
        Assert.Equal(new BigInteger(300),crowded.AreaDenominator);
        Assert.Equal(new BigInteger(13000),crowded.Sites[0].OccupiedNumerator);
        Assert.Equal(new BigInteger(17000),crowded.Sites[1].OccupiedNumerator);
        var reversed=Read(b with {AdditionalOperatingArea=200},a with {AdditionalOperatingArea=100});
        Assert.Equal(crowded.Sites.ToArray(),reversed.Sites.ToArray());
        var scaled=FoundationSharedSurfaceProductivity.Evaluate(100000,
            new[]{a with {InstalledArea=20000,AdditionalOperatingArea=100000},b with {InstalledArea=10000,AdditionalOperatingArea=200000}});
        Assert.Equal(crowded.Sites.Select(s=>s.OutputMicro).ToArray(),scaled.Sites.Select(s=>s.OutputMicro).ToArray());
    }

    [Fact]
    public void CompetingWorkReducesAvailableAreaWithoutChangingOtherCapitalOrNutrition()
    {
        var a=Use(1,20,20,2,3*U);var b=Use(2,10,10,1);
        BigInteger prior=Native(a);
        for(int claim=0;claim<=200;claim+=10)
        {
            var r=Read(a,b with {AdditionalOperatingArea=claim});
            Conserves(100,r);
            Assert.True(r.Sites[0].OutputMicro<=prior);
            prior=r.Sites[0].OutputMicro;
        }
        var baseMix=Read(a,b);
        var weak=Read(a,b with {WorkNumerator=0});
        Assert.Equal(baseMix.Sites[0],weak.Sites[0]);
        Assert.Equal(baseMix.Sites[1].OccupiedNumerator,weak.Sites[1].OccupiedNumerator);
        Assert.Equal(BigInteger.Zero,weak.Sites[1].OutputMicro);
        var doubleH=Read(a with {WorkNumerator=a.WorkNumerator*2},b);
        Assert.InRange(doubleH.Sites[0].OutputMicro,2*baseMix.Sites[0].OutputMicro,2*baseMix.Sites[0].OutputMicro+1);
        Assert.Equal(baseMix.Sites[1],doubleH.Sites[1]);
    }

    [Fact]
    public void ExactGeneralizedSquareBoundsAndNoOutputWithoutAvailableSurface()
    {
        var a=Use(1,20,80,3,7*U,1234567,765432);var b=Use(2,30,60,2);
        var reading=Read(a,b);
        var site=reading.Sites[0];
        BigInteger u=U,u2=u*u,r=a.CapitalReferenceMoneyMicro,k=r+a.SurvivingCapitalMoneyMicro;
        BigInteger v=site.AvailableNumerator,t=100*reading.AreaDenominator,n=a.EffortMicro,g=a.NaturalOutputMicro,w=a.WorkNumerator;
        var numerator=g*g*2*n*u*k*v*v*w*w;
        var denominator=(k*u2*v*v+r*n*n*t*t)*u2*u2;
        var q=site.OutputMicro;
        Assert.True(q*q*denominator<=numerator&&(q+1)*(q+1)*denominator>numerator);
        var blocked=Read(Use(1,100,0,0),Use(2,0,100,2,ulong.MaxValue));
        Conserves(100,blocked);
        Assert.Equal(BigInteger.Zero,blocked.Sites[1].AvailableNumerator);
        Assert.Equal(BigInteger.Zero,blocked.Sites[1].OutputMicro);
    }

    [Fact]
    public void ScarcityReferenceUsesSameAllocationAndOnlyUnmetIsolatedNeed()
    {
        var a=Use(1,20,10,2,3*U);var b=Use(2,10,20,1);
        var gradual=Read(a,b);
        var scarce=FoundationSharedSurfaceProductivity.EvaluateScarcityReference(100,new[]{a,b});
        Conserves(100,scarce);
        Assert.Equal(Native(a),scarce.Sites[0].OutputMicro);
        Assert.Equal(Native(b),scarce.Sites[1].OutputMicro);
        Assert.True(gradual.Sites[0].OutputMicro<scarce.Sites[0].OutputMicro);
        Assert.True(gradual.Sites[1].OutputMicro<scarce.Sites[1].OutputMicro);
        var crowdedA=a with {AdditionalOperatingArea=60};
        var crowdedB=b with {AdditionalOperatingArea=60};
        var crowded=Read(crowdedA,crowdedB);
        var reference=FoundationSharedSurfaceProductivity.EvaluateScarcityReference(100,new[]{crowdedA,crowdedB});
        Conserves(100,reference);
        Assert.Equal(crowded.AreaDenominator,reference.AreaDenominator);
        Assert.Equal(crowded.UnusedNumerator,reference.UnusedNumerator);
        for(int i=0;i<2;i++)
        {
            Assert.Equal(crowded.Sites[i].OccupiedNumerator,reference.Sites[i].OccupiedNumerator);
            Assert.Equal(crowded.Sites[i].AvailableNumerator,reference.Sites[i].AvailableNumerator);
            Assert.True(reference.Sites[i].OutputMicro>=crowded.Sites[i].OutputMicro);
        }
        Assert.True(reference.Sites[0].OutputMicro<Native(crowdedA));
        Assert.True(reference.Sites[1].OutputMicro<Native(crowdedB));
        Assert.Equal(Native(crowdedA),Assert.Single(FoundationSharedSurfaceProductivity.EvaluateScarcityReference(100,new[]{crowdedA}).Sites).OutputMicro);
        var overloaded=crowdedA with {AdditionalOperatingArea=200};
        Assert.Equal(Native(overloaded),Assert.Single(FoundationSharedSurfaceProductivity.EvaluateScarcityReference(100,new[]{overloaded}).Sites).OutputMicro);
        Assert.Throws<ArgumentException>(()=>FoundationSharedSurfaceProductivity.EvaluateScarcityReference(100,new[]{Use(1,0,0,1)}));
        Console.WriteLine($"GA_TERRITORIAL02_RESPONSE fit_gradual={gradual.Sites[0].OutputMicro},{gradual.Sites[1].OutputMicro} fit_scarcity={scarce.Sites[0].OutputMicro},{scarce.Sites[1].OutputMicro} crowded_gradual={crowded.Sites[0].OutputMicro},{crowded.Sites[1].OutputMicro} crowded_scarcity={reference.Sites[0].OutputMicro},{reference.Sites[1].OutputMicro}");
    }

    [Fact]
    public void RejectsOverlappingInstalledClaimsAndInvalidEffortInsteadOfInventingArea()
    {
        Assert.Throws<ArgumentException>(()=>Read(Use(1,60,0,0),Use(2,41,0,0)));
        Assert.Throws<ArgumentException>(()=>Read(Use(1,0,0,0),Use(1,0,0,0)));
        Assert.Throws<ArgumentException>(()=>Read(Use(1,0,1,0)));
        Assert.Throws<ArgumentException>(()=>Read(Use(1,0,0,0) with {WorkNumerator=1}));
        Assert.Throws<ArgumentException>(()=>Read(Use(1,-1,0,0)));
        Assert.Throws<ArgumentException>(()=>Read(Use(1,0,0,1) with {CapitalReferenceMoneyMicro=0}));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationSharedSurfaceProductivity.Evaluate(0,Array.Empty<FoundationSharedSurfaceProductivity.Claim>()));
    }
}
