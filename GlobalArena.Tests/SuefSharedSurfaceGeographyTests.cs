using System.Numerics;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSharedSurfaceGeographyTests
{
    [Fact]
    public void NativeConservedSurfaceUsesCommonPhysicalWeightWithoutSecondYieldPenalty()
    {
        const ulong seed=920218352UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var prior=SuefPreparedFaultWorld.Prepare(donor,true,calibration,compressHighRelief:true);
        Assert.Throws<ArgumentException>(()=>SuefSharedSurfaceGeography.Read(prior,prior.Topology.Cells[0].Id));
        var world=prior.PrepareConservedLakes();
        var digest=world.Sha256Hex;
        var rows=world.Topology.Cells.Select(c=>SuefSharedSurfaceGeography.Read(world,c.Id)).ToArray();
        Assert.Equal(world.Topology.Cells.Count,rows.Length);
        Assert.True(rows.Select(r=>r.Whole).Distinct().Count()>1);
        Assert.Contains(rows,r=>r.Excluded>0);
        Assert.Contains(rows,r=>r.Dry>0);
        Assert.Contains(rows,r=>r.DrySlopeLossEquivalent>0);
        var refs=config.Rules.Production;
        var natural=SuefTierPrimaryProductionLab.Read(world,refs);
        int land=0,wetLand=0,viable=0;
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            Assert.Equal(world.Topology.Cells[i].Id,row.Cell);
            Assert.True(row.Whole>0);
            Assert.Equal(row.Whole,row.Dry+row.Wet+row.Excluded);
            Assert.Equal(row.Dry,row.CultivableEquivalent+row.DrySlopeLossEquivalent);
            if(world.SurfaceAt(row.Cell)!=FoundationFineSurfaceKind.Land)
            {
                Assert.Equal(row.Whole,row.Excluded);
                Assert.Equal(BigInteger.Zero,row.Dry);
                continue;
            }
            land++;
            Assert.Equal(BigInteger.Zero,row.Excluded);
            var a=world.ConservedLakes!.ProductiveArea[i];
            BigInteger scale=SuefGeometricProductiveArea.Scale;
            Assert.Equal(row.Whole*a.DryMicro,row.Dry*scale);
            Assert.Equal(row.Whole*a.WetMicro,row.Wet*scale);
            Assert.Equal(row.Whole*a.CultivableMicro,row.CultivableEquivalent*scale);
            if(row.Wet>0)wetLand++;
            ulong g=natural[i].Crops.Max();
            if(row.Dry.IsZero||g==0)continue;
            // Explicit test claim only. Already conditioned native G is
            // not multiplied by the dry or cultivable fraction again.
            var claim=new FoundationSharedSurfaceProductivity.Claim(1,row.Dry,0,1_000_000,
                new BigInteger(1_000_000_000_000L),g,1_000_000,1_000_000);
            var actual=FoundationSharedSurfaceProductivity.Evaluate(row.Dry,new[]{claim});
            Assert.Equal(FoundationTileProductivityLaw.EffectiveOutputMicro(g,claim.EffortMicro,
                claim.SurvivingCapitalMoneyMicro,claim.CapitalReferenceMoneyMicro,claim.WorkNumerator),
                Assert.Single(actual.Sites).OutputMicro);
            viable++;
        }
        Assert.True(land>0&&viable>0);
        // An independent floating geometric check on the same tangent
        // fan, solely for the audit: common weight / coordinateScale^3
        // approximates twice projected area, not spherical area.
        double unit=Math.Pow(SuefGeometricProductiveArea.CoordinateScale,3);
        foreach(var row in rows.Where((_,i)=>i%97==0))
        {
            var center=world.Geometry.GetCell(row.Cell).Center;
            double sum=0;
            foreach(var eid in world.Topology.Cells[checked((int)row.Cell.Value-1)].IncidentEdgeIds)
            {
                var edge=world.Topology.Edges[checked((int)eid.Value-1)];
                var u=world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
                var v=world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
                double x=u.X-center.X,y=u.Y-center.Y,z=u.Z-center.Z;
                double dx=v.X-u.X,dy=v.Y-u.Y,dz=v.Z-u.Z;
                sum+=Math.Abs(center.X*(y*dz-z*dy)+center.Y*(z*dx-x*dz)+center.Z*(x*dy-y*dx));
            }
            double weight=(double)(row.Whole/SuefGeometricProductiveArea.Scale)/unit;
            Assert.InRange(weight/sum,0.99999,1.00001);
        }
        Assert.Equal(digest,world.Sha256Hex);
        Console.WriteLine($"GA_TERRITORIAL02_GEOGRAPHY seed={seed} tiles={rows.Length} land={land} wet_land={wetLand} viable={viable} distinct_area={rows.Select(r=>r.Whole).Distinct().Count()} native_parity=true");
    }
}
