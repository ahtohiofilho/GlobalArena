using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationLevelTerritorialProductivityTests
{
    private const ulong U=1_000_000;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(8);
    private static FoundationLevelTerritorialProductivity.Asset Asset(ulong id,int level,int workers,ulong surviving=ulong.MaxValue)
    {
        ulong stock=level==0?0:Ladder.Levels[level-1];
        return new(id,stock,surviving==ulong.MaxValue?stock:surviving,2*U,U,(BigInteger)workers*U,(BigInteger)workers*U*U);
    }
    private static BigInteger Average(FoundationLevelTerritorialProductivity.Asset asset,BigInteger effort)
        =>FoundationLevelTerritorialProductivity.Output(asset with {Effort=effort,Work=effort*U},
            FoundationLevelTerritorialProductivity.TechnicalCapacity(Ladder,asset.Surviving),1,1)*U/effort;

    [Fact]
    public void EveryIntactLevelHasItsOwnTechnicalMaximumAndPreservesOldPeakAmplitude()
    {
        for(int level=1;level<=8;level++)
        {
            var asset=Asset(1,level,level);
            var cap=FoundationLevelTerritorialProductivity.TechnicalCapacity(Ladder,asset.Surviving);
            Assert.Equal(level*cap.Denominator,cap.Numerator);
            var average=FoundationLevelTerritorialProductivity.Output(asset with {Work=(BigInteger)U*U},cap,1,1);
            // At the peak P^4=G^4(1+K).
            BigInteger g=asset.Natural,r=asset.Reference,num=BigInteger.Pow(g,4)*(r+asset.Surviving);
            Assert.True(BigInteger.Pow(average,4)*r<=num&&BigInteger.Pow(average+1,4)*r>num);
            foreach(int workers in new[]{Math.Max(1,level-1),level+1,level*2})
            {
                if(workers==level)continue;
                var off=asset with {Effort=(BigInteger)workers*U,Work=(BigInteger)U*U};
                Assert.True(FoundationLevelTerritorialProductivity.Output(off,cap,1,1)<average);
            }
        }
        var primitive=Asset(1,0,1);
        Assert.Equal(FoundationTileProductivityLaw.EffectiveOutputMicro(U,U,0,2*U,(BigInteger)U*U),
            FoundationLevelTerritorialProductivity.Output(primitive,new(1,1),1,1));
    }

    [Fact]
    public void WearInterpolatesTechnicalCapacityButDoesNotReleaseCommissionedFootprint()
    {
        var a=Asset(1,3,1,3*U);
        var capacity=FoundationLevelTerritorialProductivity.TechnicalCapacity(Ladder,a.Surviving);
        Assert.Equal(5*capacity.Denominator,2*capacity.Numerator);
        var intact=FoundationLevelTerritorialProductivity.Claim(Ladder,100,500_000,a with {Surviving=a.Commissioned});
        var worn=FoundationLevelTerritorialProductivity.Claim(Ladder,100,500_000,a);
        Assert.Equal(intact.InstalledArea,worn.InstalledArea);
        Assert.Equal(new BigInteger(200),worn.InstalledArea);
        Assert.Equal(new BigInteger(100),FoundationLevelTerritorialProductivity.Claim(Ladder,100,500_000,Asset(1,1,1)).InstalledArea);
        Assert.Equal(new BigInteger(300),FoundationLevelTerritorialProductivity.Claim(Ladder,100,500_000,Asset(1,5,1)).InstalledArea);
        Assert.Throws<ArgumentException>(()=>FoundationLevelTerritorialProductivity.Claim(Ladder,100,500_000,a with {Commissioned=3*U}));
    }

    [Fact]
    public void LoneActivityFacesItsOwnSurfaceScarcityWithoutAHardWorkerCap()
    {
        var a=Asset(1,4,4);
        FoundationLevelTerritorialProductivity.Site Read(int area,int workers)
            =>Assert.Single(FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,area,
                new[]{a with {Effort=(BigInteger)workers*U,Work=(BigInteger)workers*U*U}}).Sites);
        var roomy=Read(1000,4);
        var tight=Read(300,4);
        Assert.Equal(roomy.UnconstrainedOutput,roomy.Output);
        Assert.Equal(tight.UnconstrainedOutput,roomy.Output);
        Assert.True(tight.Output<roomy.Output);
        Assert.Equal(new BigInteger(400),tight.RequestedArea);
        BigInteger prior=0;
        for(int workers=1;workers<=200;workers++)
        {
            var r=Read(300,workers);
            Assert.True(r.Output>=prior);
            Assert.True(r.Output>0);
            prior=r.Output;
        }
        Assert.True(Read(300,200).Output-Read(300,199).Output<Read(300,5).Output-Read(300,4).Output);
        Assert.Throws<ArgumentException>(()=>Read(249,4)); // permanent structure, not labor cap
    }

    [Fact]
    public void SharedAndSelfPressureUseOneAllocationAndOneResponse()
    {
        var a=Asset(1,4,8);var b=Asset(2,1,1);
        var alone=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,600,new[]{a});
        var mixed=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,600,new[]{a,b});
        var reversed=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,600,new[]{b,a});
        Assert.Equal(mixed.Sites.ToArray(),reversed.Sites.ToArray());
        Assert.Equal(600*mixed.AreaDenominator,mixed.UnusedNumerator+
            mixed.Sites.Aggregate(BigInteger.Zero,(s,r)=>s+r.OccupiedNumerator));
        Assert.True(mixed.Sites[0].Output<alone.Sites[0].Output);
        Assert.True(mixed.Sites[0].Output>0);
        Assert.True(mixed.Sites[1].Output>0);
        var idle=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,600,new[]{a,Asset(2,1,0)});
        Assert.True(idle.Sites[0].Output<alone.Sites[0].Output);
        Assert.Equal(BigInteger.Zero,idle.Sites[1].Output);
        var weak=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,600,new[]{a,b with {Work=0}});
        Assert.Equal(mixed.Sites[0],weak.Sites[0]);
        Assert.Equal(mixed.Sites[1].RequestedArea,weak.Sites[1].RequestedArea);
        Assert.Equal(BigInteger.Zero,weak.Sites[1].Output);
        var roomy=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,4000,new[]{a,b});
        Assert.True(roomy.Sites[0].Output<roomy.Sites[0].UnconstrainedOutput);
        Assert.True(roomy.UnusedNumerator>0);
    }

    [Fact]
    public void ExactFourthRootAndExplicitUnderutilizedUpgradeTradeoff()
    {
        var a=Asset(1,4,4) with {Natural=ulong.MaxValue,Effort=BigInteger.Pow(10,22),Work=BigInteger.Pow(10,35)};
        var c=FoundationLevelTerritorialProductivity.TechnicalCapacity(Ladder,a.Surviving);
        BigInteger av=19,reference=53,u=U,u2=u*u,n=a.Effort,g=a.Natural,w=a.Work,r=a.Reference;
        BigInteger numerator=g*g*2*n*u*c.Numerator*c.Denominator*av*w*w;
        BigInteger denominator=(c.Numerator*c.Numerator*u2*av+n*n*c.Denominator*c.Denominator*reference)*u2*u2;
        BigInteger num=numerator*numerator*(r+a.Surviving),den=denominator*denominator*r;
        var q=FoundationLevelTerritorialProductivity.Output(a,c,av,reference);
        Assert.True(BigInteger.Pow(q,4)*den<=num&&BigInteger.Pow(q+1,4)*den>num);
        var l1=Asset(1,1,1);var l2=Asset(1,2,1);
        var q1=Average(l1,U);var q2=Average(l2,U);
        // Preserving the previous peak amplitude while moving the
        // optimum can reduce output of an underutilized upgrade.
        // Record the trade-off, do not conceal or approve it as policy.
        Assert.True(q2<q1);
        Console.WriteLine($"GA_TERRITORIAL06_TRADEOFF l1_one={q1} l2_one={q2} l2_two_average={Average(l2,2*U)}");
    }
}
