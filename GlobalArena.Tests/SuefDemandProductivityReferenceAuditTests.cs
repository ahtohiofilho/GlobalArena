using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Detached reference-value screen, not an economic close or a balance gate.
public sealed class SuefDemandProductivityReferenceAuditTests
{
    [Fact]
    public void CompareExistingD1AndMaintenanceCurvesWithoutChangingPolicy()
    {
        const ulong u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(920218352UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var worker=config.Rules.Settlement.Demand;
        var inventory=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        var intensity=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var workerTotal=worker.Commodities.Aggregate(0UL,(sum,item)=>checked(sum+
            worker.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,item)));
        Assert.Equal(10_100_000UL,workerTotal);
        foreach(var profile in Enum.GetValues<FoundationPhysicalDemandProfile>())
            Assert.All(worker.Commodities,item=>Assert.Equal(
                worker.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,item),
                worker.IntensityMicroPerWorker(profile,item)));
        var families=new[]{
            (Item:1U,Source:FoundationInventoryDemandSource.Forestry),
            (Item:2U,Source:FoundationInventoryDemandSource.Stone),
            (Item:3U,Source:FoundationInventoryDemandSource.Agriculture)};
        int rows=0;
        foreach(var family in families)
        foreach(ulong natural in new[]{u,1_500_000UL})
        foreach(int dry in new[]{1000,4000})
        for(int level=1;level<=ladder.Levels.Count;level++)
        foreach(int n in new[]{1,level}.Distinct())
        {
            var item=new CommodityId(family.Item);
            var profile=intensity.For(item);
            ulong stock=ladder.Levels[level-1];
            BigInteger effort=(BigInteger)n*u;
            var asset=new FoundationLevelTerritorialProductivity.Asset(1,stock,stock,
                FoundationTechnicalProductionCatalog.For(item).ReferenceCapitalMoneyMicro,natural,effort,effort*u);
            var response=FoundationContinuousTerritorialProductivity.Evaluate(ladder,1000,dry,
                new[]{new FoundationContinuousTerritorialProductivity.Use(asset,profile.ContributionMicro,profile.ExposureMicro)});
            var site=Assert.Single(response.Sites);
            var materials=inventory.Integrate(family.Source,stock).ToArray();
            BigInteger upkeep=materials.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.Numerator)
                /(u*inventory.IntegrationDenominator);
            Assert.Equal(level,site.CommissionedLevel);
            Assert.True(site.Output>0&&site.Output<=site.TechnicalOutput);
            Assert.Equal(site.Output,FoundationContinuousTerritorialProductivity.Evaluate(ladder,1000,dry,
                new[]{new FoundationContinuousTerritorialProductivity.Use(asset,profile.ContributionMicro,profile.ExposureMicro)}).Sites.Single().Output);
            Assert.True(upkeep>0);
            foreach(ulong basal in new[]{workerTotal,1_250_000UL,u,750_000UL,500_000UL})
            {
                BigInteger need=(BigInteger)n*basal+upkeep;
                // All unlike goods valued at the same explicit unit reference
                // price, NOT actual settlement. Aggregate upkeep floors once
                // only for this diagnostic; live attribution is per commodity.
                Console.WriteLine($"GA_ECON_REFERENCE family={family.Source} natural_micro={natural} dry_ref={dry}/1000 level={level} workers={n} capital_micro={stock} technical_micro={site.TechnicalOutput} output_micro={site.Output} human_reference_micro={basal} material_reference_micro={upkeep} total_reference_micro={need} reference_gap_micro={site.Output-need}");
                rows++;
            }
        }
        Assert.Equal(420,rows);
    }
}
