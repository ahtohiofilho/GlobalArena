using GlobalArena.Runtime;
using GlobalArena.Simulation;

namespace GlobalArena.Tests;

public sealed class SuefWarRingSuccessionTests
{
    private static CivilizationId Id(ulong value)=>new(value);
    private static CivilizationId[] Ids(params ulong[] ids)=>ids.Select(Id).ToArray();
    private static BaselineDiplomacyRuntimeState Ring(params ulong[] ids)
        =>BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(Ids(ids));
    private static WorldState Opening(params ulong[] ids)
        =>WorldState.CreateInitial().WithCivilizations(new CivilizationRuntimeState(Ids(ids)))
            .WithDiplomacy(Ring(ids));
    private static void AssertEnemy(BaselineDiplomacyRuntimeState state,ulong a,ulong b)
    {
        Assert.True(state.IsMandatoryWar(Id(a),Id(b)));
        Assert.True(state.IsMandatoryWar(Id(b),Id(a)));
        Assert.Equal(BaselineDiplomacyRelationKind.Enemy,state.GetRelation(Id(a),Id(b)));
        Assert.Equal(BaselineDiplomacyRelationKind.Enemy,state.GetRelation(Id(b),Id(a)));
    }

    [Fact]
    public void EliminationConnectsBothNeighborsAndPreservesUnrelatedDiplomacy()
    {
        var initial=Ring(1,2,3,4,5,6)
            .WithRelation(Id(1),Id(3),BaselineDiplomacyRelationKind.Ally)
            .WithRelation(Id(1),Id(4),BaselineDiplomacyRelationKind.Ally)
            .WithRelation(Id(2),Id(5),BaselineDiplomacyRelationKind.Enemy);
        var next=initial.AfterVerifiedEliminations(Ids(2));
        Assert.Equal(Ids(1,2,3,4,5,6),next.MandatoryWarRing.ToArray());
        Assert.Equal(Ids(1,3,4,5,6),next.ActiveWarRing.ToArray());
        Assert.Equal(Ids(2),next.EliminatedCivilizations.ToArray());
        AssertEnemy(next,1,3);
        AssertEnemy(next,1,6);
        AssertEnemy(next,3,4);
        Assert.Equal(BaselineDiplomacyRelationKind.Ally,next.GetRelation(Id(1),Id(4)));
        Assert.False(next.IsMandatoryWar(Id(1),Id(4)));
        Assert.Equal(BaselineDiplomacyRelationKind.Neutral,next.GetRelation(Id(2),Id(5)));
        Assert.DoesNotContain(next.Relations,r=>r.First==Id(2)||r.Second==Id(2));
        Assert.Throws<InvalidOperationException>(()=>next.WithRelation(Id(1),Id(3),BaselineDiplomacyRelationKind.Neutral));
        Assert.Throws<InvalidOperationException>(()=>next.WithRelation(Id(2),Id(5),BaselineDiplomacyRelationKind.Enemy));
        Assert.Equal(BaselineDiplomacyRelationKind.Ally,initial.GetRelation(Id(1),Id(3)));
        Assert.Empty(initial.EliminatedCivilizations);
        var voluntary=next.WithRelation(Id(3),Id(5),BaselineDiplomacyRelationKind.Enemy);
        Assert.Equal(next.EliminatedCivilizations.ToArray(),voluntary.EliminatedCivilizations.ToArray());
        Assert.False(voluntary.IsMandatoryWar(Id(3),Id(5)));
    }

