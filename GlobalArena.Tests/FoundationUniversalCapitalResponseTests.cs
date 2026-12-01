using System.Numerics;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationUniversalCapitalResponseTests
{
    private readonly ITestOutputHelper _output;
    public FoundationUniversalCapitalResponseTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(1_000_000U, 0UL, 1_000_000UL, 1_000_000UL)]
    [InlineData(200_000U, 0UL, 200_000UL, 5_000_000UL)]
    [InlineData(20_000U, 0UL, 20_000UL, 50_000_000UL)]
    [InlineData(200_000U, 210_000UL, 500_000UL, 2_000_000UL)]
    [InlineData(20_000U, 249_600UL, 500_000UL, 2_000_000UL)]
    public void ExactExamples(uint efficiency, ulong investment, ulong output, ulong cost)
    {
        Assert.Equal(output, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            1_000_000UL, investment, 1_000_000UL, efficiency));
        Assert.Equal(cost, FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            1_000_000UL, investment, 1_000_000UL, efficiency));
    }

    [Fact]
    public void AllFloorsAreExactAndLegacySpecializationIsPreserved()
    {
        uint[] efficiencies = { 1U, 20_000U, 150_000U, 500_000U, 1_000_000U };
        ulong[] capital = { 0UL, 1UL, 123_456UL, 1_000_000UL, 3_000_000UL, ulong.MaxValue };
        ulong[] references = { 1UL, 1_000_000UL, ulong.MaxValue };
        ulong[] geography = { 1UL, 13UL, 100_000UL, 1_000_000UL };
        int cases = 0;
        foreach (uint s in efficiencies)
        foreach (ulong i in capital)
        foreach (ulong k in references)
        foreach (ulong g in geography)
        {
            BigInteger scaleSquared = BigInteger.Pow(1_000_000, 2);
            BigInteger numerator = (BigInteger)k * s * s + (BigInteger)i * scaleSquared;
            BigInteger denominator = (BigInteger)k * scaleSquared;
            BigInteger g2 = (BigInteger)g * g;
            ulong q = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(g, i, k, s);
            ulong c = FoundationInfrastructureCapitalResponse.ProjectUnitCost(g, i, k, s);
            BigInteger q2 = (BigInteger)q * q;
            BigInteger qNext = (BigInteger)q + 1;
            Assert.True(q2 * denominator <= g2 * numerator);
            Assert.True(qNext * qNext * denominator > g2 * numerator);
            BigInteger c2 = (BigInteger)c * c;
            BigInteger cNext = (BigInteger)c + 1;
            Assert.True(c >= 1UL);
            Assert.True(c == 1UL || c2 * numerator <= g2 * denominator);
            Assert.True(cNext * cNext * numerator > g2 * denominator);
            if (s == 1_000_000U)
            {
                Assert.Equal(q, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(g, i, k));
                Assert.Equal(c, FoundationInfrastructureCapitalResponse.ProjectUnitCost(g, i, k));
                if (i == 0UL) { Assert.Equal(g, q); Assert.Equal(g, c); }
            }
            Assert.Equal(0UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(0UL, i, k, s));
            cases++;
        }
        _output.WriteLine($"R238E1C_EXACT_PASS cases={cases} legacy=true production=true freight=true");
    }

    [Theory]
    [InlineData(20_000U)]
    [InlineData(150_000U)]
    [InlineData(500_000U)]
    [InlineData(1_000_000U)]
    public void PositivePrimitiveAccessAndDiminishingReturns(uint s)
    {
        const ulong g = 1_000_000UL, k = 1_000_000UL;
        ulong q0 = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(g, 0UL, k, s);
        Assert.Equal((ulong)s, q0);
        ulong lastQ = q0, lastC = FoundationInfrastructureCapitalResponse.ProjectUnitCost(g, 0UL, k, s);
        ulong firstGain = 0UL, lastGain = ulong.MaxValue;
        for (ulong step = 1; step <= 20; step++)
        {
            ulong i = step * k;
            ulong q = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(g, i, k, s);
            ulong c = FoundationInfrastructureCapitalResponse.ProjectUnitCost(g, i, k, s);
            Assert.True(q > lastQ);
            Assert.True(c < lastC);
            ulong gain = q - lastQ;
            if (step == 1) firstGain = gain;
            Assert.True(gain <= lastGain);
            lastGain = gain;
            lastQ = q;
            lastC = c;
            Assert.Equal(q, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(g, i * 100UL, k * 100UL, s));
            Assert.Equal(c, FoundationInfrastructureCapitalResponse.ProjectUnitCost(g, i * 100UL, k * 100UL, s));
        }
        Assert.True(firstGain > lastGain);
    }

    [Fact]
    public void InvalidParametersAndFinitePrecisionAreExplicit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(1UL, 0UL, 1UL, 0U));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationInfrastructureCapitalResponse.ProjectUnitCost(1UL, 0UL, 1UL, 1_000_001U));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(0UL, 0UL, 0UL, 1U));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationInfrastructureCapitalResponse.ProjectUnitCost(0UL, 1UL, 1UL, 1U));
        Assert.Throws<OverflowException>(() => FoundationInfrastructureCapitalResponse.ProjectUnitCost(ulong.MaxValue, 0UL, 1UL, 1U));
        Assert.Throws<OverflowException>(() => FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(ulong.MaxValue, ulong.MaxValue, 1UL, 1U));
        // Sub-micro output may round to zero; no artificial production floor.
        Assert.Equal(0UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(1UL, 0UL, 1UL, 1U));
        Assert.Equal(ulong.MaxValue, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(ulong.MaxValue, 0UL, 1UL, 1_000_000U));
    }
}
