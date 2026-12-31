using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Detached reformulation: technical capacity and finite surface are
// different constraints. Preserve the old maximum technical productivity
// for each surviving capital, not the old unconditional isolated response.
// No host default, no final density, no sector-specific pair penalty.
internal static class FoundationLevelTerritorialProductivity
{
    internal sealed record Capacity(BigInteger Numerator,BigInteger Denominator);
    internal sealed record Asset(ulong Activity,ulong Commissioned,ulong Surviving,ulong Reference,
        ulong Natural,BigInteger Effort,BigInteger Work);
    internal sealed record Site(ulong Activity,Capacity TechnicalCapacity,
        BigInteger InstalledArea,BigInteger RequestedArea,BigInteger OccupiedNumerator,
        BigInteger AvailableNumerator,BigInteger UnconstrainedOutput,BigInteger Output);
    internal sealed record Reading(BigInteger AreaDenominator,BigInteger UnusedNumerator,
        IReadOnlyList<Site> Sites);

    // At intact nominal L1..Ln, the optimum is exactly 1..n.
    // Interpolate surviving capital between explicit ladder rungs so
    // wear doesn't cause a sudden capacity cliff. Primitive through L1
    // has reference capacity one; no invented tier above the catalogue.
    internal static Capacity TechnicalCapacity(FoundationCapitalInvestmentLadder ladder,ulong stock)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        var levels=ladder.Levels;
        if(stock>levels[^1])throw new ArgumentOutOfRangeException(nameof(stock));
        if(stock<=levels[0])return new(1,1);
        for(int i=1;i<levels.Count;i++)
        {
            if(stock>levels[i])continue;
            BigInteger span=levels[i]-levels[i-1];
            return new(i*span+(stock-levels[i-1]),span);
        }
        throw new InvalidOperationException("Unreachable ladder interval.");
    }

    // Permanent footprint uses the commissioned LEVEL capacity proxy,
    // not the surviving monetary stock or nutrition. No automatic
    // release of installed land due to degradation or idle labor.
    internal static FoundationSharedSurfaceProductivity.Claim Claim(
        FoundationCapitalInvestmentLadder ladder,BigInteger workerArea,uint extentMicro,Asset asset)
    {
        if(workerArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(workerArea));
        if(extentMicro>FoundationTileProductivityLaw.Whole)throw new ArgumentOutOfRangeException(nameof(extentMicro));
        if(asset.Activity==0||asset.Reference==0||asset.Surviving>asset.Commissioned||
            asset.Effort.Sign<0||asset.Work.Sign<0||asset.Effort.IsZero&&!asset.Work.IsZero)
            throw new ArgumentException("Invalid structural asset or productive work.",nameof(asset));
        // Reuse the exact existing ladder identity; pending investment is
        // not commissioned. Intermediate surviving stock is allowed.
        int level=asset.Commissioned==0?0:ladder.Levels.ToList().IndexOf(asset.Commissioned)+1;
        if(asset.Commissioned!=0&&level==0)throw new ArgumentException("Commissioned stock is off ladder.",nameof(asset));
        BigInteger u=FoundationTileProductivityLaw.Whole;
        BigInteger installed=level==0?0:workerArea+workerArea*extentMicro*(level-1)/u;
        BigInteger coverage=(workerArea*asset.Effort+u-1)/u;
        return new(asset.Activity,installed,BigInteger.Max(0,coverage-installed),
            asset.Effort,asset.Work,asset.Natural,asset.Surviving,asset.Reference);
    }

    internal static Reading Evaluate(FoundationCapitalInvestmentLadder ladder,BigInteger workerArea,
        uint extentMicro,BigInteger surfaceArea,IEnumerable<Asset> assets)
        =>EvaluateCore(ladder,workerArea,extentMicro,surfaceArea,assets,false);

    // Detached comparison, same physical claims and allocation. Only
    // the underutilized technical response changes.
    internal static Reading EvaluateMonotone(FoundationCapitalInvestmentLadder ladder,BigInteger workerArea,
        uint extentMicro,BigInteger surfaceArea,IEnumerable<Asset> assets)
        =>EvaluateCore(ladder,workerArea,extentMicro,surfaceArea,assets,true);

    private static Reading EvaluateCore(FoundationCapitalInvestmentLadder ladder,BigInteger workerArea,
        uint extentMicro,BigInteger surfaceArea,IEnumerable<Asset> assets,bool monotone)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(assets);
        var rows=assets.OrderBy(a=>a.Activity).ToArray();
        var allocation=FoundationSharedSurfaceProductivity.Allocate(surfaceArea,
            rows.Select(a=>Claim(ladder,workerArea,extentMicro,a)));
        var sites=new Site[rows.Length];
        for(int i=0;i<rows.Length;i++)
        {
            var asset=rows[i];
            var c=allocation.Claims[i];
            var capacity=TechnicalCapacity(ladder,asset.Surviving);
            var requested=c.InstalledArea+c.AdditionalOperatingArea;
            var available=allocation.Occupied[i]+allocation.Unused;
            // Single activity can now be short of its own requested
            // area. Retain gradual cross-activity competition even
            // before aggregate saturation (potential available area).
            // One congestion term, not multiplied independent penalties.
            var reference=BigInteger.Max(allocation.Total,requested*allocation.Denominator);
            sites[i]=new(asset.Activity,capacity,c.InstalledArea,requested,allocation.Occupied[i],available,
                monotone?FoundationMonotoneLevelProductivity.Output(ladder,asset,1,1):Output(asset,capacity,1,1),
                monotone?FoundationMonotoneLevelProductivity.Output(ladder,asset,available,reference):
                    Output(asset,capacity,available,reference));
        }
        return new(allocation.Denominator,allocation.Unused,Array.AsReadOnly(sites));
    }

    // P^2 = G^2 sqrt(1+K) * 2*N*C/(C^2 + N^2*D).
    // D = max(A, own area requirement)/available surface >=1.
    // D enters once, linearly in the squared crowding term. For a
    // lone activity with increasing N and finite A, D grows as N
    // beyond coverage, so neutral total approaches a finite bound
    // rather than collapsing solely because of this formulation.
    // When D=1: peak at N=C with exactly the previous peak amplitude.
    // W is effective work (microturns times prior H micro), used once.
    // Q^4 is rational; two exact integer square roots of its quotient
    // give the final floor without rounding sqrt(1+K) or capacity.
    internal static BigInteger Output(Asset asset,Capacity capacity,BigInteger available,BigInteger reference)
    {
        if(capacity.Numerator.Sign<=0||capacity.Denominator.Sign<=0||reference.Sign<=0||
            available.Sign<0||available>reference||asset.Reference==0||asset.Effort.Sign<0||
            asset.Work.Sign<0||asset.Effort.IsZero&&!asset.Work.IsZero)
            throw new ArgumentException("Invalid technical or physical response.");
        if(available.IsZero||asset.Effort.IsZero||asset.Work.IsZero||asset.Natural==0)return 0;
        BigInteger u=FoundationTileProductivityLaw.Whole,u2=u*u;
        BigInteger n=asset.Effort,c=capacity.Numerator,d=capacity.Denominator;
        BigInteger g=asset.Natural,w=asset.Work,r=asset.Reference;
        // N=n/u, C=c/d, D=reference/available.
        BigInteger numerator=g*g*2*n*u*c*d*available*w*w;
        BigInteger denominator=(c*c*u2*available+n*n*d*d*reference)*u2*u2;
        return FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                numerator*numerator*(r+asset.Surviving)/(denominator*denominator*r)));
    }
}
