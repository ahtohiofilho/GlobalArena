using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationMonotoneLevelProductivityTests
{
    private const ulong U=1_000_000UL;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(8);
    private static FoundationLevelTerritorialProductivity.Asset Asset(ulong id,int level,BigInteger effort,
        ulong reference=2*U,ulong? surviving=null)
    {
        ulong stock=level==0?0UL:Ladder.Levels[level-1];
        return new(id,stock,surviving??stock,reference,U,effort,effort*U);
    }
    private static BigInteger Output(FoundationLevelTerritorialProductivity.Asset asset,int available=1,int reference=1)
        =>FoundationMonotoneLevelProductivity.Output(Ladder,asset,available,reference);
    private static BigInteger Old(FoundationLevelTerritorialProductivity.Asset asset,int available=1,int reference=1)
        =>FoundationLevelTerritorialProductivity.Output(asset,
            FoundationLevelTerritorialProductivity.TechnicalCapacity(Ladder,asset.Surviving),available,reference);

    [Fact]
    public void CapitalAndRepairNeverReduceOutputAtFixedWorkAndTerritorialPressure()
    {
        int checks=0;
        foreach(ulong monetaryReference in new[]{1UL,U,2*U,5*U,ulong.MaxValue})
        foreach(ulong effort in new[]{1UL,100_000UL,333_333UL,U/2,U,1_500_000UL,2*U,3*U,4*U,8*U,32*U})
        foreach(var pressure in new[]{(Available:1,Reference:1),(Available:3,Reference:7),(Available:1,Reference:100)})
        {
            BigInteger prior=0;
            var stocks=new SortedSet<ulong>{0,1,Ladder.Levels[0]/2};
            for(int i=0;i<Ladder.Levels.Count;i++)
            {
                ulong rung=Ladder.Levels[i];
                stocks.Add(rung-1);stocks.Add(rung);
                if(i+1<Ladder.Levels.Count)
                {
                    stocks.Add(rung+1);
                    stocks.Add(rung+(Ladder.Levels[i+1]-rung)/2);
                }
            }
            foreach(ulong stock in stocks)
            {
                var asset=Asset(1,8,effort,monetaryReference,stock);
                var actual=Output(asset,pressure.Available,pressure.Reference);
                Assert.True(actual>=prior,$"reference={monetaryReference} effort={effort} stock={stock} pressure={pressure}");
                prior=actual;
                checks++;
            }
        }
        Console.WriteLine($"GA_TERRITORIAL07_MONOTONE comparisons={checks} fractional=true fixed_pressure=true");
    }

    [Fact]
    public void UniqueUnconstrainedAverageOptimumAndOldPeakArePreservedWithoutExtraTeamBonus()
    {
        for(int level=1;level<=8;level++)
        {
            BigInteger at=(BigInteger)level*U;
            var asset=Asset(1,level,at) with {Work=(BigInteger)U*U};
            var peak=Output(asset);
            Assert.Equal(Old(asset),peak);
            for(int quarter=1;quarter<=64;quarter++)
            {
                BigInteger effort=(BigInteger)quarter*U/4;
                if(effort==at)continue;
                Assert.True(Output(asset with {Effort=effort})<peak);
            }
            foreach(int workers in new[]{level,level+1,2*level})
            {
                var over=Asset(1,level,(BigInteger)workers*U);
                Assert.Equal(Old(over,3,7),Output(over,3,7));
            }
        }
        foreach(int level in new[]{0,1})
        foreach(ulong effort in new[]{U/4,U,2*U})
        {
            var primitive=Asset(1,level,effort);
            Assert.Equal(Old(primitive,3,7),Output(primitive,3,7));
        }
        // A worn L3 at half the L2->L3 stock interval has C=2.5.
        var worn=Asset(1,3,2_500_000,surviving:3*U) with {Work=(BigInteger)U*U};
        Assert.Equal(Old(worn),Output(worn));
        Assert.True(Output(worn with {Effort=2*U})<Output(worn));
        Assert.True(Output(worn with {Effort=3*U})<Output(worn));
    }

    [Fact]
    public void UpgradeWitnessRetainsTechnicalGainWithoutChangingPeakOrTerritorialAccounting()
    {
        var l1=Asset(1,1,U);var l2=Asset(1,2,U);
        Assert.True(Old(l2)<Old(l1));
        Assert.True(Output(l2)>Output(l1));
        Assert.Equal(Old(l1),Output(l1));
        var peak=Asset(1,2,2*U);
        Assert.Equal(Old(peak),Output(peak));
        var mixed=new[]{Asset(1,5,2*U),Asset(2,2,U)};
        var old=FoundationLevelTerritorialProductivity.Evaluate(Ladder,100,500_000,600,mixed);
        var next=FoundationLevelTerritorialProductivity.EvaluateMonotone(Ladder,100,500_000,600,mixed);
        Assert.Equal(old.AreaDenominator,next.AreaDenominator);
        Assert.Equal(old.UnusedNumerator,next.UnusedNumerator);
        Assert.Equal(old.Sites.Select(x=>(x.InstalledArea,x.RequestedArea,x.OccupiedNumerator,x.AvailableNumerator)).ToArray(),
            next.Sites.Select(x=>(x.InstalledArea,x.RequestedArea,x.OccupiedNumerator,x.AvailableNumerator)).ToArray());
        Assert.All(next.Sites,s=>Assert.True(s.Output<=s.UnconstrainedOutput));
        Assert.Equal(next.Sites.ToArray(),FoundationLevelTerritorialProductivity.EvaluateMonotone(
            Ladder,100,500_000,600,mixed.Reverse()).Sites.ToArray());
        var alone=FoundationLevelTerritorialProductivity.EvaluateMonotone(Ladder,100,500_000,300,new[]{Asset(1,4,4*U)});
        Assert.True(Assert.Single(alone.Sites).Output<alone.Sites[0].UnconstrainedOutput);
        Assert.Throws<ArgumentException>(()=>FoundationLevelTerritorialProductivity.EvaluateMonotone(
            Ladder,100,500_000,249,new[]{Asset(1,4,U)}));
        Console.WriteLine($"GA_TERRITORIAL07_UPGRADE old_l1={Old(l1)} old_l2={Old(l2)} revised_l1={Output(l1)} revised_l2={Output(l2)} l2_two={Output(peak)} two_l1={2*Output(l1)}");
    }

    [Fact]
    public void ExactFractionalUnderloadRootAndNutritionIsAppliedOnce()
    {
        var asset=Asset(1,5,2_345_678,ulong.MaxValue) with
            {Natural=ulong.MaxValue,Work=BigInteger.Pow(10,35)};
        BigInteger u=U,u2=u*u,n=asset.Effort,c=5,m=n,v=19,t=53;
        // Utilized stock lies in L2-L3; retain its fractional numerator.
        BigInteger utilized=2*U*u+2*U*(n-2*u);
        BigInteger r=asset.Reference,td=2*u*r,tn=td+u*asset.Surviving+utilized;
        BigInteger g=asset.Natural,w=asset.Work;
        BigInteger numerator=g*g*w*w*2*n*m*(c*c*u2+n*n)*v;
        BigInteger denominator=u2*u2*(m*m+n*n)*(c*c*u2*v+n*n*t);
        BigInteger num=numerator*numerator*tn,den=denominator*denominator*td;
        var q=Output(asset,19,53);
        Assert.True(BigInteger.Pow(q,4)*den<=num&&BigInteger.Pow(q+1,4)*den>num);
        Assert.InRange(Output(asset with {Work=2*w},19,53),2*q,2*q+1);
        Assert.Equal(BigInteger.Zero,Output(asset with {Work=0}));
        Assert.Equal(BigInteger.Zero,Output(asset with {Natural=0}));
        Assert.Equal(BigInteger.Zero,Output(asset,0,1));
        Assert.Throws<ArgumentException>(()=>Output(asset with {Effort=0}));
    }

    [Fact]
    public void FixedWorkComparisonDoesNotRequireBaseTwoOrAdditionalSectorCoefficients()
    {
        var ladder=new FoundationCapitalInvestmentLadder(new ulong[]{7,11,100,101,999});
        foreach(int effort in new[]{250_000,1_000_000,1_750_000,4_000_000,8_000_000})
        {
            BigInteger previous=0;
            for(ulong stock=0;stock<=999;stock++)
            {
                var asset=new FoundationLevelTerritorialProductivity.Asset(1,999,stock,11,U,effort,(BigInteger)effort*U);
                var next=FoundationMonotoneLevelProductivity.Output(ladder,asset,13,29);
                Assert.True(next>=previous);
                previous=next;
            }
        }
    }
}
