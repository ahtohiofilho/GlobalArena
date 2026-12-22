using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationTileProductivityLawTests
{
    private const ulong U=1_000_000UL;
    private static BigInteger P(BigInteger n,ulong capital=0,ulong g=U,ulong reference=U)
        =>FoundationTileProductivityLaw.AverageOutputMicro(g,n,capital,reference);
    private static BigInteger Q(BigInteger n,ulong capital=0,ulong g=U,ulong reference=U)
        =>FoundationTileProductivityLaw.TotalOutputMicro(g,n,capital,reference);

    [Fact]
    public void PrimitiveReferenceZeroWorkAndZeroNaturalYield()
    {
        Assert.Equal(new BigInteger(U),P(U));
        Assert.Equal(new BigInteger(U),Q(U));
        foreach(ulong capital in new[]{0UL,U,100*U,ulong.MaxValue})
        {
            Assert.Equal(BigInteger.Zero,P(0,capital));
            Assert.Equal(BigInteger.Zero,Q(0,capital));
            Assert.Equal(BigInteger.Zero,P(12*U,capital,0));
            Assert.Equal(BigInteger.Zero,Q(12*U,capital,0));
        }
        Assert.Throws<ArgumentOutOfRangeException>(()=>P(-1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>Q(-1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>P(0,reference:0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>Q(0,reference:0));
    }

    [Fact]
    public void CapitalMovesTechnicalOptimumWithoutHardThreshold()
    {
        foreach(ulong optimum in new[]{1UL,2UL,4UL,8UL})
        {
            ulong capital=(optimum*optimum-1)*U,n=optimum*U;
            var peak=P(n,capital);
            Assert.True(P(n-U/10,capital)<peak);
            Assert.True(P(n+U/10,capital)<peak);
            Assert.True(peak-P(n+U/10,capital)<peak-P(n+U,capital));
            Assert.Equal(P(n/2,capital),P(2*n,capital));
            Assert.True(Q(2*n,capital)>Q(n,capital));
        }
        Assert.Equal(new BigInteger(894_427),P(2*U));
        Assert.Equal(new BigInteger(1_414_213),P(2*U,3*U));
        Assert.Equal(new BigInteger(2*U),P(4*U,15*U));
        Assert.Equal(new BigInteger(8*U),Q(4*U,15*U));
    }

    [Fact]
    public void FractionalLaborAndNonConcaveThenDiminishingMarginalResponse()
    {
        foreach(ulong capital in new[]{0UL,U,3*U,15*U,100*U})
        {
            BigInteger previous=0;
            for(ulong i=1;i<=256;i++)
            {
                var n=i*U/4;
                var total=Q(n,capital);
                Assert.True(total>previous);
                previous=total;
                if(i>1)Assert.True(P(n,capital)>=P(n,capital/2));
            }
            Assert.True(Q(200*U,capital)>Q(100*U,capital));
        }
        // Q is not globally concave: its marginal initially rises,
        // then falls. Do not impose the legacy monotonic marginal rule.
        ulong k=15*U,d=U/4;
        BigInteger early=Q(d,k),next=Q(2*d,k)-early;
        Assert.True(next>early);
        Assert.True(Q(9*U,k)-Q(8*U,k)>Q(17*U,k)-Q(16*U,k));
        Assert.True(P(U/2)<P(U));
        Assert.True(Q(U/2)<Q(U));
    }

    [Fact]
    public void ExactSquareBoundsAndIndependentAggregateRounding()
    {
        foreach(var (g,n,i,r) in new (ulong,BigInteger,ulong,ulong)[]
        {
            (1_234_567,1,7,13),(1_234_567,333_333,7*U,2*U),
            (U,2*U,0,U),(ulong.MaxValue,(BigInteger)ulong.MaxValue*3,ulong.MaxValue,1),
            (ulong.MaxValue,ulong.MaxValue,ulong.MaxValue,ulong.MaxValue)
        })
        {
            BigInteger u=U,a=(BigInteger)i+r;
            BigInteger num=(BigInteger)g*g*2*n*u*a,den=a*u*u+(BigInteger)r*n*n;
            var p=P(n,i,g,r);var q=Q(n,i,g,r);
            Assert.True(p*p*den<=num && (p+1)*(p+1)*den>num);
            Assert.True(q*q*den*u*u<=num*n*n && (q+1)*(q+1)*den*u*u>num*n*n);
        }
        Assert.Equal(new BigInteger(1_788_854),Q(2*U));
        // Three standard workers: flooring P first would lose two micro-goods.
        Assert.Equal(new BigInteger(2_323_790),Q(3*U));
        Assert.Equal(new BigInteger(774_596),P(3*U));
        Assert.True(Q(3*U)>3*P(3*U));
    }

    [Fact]
    public void CapitalIsNormalizedWithoutIntermediateRoundingOrArtificialFloor()
    {
        Assert.Equal(P(3*U,7,g:U,reference:13),P(3*U,7*U,g:U,reference:13*U));
        Assert.Equal(Q(3*U,7,g:U,reference:13),Q(3*U,7*U,g:U,reference:13*U));
        Assert.True(P(U,1,g:ulong.MaxValue,reference:U)>P(U,0,g:ulong.MaxValue,reference:U));
        Assert.Equal(BigInteger.Zero,Q(1,g:1));
        Assert.True(Q((BigInteger)ulong.MaxValue*3,ulong.MaxValue,ulong.MaxValue,1)>ulong.MaxValue);
    }
}
