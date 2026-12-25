using GlobalArena.Runtime;
using GlobalArena.Simulation;

namespace GlobalArena.Tests;

public sealed class SuefMandatoryWarRingTests
{
    private static CivilizationId Id(ulong value)=>new(value);
    private static BaselineDiplomacyRuntimeState Ring(params ulong[] ids)
        =>BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(ids.Select(Id));
    private static WorldState Opening(params ulong[] ids)
        =>WorldState.CreateInitial().WithCivilizations(new CivilizationRuntimeState(ids.Select(Id)));

    [Theory]
    [InlineData(1,0)]
    [InlineData(2,1)]
    [InlineData(3,3)]
    [InlineData(7,7)]
    public void RingProducesOnlyDistinctBilateralEnemyPairs(int count,int wars)
    {
        var state=Ring(Enumerable.Range(1,count).Select(i=>(ulong)i).ToArray());
        Assert.Equal(wars,state.Relations.Count);
        for(int i=0;i<count;i++)
            for(int j=0;j<count;j++)
            {
                bool enemy=i!=j&&(Math.Abs(i-j)==1||Math.Abs(i-j)==count-1);
                Assert.Equal(enemy,state.IsMandatoryWar(Id((ulong)i+1),Id((ulong)j+1)));
                Assert.Equal(enemy?BaselineDiplomacyRelationKind.Enemy:BaselineDiplomacyRelationKind.Neutral,
                    state.GetRelation(Id((ulong)i+1),Id((ulong)j+1)));
            }
    }

    [Fact]
    public void MandatoryWarsCannotBeRemovedButOtherDiplomacyRemainsFree()
    {
        var ring=Ring(1,2,3,4,5);
        Assert.Throws<InvalidOperationException>(()=>ring.WithRelation(Id(2),Id(1),BaselineDiplomacyRelationKind.Neutral));
        Assert.Throws<InvalidOperationException>(()=>ring.WithRelation(Id(5),Id(1),BaselineDiplomacyRelationKind.Ally));
        Assert.Same(ring,ring.WithRelation(Id(1),Id(2),BaselineDiplomacyRelationKind.Enemy));
        var changed=ring.WithRelation(Id(1),Id(3),BaselineDiplomacyRelationKind.Ally);
        Assert.Equal(BaselineDiplomacyRelationKind.Ally,changed.GetRelation(Id(3),Id(1)));
        Assert.False(changed.IsMandatoryWar(Id(1),Id(3)));
        Assert.Equal(ring.MandatoryWarRing.ToArray(),changed.MandatoryWarRing.ToArray());
        var voluntary=changed.WithRelation(Id(1),Id(3),BaselineDiplomacyRelationKind.Enemy);
        Assert.False(voluntary.IsMandatoryWar(Id(3),Id(1)));
        var peace=voluntary.WithRelation(Id(3),Id(1),BaselineDiplomacyRelationKind.Neutral);
        Assert.Equal(ring.Relations.Count,peace.Relations.Count);
    }

    [Fact]
    public void RingCanonicalizesRotationAndReversalAndCopiesInput()
    {
        var ids=new[]{Id(4),Id(3),Id(2),Id(1),Id(5)};
        var state=BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(ids);
        ids[0]=Id(99);
        Assert.Equal(Ring(1,2,3,4,5).MandatoryWarRing.ToArray(),state.MandatoryWarRing.ToArray());
        Assert.Throws<ArgumentException>(()=>Ring());
        Assert.Throws<ArgumentException>(()=>Ring(1,2,1));
        // Zero is rejected by CivilizationId itself; default represents
        // the invalid identity that can actually reach the ring boundary.
        Assert.Throws<ArgumentOutOfRangeException>(()=>Id(0));
        Assert.Throws<ArgumentException>(()=>BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(new[]{default(CivilizationId),Id(2)}));
    }

    [Fact]
    public void WorldCannotDropRingMembersOrReplaceEstablishedRing()
    {
        var opening=Opening(1,2,3,4);
        var ring=Ring(1,2,3,4);
        var state=opening.WithDiplomacy(ring);
        Assert.Same(ring,state.AdvanceRevision().Diplomacy);
        Assert.Throws<InvalidOperationException>(()=>state.WithDiplomacy(BaselineDiplomacyRuntimeState.Empty));
        Assert.Throws<InvalidOperationException>(()=>state.WithDiplomacy(Ring(1,3,2,4)));
        Assert.Throws<InvalidOperationException>(()=>opening.AdvanceRevision().WithDiplomacy(ring));
        Assert.Throws<InvalidOperationException>(()=>opening.WithDiplomacy(Ring(1,2)));
        Assert.Throws<InvalidOperationException>(()=>state.WithCivilizations(new CivilizationRuntimeState(new[]{Id(1),Id(2),Id(3)})));
    }

    [Fact]
    public void CanonicalHashDistinguishesMandatoryFromVoluntaryAndRingOrder()
    {
        var opening=Opening(1,2,3,4);
        var ring=Ring(1,2,3,4);
        var voluntary=opening.WithDiplomacy(new BaselineDiplomacyRuntimeState(ring.Relations));
        var mandatory=opening.WithDiplomacy(ring);
        var hasher=new CanonicalWorldStateHasher();
        var hash=hasher.Compute(mandatory);
        Assert.Equal(CanonicalWorldStateHasher.MandatoryWarRingFormatVersion,hash.FormatVersion);
        Assert.Equal(CanonicalWorldStateHasher.FormatVersion,hasher.Compute(voluntary).FormatVersion);
        Assert.NotEqual(hasher.Compute(voluntary).HexDigest,hash.HexDigest);
        Assert.Equal(hash,hasher.Compute(opening.WithDiplomacy(Ring(3,2,1,4))));
        Assert.NotEqual(hash,hasher.Compute(opening.WithDiplomacy(Ring(1,3,2,4))));
    }
}
