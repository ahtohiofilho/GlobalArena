using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Detached density-one hypothesis. Pressure is dimensionless and unbounded,
// NOT exclusive occupied area. No land allocation or footprint admission.
// Linear logistics has no input here: its construction, maintenance and
// flow costs remain in the existing independent logistics law.
internal static class FoundationContinuousTerritorialProductivity
{
    internal const ulong ReferenceDensity=1;
    internal sealed record Use(FoundationLevelTerritorialProductivity.Asset Asset,
        uint ContributionMicro,uint ExposureMicro);
    internal sealed record Site(ulong Activity,int CommissionedLevel,BigInteger PressureNumerator,
        BigInteger CongestionNumerator,BigInteger CongestionDenominator,
        BigInteger TechnicalOutput,BigInteger Output);
    internal sealed record Reading(BigInteger PressureDenominator,BigInteger TotalPressureNumerator,
        IReadOnlyList<Site> Sites);

    // For positive dry surface A and common reference Aref:
    // T_i = contribution_i * L_i * (N_i+1)/2 * Aref/A.
    // D_i = 1 + exposure_i * sum(T_j), including its own pressure.
    // Both fractions are supplied explicitly, never inferred from price
    // or from a pair of commodities. All units share one pressure pool.
    internal static Reading Evaluate(FoundationCapitalInvestmentLadder ladder,
        BigInteger referenceArea,BigInteger dryArea,IEnumerable<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(uses);
        if(referenceArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(referenceArea));
        if(dryArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(dryArea),
            "Require a real positive terrestrial surface, not a minimum area fabricated by the model.");
        var rows=uses.OrderBy(r=>r.Asset.Activity).ToArray();
        BigInteger u=FoundationTileProductivityLaw.Whole;
        if(rows.Any(r=>r.Asset.Activity==0||r.Asset.Commissioned==0||
            r.Asset.Surviving>r.Asset.Commissioned||r.Asset.Reference==0||
            r.Asset.Effort.Sign<0||r.Asset.Work.Sign<0||
            r.Asset.Effort.IsZero&&!r.Asset.Work.IsZero||
            r.ContributionMicro>FoundationTileProductivityLaw.Whole||
            r.ExposureMicro>FoundationTileProductivityLaw.Whole)||
            rows.Select(r=>r.Asset.Activity).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require distinct valid installed productive groups and explicit intensity fractions.");
        var levels=ladder.Levels.ToArray();
        var denomin=2*u*u*dryArea;
        var pressures=new BigInteger[rows.Length];
        var installedLevels=new int[rows.Length];
        for(int i=0;i<rows.Length;i++)
        {
            int level=Array.BinarySearch(levels,rows[i].Asset.Commissioned)+1;
            if(level<=0)throw new ArgumentException("Require a commissioned ladder rung.");
            installedLevels[i]=level;
            pressures[i]=referenceArea*level*(rows[i].Asset.Effort+u)*rows[i].ContributionMicro;
        }
        var total=pressures.Aggregate(BigInteger.Zero,(sum,t)=>sum+t);
        var sites=new Site[rows.Length];
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            BigInteger dDen=denomin*u;
            BigInteger dNum=dDen+total*row.ExposureMicro;
            // Reuse the verified #2095 technology, optimum and prior
            // nutrition work. One pressure term in its denominator.
            // No actual area allocation, second yield multiplier, or
            // saturation veto. Reduce exact fractions before the root.
            var gcd=BigInteger.GreatestCommonDivisor(dDen,dNum);
            dDen/=gcd;dNum/=gcd;
            sites[i]=new(row.Asset.Activity,installedLevels[i],pressures[i],dNum,dDen,
                FoundationMonotoneLevelProductivity.Output(ladder,row.Asset,1,1),
                FoundationMonotoneLevelProductivity.Output(ladder,row.Asset,dDen,dNum));
        }
        return new(denomin,total,Array.AsReadOnly(sites));
    }
}