    [Fact]
    public void SimultaneousEliminationsAcrossWraparoundAreOrderIndependent()
    {
        var opening=Opening(1,2,3,4,5,6,7);
        var a=opening.ApplyVerifiedCivilizationEliminations(Ids(7,1,3,4));
        var b=opening.ApplyVerifiedCivilizationEliminations(Ids(4,3,1,7));
        var c=opening.ApplyVerifiedCivilizationEliminations(Ids(3)).ApplyVerifiedCivilizationEliminations(Ids(7,4,1));
        Assert.Equal(Ids(2,5,6),a.Diplomacy.ActiveWarRing.ToArray());
        Assert.Equal(Ids(1,3,4,7),a.Diplomacy.EliminatedCivilizations.ToArray());
        Assert.Equal(3,a.Diplomacy.Relations.Count);
        AssertEnemy(a.Diplomacy,2,5);
        AssertEnemy(a.Diplomacy,5,6);
        AssertEnemy(a.Diplomacy,6,2);
        var hasher=new CanonicalWorldStateHasher();
        Assert.Equal(hasher.Compute(a),hasher.Compute(b));
        Assert.Equal(hasher.Compute(a),hasher.Compute(c));
        Assert.Equal(CanonicalWorldStateHasher.MandatoryWarSuccessionFormatVersion,hasher.Compute(a).FormatVersion);
        Assert.Equal(CanonicalWorldStateHasher.MandatoryWarRingFormatVersion,hasher.Compute(opening).FormatVersion);
        Assert.NotEqual(hasher.Compute(opening),hasher.Compute(a));
        Assert.Same(opening.Civilizations,a.Civilizations);
        Assert.Same(opening.Treasury,a.Treasury);
        Assert.Same(a.Diplomacy,a.AdvanceRevision().Diplomacy);
    }

    [Fact]
    public void TwoOneAndZeroSurvivorsDoNotDuplicateWarsOrEraseHistory()
    {
        var state=Opening(1,2,3,4).ApplyVerifiedCivilizationEliminations(Ids(2,4));
        Assert.Single(state.Diplomacy.Relations);
        AssertEnemy(state.Diplomacy,1,3);
        var last=state.ApplyVerifiedCivilizationEliminations(Ids(1));
        Assert.Equal(Ids(3),last.Diplomacy.ActiveWarRing.ToArray());
        Assert.Empty(last.Diplomacy.Relations);
        var none=last.ApplyVerifiedCivilizationEliminations(Ids(3));
        Assert.Empty(none.Diplomacy.ActiveWarRing);
        Assert.Empty(none.Diplomacy.Relations);
        Assert.Equal(Ids(1,2,3,4),none.Diplomacy.MandatoryWarRing.ToArray());
        Assert.Equal(Ids(1,2,3,4),none.Diplomacy.EliminatedCivilizations.ToArray());
        Assert.Equal(4,none.Civilizations.Civilizations.Count);
        Assert.Equal(CanonicalWorldStateHasher.MandatoryWarSuccessionFormatVersion,
            new CanonicalWorldStateHasher().Compute(none).FormatVersion);
    }

    [Fact]
    public void OrdinaryDiplomacyCannotEliminateOrReviveAndInvalidBatchesFailClosed()
    {
        var opening=Opening(1,2,3,4);
        var state=opening.ApplyVerifiedCivilizationEliminations(Ids(2));
        Assert.Throws<InvalidOperationException>(()=>opening.WithDiplomacy(state.Diplomacy));
        Assert.Throws<InvalidOperationException>(()=>state.WithDiplomacy(opening.Diplomacy));
        Assert.Throws<InvalidOperationException>(()=>WorldState.CreateInitial()
            .WithCivilizations(opening.Civilizations).WithDiplomacy(state.Diplomacy));
        Assert.Throws<ArgumentException>(()=>state.ApplyVerifiedCivilizationEliminations(Ids(2)));
        Assert.Throws<ArgumentException>(()=>state.ApplyVerifiedCivilizationEliminations(Ids(99)));
        Assert.Throws<ArgumentException>(()=>state.ApplyVerifiedCivilizationEliminations(Ids(1,1)));
        Assert.Throws<ArgumentException>(()=>state.ApplyVerifiedCivilizationEliminations(new[]{default(CivilizationId)}));
        Assert.Throws<ArgumentException>(()=>WorldState.CreateInitial().ApplyVerifiedCivilizationEliminations(Ids(1)));
        Assert.Same(state,state.ApplyVerifiedCivilizationEliminations(Array.Empty<CivilizationId>()));
    }

    [Fact]
    public void AnyTwoFinalSurvivorsAreMandatoryEnemies()
    {
        const int n=12;
        var initial=Ring(Enumerable.Range(1,n).Select(i=>(ulong)i).ToArray());
        for(ulong a=1;a<=n;a++)
            for(ulong b=a+1;b<=n;b++)
            {
                var state=initial.AfterVerifiedEliminations(Enumerable.Range(1,n)
                    .Select(i=>(ulong)i).Where(i=>i!=a&&i!=b).Select(Id));
                Assert.Single(state.Relations);
                AssertEnemy(state,a,b);
            }
    }
}
