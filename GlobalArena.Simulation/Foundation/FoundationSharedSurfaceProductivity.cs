using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Detached single-surface candidate. Areas must use one physical unit
// (or common integer quanta of actual area). No money-to-area conversion,
// commodity-specific penalty, new default coefficient or runtime caller.
// One canonical group per distinct physical activity/asset use; never
// create separate territory claims merely by splitting its workers.
internal static class FoundationSharedSurfaceProductivity
{
    internal sealed record Claim(ulong Activity,BigInteger InstalledArea,
        BigInteger AdditionalOperatingArea,BigInteger EffortMicro,BigInteger WorkNumerator,
        ulong NaturalOutputMicro,ulong SurvivingCapitalMoneyMicro,ulong CapitalReferenceMoneyMicro);

    // Occupied and available area have the same exact AreaDenominator.
    // Available includes unoccupied slack: it is not another allocation.
    internal sealed record Site(ulong Activity,BigInteger OccupiedNumerator,
        BigInteger AvailableNumerator,BigInteger OutputMicro);
    internal sealed record Reading(BigInteger AreaDenominator,BigInteger UnusedNumerator,
        IReadOnlyList<Site> Sites);

    internal static Reading Evaluate(BigInteger surfaceArea,IEnumerable<Claim> claims)
        =>EvaluateCore(surfaceArea,claims,false);

    // Independent response hypothesis, on exactly the same physical
    // allocation: no extra crowding until available area falls below
    // the need that could be served in isolation. No gameplay selector.
    internal static Reading EvaluateScarcityReference(BigInteger surfaceArea,IEnumerable<Claim> claims)
        =>EvaluateCore(surfaceArea,claims,true);

    internal sealed record Allocation(BigInteger Denominator,BigInteger Total,BigInteger Unused,
        IReadOnlyList<Claim> Claims,IReadOnlyList<BigInteger> Occupied);

    // Common physical allocator for the historical and revised response.
    // No productivity calculation or law selection here.
    internal static Allocation Allocate(BigInteger surfaceArea,IEnumerable<Claim> claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if(surfaceArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(surfaceArea));
        var rows=claims.OrderBy(c=>c.Activity).ToArray();
        if(rows.Select(c=>c.Activity).Distinct().Count()!=rows.Length||
            rows.Any(c=>c.Activity==0UL||c.InstalledArea.Sign<0||c.AdditionalOperatingArea.Sign<0||
                c.EffortMicro.Sign<0||c.WorkNumerator.Sign<0||c.CapitalReferenceMoneyMicro==0UL||
                c.EffortMicro.IsZero&&(!c.WorkNumerator.IsZero||!c.AdditionalOperatingArea.IsZero)))
            throw new ArgumentException("Require unique physical uses and nonnegative consistent claims.",nameof(claims));

        var fixedArea=rows.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.InstalledArea);
        if(fixedArea>surfaceArea)
            throw new ArgumentException("Exclusive installed footprints exceed physical surface.",nameof(claims));
        var free=surfaceArea-fixedArea;
        var requested=rows.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.AdditionalOperatingArea);

        // Permanent area is never redistributed by work allocation. The
        // remaining surface serves incremental, non-overlapping operating
        // claims in proportion to their physical area requirements only
        // when these exceed the remainder. Otherwise all claims fit.
        var d=BigInteger.Max(BigInteger.One,BigInteger.Max(free,requested));
        var total=surfaceArea*d;
        var occupied=rows.Select(c=>c.InstalledArea*d+c.AdditionalOperatingArea*free).ToArray();
        var unused=total-occupied.Aggregate(BigInteger.Zero,(sum,a)=>sum+a);
        if(unused.Sign<0)throw new InvalidOperationException("Surface accounting exceeded capacity.");
        return new(d,total,unused,Array.AsReadOnly(rows),Array.AsReadOnly(occupied));
    }

    private static Reading EvaluateCore(BigInteger surfaceArea,IEnumerable<Claim> claims,bool scarcityOnly)
    {
        var allocation=Allocate(surfaceArea,claims);
        var rows=allocation.Claims;
        var occupied=allocation.Occupied;
        var d=allocation.Denominator;
        var total=allocation.Total;
        var unused=allocation.Unused;
        var sites=new Site[rows.Count];
        for(int i=0;i<rows.Count;i++)
        {
            var available=occupied[i]+unused;
            var row=rows[i];
            // Cap isolated need at actual surface: a single sector
            // reproduces the native law even if its claim is excessive.
            // An active surface-dependent comparison requires a positive
            // physical claim; missing footprint data is not a free use.
            var reference=scarcityOnly?
                BigInteger.Min(total,(row.InstalledArea+row.AdditionalOperatingArea)*d):total;
            if(scarcityOnly&&reference.IsZero&&!row.EffortMicro.IsZero)
                throw new ArgumentException("Scarcity reference requires an active physical area claim.",nameof(claims));
            sites[i]=new(row.Activity,occupied[i],available,
                Output(row,BigInteger.Min(available,reference),reference));
        }
        return new(d,unused,Array.AsReadOnly(sites));
    }

    // Generalize only the crowding term of the active tile law:
    // P_i^2 = G_i^2 2 N_i (1+K_i) / (1+K_i+(N_i/t_i)^2).
    // t_i = area available to this group / actual surface area.
    // No independent second penalty; prior H remains in W, not N.
    // Exact rational arithmetic and a single final square-root floor.
    private static BigInteger Output(Claim c,BigInteger available,BigInteger total)
    {
        if(available==total)
            return FoundationTileProductivityLaw.EffectiveOutputMicro(c.NaturalOutputMicro,c.EffortMicro,
                c.SurvivingCapitalMoneyMicro,c.CapitalReferenceMoneyMicro,c.WorkNumerator);
        if(available.IsZero||c.WorkNumerator.IsZero||c.EffortMicro.IsZero||c.NaturalOutputMicro==0UL)
            return BigInteger.Zero;
        BigInteger u=FoundationTileProductivityLaw.Whole,u2=u*u;
        BigInteger r=c.CapitalReferenceMoneyMicro,a=r+c.SurvivingCapitalMoneyMicro;
        BigInteger n=c.EffortMicro,g=c.NaturalOutputMicro,w=c.WorkNumerator;
        BigInteger av2=available*available;
        BigInteger numerator=g*g*2*n*u*a*av2*w*w;
        BigInteger denominator=(a*u2*av2+r*n*n*total*total)*u2*u2;
        return FoundationInfrastructureCapitalResponse.IntegerSquareRoot(numerator/denominator);
    }
}
