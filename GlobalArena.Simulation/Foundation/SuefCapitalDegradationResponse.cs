using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached candidate for capital degradation. Explicit dimensionless
/// weights and per-turn inertia; no default calibration or authority.</summary>
internal static class SuefCapitalDegradationResponse
{
    // Reuse the native root comparison's 64 binary fractional bits.
    internal static readonly BigInteger Scale=BigInteger.One<<64;
    internal sealed record Weight(CommodityId Item,ulong Value);
    internal sealed record Response(BigInteger FulfilledNumerator,BigInteger FulfilledDenominator,
        BigInteger IntensityScaled);
    internal sealed record Inertia(ulong Numerator,ulong Denominator);
    internal sealed record Carry(BigInteger Numerator,BigInteger Denominator);
    internal sealed record Step(ulong OpeningCapitalMicro,ulong LostCapitalMicro,
        ulong SurvivingCapitalMicro,Carry Residual);

    // Input is the existing per-asset, per-good normalized material reading.
    // All positive needs must have a positive explicit dimensionless weight.
    // No pricing of missing goods or summation of heterogeneous raw units.
    internal static Response Evaluate(IEnumerable<SuefSustainabilityPressure.Material> materials,
        IEnumerable<Weight> weights)
    {
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(weights);
        var rows=materials.ToArray();
        var basket=weights.ToArray();
        if(rows.Any(r=>r is null || !r.Item.IsValid || r.DemandMicro.Sign<=0 ||
            r.Denominator.Sign<=0 || r.FulfilledNumerator.Sign<0 || r.UnmetNumerator.Sign<0 ||
            r.FulfilledNumerator+r.UnmetNumerator!=r.Denominator ||
            r.Asset.Worker.HasValue || (r.Asset.Target.HasValue?1:0)+(r.Asset.Edge.HasValue?1:0)+(r.Asset.Industry.HasValue?1:0)+(r.Asset.MilitaryUnit.HasValue?1:0)!=1 ||
            r.Asset.Industry.HasValue!=r.Asset.IndustrialNode.HasValue) ||
            rows.Select(r=>r.Asset).Distinct().Count()>1 ||
            rows.Select(r=>r.Item).Distinct().Count()!=rows.Length ||
            basket.Any(w=>w is null || !w.Item.IsValid || w.Value==0UL) ||
            basket.Select(w=>w.Item).Distinct().Count()!=basket.Length ||
            !rows.Select(r=>r.Item).ToHashSet().SetEquals(basket.Select(w=>w.Item)))
            throw new ArgumentException("Require one capital asset with explicit positive weights for each actual need.");
        if(rows.Length==0) return new(BigInteger.One,BigInteger.One,BigInteger.Zero);
        var byItem=basket.ToDictionary(w=>w.Item,w=>w.Value);
        BigInteger n=BigInteger.Zero,d=BigInteger.One,total=BigInteger.Zero;
        foreach(var r in rows)
        {
            ulong weight=byItem[r.Item];
            total+=weight;
            n=n*r.Denominator+r.FulfilledNumerator*weight*d;
            d*=r.Denominator;
            var gcd=BigInteger.GreatestCommonDivisor(n,d);
            n/=gcd; d/=gcd;
        }
        d*=total;
        var reduce=BigInteger.GreatestCommonDivisor(n,d);
        n/=reduce; d/=reduce;
        return FromFulfillment(n,d);
    }

    internal static Response FromFulfillment(BigInteger numerator,BigInteger denominator)
    {
        if(denominator.Sign<=0 || numerator.Sign<0 || numerator>denominator)
            throw new ArgumentOutOfRangeException(nameof(numerator));
        var gcd=BigInteger.GreatestCommonDivisor(numerator,denominator);
        numerator/=gcd; denominator/=gcd;
        // Complement of floor(sqrt(x)*Scale): a positive deficit is not
        // erased by root quantization. Error < 1/Scale; no gameplay floor.
        var root=FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
            numerator*Scale*Scale/denominator);
        return new(numerator,denominator,Scale-root);
    }

    internal static Step Advance(ulong installed,Response response,Inertia inertia,Carry? previous=null)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(inertia);
        if(inertia.Denominator==0UL || inertia.Numerator==0UL ||
            inertia.Numerator>inertia.Denominator || response!=FromFulfillment(
                response.FulfilledNumerator,response.FulfilledDenominator))
            throw new ArgumentException("Require a valid root response and explicit positive bounded per-turn inertia.");
        BigInteger denominator=Scale*inertia.Denominator;
        var carry=previous?.Numerator??BigInteger.Zero;
        if(carry.Sign<0 || carry>=denominator || (previous is not null && previous.Denominator!=denominator) ||
            (installed==0UL && !carry.IsZero))
            throw new ArgumentException("Residual must belong to the same fixed inertia denominator and living stock.");
        var numerator=(BigInteger)installed*inertia.Numerator*response.IntensityScaled+carry;
        var loss=BigInteger.DivRem(numerator,denominator,out var residual);
        if(loss>installed) throw new InvalidOperationException("Loss exceeds surviving capital.");
        ulong lost=checked((ulong)loss);
        ulong surviving=installed-lost;
        return new(installed,lost,surviving,new(surviving==0UL?BigInteger.Zero:residual,denominator));
    }
}
