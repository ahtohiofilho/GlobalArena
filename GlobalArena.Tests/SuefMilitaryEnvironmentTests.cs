using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryEnvironmentTests
{
    private static SuefTerrainKind Terrain=>Enum.GetValues<SuefTerrainKind>().First();
    private static SuefMilitaryEnvironmentPolicy Environment(uint cover=1_500_000U)
        =>new(new[]{new SuefTerrainProtection(Terrain,cover)},1000UL,500_000U);

    [Fact]
    public void SurvivingRoadCapitalReducesNaturalDurationButCannotEliminateIt()
    {
        var policy=Environment();
        Assert.Equal(400_000UL,policy.DurationMicro(4,10U,0UL));
        Assert.Equal(300_000UL,policy.DurationMicro(4,10U,500UL));
        Assert.Equal(200_000UL,policy.DurationMicro(4,10U,1000UL));
        Assert.Equal(200_000UL,policy.DurationMicro(4,10U,ulong.MaxValue));
        Assert.Equal(166_667UL,policy.DurationMicro(1,3U,1000UL));
        Assert.Equal(1UL,policy.DurationMicro(1,uint.MaxValue,1000UL));
        Assert.Throws<ArgumentException>(()=>policy.DurationMicro(0,10U,1000UL));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),0UL,500_000U));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1000UL,500_001U));
        Assert.Throws<ArgumentException>(()=>Environment(2_000_001U));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryEnvironmentPolicy(new[]{
            new SuefTerrainProtection(Terrain,1_000_000U),new SuefTerrainProtection(Terrain,1_500_000U)},1000UL,500_000U));
    }

    [Fact]
    public void ContinuousRoadCapitalHasDiminishingReturnsWithoutAReferenceCap()
    {
        var policy=new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),
            1000UL,0U,continuousGroundCapital:true);
        Assert.Equal(400_000UL,policy.DurationMicro(4,10U,0UL));
        Assert.Equal(266_667UL,policy.DurationMicro(4,10U,500UL));
        Assert.Equal(200_000UL,policy.DurationMicro(4,10U,1000UL));
        Assert.Equal(100_000UL,policy.DurationMicro(4,10U,3000UL));
        Assert.Equal(40_000UL,policy.DurationMicro(4,10U,9000UL));
        Assert.Equal(1UL,policy.DurationMicro(1,uint.MaxValue,ulong.MaxValue));
        Assert.True(policy.DurationMicro(4,10U,250UL)>policy.DurationMicro(4,10U,1000UL));
        Assert.True(policy.DurationMicro(4,10U,0UL)-policy.DurationMicro(4,10U,1000UL)>
            policy.DurationMicro(4,10U,1000UL)-policy.DurationMicro(4,10U,2000UL));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),
            1000UL,500_000U,continuousGroundCapital:true));
        byte[] Identity(SuefMilitaryEnvironmentPolicy p)
        {
            using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
            p.WriteIdentity(writer);return stream.ToArray();
        }
        Assert.False(Identity(policy).SequenceEqual(Identity(new SuefMilitaryEnvironmentPolicy(
            Array.Empty<SuefTerrainProtection>(),1000UL,0U))));
    }

    private static MilitaryUnitRuntimeState Unit(ulong id,ulong owner)
        =>new(new MilitaryUnitId(id),new CivilizationId(owner),new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,
            TacticalTile=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(id)),
            AcquisitionMoneyMicro=1UL,IntegrityMicro=1_000_000UL};

    [Fact]
    public void CoverMultipliesProtectionWithoutCreatingAnotherUnitAttribute()
    {
        var a=Unit(1,1);var b=Unit(2,2);var units=new[]{a,b};
        var combat=new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true);
        var type=new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
            new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
            new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,2U));
        SuefMilitaryUnitPolicy Catalogue(SuefMilitaryEnvironmentPolicy? environment)
            =>new(new[]{type},groundEffortUnitsPerTurn:2U,combat:combat,simultaneousGroundMovement:true,
                simultaneousCombat:true,groundRangeEnabled:true,environment:environment);
        IReadOnlyList<MilitaryUnitRuntimeState> Fight(SuefMilitaryUnitPolicy policy)
            =>SuefSimultaneousCombat.Resolve(units,units,Array.Empty<SuefMilitaryEngagementOrder>(),
                new[]{new SuefMilitaryMovementContact(a.Id,b.Id)},Array.Empty<MilitaryUnitId>(),policy,
                Array.Empty<SuefMilitaryEngagementOrder>(),_=>Terrain);
        Assert.All(Fight(Catalogue(null)),u=>Assert.Equal(750_000UL,u.IntegrityMicro));
        Assert.All(Fight(Catalogue(Environment())),u=>Assert.Equal(800_000UL,u.IntegrityMicro));
        Assert.All(Fight(Catalogue(Environment(2_000_000U))),u=>Assert.Equal(833_334UL,u.IntegrityMicro));
        byte[] Identity(SuefMilitaryUnitPolicy policy)
        {
            using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
            policy.WriteIdentity(writer);writer.Flush();return stream.ToArray();
        }
        Assert.False(Identity(Catalogue(null)).SequenceEqual(Identity(Catalogue(Environment()))));
        Assert.False(Identity(Catalogue(Environment())).SequenceEqual(Identity(Catalogue(Environment(2_000_000U)))));
    }
}
