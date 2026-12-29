using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefBasicRevenuePreparedWorldTests
{
    [Theory]
    [InlineData(104729UL)]
    [InlineData(1618033UL)]
    public void ReadExactPreparedPlanetBeforeFounderPlacement(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var r=SuefBasicRevenueReference.Read(consumers,config.Rules.Settlement.Demand);
        var field=world.Topology.Cells.Select((c,i)=>(Land:world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land,
            Best:consumers.Production[i].Crops.Max())).ToArray();
        var expected=field.Where(t=>t.Land&&t.Best>0UL).ToArray();
        Assert.Equal(expected.Length,r.ProductiveLandTiles);
        Assert.Equal(expected.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.Best),r.CropOutputSumMicro);
        BigInteger rb=r.RevenueMicro;
        BigInteger radicand=r.CropOutputSumMicro*r.BasalDemandMicro;
        Assert.True(rb*rb*r.ProductiveLandTiles<=radicand&&(rb+1)*(rb+1)*r.ProductiveLandTiles>radicand);
        var again=SuefBasicRevenueReference.Read(consumers,config.Rules.Settlement.Demand);
        Assert.Equal(r.RevenueMicro,again.RevenueMicro);
        var land=field.Select(t=>t.Land).ToArray();var crop=field.Select(t=>t.Best).ToArray();
        var weights=SuefWeightedFounderPlacement.Weights(land,crop,new SuefFounderDistributionProfile(125,0));
        decimal mean=(decimal)r.CropOutputSumMicro/r.ProductiveLandTiles;
        for(int i=0;i<field.Length;i++)
            if(land[i]&&crop[i]>0UL)
                Assert.Equal(Math.Max(50L,(long)decimal.Round(1000m*crop[i]/mean,0,MidpointRounding.AwayFromZero)),weights[i]);
        Console.WriteLine($"GA_ECON_RB seed={seed} physical=48 model=CurrentParent productive_land={r.ProductiveLandTiles} sum_micro={r.CropOutputSumMicro} demand_micro={r.BasalDemandMicro} rb_micro={r.RevenueMicro} founder_metric_parity=true");
        foreach(uint factor in new[]{2U,3U,4U})
            Console.WriteLine($"GA_ECON_RB_LADDER seed={seed} factor={factor} alpha=1 levels={string.Join(",",r.CreateLadder(factor,6,1,1).Levels)}");
        ReadAffordability(seed,config.Roster,config.Rules,consumers,r);
    }

    // A stationary, no-spending control, not a proposed new genesis.
    // Measure genuine available cash instead of equating RB with savings.
    private static void ReadAffordability(ulong seed,CivilizationRuntimeState roster,
        SuefNewGameRules rules,SuefPreparedFaultConsumers consumers,SuefBasicRevenueReference rb)
    {
        var founders=SuefNewGame.PlaceFaultFounders(consumers,roster,true,rules.FounderMinimumCropOutputMicro,
            SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Seeded,seed));
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,roster,rules.Nutrition);
        var genesis=source.Current;
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        // One common base-2 ladder samples absolute scales 1/4 to 32 RB.
        // No assignment of these scales to actual asset categories yet.
        var levels=rb.CreateLadder(2,8,1,4).Levels;
        var first=new Dictionary<(CivilizationId Owner,int Index),ulong>();
        var finalCash=new Dictionary<CivilizationId,BigInteger>();
        SuefProvinceStationaryPublication? prior=null;
        const ulong horizon=12UL;
        for(ulong turn=1;turn<=horizon;turn++)
        {
            var current=prior is null?
                SuefProvinceStationaryPublication.Publish(source,rules.Time,provider,rules.Settlement,policy,4096,hybridRegional:true):
                prior.Advance();
            Assert.Equal(turn,current.State.Revision);
            Assert.Same(genesis,source.Current);
            Assert.Equal(roster.Civilizations.Count,current.State.Workers.Workers.Count);
            foreach(var owner in roster.Civilizations)
            {
                var account=current.State.Treasury.Get(owner);
                var burden=current.Consequences.Sustainability!.Finances.Single(f=>f.Owner==owner).BurdenScaled;
                BigInteger opening=prior?.State.Treasury.Get(owner).CashScaled??BigInteger.Zero;
                Assert.Equal(opening+current.Consequences.Credits[owner]-burden,account.CashScaled);
                Assert.Equal(BigInteger.Zero,account.TotalInfrastructureInvestmentScaled);
                Assert.Equal(BigInteger.Zero,account.TotalDemographicPurchaseDebitsScaled);
                finalCash[owner]=account.CashScaled;
                for(int i=0;i<levels.Count;i++)
                    if(account.CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(levels[i]))
                        first.TryAdd((owner,i),turn);
            }
            prior=current;
        }
        ulong rate=provider.ConstructionRate!.Value;
        for(int i=0;i<levels.Count;i++)
        {
            ulong price=levels[i];
            ulong delta=price-(i==0?0UL:levels[i-1]);
            var turns=roster.Civilizations.Where(o=>first.ContainsKey((o,i)))
                .Select(o=>first[(o,i)]).OrderBy(t=>t).ToArray();
            // Cash-only first affordability; no reserve, work or upgrade
            // is submitted. Non-affordability within the horizon is censored.
            string reached=turns.Length==0?"none":string.Join(",",turns);
            Console.WriteLine($"GA_ECON_CAPITAL01C seed={seed} horizon={horizon} scale_numerator={1UL<<i} scale_denominator=4 price_micro={price} increment_micro={delta} work_micro={FoundationConstructionWorkPolicy.RequiredWorkMicro(price,rate)} increment_work_micro={FoundationConstructionWorkPolicy.RequiredWorkMicro(delta,rate)} affordable={turns.Length}/{roster.Civilizations.Count} first_turns={reached}");
        }
        var unit=GlobalArenaMoneyScale.FromMoneyMicro(rb.RevenueMicro);
        Console.WriteLine($"GA_ECON_CAPITAL01C_CASH seed={seed} horizon={horizon} rb_micro={rb.RevenueMicro} rb_scaled={unit} balances_scaled={string.Join(",",finalCash.OrderBy(p=>p.Key.Value).Select(p=>p.Value))}");
        // At the existing technical references, compute the response of
        // full, undegraded stock. This is not a new operating policy.
        var ground=rules.Logistics.Construction.LandBaseCostMoneyMicro;
        var farm=FoundationTechnicalProductionCatalog.For(new CommodityId(3U)).ReferenceCapitalMoneyMicro;
        foreach(ulong capital in levels)
        {
            ulong freight=FoundationInfrastructureCapitalResponse.ProjectUnitCost(250_000UL,capital,ground);
            var output=FoundationTileProductivityLaw.TotalOutputMicro(1_000_000UL,1_000_000UL,capital,farm);
            Console.WriteLine($"GA_ECON_CAPITAL01C_RESPONSE seed={seed} capital_micro={capital} ground_reference_micro={ground} farm_reference_micro={farm} flat_freight_micro={freight} farm_reference_output_micro={output}");
        }
    }

}
