using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Read only one prepared map. No game close, market solve or player policy.
public sealed class SuefDemandGeographicReferenceAuditTests
{
    private const ulong U=1_000_000UL;

    [Fact]
    public void MeasureBasicReferenceOnManualG96ProfileE()
    {
        const ulong seed=920218352UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,96,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,
            differentiatedCargo:true,manualRoster:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration,
            compressHighRelief:true).PrepareConservedLakes();
        // Same prepared natural production projection used by the civilian provider.
        // No mineral projection, routing graph, founder simulation or UI required.
        var production=SuefTierPrimaryProductionLab.Read(world,config.Rules.Production);
        var cells=world.Topology.Cells;
        Assert.Equal(cells.Count,production.Count);
        var referenceArea=cells.Aggregate(BigInteger.Zero,(sum,c)=>
            sum+SuefGeometricProductiveArea.HorizontalFanWeightForAudit(world,c.Id)*SuefGeometricProductiveArea.Scale)/cells.Count;
        Assert.True(referenceArea>0);
        var land=cells.Select(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        var best=production.Select(p=>p.Crops.Max()).ToArray();
        var demand=config.Rules.Settlement.Demand;
        var basal=demand.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,new CommodityId(3U));
        var rb=SuefBasicRevenueReference.FromNaturalCropField(land,best,basal);
        var rawBasket=demand.Commodities.Aggregate(0UL,(sum,item)=>checked(sum+
            demand.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,item)));
        Console.WriteLine($"GA_ECON_GEO_PLANET seed={seed} physical=96 regional=12 profile=E land_target={options.LandTargetPercent} tiles={cells.Count} land={land.Count(b=>b)} productive_crop={rb.ProductiveLandTiles} crop_mean_micro={rb.CropOutputSumMicro/rb.ProductiveLandTiles} original_rb_micro={rb.RevenueMicro} original_basal_crop_micro={basal} raw_basket_micro={rawBasket}");
        var inventory=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var intensity=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var families=new[]{
            (Item:3U,Source:FoundationInventoryDemandSource.Agriculture,Field:best),
            (Item:1U,Source:FoundationInventoryDemandSource.Forestry,Field:production.Select(p=>p.Wood).ToArray()),
            (Item:2U,Source:FoundationInventoryDemandSource.Stone,Field:production.Select(p=>p.Stone).ToArray())};
        foreach(var family in families)
        {
            var indices=Enumerable.Range(0,cells.Count).Where(i=>land[i])
                .OrderBy(i=>family.Field[i]).ThenBy(i=>cells[i].Id.Value).ToArray();
            Assert.NotEmpty(indices);
            var positive=indices.Where(i=>family.Field[i]>0UL).ToArray();
            Assert.NotEmpty(positive);
            ulong Quantile(int percent)=>family.Field[indices[(indices.Length-1)*percent/100]];
            BigInteger sum=indices.Aggregate(BigInteger.Zero,(s,i)=>s+family.Field[i]);
            Console.WriteLine($"GA_ECON_GEO_NATURAL family={family.Source} land={indices.Length} positive={positive.Length} mean_all_micro={sum/indices.Length} mean_positive_micro={sum/positive.Length} p10={Quantile(10)} p50={Quantile(50)} p90={Quantile(90)} max={Quantile(100)}");
            // 65 deterministic rank-spaced sites from positive land per family.
            // Include the actual user's first tile when it has positive yield.
            // This is a quantile screen, not an unbiased population estimate.
            var sample=Enumerable.Range(0,65).Select(k=>positive[(positive.Length-1)*k/64]).ToList();
            var manual=Array.FindIndex(cells.Select(c=>c.Id.Value).ToArray(),id=>id==29758UL);
            if(manual>=0&&land[manual]&&family.Field[manual]>0UL)sample.Add(manual);
            var sites=sample.Distinct().ToArray();
            var item=new CommodityId(family.Item);
            var profile=intensity.For(item);
            var kref=FoundationTechnicalProductionCatalog.For(item).ReferenceCapitalMoneyMicro;
            var dry=sites.ToDictionary(i=>i,i=>SuefSharedSurfaceGeography.Read(world,cells[i].Id).Dry);
            // Positive natural land output should require a positive dry surface.
            Assert.All(dry.Values,a=>Assert.True(a>0));
            BigInteger Output(int i,int level,int workers)
            {
                ulong stock=ladder.Levels[level-1];
                BigInteger effort=(BigInteger)workers*U;
                var asset=new FoundationLevelTerritorialProductivity.Asset(1,stock,stock,kref,
                    family.Field[i],effort,effort*U);
                var site=Assert.Single(FoundationContinuousTerritorialProductivity.Evaluate(ladder,
                    referenceArea,dry[i],new[]{new FoundationContinuousTerritorialProductivity.Use(
                        asset,profile.ContributionMicro,profile.ExposureMicro)}).Sites);
                Assert.True(site.Output>=0&&site.Output<=site.TechnicalOutput);
                return site.Output;
            }
            BigInteger Upkeep(int level)=>inventory.Integrate(family.Source,ladder.Levels[level-1])
                .Aggregate(BigInteger.Zero,(s,r)=>s+r.Numerator)/(U*inventory.IntegrationDenominator);
            var l1=sites.ToDictionary(i=>i,i=>Output(i,1,1));
            BigInteger Q(BigInteger[] sorted,int percent)=>sorted[(sorted.Length-1)*percent/100];
            for(int level=1;level<=ladder.Levels.Count;level++)
            foreach(int workers in new[]{1,level}.Distinct())
            {
                var upkeep=Upkeep(level);
                var outputs=sites.Select(i=>Output(i,level,workers)).ToArray();
                var sorted=outputs.OrderBy(v=>v).ToArray();
                // Compare to N identical L1 sites, not an actual placement option.
                // Reference-value comparison excludes price, logistics, construction,
                // imports and dynamic degradation. No assertion about profitability.
                var delta=sites.Select((i,j)=>outputs[j]-workers*l1[i]-
                    (upkeep-workers*Upkeep(1))).OrderBy(v=>v).ToArray();
                Console.WriteLine($"GA_ECON_GEO_CURVE family={family.Source} level={level} workers={workers} sample={sites.Length} upkeep_micro={upkeep} output_p10={Q(sorted,10)} output_p50={Q(sorted,50)} output_p90={Q(sorted,90)} output_max={sorted[^1]} reference_delta_vs_n_l1_p50={Q(delta,50)} positive_delta_sites={delta.Count(v=>v>0)}");
                foreach(ulong x in new[]{1_250_000UL,U,750_000UL,500_000UL})
                {
                    BigInteger need=(BigInteger)workers*x+upkeep;
                    Console.WriteLine($"GA_ECON_GEO_PRESSURE family={family.Source} level={level} workers={workers} basal_micro={x} sample={sites.Length} need_micro={need} reference_covered_sites={outputs.Count(v=>v>=need)}");
                }
                if(sites.Contains(manual))
                    Console.WriteLine($"GA_ECON_GEO_MANUAL tile=29758 family={family.Source} level={level} workers={workers} natural_micro={family.Field[manual]} output_micro={outputs[Array.IndexOf(sites,manual)]} upkeep_micro={upkeep}");
            }
        }
    }
}
