using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialTrialCalibrationTests
{
    private const ulong U=1_000_000UL;

    [Fact]
    public void ExplicitPlanAUsesOneCommonAreaScaleAndNoLocalRenormalization()
    {
        var profile=SuefTerritorialTrialCalibration.PlanAForAudit(1600);
        Assert.Equal(16UL,profile.WorkersPerReferenceCell);
        Assert.Equal(500_000U,profile.ExtentMicro);
        Assert.Equal(new BigInteger(100),profile.WorkerArea);
        var claim=profile.Project(1,3*U,3*U,U,U,(BigInteger)U*U,U);
        Assert.Equal(new BigInteger(150),claim.InstalledArea);
        var large=FoundationSharedSurfaceProductivity.Evaluate(1600,new[]{claim});
        var small=FoundationSharedSurfaceProductivity.Evaluate(800,new[]{claim});
        Assert.Equal(new BigInteger(150),large.Sites[0].OccupiedNumerator/large.AreaDenominator);
        Assert.Equal(new BigInteger(150),small.Sites[0].OccupiedNumerator/small.AreaDenominator);
        Assert.Equal(large.Sites[0].OutputMicro,small.Sites[0].OutputMicro);
        Assert.Throws<ArgumentException>(()=>FoundationSharedSurfaceProductivity.Evaluate(149,new[]{claim}));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefTerritorialTrialCalibration.CompareForAudit(1600,0,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefTerritorialTrialCalibration.CompareForAudit(1600,16,1_000_001));
    }

    [Fact]
    public void G96TrialRetainsEarlyCoexistenceAndExposesOperationalScarcity()
    {
        const ulong seed=920218352UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,96,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic,compressHighRelief:true).PrepareConservedLakes();
        string digest=world.Sha256Hex;
        var areas=world.Topology.Cells.Select(c=>SuefSharedSurfaceGeography.Read(world,c.Id)).ToArray();
        Assert.Equal(92162,areas.Length);
        var mean=areas.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.Whole)/areas.Length;
        var native=SuefTierPrimaryProductionLab.Read(world,config.Rules.Production);
        var eligible=Enumerable.Range(0,areas.Length).Where(i=>areas[i].Dry>0&&native[i].Crops.Max()>0&&native[i].Wood>0).ToArray();
        Assert.NotEmpty(eligible);
        var index=eligible.Where(i=>areas[i].Dry==areas[i].Whole&&native[i].Stone>0)
            .OrderBy(i=>BigInteger.Abs(areas[i].Whole-mean)).ThenBy(i=>i).First();
        var site=areas[index];
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        ulong cropRef=FoundationTechnicalProductionCatalog.For(new CommodityId(3U)).ReferenceCapitalMoneyMicro;
        ulong woodRef=FoundationTechnicalProductionCatalog.For(new CommodityId(1U)).ReferenceCapitalMoneyMicro;
        ulong stoneRef=FoundationTechnicalProductionCatalog.For(new CommodityId(2U)).ReferenceCapitalMoneyMicro;

        FoundationSharedSurfaceProductivity.Claim Claim(SuefTerritorialTrialCalibration profile,
            ulong id,int level,int workers,ulong reference,ulong natural)
        {
            ulong stock=ladder.Levels[level-1];
            BigInteger effort=(BigInteger)workers*U;
            return profile.Project(id,stock,stock,reference,effort,effort*U,natural);
        }
        static BigInteger Native(FoundationSharedSurfaceProductivity.Claim c)
            =>FoundationTileProductivityLaw.EffectiveOutputMicro(c.NaturalOutputMicro,c.EffortMicro,
                c.SurvivingCapitalMoneyMicro,c.CapitalReferenceMoneyMicro,c.WorkNumerator);

        int trials=0;
        foreach(ulong density in new ulong[]{8,16,32})
        {
            var profile=density==SuefTerritorialTrialCalibration.PlanADensity?
                SuefTerritorialTrialCalibration.PlanAForAudit(mean):
                SuefTerritorialTrialCalibration.CompareForAudit(mean,density,SuefTerritorialTrialCalibration.PlanAExtentMicro);
            foreach(var scenario in new[]{(Name:"genesis",FarmLevel:1,WoodLevel:1,Farm:1,Wood:1,Stone:0),
                (Name:"manual-like",FarmLevel:2,WoodLevel:1,Farm:3,Wood:1,Stone:0),
                (Name:"diverse",FarmLevel:2,WoodLevel:1,Farm:3,Wood:1,Stone:1),
                (Name:"developed",FarmLevel:4,WoodLevel:4,Farm:8,Wood:4,Stone:2),
                (Name:"crowded",FarmLevel:4,WoodLevel:4,Farm:24,Wood:8,Stone:4)})
            {
                var farm=Claim(profile,3,scenario.FarmLevel,scenario.Farm,cropRef,native[index].Crops.Max());
                var wood=Claim(profile,1,scenario.WoodLevel,scenario.Wood,woodRef,native[index].Wood);
                var claims=new List<FoundationSharedSurfaceProductivity.Claim>{farm,wood};
                if(scenario.Stone>0)claims.Add(Claim(profile,2,1,scenario.Stone,stoneRef,native[index].Stone));
                var fixedArea=claims.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.InstalledArea);
                var request=claims.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.InstalledArea+c.AdditionalOperatingArea);
                int admitted=eligible.Count(i=>areas[i].Dry>=fixedArea);
                int fits=eligible.Count(i=>areas[i].Dry>=request);
                Assert.True(fits<=admitted&&admitted<=eligible.Length);
                Assert.True(fixedArea<=site.Dry);
                var gradual=FoundationSharedSurfaceProductivity.Evaluate(site.Dry,claims);
                var scarcity=FoundationSharedSurfaceProductivity.EvaluateScarcityReference(site.Dry,claims);
                Assert.Equal(site.Dry*gradual.AreaDenominator,gradual.UnusedNumerator+
                    gradual.Sites.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.OccupiedNumerator));
                foreach(var c in claims)
                {
                    var gradualSite=gradual.Sites.Single(row=>row.Activity==c.Activity);
                    var scarcitySite=scarcity.Sites.Single(row=>row.Activity==c.Activity);
                    Assert.True(gradualSite.OutputMicro<=scarcitySite.OutputMicro&&scarcitySite.OutputMicro<=Native(c));
                    if(request<=site.Dry)Assert.Equal(Native(c),scarcitySite.OutputMicro);
                }
                if(density==SuefTerritorialTrialCalibration.PlanADensity)
                {
                    if(scenario.Name is "genesis" or "manual-like" or "diverse")
                    {
                        // Early diversification must leave substantial
                        // slack on the representative dry site. This is
                        // a provisional design gate, not physical data.
                        Assert.True(request*2<site.Dry);
                        Assert.True(gradual.Sites.All(s=>s.OutputMicro>0));
                    }
                    if(scenario.Name=="crowded")
                    {
                        Assert.True(request>site.Dry);
                        Assert.Equal(BigInteger.Zero,gradual.UnusedNumerator);
                        Assert.Contains(scarcity.Sites,s=>s.OutputMicro<Native(claims.Single(c=>c.Activity==s.Activity)));
                    }
                }
                string Loss(ulong id)
                {
                    var isolated=Native(claims.Single(c=>c.Activity==id));
                    if(isolated.IsZero)return "undefined";
                    return ((isolated-gradual.Sites.Single(s=>s.Activity==id).OutputMicro)*10000/isolated).ToString();
                }
                Console.WriteLine($"GA_TERRITORIAL04_TRIAL density={density} extent={profile.ExtentMicro} scenario={scenario.Name} fixed_bp={fixedArea*10000/site.Dry} requested_bp={request*10000/site.Dry} farm_loss_bp={Loss(3)} wood_loss_bp={Loss(1)} stone_loss_bp={(scenario.Stone>0?Loss(2):"na")} admitted={admitted} fits={fits} crop_wood_eligible={eligible.Length}");
                trials++;
            }
        }
        Assert.Equal(15,trials);

        // Revised #2095 response: equal capital and effective work.
        // Separate homogeneous reference clones from real adjacent
        // tiles with distinct geography. Do not select a density here.
        var dryOrdered=eligible.OrderBy(i=>areas[i].Dry).ThenBy(i=>i).ToArray();
        var drySamples=new[]{(Name:"p10",Area:areas[dryOrdered[dryOrdered.Length/10]].Dry),
            (Name:"p50",Area:areas[dryOrdered[dryOrdered.Length/2]].Dry),
            (Name:"p90",Area:areas[dryOrdered[dryOrdered.Length*9/10]].Dry),
            (Name:"full",Area:site.Dry)};
        var eligibleSet=eligible.ToHashSet();
        var edges=world.Topology.Edges.Where(e=>{
            int left=checked((int)e.IncidentCellIds[0].Value-1),right=checked((int)e.IncidentCellIds[1].Value-1);
            return eligibleSet.Contains(left)&&eligibleSet.Contains(right);
        }).OrderBy(e=>e.Id.Value).ToArray();
        Assert.True(edges.Length>=96);
        var adjacent=Enumerable.Range(0,96).Select(i=>edges[(int)((long)i*edges.Length/96)]).ToArray();
        FoundationMatchedTerritorialTrial.Site LayoutSite(ulong tile,BigInteger dry,int level,int workers,
            CommodityId commodity,ulong natural)
        {
            ulong stock=ladder.Levels[level-1];
            BigInteger effort=(BigInteger)workers*U;
            return new(tile,dry,commodity,new(tile,stock,stock,cropRef,natural,effort,effort*U));
        }
        string Ratio(FoundationMatchedTerritorialTrial.Reading reading)
            =>reading.Concentrated.Output is { } a&&reading.Dispersed.Output is { } b&&b>0?
                (a*10000/b).ToString():"na";
        int matchedCases=0,actualCases=0,diverseCases=0;
        foreach(ulong density in new ulong[]{4,8,16,32})
        foreach(uint extent in new uint[]{250_000,500_000,1_000_000})
        {
            var workerArea=FoundationTerritorialFootprintProxy.ReferenceWorkerArea(mean,density);
            foreach(var sample in drySamples)
            foreach(int level in new[]{2,3,4})
            {
                int count=1<<(level-1);
                var crop=new CommodityId(3);
                var concentrated=new[]{LayoutSite(1,sample.Area,level,count,crop,U)};
                var dispersed=Enumerable.Range(1,count).Select(i=>LayoutSite((ulong)i,sample.Area,1,1,crop,U)).ToArray();
                var result=FoundationMatchedTerritorialTrial.Compare(ladder,workerArea,extent,concentrated,dispersed);
                Assert.Equal(result.Concentrated.Budget,result.Dispersed.Budget);
                var intermediate=new[]{LayoutSite(1,sample.Area,level-1,count/2,crop,U),
                    LayoutSite(2,sample.Area,level-1,count/2,crop,U)};
                var pair=FoundationMatchedTerritorialTrial.Compare(ladder,workerArea,extent,concentrated,intermediate);
                Console.WriteLine($"GA_TERRITORIAL08_MATCH density={density} extent={extent} surface={sample.Name} level={level} workers={count} dry_bp={sample.Area*10000/mean} ratio_bp={Ratio(result)} pair_ratio_bp={Ratio(pair)} concentrated_conflicts={result.Concentrated.FootprintConflicts} dispersed_conflicts={result.Dispersed.FootprintConflicts} concentrated_shortage={result.Concentrated.OperationalShortages}");
                matchedCases++;
            }

            // Test both endpoints, same viable crop chosen by largest
            // combined native yield. No preferred concentrated endpoint.
            int wins=0,losses=0,ties=0,conflicts=0,skipped=0;
            foreach(var edge in adjacent)
            {
                int left=checked((int)edge.IncidentCellIds[0].Value-1),right=checked((int)edge.IncidentCellIds[1].Value-1);
                var crops=Enumerable.Range(0,native[left].Crops.Count)
                    .Where(i=>native[left].Crops[i]>0&&native[right].Crops[i]>0)
                    .OrderByDescending(i=>(BigInteger)native[left].Crops[i]+native[right].Crops[i]).ThenBy(i=>i).ToArray();
                if(crops.Length==0){skipped++;continue;}
                int choice=crops[0];
                // Commodity identity is a comparison label for this
                // exact common crop index; both sides share the label.
                var crop=new CommodityId((uint)(3+choice));
                var dispersed=new[]{LayoutSite(areas[left].Cell.Value,areas[left].Dry,1,1,crop,native[left].Crops[choice]),
                    LayoutSite(areas[right].Cell.Value,areas[right].Dry,1,1,crop,native[right].Crops[choice])};
                foreach(int endpoint in new[]{left,right})
                {
                    var concentrated=new[]{LayoutSite(areas[endpoint].Cell.Value,areas[endpoint].Dry,2,2,crop,native[endpoint].Crops[choice])};
                    var result=FoundationMatchedTerritorialTrial.Compare(ladder,workerArea,extent,concentrated,dispersed);
                    if(result.Concentrated.Output is not { } a||result.Dispersed.Output is not { } b)conflicts++;
                    else if(a>b)wins++;
                    else if(a<b)losses++;
                    else ties++;
                    actualCases++;
                }
            }
            Assert.Equal(2*(adjacent.Length-skipped),wins+losses+ties+conflicts);
            Console.WriteLine($"GA_TERRITORIAL08_ADJACENT density={density} extent={extent} wins={wins} losses={losses} ties={ties} conflicts={conflicts} skipped_edges={skipped}");

            // Same capital/work and G in both placements, cloned dry
            // geometry. Distinct goods are never summed.
            foreach(int farmWorkers in new[]{1,3})
            {
                int farmLevel=farmWorkers==1?1:2;
                var farm=LayoutSite(3,site.Dry,farmLevel,farmWorkers,new CommodityId(3),native[index].Crops.Max()).Asset;
                var logger=LayoutSite(1,site.Dry,1,1,new CommodityId(1),native[index].Wood).Asset with {Reference=woodRef};
                var farmClaim=FoundationLevelTerritorialProductivity.Claim(ladder,workerArea,extent,farm);
                var logClaim=FoundationLevelTerritorialProductivity.Claim(ladder,workerArea,extent,logger);
                var fixedArea=farmClaim.InstalledArea+logClaim.InstalledArea;
                var need=fixedArea+farmClaim.AdditionalOperatingArea+logClaim.AdditionalOperatingArea;
                if(fixedArea<=site.Dry)
                {
                    var together=FoundationLevelTerritorialProductivity.EvaluateMonotone(ladder,workerArea,extent,site.Dry,new[]{farm,logger});
                    var farmAlone=FoundationLevelTerritorialProductivity.EvaluateMonotone(ladder,workerArea,extent,site.Dry,new[]{farm}).Sites[0];
                    var loggerAlone=FoundationLevelTerritorialProductivity.EvaluateMonotone(ladder,workerArea,extent,site.Dry,new[]{logger}).Sites[0];
                    var actualFarm=together.Sites.Single(x=>x.Activity==farm.Activity);
                    var actualLog=together.Sites.Single(x=>x.Activity==logger.Activity);
                    Assert.True(actualFarm.Output<=farmAlone.Output&&actualLog.Output<=loggerAlone.Output);
                    Console.WriteLine($"GA_TERRITORIAL08_DIVERSE density={density} extent={extent} farm_workers={farmWorkers} requested_bp={need*10000/site.Dry} farm_ratio_bp={actualFarm.Output*10000/farmAlone.Output} wood_ratio_bp={actualLog.Output*10000/loggerAlone.Output}");
                }
                else Console.WriteLine($"GA_TERRITORIAL08_DIVERSE density={density} extent={extent} farm_workers={farmWorkers} requested_bp={need*10000/site.Dry} blocked=true");
                diverseCases++;
            }
        }
        Assert.Equal(144,matchedCases);
        Assert.Equal(24,diverseCases);
        Assert.True(actualCases>0);
        Console.WriteLine($"GA_TERRITORIAL08_PASS matched={matchedCases} adjacent={actualCases} diverse={diverseCases} calibration_selected=false readonly=true");
        // Operator-requested density 1, literal existing footprint rule.
        // Do not shrink the fixed footprint to make the trial admissible.
        // Compare against density 8 with identical natural viability sets.
        var agriculturalSites=Enumerable.Range(0,areas.Length)
            .Where(i=>areas[i].Dry>0&&native[i].Crops.Max()>0).ToArray();
        Assert.NotEmpty(agriculturalSites);
        int densityOneCases=0;
        foreach(ulong trialDensity in new ulong[]{1,8})
        {
            var areaPerWorker=FoundationTerritorialFootprintProxy.ReferenceWorkerArea(mean,trialDensity);
            if(trialDensity==1)Assert.Equal(mean,areaPerWorker);
            foreach(var scenario in new[]{
                (Name:"L1_idle",Level:1,Farm:0,Wood:0),
                (Name:"L1_one",Level:1,Farm:1,Wood:0),
                (Name:"L1_two",Level:1,Farm:2,Wood:0),
                (Name:"L2_one",Level:2,Farm:1,Wood:0),
                (Name:"L2_optimum",Level:2,Farm:2,Wood:0),
                (Name:"L3_optimum",Level:3,Farm:3,Wood:0),
                (Name:"L4_optimum",Level:4,Farm:4,Wood:0),
                (Name:"L1_plus_wood",Level:1,Farm:1,Wood:1),
                (Name:"L2_plus_wood",Level:2,Farm:2,Wood:1)})
            {
                var agriculture=LayoutSite(3,site.Dry,scenario.Level,scenario.Farm,new CommodityId(3),native[index].Crops.Max()).Asset;
                var assets=new List<FoundationLevelTerritorialProductivity.Asset>{agriculture};
                if(scenario.Wood>0)assets.Add(LayoutSite(1,site.Dry,1,scenario.Wood,new CommodityId(1),native[index].Wood).Asset with {Reference=woodRef});
                var claims=assets.Select(asset=>FoundationLevelTerritorialProductivity.Claim(ladder,areaPerWorker,500_000,asset)).ToArray();
                var fixedDemand=claims.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.InstalledArea);
                var totalDemand=claims.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.InstalledArea+c.AdditionalOperatingArea);
                var candidates=scenario.Wood>0?eligible:agriculturalSites;
                int admitted=candidates.Count(i=>areas[i].Dry>=fixedDemand);
                int fullFit=candidates.Count(i=>areas[i].Dry>=totalDemand);
                Assert.InRange(fullFit,0,admitted);
                Assert.InRange(admitted,0,candidates.Length);
                var maxDry=candidates.Max(i=>areas[i].Dry);
                if(fixedDemand>maxDry)Assert.Equal(0,admitted);
                string status="footprint_conflict";
                string output="na",unconstrained="na";
                if(site.Dry>=fixedDemand)
                {
                    var response=FoundationLevelTerritorialProductivity.EvaluateMonotone(ladder,areaPerWorker,500_000,site.Dry,assets);
                    var farmSite=response.Sites.Single(s=>s.Activity==3);
                    output=farmSite.Output.ToString();
                    unconstrained=farmSite.UnconstrainedOutput.ToString();
                    status=site.Dry>=totalDemand?"fit":"operational_shortage";
                    Assert.True(farmSite.Output<=farmSite.UnconstrainedOutput);
                }
                Console.WriteLine($"GA_TERRITORIAL10_DENSITY density={trialDensity} extent=500000 scenario={scenario.Name} fixed_ref_bp={fixedDemand*10000/mean} requested_ref_bp={totalDemand*10000/mean} eligible={candidates.Length} admitted={admitted} fit={fullFit} max_dry_ref_bp={maxDry*10000/mean} sample_status={status} farm_output={output} farm_unconstrained={unconstrained}");
                densityOneCases++;
            }
        }
        Assert.Equal(18,densityOneCases);
        Console.WriteLine($"GA_TERRITORIAL10_G96_PASS cases={densityOneCases} seed={seed} tiles={areas.Length} no_runtime=true");
        // Density 1 reinterpreted as dimensionless pressure. Same G96
        // planet, no new preparation. The old footprint conflicts above
        // remain as a historical counterexample, not active admission.
        var intensity=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        FoundationContinuousTerritorialProductivity.Use PressureUse(
            FoundationLevelTerritorialProductivity.Asset asset,CommodityId item)
        {
            var profile=intensity.For(item);
            return new(asset,profile.ContributionMicro,profile.ExposureMicro);
        }
        var orderedAgriculture=agriculturalSites.OrderBy(i=>areas[i].Dry).ThenBy(i=>i).ToArray();
        var sampledAgriculture=Enumerable.Range(0,96)
            .Select(i=>orderedAgriculture[(int)((long)i*(orderedAgriculture.Length-1)/95)]).ToArray();
        int pressureSamples=0,priorL1Conflicts=0,priorL2Conflicts=0,sublinear=0,zeroFloor=0;
        foreach(int cellIndex in sampledAgriculture)
        {
            var cell=areas[cellIndex];
            int cropIndex=Enumerable.Range(0,native[cellIndex].Crops.Count)
                .OrderByDescending(i=>native[cellIndex].Crops[i]).ThenBy(i=>i).First();
            var item=new CommodityId((uint)(3+cropIndex));
            ulong g= native[cellIndex].Crops[cropIndex];
            var first=LayoutSite(3,cell.Dry,1,1,item,g).Asset;
            var second=LayoutSite(3,cell.Dry,2,2,item,g).Asset;
            var one=FoundationContinuousTerritorialProductivity.Evaluate(ladder,mean,cell.Dry,new[]{PressureUse(first,item)});
            var two=FoundationContinuousTerritorialProductivity.Evaluate(ladder,mean,cell.Dry,new[]{PressureUse(second,item)});
            Assert.Equal(3*one.TotalPressureNumerator,two.TotalPressureNumerator);
            Assert.Equal(one.PressureDenominator,two.PressureDenominator);
            var q1=one.Sites[0].Output;
            var q2=two.Sites[0].Output;
            Assert.True(q1<=one.Sites[0].TechnicalOutput&&q2<=two.Sites[0].TechnicalOutput);
            if(q1==0||q2==0)zeroFloor++;
            else if(q2>q1&&q2<2*q1)sublinear++;
            if(cell.Dry<mean)priorL1Conflicts++;
            if(cell.Dry<mean+mean/2)priorL2Conflicts++;
            pressureSamples++;
        }
        Assert.Equal(96,pressureSamples);
        Assert.True(priorL1Conflicts>0&&priorL2Conflicts>0&&sublinear>0);
        Console.WriteLine($"GA_TERRITORIAL11_G96_SAMPLE evaluated={pressureSamples} prior_l1_conflicts={priorL1Conflicts} prior_l2_conflicts={priorL2Conflicts} sublinear={sublinear} zero_floor={zeroFloor}");
        // Early mixed sectors at the reference-like real tile. No
        // commodity-pair coefficient, no combining unlike output units.
        // The existing explicit surface hypothesis assigns full intensity
        // to crop, wood and stone. Lower sector intensities remain open.
        var farmItem=new CommodityId(3);
        var woodItem=new CommodityId(1);
        foreach(var workload in new[]{(Level:1,Farm:1,Wood:1),(Level:2,Farm:2,Wood:1),
            (Level:4,Farm:4,Wood:1),(Level:1,Farm:500,Wood:1)})
        {
            var farmAsset=LayoutSite(3,site.Dry,workload.Level,workload.Farm,farmItem,native[index].Crops.Max()).Asset;
            var woodAsset=LayoutSite(1,site.Dry,1,workload.Wood,woodItem,native[index].Wood).Asset with {Reference=woodRef};
            var farmUse=PressureUse(farmAsset,farmItem);
            var woodUse=PressureUse(woodAsset,woodItem);
            var both=FoundationContinuousTerritorialProductivity.Evaluate(ladder,mean,site.Dry,new[]{farmUse,woodUse});
            var farmOnly=FoundationContinuousTerritorialProductivity.Evaluate(ladder,mean,site.Dry,new[]{farmUse});
            var woodOnly=FoundationContinuousTerritorialProductivity.Evaluate(ladder,mean,site.Dry,new[]{woodUse});
            var farmResult=both.Sites.Single(s=>s.Activity==3);
            var woodResult=both.Sites.Single(s=>s.Activity==1);
            Assert.Equal(farmOnly.TotalPressureNumerator+woodOnly.TotalPressureNumerator,both.TotalPressureNumerator);
            Assert.True(farmResult.Output<=farmOnly.Sites[0].Output&&woodResult.Output<=woodOnly.Sites[0].Output);
            Assert.True(farmResult.Output>0&&woodResult.Output>0);
            Console.WriteLine($"GA_TERRITORIAL11_G96_MIXED farm_level={workload.Level} farmers={workload.Farm} loggers={workload.Wood} pressure_bp={both.TotalPressureNumerator*10000/both.PressureDenominator} farm_output={farmResult.Output} farm_alone={farmOnly.Sites[0].Output} wood_output={woodResult.Output} wood_alone={woodOnly.Sites[0].Output}");
        }
        Console.WriteLine($"GA_TERRITORIAL11_G96_PASS seed={seed} tiles={areas.Length} density=1 sampled={pressureSamples} mixed=4 no_runtime=true");
        Assert.Equal(digest,world.Sha256Hex);
        Console.WriteLine($"GA_TERRITORIAL04_PASS seed={seed} tiles={areas.Length} tile={site.Cell.Value} density={SuefTerritorialTrialCalibration.PlanADensity} extent={SuefTerritorialTrialCalibration.PlanAExtentMicro} trials={trials} reference={mean} no_runtime=true");
    }
}
