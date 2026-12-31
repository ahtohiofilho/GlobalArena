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
        Assert.Equal(digest,world.Sha256Hex);
        Console.WriteLine($"GA_TERRITORIAL04_PASS seed={seed} tiles={areas.Length} tile={site.Cell.Value} density={SuefTerritorialTrialCalibration.PlanADensity} extent={SuefTerritorialTrialCalibration.PlanAExtentMicro} trials={trials} reference={mean} no_runtime=true");
    }
}
