using System.Numerics;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedEnergyAtlasTests
{
    [Fact]
    public void HydroResponseHasNoFiniteCapAndSupportsMoreAggressiveHead()
    {
        const int cells=23_042;
        const long flow=1_000_000;
        int Potential(long head)=>SuefNaturalEnergyGeography.RecomposedHydroPotential(flow,head,cells);
        Assert.Equal(0,Potential(0));
        Assert.Equal(0,SuefNaturalEnergyGeography.RecomposedHydroPotential(0,100_000,cells));
        Assert.Equal(333_333,Potential(50_000));
        Assert.Equal(500_000,Potential(100_000));
        Assert.Equal(600_000,Potential(150_000));
        Assert.Equal(666_666,Potential(200_000));
        Assert.Equal(750_000,Potential(300_000));
        Assert.Equal(900_000,Potential(900_000));
        Assert.Equal(Potential(150_000),
            SuefNaturalEnergyGeography.RecomposedHydroPotential(4*flow,150_000,4*cells));
        Assert.Equal(999_999,SuefNaturalEnergyGeography.RecomposedHydroPotential(long.MaxValue,long.MaxValue,2));
        Assert.Throws<ArgumentOutOfRangeException>(()=>Potential(-1));
    }

    [Theory]
    [InlineData(104729UL,48)]
    [InlineData(1618033UL,96)]
    public void GeologicalHistoryAtlasUsesFinalLandClimateVolcanismAndActualRiverBanks(ulong seed,int physical)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var hash=world.Sha256Hex;
        var atlas=world.NaturalEnergy;
        Assert.Same(atlas,world.NaturalEnergy);
        Assert.Equal(world.Topology.Parameters,atlas.Physical);
        Assert.Equal(world.Topology.Cells.Count,atlas.Tiles.Count);
        var volcanic=Assert.IsType<FoundationVolcanicProjection>(donor.Surface.Source.World.Volcanism);
        int land=0;
        foreach(var cell in world.Topology.Cells)
        {
            int i=checked((int)cell.Id.Value-1);
            var site=atlas.At(new PhysicalTacticalTileId(atlas.Physical,cell.Id));
            Assert.InRange(site.SolarMicro,0,1_000_000);
            Assert.InRange(site.WindMicro,0,1_000_000);
            if(world.SurfaceAt(cell.Id)==FoundationFineSurfaceKind.Land)
            {
                land++;
                Assert.Equal(volcanic.GeothermalMicro[i],site.GeothermalMicro!.Value);
                var climate=world.Geography.Tiles[i];
                long latitude=Math.Abs((long)Math.Round(world.Geometry.Cells[i].Center.Z*1_000_000,
                    MidpointRounding.AwayFromZero));
                long Mul(long x,long y)=>x*y/1_000_000L;
                long sun=1_000_000L-650_000L*Math.Min(1_000_000L,latitude)/1_000_000L;
                long sky=1_000_000L-450_000L*Math.Clamp(climate.MoistureRaw,0L,1_000_000L)/1_000_000L;
                long temp=1_000_000L-200_000L*Math.Max(0L,climate.TemperatureRaw-300_000L)/700_000L;
                long snow=1_000_000L-800_000L*FoundationLandClimateResponse.SnowCoverageMicro(climate.TemperatureRaw)/1_000_000L;
                Assert.Equal((int)Math.Clamp(Mul(Mul(sun,sky),Mul(temp,snow)),0L,1_000_000L),site.SolarMicro);
            }
            else Assert.Equal(new SuefNaturalEnergySite(0,0,0),site);
        }
        Assert.InRange(land,1,atlas.Tiles.Count-1);
        var graph=world.Geography.Graph;
        var reaches=world.Rivers.Rivers.GroupBy(r=>r.Edge!.Value).ToDictionary(g=>g.Key,g=>g.ToArray());
        var full=world.ConservedLakes!.RiverReview.Reaches
            .Where(r=>r.Exposed.Count==1&&r.Exposed[0].Start==0m&&r.Exposed[0].End==1m)
            .Select(r=>r.Link).ToHashSet();
        var expected=new List<SuefHydroelectricSite>();
        foreach(var group in reaches.OrderBy(p=>p.Key.Value))
        {
            if(group.Value.Length!=1)continue;
            var reach=group.Value[0];var flow=reach.Flow;
            var edge=world.Topology.Edges[checked((int)group.Key.Value-1)];
            if(!reach.IsRiver||!full.Contains(flow.Link)||
                edge.IncidentCellIds.Any(c=>world.SurfaceAt(c)!=FoundationFineSurfaceKind.Land))continue;
            long head=Math.Max(0L,(graph.Nodes[flow.From].FloorSumRaw-graph.Nodes[flow.To].FloorSumRaw)/2L);
            BigInteger product=(BigInteger)flow.Raw*head*23_042L;
            BigInteger reference=(BigInteger)atlas.Tiles.Count*1_000_000L*100_000L;
            int potential=(int)(product*1_000_000L/(reference+product));
            if(potential>0)expected.Add(new(group.Key,flow.Raw,head,potential));
        }
        Assert.NotEmpty(expected);
        Assert.Equal(expected.ToArray(),atlas.Rivers.ToArray());
        Assert.All(atlas.Rivers,r=>Assert.InRange(r.PotentialMicro,1,999_999));
        Assert.True(atlas.Rivers.Select(r=>r.PotentialMicro).Distinct().Count()>1);
        foreach(var river in atlas.Rivers)
            Assert.Equal(river,atlas.RiverAt(new PhysicalTacticalEdgeId(atlas.Physical,river.Edge))!.Value);
        Assert.Equal(hash,world.Sha256Hex);
        var terrestrial=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land)
            .Select(c=>atlas.Tiles[checked((int)c.Id.Value-1)]).ToArray();
        string Stats(IEnumerable<int> source)
        {
            var values=source.OrderBy(v=>v).ToArray();
            return $"{values[0]}/{values[(values.Length-1)/2]}/{values[(values.Length-1)*9/10]}/{values[^1]}";
        }
        // Counterfactual head multipliers on identical accepted reaches:
        // isolate response, do not claim a rerouted aggressive world.
        foreach(int percent in new[]{100,150,200,300})
        {
            int[] values=atlas.Rivers.Select(r=>SuefNaturalEnergyGeography.RecomposedHydroPotential(
                r.FlowRaw,checked(r.HeadRaw*percent/100),atlas.Tiles.Count)).ToArray();
            Assert.All(values,v=>Assert.InRange(v,1,999_999));
            Console.WriteLine($"GA_ENERGY11B seed={seed} physical={physical} head_percent={percent} hydro_min_p50_p90_max={Stats(values)} distinct={values.Distinct().Count()}");
        }
        Console.WriteLine($"GA_ENERGY10 seed={seed} physical={physical} land={land} hydro={atlas.Rivers.Count} solar_min_p50_p90_max={Stats(terrestrial.Select(t=>t.SolarMicro))} wind_min_p50_p90_max={Stats(terrestrial.Select(t=>t.WindMicro))} geothermal_min_p50_p90_max={Stats(terrestrial.Select(t=>t.GeothermalMicro!.Value))} hydro_min_p50_p90_max={Stats(atlas.Rivers.Select(t=>t.PotentialMicro))}");
    }
}
