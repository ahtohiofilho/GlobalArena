using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached candidate. Explicit coefficients only; no gameplay
/// default, world mutation, eligibility decision or policy serialization.
/// Inputs are normalized signed fine geography, not physical Celsius or km.</summary>
public sealed record FoundationNaturalLogisticsCostPreview(
    ulong LandBaseMicro, ulong ReliefMicro, ulong ClimateMicro,
    ulong DrainageMicro, ulong TransferMicro, bool ProgressiveDrainage = false)
{
    private const long Scale = 1_000_000L;

    // Explicit independent diffuse soil resistance. Zero preserves all
    // historical quotes. It is not a second river crossing charge.
    public ulong WetSoilMicro {get;init;}
    // Opt-in shared sampled crossing instead of the legacy center delta.
    // A two-leg variation can span up to four normalized height units.
    public bool SampledCrossingRelief {get;init;}

    public ulong WetSoil(long moisture)
    {
        if(moisture<0||moisture>Scale)throw new ArgumentOutOfRangeException(nameof(moisture));
        long excess=Math.Max(0L,moisture-Scale/2);
        return checked((ulong)((UInt128)WetSoilMicro*(ulong)excess*(ulong)excess/
            (ulong)(Scale/2)/(ulong)(Scale/2)));
    }

    private void Validate()
    {
        if (LandBaseMicro < 2UL || TransferMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(LandBaseMicro),
                "Positive land and transfer costs are required.");
    }

    // Local climate proxy: extremes of thermal index and lack of moisture.
    // The legacy coefficient describes thermal/aridity resistance.
    // Optional diffuse wet-soil resistance is independent of channel flow.
    private ulong Climate(long temperature, long moisture)
    {
        if (temperature < -Scale || temperature > Scale ||
            moisture < 0 || moisture > Scale)
            throw new ArgumentOutOfRangeException(nameof(temperature));
        BigInteger dry = Scale - moisture;
        BigInteger t = temperature;
        return checked((ulong)((BigInteger)ClimateMicro * (t * t + dry * dry) /
            ((BigInteger)Scale * Scale)));
    }

    private ulong Relief(long heightDelta)
    {
        if (heightDelta < 0 || heightDelta > (SampledCrossingRelief?4:2) * Scale)
            throw new ArgumentOutOfRangeException(nameof(heightDelta));
        return checked((ulong)((BigInteger)ReliefMicro * heightDelta / Scale));
    }

    /// <summary>sqrt(1+Q/Qref)-1: linear near zero, square-root at high
    /// flow; no river category or breakpoint. Round once in money-micro.
    /// Avoid amplifying tiny runoff with the infinite slope of sqrt(Q).</summary>
    public ulong Transverse(long flow)
    {
        if (flow < 0) throw new ArgumentOutOfRangeException(nameof(flow));
        BigInteger a = DrainageMicro;
        BigInteger reference = Scale;
        if (ProgressiveDrainage)
        {
            // k * sqrt(q) * q/(1+q), q = flow/reference.
            // One exact integer square root: low flow ~q^1.5,
            // high flow ~sqrt(q); no discrete river classes.
            BigInteger q = flow;
            BigInteger sum = reference + q;
            return checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                a * a * q * q * q / (reference * sum * sum)));
        }
        return checked((ulong)(FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            a * a * (reference + flow) / reference) - a));
    }

    public ulong Ground(long temperatureA, long moistureA, long temperatureB,
        long moistureB, long heightDelta, long flow)
    {
        Validate();
        ulong a = checked(Climate(temperatureA, moistureA)+WetSoil(moistureA)),
            b = checked(Climate(temperatureB, moistureB)+WetSoil(moistureB));
        return checked(LandBaseMicro + Relief(heightDelta) +
            (ulong)(((UInt128)a + b) / 2) + Transverse(flow));
    }

    /// <summary>Same terrestrial approach over half a logical edge, plus
    /// common modal transfer. Approach relief is the elevation difference
    /// from land center to assumed shoreline; no transverse river charge.
    /// Sea and river use exactly this same function. Actual shore geometry
    /// and possible water-side accessibility remain separate hypotheses.</summary>
    public ulong Access(long temperature, long moisture, long approachHeightDelta)
    {
        Validate();
        return checked(LandBaseMicro / 2 + Relief(approachHeightDelta) +
            (Climate(temperature, moisture)+WetSoil(moisture)) / 2 + TransferMicro);
    }
}
