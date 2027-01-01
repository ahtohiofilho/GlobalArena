using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRootInstalledDemandAuditTests
{
    [Fact]
    public void HigherRungMixedClaimsRetainMoneyAndReconcileLossEvidence()
    {
        const ulong u=1_000_000UL;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var policy=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        var fine=new GoldbergParameters(48,0);
        var a=new PhysicalTacticalTileId(fine,new StrategicCellId(1UL));
        var b=new PhysicalTacticalTileId(fine,new StrategicCellId(2UL));
        var owner=new CivilizationId(1UL);
        var farm=new FoundationProductiveTarget(a,FoundationProductiveActivity.Agriculture);
        var forest=new FoundationProductiveTarget(a,FoundationProductiveActivity.Forestry);
        var edge=new PhysicalTacticalEdgeId(fine,new StrategicEdgeId(1UL));
        var rows=new List<SuefInstalledDemand.Contribution>();
        var den=2*SuefLevelMaintenanceDemand.Read(policy,ladder,
            FoundationInventoryDemandSource.Agriculture,0,SuefLevelMaintenanceDemand.ExposureLaw.SquareRoot).Denominator;
        void Add(PhysicalTacticalTileId node,FoundationInventoryDemandSource source,ulong stock,
            int halves,FoundationProductiveTarget? target=null,PhysicalTacticalEdgeId? road=null)
        {
            var reading=SuefLevelMaintenanceDemand.Read(policy,ladder,source,stock,
                SuefLevelMaintenanceDemand.ExposureLaw.SquareRoot);
            Assert.Equal(den,2*reading.Denominator);
            rows.AddRange(reading.Rows.Select(r=>new SuefInstalledDemand.Contribution(
                owner,node,r.Commodity,source,target,road,null,stock,r.Numerator*halves)));
        }
        // Synthetic detached claims, not an accepted world or an assertion
        // of actual affordability. L3 farm, worn L2 forest, L4 ground edge.
        Add(a,FoundationInventoryDemandSource.Agriculture,4*u,2,target:farm);
        Add(a,FoundationInventoryDemandSource.Forestry,1_500_000,2,target:forest);
        Add(a,FoundationInventoryDemandSource.GroundLogistics,8*u,1,road:edge);
        Add(b,FoundationInventoryDemandSource.GroundLogistics,8*u,1,road:edge);
        var reading=SuefInstalledDemand.Attribute(rows,den);
        var reversed=SuefInstalledDemand.Attribute(rows.AsEnumerable().Reverse(),den);
        Assert.Equal(reading.Demand.ToArray(),reversed.Demand.ToArray());
        Assert.Equal(reading.Contributions.ToArray(),reversed.Contributions.ToArray());
        foreach(var group in reading.Contributions.GroupBy(r=>(r.Owner,r.Node,r.Commodity)))
        {
            var exact=group.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator);
            var attributed=group.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro));
            Assert.Equal(exact/den,new BigInteger(attributed));
            Assert.Equal(attributed,reading.Demand.Single(r=>r.Owner==group.Key.Owner&&
                r.Node==group.Key.Node&&r.Commodity==group.Key.Commodity).DemandMicro);
        }
        // Explicit zero receipt witness only for this detached loss audit.
        // Never reuse legacy close receipts for counterfactual root needs.
        var materials=reading.Contributions.Where(r=>r.DemandMicro>0)
            .GroupBy(r=>(Asset:new SuefSustainabilityPressure.AssetKey(r.Owner,null,r.Target,r.Edge,r.RiverBank),r.Commodity))
            .Select(g=>new SuefSustainabilityPressure.Material(g.Key.Asset,g.Key.Commodity,
                g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.DemandMicro),0,1,1)).ToArray();
        var weights=policy.Coefficients.Select(r=>new SuefCapitalLossAudit.Weight(r.Source,r.Commodity,1)).ToArray();
        var evidence=SuefCapitalLossAudit.ReadEvidence(reading,1,materials,weights,new(1,10));
        Assert.Equal(3,evidence.Assets.Count);
        foreach(var asset in evidence.Assets)
        {
            ulong money=asset.Source switch
            {
                FoundationInventoryDemandSource.Agriculture=>4*u,
                FoundationInventoryDemandSource.Forestry=>1_500_000UL,
                FoundationInventoryDemandSource.GroundLogistics=>8*u,
                _=>throw new InvalidOperationException()
            };
            Assert.Equal(money,asset.Step.OpeningCapitalMicro);
            Assert.Equal(money/10,asset.Step.LostCapitalMicro);
            Assert.Equal(money-money/10,asset.Step.SurvivingCapitalMicro);
        }
        Assert.Throws<InvalidOperationException>(()=>SuefCapitalLossAudit.ReadEvidence(reading,1,
            materials.Skip(1),weights,new(1,10)));
        Console.WriteLine("GA_ECON_ROOT_ATTRIBUTION mixed=true edge_halves=true exact_aggregate=true monetary_loss_base=true");
    }
}
