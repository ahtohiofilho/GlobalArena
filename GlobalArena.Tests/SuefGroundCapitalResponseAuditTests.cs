using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGroundCapitalResponseAuditTests
{
    [Theory]
    [InlineData(104729UL)]
    [InlineData(1618033UL)]
    public void CompareActualGroundReferencesAtMatchedCapitalAndFixedCargo(ulong seed)
    {
        const ulong u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var rb=SuefBasicRevenueReference.Read(consumers,rules.Settlement.Demand);
        var ground=consumers.CreateGroundCoast();
        var stock=ground.Stock.Where(r=>r.NaturalConstructionCostMoneyMicro is >0UL&&
            r.CargoMicroAtReferenceLoad is >0UL and <ulong.MaxValue&&
            world.Topology.Edges[checked((int)r.Edge.FineStrategicEdgeId.Value-1)].IncidentCellIds
                .All(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.Land))
            .OrderBy(r=>r.NaturalConstructionCostMoneyMicro!.Value).ThenBy(r=>r.Edge.FineStrategicEdgeId.Value).ToArray();
        Assert.NotEmpty(stock);
        var sensitivity=rules.Logistics.Sensitivity.GroundMicro;
        var relaxation=rules.Cycle.CongestionRelaxation;
        ulong farm=FoundationTechnicalProductionCatalog.For(new CommodityId(3U)).ReferenceCapitalMoneyMicro;
        var owner=config.Roster.Civilizations.First();
        Console.WriteLine($"GA_ECON_CAPITAL04B_STOCK seed={seed} rb={rb.RevenueMicro} ground_count={stock.Length} min_k={stock[0].NaturalConstructionCostMoneyMicro} median_k={stock[stock.Length/2].NaturalConstructionCostMoneyMicro} max_k={stock[^1].NaturalConstructionCostMoneyMicro} farm_k={farm} sensitivity={sensitivity} relaxation={relaxation}");
        var samples=new[]{(Label:"min",Row:stock[0]),(Label:"median",Row:stock[stock.Length/2]),(Label:"max",Row:stock[^1])};
        foreach(var sample in samples)
        {
            var row=sample.Row;
            ulong k=row.NaturalConstructionCostMoneyMicro!.Value;
            var natural=SuefPreparedLandFreight.GroundProfile(row,sensitivity);
            ulong capacity=natural.NaturalReferenceCargoMicro;
            // Hold absolute cargo fixed across each investment series.
            // Cargo is a declared stress input, NOT a settled shipment.
            var loads=new[]{0UL,capacity/2,capacity,checked(2*capacity),checked(4*capacity)};
            FoundationLogisticsResourceProfile Profile(ulong i)
            {
                var activated=i==0UL?row:row with {OwnershipKind=PhysicalTransportOwnershipKind.Owned,
                    InfrastructureOwner=owner,CommittedInvestmentMoneyMicro=i};
                return SuefPreparedLandFreight.GroundProfile(activated,sensitivity);
            }
            FoundationLogisticsResourceQuote Quote(FoundationLogisticsResourceProfile profile,ulong load,uint smoothing=1U,
                FoundationLogisticsResourceQuote? previous=null)
                =>FoundationLogisticsResourceCongestionPreview.Next(new[]{profile},
                    new[]{new FoundationLogisticsResourceLoad(profile.Resource,load)},smoothing,
                    previous is null?null:new[]{previous}).Single();
            var baseline=loads.Select(l=>Quote(natural,l)).ToArray();
            Assert.Equal(natural.ForwardFreeHalfMicro,baseline[0].ForwardNextRateHalfMicro);
            Assert.True(baseline[^1].ForwardNextRateHalfMicro>baseline[0].ForwardNextRateHalfMicro);
            void Measure(string axis,ulong invested,ulong farmInvestment)
            {
                var profile=Profile(invested);
                var quotes=loads.Select(l=>Quote(profile,l)).ToArray();
                ulong expectedCapacity=FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(capacity,invested,k);
                Assert.Equal(expectedCapacity,quotes[0].EffectiveReferenceCargoMicro);
                Assert.Equal(checked(2UL*FoundationInfrastructureCapitalResponse.ProjectUnitCost(
                    row.FreePhysicalCostMicroPerWholeCargoUnit,invested,k)),profile.ForwardFreeHalfMicro);
                Assert.Equal(profile.ForwardFreeHalfMicro,quotes[0].ForwardNextRateHalfMicro);
                Assert.All(quotes,q=>Assert.Equal(q.ForwardNextRateHalfMicro,q.ReverseNextRateHalfMicro));
                for(int j=0;j<loads.Length;j++)
                    Assert.Equal(FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(profile.ForwardFreeHalfMicro,
                        loads[j],expectedCapacity,sensitivity,invested,k),quotes[j].ForwardNextRateHalfMicro);
                var h=baseline[^1];
                var rebased=FoundationLogisticsResourceCongestionPreview.RebaseOpening(profile,h);
                Assert.Equal(h.ForwardNextSurchargeHalfMicro,rebased.ForwardNextSurchargeHalfMicro);
                var next=Quote(profile,loads[^1],relaxation,h);
                Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(profile.ForwardFreeHalfMicro,
                    h.ForwardNextSurchargeHalfMicro,loads[^1],expectedCapacity,sensitivity,relaxation,invested,k),
                    next.ForwardNextSurchargeHalfMicro);
                BigInteger output=FoundationTileProductivityLaw.TotalOutputMicro(u,u,farmInvestment,farm);
                Console.WriteLine($"GA_ECON_CAPITAL04B_CURVE seed={seed} sample={sample.Label} edge={row.Edge.FineStrategicEdgeId.Value} axis={axis} i={invested} k={k} farm_i={farmInvestment} farm_output={output} capacity={expectedCapacity} load={string.Join(",",loads)} free={profile.ForwardFreeHalfMicro} targets={string.Join(",",quotes.Select(q=>q.ForwardNextRateHalfMicro))} old_surcharge={h.ForwardNextSurchargeHalfMicro} rebased_rate={rebased.ForwardNextRateHalfMicro} relaxed_rate={next.ForwardNextRateHalfMicro}");
            }
            // Same normalized I/K in both actual response functions.
            // Include below-reference investments where rounding permits.
            Measure("matched_0",0,0);
            foreach(ulong ratio in new[]{1UL,4UL,16UL,64UL})
                Measure($"matched_{ratio}",checked(k*ratio),checked(farm*ratio));
            // Same absolute RB investment, not the same normalized ratio.
            var levels=rb.CreateLadder(2,8,1,4).Levels;
            for(int i=0;i<levels.Count;i++)Measure($"rb_{1UL<<i}_over_4",levels[i],levels[i]);
        }
    }
}
