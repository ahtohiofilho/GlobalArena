using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryCatalogueTests
{
    private static SuefMilitaryTacticalProfile Profile(uint attack=2,uint protection=3,uint range=1,uint mobility=4,
        SuefMilitaryDomain domain=SuefMilitaryDomain.Land,SuefMilitaryDomain targets=SuefMilitaryDomain.Land)
        =>new(domain,targets,attack,protection,range,mobility);

    private static SuefMilitaryUnitDefinition Definition(uint id,SuefMilitaryTacticalProfile? profile)
        =>new(id,SuefIndustrialFamily.Infantry,1UL,1UL,new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},profile);

    private static MilitaryUnitRuntimeState Unit(uint type,ulong id,ulong owner,ulong tile)
        =>new(new MilitaryUnitId(id),new CivilizationId(owner),new StrategicCellId(1UL))
        {UnitType=type,Family=SuefIndustrialFamily.Infantry,
            TacticalTile=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(tile)),
            AcquisitionMoneyMicro=1UL};

    private static byte[] Identity(SuefMilitaryUnitPolicy policy)
    {
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
        policy.WriteIdentity(writer);writer.Flush();return stream.ToArray();
    }

    [Fact]
    public void ExplicitProfilesAreCompleteCanonicalAndBoundToEveryAttribute()
    {
        SuefMilitaryUnitPolicy Policy(params SuefMilitaryUnitDefinition[] defs)=>new(defs,groundEffortUnitsPerTurn:9U);
        var a=Definition(1,Profile());var b=Definition(2,Profile(mobility:8));
        var baseline=Policy(a,b);
        Assert.True(baseline.HasTacticalProfiles);
        Assert.Equal(Identity(baseline),Identity(Policy(b,a)));
        Assert.Throws<ArgumentException>(()=>Policy(a,Definition(2,null)));
        foreach(var changed in new[]{Profile(attack:3),Profile(protection:4),Profile(range:2),Profile(mobility:5),
            Profile(domain:SuefMilitaryDomain.Air),Profile(targets:SuefMilitaryDomain.Air)})
            Assert.False(Identity(baseline).SequenceEqual(Identity(Policy(a with {TacticalProfile=changed},b))));
        var legacy=Policy(Definition(1,null),Definition(2,null));
        Assert.False(legacy.HasTacticalProfiles);
        Assert.Null(legacy.ProfileFor(Unit(1,1,1,1)));
        Assert.Equal(9U,legacy.GroundSpeedFor(Unit(1,1,1,1)));
        Assert.False(Identity(baseline).SequenceEqual(Identity(legacy)));
        Assert.Equal(4U,baseline.GroundSpeedFor(Unit(1,1,1,1)));
        Assert.Equal(8U,baseline.GroundSpeedFor(Unit(2,2,1,2)));
        Assert.Throws<InvalidOperationException>(()=>baseline.ProfileFor(Unit(99,3,1,3)));
        Assert.Throws<InvalidOperationException>(()=>Policy(Definition(1,Profile(mobility:0))).GroundSpeedFor(Unit(1,1,1,1)));
        Assert.Throws<InvalidOperationException>(()=>Policy(Definition(1,Profile(domain:SuefMilitaryDomain.Air))).GroundSpeedFor(Unit(1,1,1,1)));
        Assert.Throws<InvalidOperationException>(()=>new SuefMilitaryUnitPolicy(new[]{a}).GroundSpeedFor(Unit(1,1,1,1)));
    }

    [Fact]
    public void ExpandedCapacityIsOptInBoundedAndPartOfPolicyIdentity()
    {
        var defs=new[]{Definition(1,Profile())};
        var single=new SuefMilitaryUnitPolicy(defs);
        var triple=new SuefMilitaryUnitPolicy(defs,groundCapacity:3);
        Assert.Equal(1,single.GroundCapacity);
        Assert.Equal(3,triple.GroundCapacity);
        Assert.False(Identity(single).SequenceEqual(Identity(triple)));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryUnitPolicy(defs,groundCapacity:4));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryUnitPolicy(defs,groundCapacity:0));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryUnitPolicy(new[]{Definition(1,null)},groundCapacity:3));
    }

    [Fact]
    public void ExplicitTargetGateControlsAttackAndReciprocalDamage()
    {
        var attacker=Unit(1,1,1,1);var defender=Unit(2,2,2,2);
        var catalogue=new SuefMilitaryUnitPolicy(new[]{Definition(1,Profile()),
            Definition(2,Profile(attack:0,range:0,targets:SuefMilitaryDomain.None))});
        var combat=new SuefMilitaryCombatPolicy(250_000U,new[]{new SuefMilitaryHostilePair(attacker.Owner,defender.Owner)});
        var units=new[]{attacker,defender};
        var order=new SuefMilitaryEngagementOrder(attacker.Owner,attacker.Id,defender.Id);
        combat.Validate(units,new[]{order},Array.Empty<MilitaryUnitId>(),(_,_,_)=>true,catalogue:catalogue);
        var result=combat.Resolve(units,new[]{order},catalogue);
        Assert.Same(attacker,result[0]);Assert.Equal(750_000UL,result[1].IntegrityMicro);
        Assert.True(catalogue.CanAttackGroundAsset(attacker));
        Assert.False(catalogue.CanAttackGroundAsset(defender));
        Assert.Throws<InvalidOperationException>(()=>combat.Validate(units,
            new[]{new SuefMilitaryEngagementOrder(defender.Owner,defender.Id,attacker.Id)},
            Array.Empty<MilitaryUnitId>(),(_,_,_)=>true,catalogue:catalogue));
        var legacy=combat.Resolve(units,new[]{order});
        Assert.Equal(750_000UL,legacy[0].IntegrityMicro);
        Assert.Equal(750_000UL,legacy[1].IntegrityMicro);
    }
}
