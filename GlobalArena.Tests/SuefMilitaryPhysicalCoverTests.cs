using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryPhysicalCoverTests
{
    [Theory]
    [InlineData(0L,0,1_000_000U)]
    [InlineData(0L,1_000_000,1_250_000U)]
    [InlineData(100_000L,0,1_375_000U)]
    [InlineData(100_000L,500_000,1_500_000U)]
    [InlineData(200_000L,1_000_000,1_750_000U)]
    public void ProtectionUsesContinuousNaturalCover(long relief,int forest,uint expected)
    {
        Assert.Equal(expected,SuefMilitaryEnvironmentPolicy.PhysicalCoverMicro(relief,forest));
    }

    [Fact]
    public void CoverIsMonotoneAndNoCategoricalBonusCanBeCombined()
    {
        uint previous=0;
        for(long r=0;r<=2_000_000;r+=1000)
        {
            uint current=SuefMilitaryEnvironmentPolicy.PhysicalCoverMicro(r,500_000);
            Assert.True(current>=previous);
            Assert.InRange(current,1_000_000U,2_000_000U);
            previous=current;
        }
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMilitaryEnvironmentPolicy.PhysicalCoverMicro(-1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMilitaryEnvironmentPolicy.PhysicalCoverMicro(0,1_000_001));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryEnvironmentPolicy(new[]{
            new SuefTerrainProtection(SuefTerrainKind.ForestPlain,1_250_000U)},1000UL,0U,physicalCover:true));
        var legacy=SuefMilitaryCandidateCatalogue.Create();
        var physical=SuefMilitaryCandidateCatalogue.Create(physicalGroundEffort:true);
        Assert.False(legacy.Environment!.PhysicalCover);
        Assert.True(physical.Environment!.PhysicalCover);
        Assert.Empty(physical.Environment.TerrainProtection);
        byte[] Identity(SuefMilitaryEnvironmentPolicy p)
        {
            using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
            p.WriteIdentity(writer);writer.Flush();return stream.ToArray();
        }
        Assert.False(Identity(new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1000UL,0U))
            .SequenceEqual(Identity(new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1000UL,0U,physicalCover:true))));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void BoundLandCoverUsesSharedReliefAndClimateRatherThanTerrainLabels(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var world=surface.Source.World;
        var shared=surface.Source.SharedRelief!;
        var environment=config.Rules.MilitaryUnits!.Environment!;
        Assert.True(environment.PhysicalCover);
        int land=0;
        uint min=uint.MaxValue,max=0;
        long sum=0;
        foreach(var tile in world.Tiles)
        {
            if(surface.SurfaceAt(tile.Id.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)continue;
            var local=shared.Tiles[checked((int)tile.Id.FineStrategicCellId.Value-1)].ReliefRaw;
            int forest=FoundationLandClimateResponse.ForestryFactorMicro(tile.TemperatureRaw,tile.MoistureRaw);
            uint expected=checked(1_000_000U+(uint)(250_000L*forest/1_000_000L)+
                (uint)(750_000L*local/(local+100_000L)));
            uint actual=environment.Cover(surface,tile.Id);
            Assert.Equal(expected,actual);
            min=Math.Min(min,actual);max=Math.Max(max,actual);sum+=actual;land++;
        }
        Assert.True(land>0&&max>min);
        Assert.InRange(min,1_000_000U,2_000_000U);
        Assert.InRange(max,1_000_000U,2_000_000U);
        Console.WriteLine(FormattableString.Invariant($"GA_MILGEO02 seed={seed} land={land} min_cover={min} max_cover={max} mean_cover={sum/(double)land:F3}"));
    }
}
