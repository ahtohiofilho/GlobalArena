using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSampledProductionTests
{
    [Fact]
    public void LocalReliefAffectsCropSuitabilityEvenWhenNeighborCentersAreEqual()
    {
        var geography=new AgriculturalLogicalGeography(
            new[]{new AgriculturalGeographicNode(1,0,0,500_000,true),
                new AgriculturalGeographicNode(2,0,0,500_000,true)},
            new[]{0,1,2},new[]{1,0});
        var baseline=AgriculturalGeographyProjection.Build(geography);
        var local=AgriculturalGeographyProjection.Build(geography,new[]{300_000,0});
        Assert.Equal(0,baseline.GetSlope(0));
        Assert.Equal(300_000,local.GetSlope(0));
        Assert.Equal(0,local.GetSlope(1));
        foreach(var crop in CropCatalog.All)
        {
            Assert.Equal(AgriculturalSuitability.Evaluate(crop.Id,new AgriculturalNode(0,500_000,300_000,true)),
                local.GetSuitability(0,crop.Id));
            Assert.True(local.GetSuitability(0,crop.Id)<=baseline.GetSuitability(0,crop.Id));
            Assert.Equal(baseline.GetSuitability(1,crop.Id),local.GetSuitability(1,crop.Id));
        }
        Assert.Throws<ArgumentException>(()=>AgriculturalGeographyProjection.Build(geography,new[]{0}));
        Assert.Throws<ArgumentException>(()=>AgriculturalGeographyProjection.Build(geography,new[]{0,1_000_001}));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void NativeProductionUsesLocalReliefAndKeepsWoodClimateLaw(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var world=surface.Source.World;
        var references=config.Rules.Production;
        Assert.True(references.SampledLocalRelief);
        var crops=CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U));
        var wood=new CommodityId(1U);var stone=new CommodityId(2U);
        var actual=new SuefPrimaryProduction(geography,references,crops,wood,stone);
        var control=new SuefPrimaryProduction(geography,references with {SampledLocalRelief=false},crops,wood,stone);
        long span=world.Tiles.Max(t=>t.ElevationRaw)-world.SeaLevelRaw;
        int land=0,rougher=0,smoother=0,changedCrops=0,changedStone=0;
        long sumOld=0,sumNew=0;
        foreach(var cell in world.PhysicalTopology.Cells)
        {
            int i=checked((int)cell.Id.Value-1);
            var raw=world.Tiles[i];
            var node=raw.Id;
            bool isLand=surface.SurfaceAt(cell.Id)==FoundationFineSurfaceKind.Land;
            int relief=checked((int)Math.Min(AgriculturalSuitability.Scale,surface.Source.SharedRelief!.Tiles[i].ReliefRaw));
            int oldRelief=checked((int)Math.Min(AgriculturalSuitability.Scale,
                cell.AdjacentCellIds.Sum(n=>Math.Abs(raw.ElevationRaw-world.Tiles[checked((int)n.Value-1)].ElevationRaw))/cell.AdjacentCellIds.Count));
            if(isLand)
            {
                land++;sumOld+=oldRelief;sumNew+=relief;
                if(relief>oldRelief)rougher++;
                if(relief<oldRelief)smoother++;
            }
            foreach(var crop in CropCatalog.All)
            {
                var item=crops[crop.Id];
                int score=AgriculturalSuitability.Evaluate(crop.Id,new AgriculturalNode(
                    checked((int)raw.TemperatureRaw),checked((int)raw.MoistureRaw),relief,isLand));
                ulong expected=FoundationLandClimateResponse.LimitAgriculturalOutput(
                    checked((ulong)((UInt128)references.CropYieldMicro*(uint)score/AgriculturalSuitability.Scale)),raw.TemperatureRaw);
                var output=actual.Quote(node,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput;
                Assert.Equal(expected,output);
                if(output!=control.Quote(node,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)changedCrops++;
            }
            ulong timber=actual.Quote(node,PhysicalWorkerOccupation.Forestry,wood).WholeTurnOutput;
            Assert.Equal(control.Quote(node,PhysicalWorkerOccupation.Forestry,wood).WholeTurnOutput,timber);
            Assert.Equal(isLand?FoundationLandClimateResponse.LimitForestryOutput(references.WoodYieldMicro,
                raw.TemperatureRaw,raw.MoistureRaw):0UL,timber);
            ulong rock=actual.Quote(node,PhysicalWorkerOccupation.Mining,stone).WholeTurnOutput;
            int altitude=isLand&&span>0?checked((int)((raw.ElevationRaw-world.SeaLevelRaw)*FoundationLandClimateResponse.Scale/span)):0;
            Assert.Equal(isLand?FoundationLandClimateResponse.LimitStoneOutput(references.StoneYieldMicro,
                altitude,relief,raw.TemperatureRaw):0UL,rock);
            if(rock!=control.Quote(node,PhysicalWorkerOccupation.Mining,stone).WholeTurnOutput)changedStone++;
        }
        Assert.True(land>0&&rougher+smoother>0&&changedCrops>0&&changedStone>0);
        Assert.False(SuefExperimentalStartup.MilitaryCandidate(seed,48,7).Rules.Production.SampledLocalRelief);
        var rules=config.Rules;
        var oldProvider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:control);
        var newProvider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:actual);
        Assert.NotEqual(Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,oldProvider,rules.Settlement,rules.Cycle)),
            Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,newProvider,rules.Settlement,rules.Cycle)));
        Assert.Equal(seed==20261013UL?2948:1839,surface.GameplayRivers.Count);
        Console.WriteLine(FormattableString.Invariant($"GA_ECONGEO03 seed={seed} land={land} rougher={rougher} smoother={smoother} changed_crop_quotes={changedCrops} changed_stone_quotes={changedStone} mean_old={sumOld/(double)land:F3} mean_local={sumNew/(double)land:F3} changed_wood_quotes=0"));
    }
}
