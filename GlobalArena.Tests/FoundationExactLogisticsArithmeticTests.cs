using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationExactLogisticsArithmeticTests
{
    [Fact]
    public void FractionalCapacityDoesNotBecomeOneCargoQuantumInCongestion()
    {
        var capacity=new FoundationFractionalCargo(1UL,4UL);
        Assert.Equal(capacity,new FoundationFractionalCargo(25UL,100UL));
        Assert.Equal(1UL,capacity.Ceiling());
        var rate=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(100,1,capacity,500_000);
        // 100 * (1 + (1/2)*4^4) = 12900, not 150.
        Assert.Equal(12_900UL,rate.ToUInt64());
        Assert.Equal(150UL,FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(100,1,1,500_000));
        var profile=new FoundationLogisticsResourceProfile(
            new(FoundationLogisticsResourceKind.OpenWaterBorder,1,2),100,100,1,500_000)
            {FractionalReference=capacity};
        var load=new FoundationLogisticsResourceLoad(profile.Resource,1);
        var next=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(new[]{profile},new[]{load},1));
        Assert.Equal(12_900UL,next.ForwardNextRateHalfMicro);
        Assert.Equal(capacity,next.Profile.FractionalReference!.Value);
        Assert.Equal(100UL,Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
            new[]{profile},Array.Empty<FoundationLogisticsResourceLoad>(),1,new[]{next})).ForwardNextRateHalfMicro);
        Assert.Throws<ArgumentException>(()=>FoundationLogisticsResourceCongestionPreview.Next(
            new[]{profile with {NaturalReferenceCargoMicro=2}},new[]{load},1));
    }

    [Fact]
    public void WideMoneyPromotesAndDemotesExactlyWithoutOverflowOrSaturation()
    {
        var one=new FoundationWideMoney(1);
        var max64=new FoundationWideMoney(ulong.MaxValue);
        var over64=max64+one;
        Assert.Equal((byte)1,over64.Tier);
        Assert.Equal(BigInteger.One<<64,over64.Exact);
        Assert.Equal(max64,over64-one);
        var max128=FoundationWideMoney.From((BigInteger)UInt128.MaxValue);
        var over128=max128+one;
        Assert.Equal((byte)2,over128.Tier);
        Assert.Equal(BigInteger.One<<128,over128.Exact);
        Assert.Equal(max128,over128-one);
        Assert.Equal((byte)1,(over128-one).Tier);
        Assert.Equal((byte)0,(over64-max64).Tier);
        Assert.True(max64<over64&&over64<over128);
        Assert.Throws<OverflowException>(()=>over64.ToUInt64());
        Assert.Throws<ArgumentOutOfRangeException>(()=>one-over64);
        Assert.Equal(default,one-one);
        Assert.Equal(over128,FoundationWideMoney.From(over128.Exact));
        Assert.Equal((BigInteger.One<<127),over128.CeilingDivide(2).Exact);
        Assert.Equal(new BigInteger(4),new FoundationWideMoney(10).CeilingDivide(3).Exact);
        Assert.Equal((byte)1,FoundationWideMoney.Relax(over128,default,2).Tier);
        Assert.Equal(BigInteger.One<<127,FoundationWideMoney.Relax(default,over128,2).Exact);
    }

    [Theory]
    [InlineData(1UL,1UL)]
    [InlineData(1_000_000UL,2_000_000UL)]
    [InlineData(100_000_000UL,1_000_000UL)]
    public void OrdinaryIntegerRatesAndRelaxationAreIdentical(ulong cargo,ulong capacity)
    {
        const ulong free=25_000;
        const uint sensitivity=500_000;
        var rational=new FoundationFractionalCargo(capacity,1);
        ulong old=FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(free,cargo,capacity,sensitivity);
        var wide=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(free,cargo,rational,sensitivity);
        Assert.Equal(old,wide.ToUInt64());
        ulong prior=12345;
        Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(free,prior,cargo,capacity,sensitivity,4),
            FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,new(prior),cargo,rational,sensitivity,4).ToUInt64());
    }

    [Fact]
    public void ExtremePositiveCutHasFiniteExactRateAndRecoversWhenIdle()
    {
        var capacity=SuefAquaticWidthCapacity.ExactForQuanta(1,1_000_000_000_000L,100_000_000UL);
        Assert.Equal(new FoundationFractionalCargo(1UL,10_000UL),capacity);
        const ulong free=50_000,load=100_000_000;
        var rate=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(free,load,capacity,500_000);
        var expected=new BigInteger(free)+25_000*BigInteger.Pow(new BigInteger(load)*10_000,4);
        Assert.Equal(expected,rate.Exact);
        Assert.Equal((byte)2,rate.Tier);
        var surcharge=FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,default,load,capacity,500_000,1);
        Assert.Equal(expected-free,surcharge.Exact);
        var idle=FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,surcharge,0,capacity,500_000,4);
        Assert.Equal(surcharge.Exact-(surcharge.Exact+3)/4,idle.Exact);
        Assert.Equal(default,FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,idle,0,capacity,500_000,1));
        Console.WriteLine($"GA_WIDE_CONGESTION numerator={capacity.Numerator} denominator={capacity.Denominator} rate={rate.Exact} tier={rate.Tier} recovered=true");
    }

    [Fact]
    public void ExactSharedUpdateKeepsWideHistoryAcrossRebaseAndDormantDecay()
    {
        var fraction=new FoundationFractionalCargo(1UL,10_000UL);
        var profile=new FoundationLogisticsResourceProfile(
            new(FoundationLogisticsResourceKind.OpenWaterBorder,1,2),50_000,50_000,1,500_000)
            {FractionalReference=fraction};
        var empty=new Dictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)>();
        var loaded=Assert.Single(FoundationLogisticsResourceCongestionPreview.NextSparseExact(new[]{profile},
            new[]{new FoundationLogisticsResourceLoad(profile.Resource,100_000_000UL)},1,empty));
        Assert.True(loaded.RequiresWideRate);
        Assert.Equal((byte)2,loaded.ForwardExact.Tier);
        Assert.Equal(FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(
            50_000,100_000_000UL,fraction,500_000),loaded.ForwardExactRate);
        Assert.Throws<OverflowException>(()=>loaded.ForwardNextSurchargeHalfMicro);
        Assert.Equal(loaded,FoundationLogisticsResourceCongestionPreview.RebaseOpening(profile,loaded));
        var changed=loaded with {ForwardExact=loaded.ForwardExact+new FoundationWideMoney(1)};
        Assert.NotEqual(loaded,changed);
        // No wrap, clamp, or change to the existing relaxation law.
        var prior=new Dictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)>
            {{profile.Resource,(loaded.ForwardExact,loaded.ReverseExact)}};
        var dormant=Assert.Single(FoundationLogisticsResourceCongestionPreview.NextSparseExact(new[]{profile},
            Array.Empty<FoundationLogisticsResourceLoad>(),4,prior));
        Assert.Equal(loaded.ForwardExact.Exact-(loaded.ForwardExact.Exact+3)/4,dormant.ForwardExact.Exact);
        Assert.Equal(0UL,dormant.ObservedCargoMicro);
        var cleared=Assert.Single(FoundationLogisticsResourceCongestionPreview.NextSparseExact(new[]{profile},
            Array.Empty<FoundationLogisticsResourceLoad>(),1,prior));
        Assert.False(cleared.HasSurcharge);
        Assert.Equal(50_000UL,cleared.ForwardNextRateHalfMicro);
        // Retain source-compatible legacy init semantics.
        var legacy=cleared with {ForwardNextSurchargeHalfMicro=7UL};
        Assert.Equal(new FoundationWideMoney(7),legacy.ForwardExact);
        Assert.Equal(50_007UL,legacy.ForwardNextRateHalfMicro);
    }


    [Fact]
    public void DiagnosticScopeCountsTiersAndPromotionWithoutChangingValues()
    {
        var small=new FoundationWideMoney(ulong.MaxValue);
        using var diagnostic=FoundationAdaptiveMoneyDiagnostics.Begin();
        var medium=small+new FoundationWideMoney(1UL);
        var large=FoundationWideMoney.From(BigInteger.One<<128);
        var larger=large+medium;
        var back=medium-new FoundationWideMoney(1UL);
        Assert.Equal((byte)1,medium.Tier);
        Assert.Equal((byte)2,larger.Tier);
        Assert.Equal(small,back);
        Assert.Equal(1L,diagnostic.Ops(FoundationAdaptiveMoneyDiagnostics.Operation.Add,1));
        Assert.Equal(1L,diagnostic.Ops(FoundationAdaptiveMoneyDiagnostics.Operation.Add,2));
        Assert.Equal(1L,diagnostic.Ops(FoundationAdaptiveMoneyDiagnostics.Operation.Subtract,1));
        Assert.Equal(1L,diagnostic.Ops(FoundationAdaptiveMoneyDiagnostics.Operation.Import,2));
        Assert.Equal(1L,diagnostic.Promotions);
        Assert.Equal(1L,diagnostic.Demotions);
        diagnostic.Dispose();
        _=small+new FoundationWideMoney(1UL);
        Assert.Equal(1L,diagnostic.Promotions);
        using var fresh=FoundationAdaptiveMoneyDiagnostics.Begin();
        Assert.Equal(0L,fresh.TotalOperations(1));
    }


    [Fact]
    public void CompactAdaptiveMagnitudeMatchesIndependentBigIntegerOracle()
    {
        var values=new List<BigInteger>{0,1,2,ulong.MaxValue-1UL,ulong.MaxValue,
            BigInteger.One<<64,(BigInteger.One<<64)+1,(BigInteger.One<<127),
            (BigInteger.One<<128)-1,BigInteger.One<<128,(BigInteger.One<<128)+1,
            (BigInteger.One<<512)-1,BigInteger.One<<512};
        var random=new Random(170819);
        for(int i=0;i<180;i++)
        {
            var bytes=new byte[new[]{8,16,17,64}[i%4]];
            random.NextBytes(bytes);values.Add(new BigInteger(bytes,isUnsigned:true));
        }
        byte Tier(BigInteger n)=>n<=ulong.MaxValue?(byte)0:n<=(BigInteger)UInt128.MaxValue?(byte)1:(byte)2;
        void Check(FoundationWideMoney actual,BigInteger expected)
        {
            Assert.Equal(expected,actual.Exact);
            Assert.Equal(Tier(expected),actual.Tier);
            var imported=FoundationWideMoney.From(expected);
            Assert.Equal(imported,actual);
            Assert.Equal(imported.GetHashCode(),actual.GetHashCode());
            if(expected<=ulong.MaxValue)Assert.Equal((ulong)expected,actual.ToUInt64());
            else Assert.Throws<OverflowException>(()=>actual.ToUInt64());
        }
        foreach(var n in values)
        {
            var a=FoundationWideMoney.From(n);
            Check(a,n);
            foreach(var m in values.Take(13).Append(values[random.Next(values.Count)]))
            {
                var b=FoundationWideMoney.From(m);
                Assert.Equal(Math.Sign(n.CompareTo(m)),Math.Sign(a.CompareTo(b)));
                Check(a+b,n+m);
                if(n>=m)Check(a-b,n-m);
                else Assert.Throws<ArgumentOutOfRangeException>(()=>a-b);
                uint divisor=(uint)random.Next(1,int.MaxValue);
                Check(a.CeilingDivide(divisor),(n+divisor-1)/divisor);
                BigInteger delta=BigInteger.Abs(m-n);
                var expected=n+(m>=n?1:-1)*((delta+divisor-1)/divisor);
                Check(FoundationWideMoney.Relax(a,b,divisor),expected);
            }
        }
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationWideMoney.From(-BigInteger.One));
        Assert.Throws<ArgumentOutOfRangeException>(()=>default(FoundationWideMoney).CeilingDivide(0));
        int bytesActual=System.Runtime.CompilerServices.Unsafe.SizeOf<FoundationWideMoney>();
        Assert.True(bytesActual<=24);
        Console.WriteLine($"GA_COMPACT_MONEY bytes={bytesActual} old_x64_bytes=48 values={values.Count} oracle=true");
    }

}
