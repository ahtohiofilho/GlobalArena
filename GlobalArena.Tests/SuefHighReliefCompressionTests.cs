using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefHighReliefCompressionTests
{
    [Fact]
    public void CurvePreservesDatumLowReliefAndSignedOrderWithoutHardCeiling()
    {
        const long sea=-138_917;
        long previous=long.MinValue;
        for(long h=-2_000_000;h<=20_000_000;h+=101)
        {
            long actual=SuefHighReliefCompression.Apply(sea+h,sea);
            Assert.True(actual>=previous);
            Assert.True(actual<=sea+h);
            if(h<=SuefHighReliefCompression.OnsetRaw)Assert.Equal(sea+h,actual);
            else Assert.True(actual>sea+SuefHighReliefCompression.OnsetRaw);
            previous=actual;
        }
        Assert.Equal(sea+1_000_000,SuefHighReliefCompression.Apply(sea+1_000_000,sea));
        Assert.InRange(SuefHighReliefCompression.Apply(sea+4_394_178,sea)-sea,2_300_000L,2_500_000L);
        Assert.InRange(SuefHighReliefCompression.Apply(sea+10_348_446,sea)-sea,3_500_000L,3_700_000L);
        Assert.True(SuefHighReliefCompression.Apply(sea+20_000_000,sea)>
            SuefHighReliefCompression.Apply(sea+10_348_446,sea));
    }

    [Theory]
    [InlineData(104729UL)]
    [InlineData(1618033UL)]
    public void CommonTransformPreservesActualBankSeamsBeforeIncision(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var shared=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var projection=SuefRegionalFaultLab.Project(topology,geometry,shared,seed,true,geologicalHistory:true);
        const long sea=0;
        var original=SuefFaultBankRelief.FromProjection(topology,shared,projection,datum:sea);
        var candidate=SuefFaultBankRelief.FromProjection(topology,shared,projection,datum:sea,compressHighRelief:true);
        foreach(var cell in topology.Cells)
            Assert.Equal(SuefHighReliefCompression.Apply(original.Center(cell.Id),sea),candidate.Center(cell.Id));
        foreach(var edge in topology.Edges)
            foreach(var cell in edge.IncidentCellIds)
                for(int k=0;k<5;k++)
                    Assert.Equal(SuefHighReliefCompression.Apply(original.Bank(edge.Id,cell).At(k),sea),
                        candidate.Bank(edge.Id,cell).At(k));
        Assert.True(candidate.SplitEdgeCount<=original.SplitEdgeCount);
    }

    [Theory]
    [InlineData(104729UL,48)]
    [InlineData(314159265UL,48)]
    [InlineData(17UL,48)]
    [InlineData(20261013UL,48)]
    [InlineData(1618033UL,96)]
    [InlineData(555555555UL,96)]
    public void RecomposeClimateAndHydrologyOnCompressedPhysicalField(ulong seed,int physical)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var before=Measure(SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes());
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration,compressHighRelief:true).PrepareConservedLakes();
        var after=Measure(world);
        Assert.True(world.CompressHighRelief);
        Assert.Equal(before.Sea,after.Sea);
        Assert.Same(donor,world.Donor);
        Assert.NotEqual(before.Hash,after.Hash);
        if(before.Peak>SuefHighReliefCompression.OnsetRaw)
            Assert.True(after.Peak<before.Peak);
        var g=world.Geography;
        Assert.Equal(g.Tiles.Sum(t=>t.LiquidRunoffRaw),g.Balance.InputRaw);
        Assert.Equal(g.Balance.InputRaw,g.Balance.CoastalRaw+g.Balance.LossRaw);
        Assert.Equal(g.Graph.Nodes.Count,g.Drainage.ReachedNodes);
        Assert.All(g.Tiles,t=>Assert.InRange(t.TemperatureRaw,-1_000_000L,1_000_000L));
        Assert.All(g.Tiles.Where(t=>g.Ocean.Contains(t.Cell)),t=>Assert.True(t.ElevationRaw<=g.SeaLevelRaw));
        foreach(var c in world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land))
        {
            var a=world.ConservedLakes!.ProductiveArea[checked((int)c.Id.Value-1)];
            Assert.Equal(1_000_000,a.DryMicro+a.WetMicro);
            Assert.Equal(a.DryMicro,a.CultivableMicro+a.DrySlopeLossMicro);
        }
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        Assert.Empty(consumers.Logistics.UnresolvedCoasts);
        Assert.Empty(consumers.Logistics.ParallelRivers);
        Assert.Equal(world.Topology.Cells.Count,consumers.Production.Count);
        Assert.All(world.NaturalEnergy.Rivers,r=>Assert.InRange(r.PotentialMicro,1,999_999));
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var genesis=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var cycle=config.Rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var none=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,config.Rules.Time,provider,config.Rules.Settlement,cycle);
        var second=first.Advance(none);
        Assert.Equal(2UL,second.State.Revision);
        Assert.Equal(second.Hash,first.Advance(none).Hash);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_WORLDGEN22B seed={seed} physical={physical} sea={before.Sea} h50={before.H50}/{after.H50} h90={before.H90}/{after.H90} h99={before.H99}/{after.H99} peak={before.Peak}/{after.Peak} mean_gradient={before.Gradient:F6}/{after.Gradient:F6} local_relief50={before.Local50}/{after.Local50} local_relief90={before.Local90}/{after.Local90} local_relief99={before.Local99}/{after.Local99} land_area={before.LandArea:F6}/{after.LandArea:F6} snow_eq={before.Snow:F6}/{after.Snow:F6} full_snow={before.FullSnow:F6}/{after.FullSnow:F6} thermal_crop_eq={before.Crop:F6}/{after.Crop:F6} rivers={before.Rivers}/{after.Rivers} hydro={before.Hydro}/{after.Hydro} replay=true"));
    }

    private sealed record Stats(string Hash,long Sea,long H50,long H90,long H99,long Peak,
        double Gradient,long Local50,long Local90,long Local99,double LandArea,double Snow,double FullSnow,double Crop,int Rivers,int Hydro);
    private static Stats Measure(SuefPreparedFaultWorld world)
    {
        long sea=world.Geography.SeaLevelRaw;
        var heights=new List<long>();var localRelief=new List<long>();
        double land=0,snow=0,full=0,crop=0,gradient=0;
        foreach(var t in world.Geography.Tiles)
        {
            if(world.SurfaceAt(t.Cell)!=FoundationFineSurfaceKind.Land)continue;
            int i=checked((int)t.Cell.Value-1);
            var terrain=world.GeometricTerrain[i];
            double area=terrain.HorizontalArea;
            heights.Add(t.ElevationRaw-sea);
            long lo=t.ElevationRaw,hi=lo;
            foreach(var edge in world.Topology.Cells[i].IncidentEdgeIds)
            {
                var bank=world.Relief.Bank(edge,t.Cell);
                for(int k=0;k<5;k++){long h=bank.At(k);lo=Math.Min(lo,h);hi=Math.Max(hi,h);}
            }
            localRelief.Add(hi-lo);
            int cover=FoundationLandClimateResponse.SnowCoverageMicro(t.TemperatureRaw);
            land+=area;gradient+=area*terrain.MeanGradient;
            snow+=area*cover/1_000_000d;
            if(cover==1_000_000)full+=area;
            crop+=area*world.ConservedLakes!.ProductiveArea[i].CultivableMicro/1_000_000d*
                FoundationLandClimateResponse.AgricultureFactorMicro(t.TemperatureRaw)/1_000_000d;
        }
        Assert.NotEmpty(heights);heights.Sort();localRelief.Sort();
        long Q(int p)=>heights[(heights.Count-1)*p/100];
        long L(int p)=>localRelief[(localRelief.Count-1)*p/100];
        return new(world.Sha256Hex,sea,Q(50),Q(90),Q(99),Q(100),gradient/land,L(50),L(90),L(99),land,snow,full,crop,
            world.Rivers.Rivers.Count,world.NaturalEnergy.Rivers.Count);
    }
}
