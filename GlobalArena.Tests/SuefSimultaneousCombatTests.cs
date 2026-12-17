using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefSimultaneousCombatTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static SuefMilitaryUnitDefinition Type(uint id,uint attack,uint protection)
        =>new(id,SuefIndustrialFamily.Infantry,1UL,1UL,new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
            new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,attack==0U?SuefMilitaryDomain.None:SuefMilitaryDomain.Land,
                attack,protection,attack==0U?0U:1U,2U));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,uint type,ulong integrity=1_000_000UL)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=type,Family=SuefIndustrialFamily.Infantry,TacticalTile=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(id)),
            AcquisitionMoneyMicro=1UL,IntegrityMicro=integrity};
    private static SuefMilitaryUnitPolicy Policy(uint rate=250_000U,bool singleTarget=false)
        =>new(new[]{Type(1,10,10),Type(2,30,10),Type(3,10,30),Type(4,0,10)},
            groundEffortUnitsPerTurn:2U,combat:new SuefMilitaryCombatPolicy(rate,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            groundCapacity:3,simultaneousGroundMovement:true,simultaneousCombat:true,singleCombatTarget:singleTarget);
    private static SuefMilitaryMovementContact Contact(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)=>new(a.Id,b.Id);
    private static IReadOnlyList<MilitaryUnitRuntimeState> Fight(MilitaryUnitRuntimeState[] units,
        SuefMilitaryMovementContact[] contacts,SuefMilitaryUnitPolicy? policy=null,
        SuefMilitaryEngagementOrder[]? orders=null,MilitaryUnitRuntimeState[]? opening=null,MilitaryUnitId[]? reserved=null)
        =>SuefSimultaneousCombat.Resolve(units,opening??units,orders??Array.Empty<SuefMilitaryEngagementOrder>(),contacts,
            reserved??Array.Empty<MilitaryUnitId>(),policy??Policy());
    private static ulong Integrity(IReadOnlyList<MilitaryUnitRuntimeState> result,MilitaryUnitRuntimeState u)
        =>result.Single(v=>v.Id==u.Id).IntegrityMicro;

    [Fact]
    public void AttackAndProtectionDifferentiateDamageWithoutChangingReferenceExchange()
    {
        var a=Unit(1,A,2);var b=Unit(2,B,1);
        var strong=Fight(new[]{a,b},new[]{Contact(a,b)});
        Assert.Equal(750_000UL,Integrity(strong,a));Assert.Equal(625_000UL,Integrity(strong,b));
        var shield=Unit(3,B,3);
        var protectedResult=Fight(new[]{a,shield},new[]{Contact(a,shield)});
        Assert.Equal(750_000UL,Integrity(protectedResult,a));Assert.Equal(750_000UL,Integrity(protectedResult,shield));
        var normal=Unit(4,A,1);
        var weak=Fight(new[]{normal,shield},new[]{Contact(normal,shield)});
        Assert.Equal(875_000UL,Integrity(weak,shield));
    }

    [Fact]
    public void MultipleContactsShareBudgetAndDuplicateOrdersDoNotMultiplyDamage()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,1);var c=Unit(3,B,1);
        var units=new[]{a,b,c};var contacts=new[]{Contact(a,b),Contact(a,c),Contact(b,a)};
        var orders=new[]{new SuefMilitaryEngagementOrder(A,a.Id,b.Id)};
        var result=Fight(units,contacts,orders:orders);
        Assert.Equal(500_000UL,Integrity(result,a));
        Assert.Equal(875_000UL,Integrity(result,b));Assert.Equal(875_000UL,Integrity(result,c));
        var reverse=Fight(units.Reverse().ToArray(),contacts.Reverse().ToArray(),orders:orders);
        foreach(var u in units)Assert.Equal(Integrity(result,u),Integrity(reverse,u));
    }

    [Fact]
    public void SingleTargetPreservesExplicitFocusAndRetaliationWithoutAreaDamage()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,1);var c=Unit(3,B,1);
        var units=new[]{a,b,c};
        var contacts=new[]{Contact(a,b),Contact(a,c),Contact(b,a)};
        var order=new SuefMilitaryEngagementOrder(A,a.Id,c.Id);
        var result=Fight(units,contacts,Policy(singleTarget:true),orders:new[]{order});
        Assert.Equal(500_000UL,Integrity(result,a));
        Assert.Equal(1_000_000UL,Integrity(result,b));
        Assert.Equal(750_000UL,Integrity(result,c));
        var d=Unit(4,A,1);
        var focused=Fight(new[]{a,b,c,d},new[]{Contact(a,b),Contact(d,b)},Policy(singleTarget:true),
            orders:new[]{order,new SuefMilitaryEngagementOrder(A,d.Id,c.Id)});
        Assert.Equal(500_000UL,Integrity(focused,c));Assert.Equal(1_000_000UL,Integrity(focused,b));
        Assert.Equal(750_000UL,Integrity(focused,a));Assert.Equal(750_000UL,Integrity(focused,d));
    }

    [Fact]
    public void AutomaticEncountersDistributeSingleTargetsDeterministically()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,1);var c=Unit(3,A,1);var d=Unit(4,B,1);
        var units=new[]{a,b,c,d};var contacts=new[]{Contact(a,b),Contact(a,d),Contact(c,b),Contact(c,d)};
        var policy=Policy(singleTarget:true);
        var result=Fight(units,contacts,policy);
        Assert.All(result,u=>Assert.Equal(750_000UL,u.IntegrityMicro));
        var reverse=Fight(units.Reverse().ToArray(),contacts.Reverse().ToArray(),policy);
        foreach(var u in units)Assert.Equal(Integrity(result,u),Integrity(reverse,u));
        // An explicit order is allowed to concentrate fire; the remaining
        // automatic attacker prefers the less-assigned eligible opponent.
        var focus=Fight(units,contacts,policy,orders:new[]{new SuefMilitaryEngagementOrder(A,a.Id,d.Id)});
        Assert.All(focus,u=>Assert.Equal(750_000UL,u.IntegrityMicro));

        var active=units.ToDictionary(u=>u.Id);
        var eligible=new Dictionary<MilitaryUnitId,HashSet<MilitaryUnitId>>
        {{a.Id,new(){b.Id,d.Id}},{c.Id,new(){b.Id,d.Id}},{b.Id,new(){a.Id,c.Id}},{d.Id,new(){a.Id,c.Id}}};
        var selected=SuefMilitaryTargetSelection.Select(active,eligible,
            new[]{new SuefMilitaryEngagementOrder(A,a.Id,d.Id)},new[]{new SuefMilitaryEngagementOrder(B,d.Id,a.Id)});
        Assert.Equal(d.Id,selected[a.Id]);Assert.Equal(b.Id,selected[c.Id]);
        Assert.Equal(a.Id,selected[d.Id]);Assert.Equal(c.Id,selected[b.Id]);
        Assert.Equal(4,selected.Count);
    }

    [Fact]
    public void CommonSnapshotAllowsMutualEliminationButExcludesInactiveAndNewUnits()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,1);
        var mutual=Fight(new[]{a,b},new[]{Contact(a,b)},Policy(1_000_000U));
        Assert.All(mutual,u=>Assert.Equal(0UL,u.IntegrityMicro));
        var inactive=Unit(2,B,1,0UL);
        Assert.Same(a,Fight(new[]{a,inactive},new[]{Contact(a,inactive)})[0]);
        Assert.Same(a,Fight(new[]{a,b},new[]{Contact(a,b)},opening:new[]{a})[0]);
        var transport=Unit(3,B,4);
        var unarmed=Fight(new[]{a,transport},new[]{Contact(a,transport)});
        Assert.Same(a,unarmed[0]);Assert.Equal(750_000UL,Integrity(unarmed,transport));
        var reserved=Fight(new[]{a,b},new[]{Contact(a,b)},reserved:new[]{a.Id});
        Assert.Equal(750_000UL,Integrity(reserved,a));Assert.Same(b,reserved[1]);
    }

    [Fact]
    public void SharedStationaryDefenderIsAdmittedButDuplicateAttackerIsNot()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,1);var c=Unit(3,A,1);
        var catalogue=Policy();var combat=catalogue.Combat!;
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var first=new SuefMilitaryEngagementOrder(A,a.Id,b.Id);
        var second=new SuefMilitaryEngagementOrder(A,c.Id,b.Id);
        combat.Validate(new[]{a,b,c},new[]{first,second},Array.Empty<MilitaryUnitId>(),(_,_,_)=>true,diplomacy,catalogue);
        Assert.Throws<InvalidOperationException>(()=>combat.Validate(new[]{a,b,c},new[]{first,first},
            Array.Empty<MilitaryUnitId>(),(_,_,_)=>true,diplomacy,catalogue));
    }
}
