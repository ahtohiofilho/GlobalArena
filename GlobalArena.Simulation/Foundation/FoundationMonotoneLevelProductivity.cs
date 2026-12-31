using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Detached alternative to #2094. Keep the old peak amplitude, capacity,
// overutilized response and physical scarcity; change only the technical
// underutilization limb. No host default or sector-specific parameter.
internal static class FoundationMonotoneLevelProductivity
{
    internal static BigInteger Output(FoundationCapitalInvestmentLadder ladder,
        FoundationLevelTerritorialProductivity.Asset asset,BigInteger available,BigInteger reference)
    {
        var capacity=FoundationLevelTerritorialProductivity.TechnicalCapacity(ladder,asset.Surviving);
        if(reference.Sign<=0||available.Sign<0||available>reference||asset.Reference==0||
            asset.Effort.Sign<0||asset.Work.Sign<0||asset.Effort.IsZero&&!asset.Work.IsZero)
            throw new ArgumentException("Invalid technical or physical response.");
        if(available.IsZero||asset.Effort.IsZero||asset.Work.IsZero||asset.Natural==0)return 0;

        BigInteger u=FoundationTileProductivityLaw.Whole,u2=u*u;
        BigInteger n=asset.Effort,c=capacity.Numerator,d=capacity.Denominator;
        BigInteger matched=BigInteger.Max(u,n);
        // At and above technical capacity, or at primitive/L1 capacity,
        // preserve the exact prior response at every territorial pressure.
        if(matched*d>=c*u)
            return FoundationLevelTerritorialProductivity.Output(asset,capacity,available,reference);

        // Below capacity, the workforce can utilize the stock at its
        // matching level; remaining capital is partially productive.
        // Inverse of the existing continuous ladder, in exact microturn
        // units. The arithmetic midpoint is one explicit hypothesis,
        // not measured technology data or a calibrated per-sector weight.
        int low=checked((int)(matched/u)); // 1 <= low < ladder count
        BigInteger lower=ladder.Levels[low-1],upper=ladder.Levels[low];
        BigInteger utilized=lower*u+(upper-lower)*(matched-low*u);
        BigInteger r=asset.Reference;
        BigInteger techDen=2*u*r,techNum=techDen+u*asset.Surviving+utilized;

        // P^2 = G^2 sqrt(1+K_eff) * f(N,M) *
        //       (C^2+N^2)/(C^2+N^2 D),
        // M=max(1,N) here, f=2NM/(M^2+N^2);
        // K_eff=(I+I_matched)/(2R), D=reference/available.
        // D appears in exactly one denominator; same pressure as #2094.
        // At N=C the two limbs coincide. At fixed N and D the new
        // underloaded limb is nondecreasing in surviving stock, and the
        // old overloaded limb is nondecreasing until this boundary.
        // At D=1 the unique continuous average peak remains N=C;
        // its amplitude is identical to #2094. Q^4 is rational.
        BigInteger technicalBase=c*c*u2+n*n*d*d;
        BigInteger physicalBase=c*c*u2*available+n*n*d*d*reference;
        BigInteger g=asset.Natural,w=asset.Work;
        BigInteger numerator=g*g*w*w*2*n*matched*technicalBase*available;
        BigInteger denominator=u2*u2*(matched*matched+n*n)*physicalBase;
        return FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                numerator*numerator*techNum/(denominator*denominator*techDen)));
    }
}
