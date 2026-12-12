using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationEconomicOpportunityComparisonTests
{
    private const ulong T = FoundationEconomicOpportunityComparison.MicroTurnsPerTurn;
    private static FoundationEconomicOpportunityQuote Quote(
        FoundationEconomicOpportunityKind kind, ulong id = 1UL, ulong delay = T,
        long cost = 0, long lost = 0, long gain = 0) =>
        new(kind, id, delay, cost, lost, gain);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EqualEconomicEvidenceHasEqualScore(int kind)
    {
        var q = Quote((FoundationEconomicOpportunityKind)kind, delay: 1_500_000UL, cost: 7, lost: 4, gain: 10);
        Assert.Equal(new BigInteger(22) * T,
            FoundationEconomicOpportunityComparison.Evaluate(q, 5*T).IncrementalMoneyNumerator);
    }

    [Fact]
    public void EveryCategoryCanWinWithoutPreferenceOrTurnNumber()
    {
        var all = new[] {
            Quote(FoundationEconomicOpportunityKind.Expansion, gain: 3),
            Quote(FoundationEconomicOpportunityKind.Logistics, gain: 3),
            Quote(FoundationEconomicOpportunityKind.ProductiveCapital, gain: 3),
            Quote(FoundationEconomicOpportunityKind.DemographicGrowth, gain: 3)
        };
        foreach (var candidate in all)
        {
            var quotes = all.Select(q => q.Kind == candidate.Kind ?
                q with { IncrementalNetIncomePerTurnScaled = 4 } : q).ToArray();
            Assert.Equal(candidate.Kind, FoundationEconomicOpportunityComparison.Choose(quotes, 5*T, 100)!.Quote.Kind);
            Assert.Equal(candidate.Kind, FoundationEconomicOpportunityComparison.Choose(quotes.Reverse(), 5*T, 100)!.Quote.Kind);
        }
    }

    [Fact]
    public void ContinueProductionWhenNoAffordablePositiveIncrementExists()
    {
        var quotes = new[] {
            Quote(FoundationEconomicOpportunityKind.Expansion, lost: 4, gain: 1),
            Quote(FoundationEconomicOpportunityKind.Logistics, cost: 101, gain: 100),
            Quote(FoundationEconomicOpportunityKind.ProductiveCapital, cost: 4, gain: 1)
        };
        Assert.Null(FoundationEconomicOpportunityComparison.Choose(quotes, 5*T, 100));
        Assert.Null(FoundationEconomicOpportunityComparison.Choose(Array.Empty<FoundationEconomicOpportunityQuote>(), 5*T, 100));
    }

    [Fact]
    public void DelayAndForgoneProductionAreNotRoundedToWholeTurns()
    {
        var q = Quote(FoundationEconomicOpportunityKind.Expansion, delay: 1_400_000UL, lost: 5, gain: 8);
        Assert.Equal(new BigInteger(5_800_000),
            FoundationEconomicOpportunityComparison.Evaluate(q, 3*T).IncrementalMoneyNumerator);
        Assert.Equal(new BigInteger(-5)*T,
            FoundationEconomicOpportunityComparison.Evaluate(q, T).IncrementalMoneyNumerator);
    }

    [Fact]
    public void PlanningHorizonCanChangeTheChoiceWithoutChangingGameRules()
    {
        var expansion = Quote(FoundationEconomicOpportunityKind.Expansion, gain: 4);
        var capital = Quote(FoundationEconomicOpportunityKind.ProductiveCapital, delay: 2*T, cost: 8, lost: 2, gain: 10);
        Assert.Equal(expansion, FoundationEconomicOpportunityComparison.Choose(new[] { expansion, capital }, 3*T, 10)!.Quote);
        Assert.Equal(capital, FoundationEconomicOpportunityComparison.Choose(new[] { expansion, capital }, 10*T, 10)!.Quote);
    }

    [Fact]
    public void EqualScoresHaveStableTieBreakAndAmbiguousIdentityFails()
    {
        var a = Quote(FoundationEconomicOpportunityKind.Expansion, id: 2UL, gain: 4);
        var b = a with { CandidateId = 1UL };
        Assert.Equal(b, FoundationEconomicOpportunityComparison.Choose(new[] { a, b }, 5*T, 0)!.Quote);
        Assert.Equal(b, FoundationEconomicOpportunityComparison.Choose(new[] { b, a }, 5*T, 0)!.Quote);
        Assert.Throws<ArgumentException>(() => FoundationEconomicOpportunityComparison.Choose(new[] { a, a }, 5*T, 0));
    }

    [Fact]
    public void ExactLargeMoneyAndSubUnitDifferencesRemainComparable()
    {
        var q = Quote(FoundationEconomicOpportunityKind.Logistics, delay: 1UL) with
        { IncrementalNetIncomePerTurnScaled = BigInteger.Pow(10, 40) };
        var v = FoundationEconomicOpportunityComparison.Evaluate(q, T);
        Assert.Equal(BigInteger.Pow(10, 40)*(T-1), v.IncrementalMoneyNumerator);
        var tiny = Quote(FoundationEconomicOpportunityKind.ProductiveCapital, delay: T-1, gain: 1);
        Assert.Equal(BigInteger.One, FoundationEconomicOpportunityComparison.Evaluate(tiny, T).IncrementalMoneyNumerator);
    }

    [Fact]
    public void InvalidQuotesFailClosed()
    {
        var q = Quote(FoundationEconomicOpportunityKind.Expansion);
        Assert.Throws<ArgumentException>(() => FoundationEconomicOpportunityComparison.Evaluate(q, 0UL));
        Assert.Throws<ArgumentException>(() => FoundationEconomicOpportunityComparison.Evaluate(q with { DelayMicro = 0UL }, T));
        Assert.Throws<ArgumentException>(() => FoundationEconomicOpportunityComparison.Evaluate(q with { UpfrontMoneyScaled = -1 }, T));
        Assert.Throws<ArgumentException>(() => FoundationEconomicOpportunityComparison.Evaluate(q with { ForgoneNetIncomePerTurnScaled = -1 }, T));
        Assert.Throws<ArgumentException>(() => FoundationEconomicOpportunityComparison.Choose(new[] { q }, T, -1));
    }
}
