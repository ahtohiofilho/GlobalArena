using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryDetectionTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,uint type,ulong tile,
        SuefIndustrialFamily family,bool atSea=false,bool submerged=false,ulong integrity=1_000_000UL)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=type,Family=family,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,
            Embarkation=atSea?new SuefMilitaryEmbarkation(Tile(9),1000UL,submerged):null,
            AirBase=family==SuefIndustrialFamily.Aeronautics?Tile(9):null,IntegrityMicro=integrity};

    [Fact]
    public void CurrentSightAndSubmergedDetectionAreIndependentOfWeaponCapability()
    {
        var detector=Unit(1,A,1,1,SuefIndustrialFamily.Naval,true);
        var ship=Unit(2,B,2,2,SuefIndustrialFamily.Naval,true);
        var sub=Unit(3,B,3,2,SuefIndustrialFamily.Naval,true,true);
        var transport=Unit(4,B,4,2,SuefIndustrialFamily.Infantry,true);
        var air=Unit(5,B,5,2,SuefIndustrialFamily.Aeronautics);
        var remote=Unit(6,B,2,3,SuefIndustrialFamily.Naval,true);
        var destroyed=Unit(7,B,2,2,SuefIndustrialFamily.Naval,true,integrity:0UL);
        var policy=new SuefMilitaryDetectionPolicy(new[]{1U});
        Assert.True(policy.DetectsSubmerged(detector));Assert.False(policy.DetectsSubmerged(ship));
        Assert.False(policy.DetectsSubmerged(Unit(8,A,1,1,SuefIndustrialFamily.Infantry,true)));
        Assert.False(policy.DetectsSubmerged(Unit(9,A,1,1,SuefIndustrialFamily.Naval,true,integrity:0UL)));
        var all=new[]{detector,ship,sub,transport,air,remote,destroyed};
        var byTile=all.ToLookup(u=>u.TacticalTile!.Value);
        var sight=new[]{Tile(1),Tile(2)};
        var optical=SuefMilitaryDetection.Read(A,sight,new HashSet<PhysicalTacticalTileId>(),byTile);
        Assert.Equal(new[]{ship.Id,transport.Id,air.Id},optical.Select(c=>c.Unit).ToArray());
        Assert.Equal(SuefMilitaryDomain.SurfaceNaval,optical[1].Domain);
        Assert.Equal(SuefMilitaryDomain.Air,optical[2].Domain);
        var sonar=new HashSet<PhysicalTacticalTileId>{Tile(1),Tile(2)};
        var detected=SuefMilitaryDetection.Read(A,sight,sonar,byTile);
        Assert.Equal(new[]{ship.Id,sub.Id,transport.Id,air.Id},detected.Select(c=>c.Unit).ToArray());
        Assert.Equal(SuefMilitaryDomain.Submarine,detected[1].Domain);
        Assert.Equal(detected.ToArray(),SuefMilitaryDetection.Read(A,sight.Reverse(),sonar,
            all.Reverse().ToLookup(u=>u.TacticalTile!.Value)).ToArray());
        Assert.Empty(SuefMilitaryDetection.Read(A,new[]{Tile(1)},sonar,byTile));
        var figures=SuefMilitaryFigures.Project(A,new[]{SuefMilitaryFigures.Own(detector)},optical,sight.ToHashSet());
        Assert.Equal(new[]{detector.Id,ship.Id,transport.Id,air.Id},figures.Select(u=>u.Unit).ToArray());
        Assert.All(figures.Where(u=>u.Owner==B),u=>{Assert.Null(u.OwnType);Assert.Null(u.OwnIntegrityMicro);});
        Assert.DoesNotContain(figures,u=>u.Unit==sub.Id||u.Unit==remote.Id||u.Unit==destroyed.Id);
        var detectedFigures=SuefMilitaryFigures.Project(A,new[]{SuefMilitaryFigures.Own(detector)},detected,sight.ToHashSet());
        Assert.Contains(detectedFigures,u=>u.Unit==sub.Id&&u.Kind==SuefMilitaryFigureKind.Submarine);
    }

    [Fact]
    public void DetectorRolesAreCanonicalAndRejectInvalidIds()
    {
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryDetectionPolicy(new[]{0U}));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryDetectionPolicy(new[]{1U,1U}));
        var p=new SuefMilitaryDetectionPolicy(new[]{3U,1U});
        Assert.Equal(new[]{1U,3U},p.SubmergedDetectorTypes.ToArray());
        using var first=new MemoryStream();using var second=new MemoryStream();
        using var a=new BinaryWriter(first);using var b=new BinaryWriter(second);
        p.WriteIdentity(a);new SuefMilitaryDetectionPolicy(new[]{1U,3U}).WriteIdentity(b);
        Assert.Equal(first.ToArray(),second.ToArray());
    }
}
