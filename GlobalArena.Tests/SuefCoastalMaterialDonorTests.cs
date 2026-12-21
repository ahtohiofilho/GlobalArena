using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefCoastalMaterialDonorTests
{
    private static SuefCoastalMaterialDonor.Candidate Land(ulong id,SuefTerrainKind terrain,long moisture)
        =>new(new StrategicCellId(id),terrain,SuefLandCoverReading.FromClimate(moisture,0));

    [Fact]
    public void MajorityUsesVisualBandRatherThanExactTerrainOrMoisture()
    {
        var rows=new[]{
            Land(1,SuefTerrainKind.AridPlain,100_000),
            Land(7,SuefTerrainKind.GrasslandHill,650_000),
            Land(5,SuefTerrainKind.GrasslandPlain,660_000),
            Land(2,SuefTerrainKind.OpenWater,650_000),
            Land(3,SuefTerrainKind.FrozenWater,650_000)};
        Assert.Equal(new StrategicCellId(5),SuefCoastalMaterialDonor.Select(rows,true));
        Assert.Equal(new StrategicCellId(5),SuefCoastalMaterialDonor.Select(rows.Reverse(),true));
        Assert.Equal(new StrategicCellId(1),SuefCoastalMaterialDonor.Select(rows,false));
    }

    [Fact]
    public void WetlandsRetainTheirDistinctMaterialAndTiesAreStable()
    {
        var rows=new[]{
            Land(4,SuefTerrainKind.Wetland,650_000),
            Land(6,SuefTerrainKind.Wetland,650_000),
            Land(2,SuefTerrainKind.GrasslandPlain,650_000)};
        Assert.Equal(new StrategicCellId(4),SuefCoastalMaterialDonor.Select(rows,true));
        Assert.Equal(new StrategicCellId(2),SuefCoastalMaterialDonor.Select(rows.TakeLast(2),true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachLandFacingSectorInheritsItsOwnNeighborEvenInMinority(bool environmental)
    {
        var desert=Land(1,SuefTerrainKind.AridPlain,100_000);
        var fieldsA=Land(5,SuefTerrainKind.GrasslandPlain,650_000);
        var fieldsB=Land(7,SuefTerrainKind.GrasslandPlain,660_000);
        var sea=Land(2,SuefTerrainKind.OpenWater,650_000);
        var ice=Land(3,SuefTerrainKind.FrozenWater,650_000);
        var majority=SuefCoastalMaterialDonor.Select(new[]{desert,fieldsA,fieldsB,sea,ice},environmental);
        Assert.Equal(fieldsA.Cell,majority);
        Assert.Equal(desert.Cell,SuefCoastalMaterialDonor.SelectSector(desert,majority));
        Assert.Equal(fieldsA.Cell,SuefCoastalMaterialDonor.SelectSector(fieldsA,majority));
        Assert.Equal(fieldsB.Cell,SuefCoastalMaterialDonor.SelectSector(fieldsB,majority));
        Assert.Equal(majority,SuefCoastalMaterialDonor.SelectSector(sea,majority));
        Assert.Equal(majority,SuefCoastalMaterialDonor.SelectSector(ice,majority));
        Assert.Null(SuefCoastalMaterialDonor.SelectSector(sea,null));
    }

    [Fact]
    public void NoLandNeighborReturnsNoDonor()
    {
        Assert.Null(SuefCoastalMaterialDonor.Select(Array.Empty<SuefCoastalMaterialDonor.Candidate>(),true));
        Assert.Null(SuefCoastalMaterialDonor.Select(new[]{
            Land(1,SuefTerrainKind.OpenWater,650_000),Land(2,SuefTerrainKind.FrozenWater,650_000)},true));
    }
}
