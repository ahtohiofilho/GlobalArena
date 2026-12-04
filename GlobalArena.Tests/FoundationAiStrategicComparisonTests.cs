using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationAiStrategicComparisonTests
{
    private const ulong T=1_000_000UL;
    private static readonly PhysicalTacticalTileId Source=new(new GoldbergParameters(18,0),new(1UL));
    private static readonly PhysicalTacticalTileId Destination=new(new GoldbergParameters(18,0),new(2UL));

    private static FoundationEconomicOpportunityQuote Q(FoundationEconomicOpportunityKind kind,
        ulong id=1UL,long gain=10,long cost=0,long lost=0,ulong delay=T) =>
        new(kind,id,delay,cost,lost,gain);
    private static FoundationAiExpansionEstimate Expansion(ulong id=1UL,long gain=10,
        bool partial=false,bool missing=false,long cost=0) =>
        new(id,new PhysicalWorkerId(1UL),new(Source,Destination,0,0,T),
            0,missing?null:new BigInteger(gain),partial?1:0,0,
            missing?null:Q(FoundationEconomicOpportunityKind.Expansion,id,gain,cost));
    private static FoundationAiLogisticsEstimate Road(long gain=10) =>
        new(1UL,new(default,Source,10UL,1UL,100UL,80UL),10UL,T,
            Q(FoundationEconomicOpportunityKind.Logistics,gain:gain));
    private static FoundationAiProductiveEstimate Capital(long gain=10) =>
        new(1UL,new(new FoundationProductiveTarget(Source,FoundationProductiveActivity.Forestry),
            1UL,T,0,0),1,0,Q(FoundationEconomicOpportunityKind.ProductiveCapital,gain:gain));
    private static FoundationAiStrategicPreference Profile(bool partial=true,ulong horizon=10*T,
        ulong expansion=10*T,ulong logistics=10*T,ulong productive=10*T) =>
        new(new(expansion,logistics,productive),horizon,partial);
    private static IReadOnlyList<FoundationAiStrategicCandidate> Inventory(
        FoundationAiExpansionEstimate[]? e=null,FoundationAiLogisticsEstimate[]? l=null,
        FoundationAiProductiveEstimate[]? p=null) =>
        FoundationAiStrategicCandidate.Combine(e??Array.Empty<FoundationAiExpansionEstimate>(),
            l??Array.Empty<FoundationAiLogisticsEstimate>(),p??Array.Empty<FoundationAiProductiveEstimate>());

    [Fact]
    public void EachActionCanWinAndTypedTargetIsPreserved()
    {
        var move=Expansion(gain:30); var road=Road(20); var capital=Capital(10);
        var a=FoundationAiStrategicComparison.Decide(Inventory(new[]{move},new[]{road},new[]{capital}),Profile(),100);
        Assert.Equal(move,a.Selected!.Candidate.Expansion);
        road=Road(40);
        var b=FoundationAiStrategicComparison.Decide(Inventory(new[]{move},new[]{road},new[]{capital}),Profile(),100);
        Assert.Equal(road,b.Selected!.Candidate.Logistics);
        capital=Capital(50);
        var c=FoundationAiStrategicComparison.Decide(Inventory(new[]{move},new[]{road},new[]{capital}),Profile(),100);
        Assert.Equal(capital,c.Selected!.Candidate.Productive);
        Assert.Equal(3,c.Rows.Count);
    }

    [Fact]
    public void PartialEvidenceAndPaybackAreSeparateProfileChoices()
    {
        var e=Expansion(gain:20,partial:true,cost:60);
        var l=Road(10);
        var candidates=Inventory(new[]{e},new[]{l});
        var permissive=FoundationAiStrategicComparison.Decide(candidates,Profile(),100);
        Assert.Equal(e,permissive.Selected!.Candidate.Expansion);
        var strict=FoundationAiStrategicComparison.Decide(candidates,Profile(partial:false),100);
        Assert.Equal(l,strict.Selected!.Candidate.Logistics);
        Assert.Equal(FoundationAiStrategicStatus.PartialEvidence,strict.Rows[0].Status);
        Assert.Equal(permissive.Rows[0].ScoreNumerator,strict.Rows[0].ScoreNumerator);
        var shortPayback=FoundationAiStrategicComparison.Decide(candidates,Profile(expansion:3*T),100);
        Assert.Equal(l,shortPayback.Selected!.Candidate.Logistics);
        Assert.Equal(FoundationAiStrategicStatus.OutsidePayback,shortPayback.Rows[0].Status);
    }

    [Fact]
    public void MissingUnaffordableOutsidePaybackAndNonpositiveAreAuditable()
    {
        var candidates=Inventory(new[]{
            Expansion(1,missing:true),Expansion(2,cost:101),
            Expansion(3,gain:-1),Expansion(4,gain:10,cost:20)
        });
        var r=FoundationAiStrategicComparison.Decide(candidates,Profile(horizon:3*T),100);
        Assert.Null(r.Selected);
        Assert.Equal(new[]{FoundationAiStrategicStatus.MissingQuote,FoundationAiStrategicStatus.Unaffordable,
            FoundationAiStrategicStatus.OutsidePayback,FoundationAiStrategicStatus.NonpositiveReturn},
            r.Rows.Select(x=>x.Status));
        Assert.Null(r.Rows[0].ScoreNumerator);
        Assert.Equal(BigInteger.Zero,r.Rows[3].ScoreNumerator!.Value);
        Assert.Equal(new BigInteger(3*T),r.Rows[3].BreakEvenMicro!.Value);
        Assert.Null(FoundationAiStrategicComparison.Decide(Inventory(),Profile(),100).Selected);
    }

    [Fact]
    public void StableOrderingAndDistinctCategoryIdentities()
    {
        var candidates=Inventory(new[]{Expansion(2),Expansion(1)},new[]{Road()},new[]{Capital()});
        var a=FoundationAiStrategicComparison.Decide(candidates,Profile(),100);
        var b=FoundationAiStrategicComparison.Decide(candidates.Reverse().ToArray(),Profile(),100);
        Assert.Equal(a.Rows.ToArray(),b.Rows.ToArray());
        Assert.Equal(a.Selected,b.Selected);
        Assert.Equal((FoundationEconomicOpportunityKind.Expansion,1UL),a.Selected!.Candidate.Key);
        Assert.Throws<ArgumentException>(()=>FoundationAiStrategicComparison.Decide(
            Inventory(new[]{Expansion(1),Expansion(1,missing:true)}),Profile(),100));
    }

    [Fact]
    public void InvalidPreferencesFailEvenWithoutCandidates()
    {
        Assert.Throws<ArgumentException>(()=>FoundationAiStrategicComparison.Decide(Inventory(),Profile(horizon:0),100));
        Assert.Throws<ArgumentException>(()=>FoundationAiStrategicComparison.Decide(Inventory(),Profile(logistics:0),100));
        Assert.Throws<ArgumentException>(()=>FoundationAiStrategicComparison.Decide(Inventory(),Profile(),-1));
    }
}
