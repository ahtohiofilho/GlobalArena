using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryTacticalProfileTests
{
    private static SuefMilitaryTacticalProfile Profile(SuefMilitaryDomain domain,SuefMilitaryDomain targets)
        =>new(domain,targets,10U,10U,1U,2U);

    [Fact]
    public void FourDomainsUseThreeLogicalBandsWithoutConferringLandControl()
    {
        var land=Profile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land);
        var naval=Profile(SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.Submarine);
        var air=Profile(SuefMilitaryDomain.Air,SuefMilitaryDomain.Land|SuefMilitaryDomain.Air);
        var submarine=Profile(SuefMilitaryDomain.Submarine,SuefMilitaryDomain.SurfaceNaval);
        Assert.Equal(SuefMilitaryOccupancyBand.Surface,land.OccupancyBand);
        Assert.Equal(land.OccupancyBand,naval.OccupancyBand);
        Assert.Equal(SuefMilitaryOccupancyBand.Air,air.OccupancyBand);
        Assert.Equal(SuefMilitaryOccupancyBand.Submerged,submarine.OccupancyBand);
        Assert.True(land.CanControlLand);
        Assert.False(naval.CanControlLand);
        Assert.False(air.CanControlLand);
        Assert.False(submarine.CanControlLand);
    }

    [Fact]
    public void TargetEligibilityIsDirectionalAndIndependentOfOccupancyBand()
    {
        var land=Profile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land);
        var air=Profile(SuefMilitaryDomain.Air,SuefMilitaryDomain.Land|SuefMilitaryDomain.Air);
        var naval=Profile(SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.Submarine);
        var submarine=Profile(SuefMilitaryDomain.Submarine,SuefMilitaryDomain.SurfaceNaval);
        Assert.True(air.CanTargetDomain(land));
        Assert.False(land.CanTargetDomain(air));
        Assert.True(naval.CanTargetDomain(submarine));
        Assert.True(submarine.CanTargetDomain(naval));
        Assert.False(land.CanTargetDomain(submarine));
        var transport=new SuefMilitaryTacticalProfile(SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.None,0,1,0,2);
        Assert.False(transport.CanTargetDomain(submarine));
    }

    [Fact]
    public void InvalidDomainAndIncoherentProfilesAreRejected()
    {
        Assert.Throws<ArgumentException>(()=>Profile(SuefMilitaryDomain.None,SuefMilitaryDomain.Land));
        Assert.Throws<ArgumentException>(()=>Profile(SuefMilitaryDomain.Land|SuefMilitaryDomain.Air,SuefMilitaryDomain.Land));
        Assert.Throws<ArgumentException>(()=>Profile(SuefMilitaryDomain.Land,(SuefMilitaryDomain)16));
        Assert.Throws<ArgumentException>(()=>Profile(SuefMilitaryDomain.Land,SuefMilitaryDomain.None));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,0,1,1,1));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,1,0,1,1));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,1,1,0,1));
        var fixedDefense=new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Air,1,1,1,0);
        Assert.Equal(0U,fixedDefense.Mobility);
    }
}
