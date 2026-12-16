using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryCombatPolicyTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,ulong tile,ulong integrity=1_000_000UL)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(tile)),
            AcquisitionMoneyMicro=100UL,IntegrityMicro=integrity,IntegrityResidual=integrity==0UL?BigInteger.Zero:new BigInteger(7)};
    private static SuefMilitaryCombatPolicy Policy(uint rate=250_000U)=>new(rate,new[]{new SuefMilitaryHostilePair(A,B)});
    private static bool Known(CivilizationId owner,PhysicalTacticalTileId a,PhysicalTacticalTileId b)=>true;

    [Fact]
    public void ReciprocalLossUsesOneSnapshotAndPreservesFiscalIdentity()
    {
        var a=Unit(1,A,1,800_000);var b=Unit(2,B,2,400_000);
        var units=new[]{a,b};var orders=new[]{new SuefMilitaryEngagementOrder(A,a.Id,b.Id)};
        var policy=Policy();
        policy.Validate(units,orders,Array.Empty<MilitaryUnitId>(),Known);
        var result=policy.Resolve(units,orders);
        Assert.Equal(700_000UL,result[0].IntegrityMicro);
        Assert.Equal(200_000UL,result[1].IntegrityMicro);
        Assert.Equal(a.IntegrityResidual,result[0].IntegrityResidual);
        Assert.Equal(a.AcquisitionMoneyMicro,result[0].AcquisitionMoneyMicro);
        Assert.Equal(b.TacticalTile,result[1].TacticalTile);
        Assert.Equal(800_000UL,a.IntegrityMicro);
        Assert.True(MilitaryUnitRuntimeState.MatchesVerifiedLoss(a,result[0]));
        Assert.True(MilitaryUnitRuntimeState.MatchesVerifiedLoss(b,result[1]));
    }

    [Fact]
    public void RejectsUnauthorizedFriendlyUnknownMovingAndDuplicateOrders()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,2);var c=Unit(3,A,3);
        var units=new[]{a,b,c};var order=new SuefMilitaryEngagementOrder(A,a.Id,b.Id);
        var policy=Policy();
        void Validate(SuefMilitaryEngagementOrder[] orders,MilitaryUnitId[]? moving=null,
            Func<CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId,bool>? known=null)
            =>policy.Validate(units,orders,moving??Array.Empty<MilitaryUnitId>(),known??Known);
        Assert.Throws<InvalidOperationException>(()=>Validate(new[]{order with {Owner=B}}));
        Assert.Throws<InvalidOperationException>(()=>Validate(new[]{order with {Defender=c.Id}}));
        Assert.Throws<InvalidOperationException>(()=>Validate(new[]{order},known:(_,_,_)=>false));
        Assert.Throws<InvalidOperationException>(()=>Validate(new[]{order},new[]{b.Id}));
        Assert.Throws<InvalidOperationException>(()=>Validate(new[]{order,new SuefMilitaryEngagementOrder(B,b.Id,c.Id)}));
        Assert.Throws<InvalidOperationException>(()=>new SuefMilitaryCombatPolicy(1U,Array.Empty<SuefMilitaryHostilePair>())
            .Validate(units,new[]{order},Array.Empty<MilitaryUnitId>(),Known));
        Assert.Throws<InvalidOperationException>(()=>policy.RequireRoster(new[]{A}));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryCombatPolicy(0U,new[]{new SuefMilitaryHostilePair(A,B)}));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryCombatPolicy(1U,new[]{new SuefMilitaryHostilePair(A,B),new SuefMilitaryHostilePair(B,A)}));
    }

    [Fact]
    public void EliminationClearsCarryAndAlreadyInactiveUnitDoesNotExchange()
    {
        var a=Unit(1,A,1,1);var b=Unit(2,B,2,1);
        var orders=new[]{new SuefMilitaryEngagementOrder(A,a.Id,b.Id)};
        var policy=Policy(1U);
        policy.Validate(new[]{a,b},orders,Array.Empty<MilitaryUnitId>(),Known);
        var result=policy.Resolve(new[]{a,b},orders);
        Assert.All(result,u=>{Assert.False(u.IsActiveSuefUnit);Assert.Equal(BigInteger.Zero,u.IntegrityResidual);});
        var inactive=Unit(2,B,2,0);
        var skipped=policy.Resolve(new[]{a,inactive},orders);
        Assert.Same(a,skipped[0]);Assert.Same(inactive,skipped[1]);
    }

    [Fact]
    public void OrdersAndCanonicalHostilityIdentityRoundTrip()
    {
        var order=new SuefMilitaryEngagementOrder(A,new MilitaryUnitId(1UL),new MilitaryUnitId(2UL));
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true);
        SuefMilitaryCombatPolicy.WriteOrders(writer,new[]{order});writer.Flush();stream.Position=0;
        using var reader=new BinaryReader(stream,System.Text.Encoding.UTF8,true);
        Assert.Equal(order,Assert.Single(SuefMilitaryCombatPolicy.ReadOrders(reader,n=>Assert.Equal(1,n))));
        byte[] Identity(SuefMilitaryCombatPolicy p)
        {using var s=new MemoryStream();using var w=new BinaryWriter(s);p.WriteIdentity(w);w.Flush();return s.ToArray();}
        Assert.Equal(Identity(Policy()),Identity(new SuefMilitaryCombatPolicy(250_000U,new[]{new SuefMilitaryHostilePair(B,A)})));
    }
}
