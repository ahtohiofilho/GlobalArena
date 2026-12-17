using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefOperationalAccessTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL),C=new(3UL);

    [Fact]
    public void HostileBorderClosesEconomicServiceWithoutChangingOwner()
    {
        var peaceful=BaselineDiplomacyRuntimeState.Empty;
        var hostile=peaceful.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var frontier=new[]{A,B};
        Assert.True(SuefOperationalAccess.Allows(B,B,frontier,peaceful));
        Assert.False(SuefOperationalAccess.Allows(B,B,frontier,hostile));
        Assert.False(SuefOperationalAccess.Allows(A,B,frontier,hostile));
        Assert.False(SuefOperationalAccess.Allows(C,B,frontier,hostile));
        Assert.True(SuefOperationalAccess.Allows(A,A,new[]{A,A},hostile));
        Assert.True(SuefOperationalAccess.Allows(C,A,new[]{A,A},hostile));
        Assert.False(SuefOperationalAccess.Allows(B,A,new[]{A,A},hostile));
    }

    [Fact]
    public void UnbuiltCrossingAndIndependentBankRespectOnlyTheirOwnAnchors()
    {
        var hostile=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        Assert.False(SuefOperationalAccess.Allows(A,null,new[]{A,B},hostile));
        Assert.False(SuefOperationalAccess.Allows(B,null,new[]{A,B},hostile));
        Assert.True(SuefOperationalAccess.Allows(C,null,new[]{A,B},hostile));
        Assert.True(SuefOperationalAccess.Allows(A,A,new[]{A},hostile));
        Assert.True(SuefOperationalAccess.Allows(B,B,new[]{B},hostile));
        Assert.False(SuefOperationalAccess.Allows(B,B,new[]{A},hostile));
        Assert.True(SuefOperationalAccess.Allows(A,null,Array.Empty<CivilizationId>(),hostile));
    }
}
