using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefWorldgenSampleReuseTests
{
    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void ReusedSamplesMatchFullProceduralResamplingExactly(ulong seed)
    {
        var options=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture).World;
        var topology=GoldbergStrategicTopologyGenerator.Generate(options.Physical);
        var mode=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture;
        SuefEdgeDrainageCandidate Generate(bool reuse)=>SuefHistoricalTerrainAudit.Generate(topology,seed,mode,
            options.LandTargetPercent,options.Retention,options.RetentionLossRaw,reuseMaturationSamples:reuse);
        // Alternate order across seeds to reduce systematic warmup bias.
        var clock=System.Diagnostics.Stopwatch.StartNew();
        bool reuseFirst=seed==104729UL||seed==20261013UL;
        var first=Generate(reuseFirst);
        long firstMs=clock.ElapsedMilliseconds;
        var second=Generate(!reuseFirst);
        long secondMs=clock.ElapsedMilliseconds-firstMs;
        var old=reuseFirst?second:first;
        var reused=reuseFirst?first:second;
        long oldMs=reuseFirst?secondMs:firstMs;
        long reusedMs=reuseFirst?firstMs:secondMs;
        var a=Assert.IsType<SuefPhysicalReliefProjection>(old.SharedRelief);
        var b=Assert.IsType<SuefPhysicalReliefProjection>(reused.SharedRelief);
        Assert.NotNull(a.OutletIncisions);
        Assert.NotNull(b.OutletIncisions);
        Assert.Equal(a.OutletIncisions!.ToArray(),b.OutletIncisions!.ToArray());
        Assert.Equal(a.Tiles.ToArray(),b.Tiles.ToArray());
        Assert.Equal(a.Boundaries.ToArray(),b.Boundaries.ToArray());
        Assert.Equal(a.VertexElevationRaw.ToArray(),b.VertexElevationRaw.ToArray());
        Assert.Equal(old.World.SeaLevelRaw,reused.World.SeaLevelRaw);
        Assert.Equal(old.World.Tiles.Select(t=>(t.Id,t.ElevationRaw,t.TemperatureRaw,t.MoistureRaw,t.ReliefRaw,t.TerrainCandidate,t.SurfaceCandidate)),
            reused.World.Tiles.Select(t=>(t.Id,t.ElevationRaw,t.TemperatureRaw,t.MoistureRaw,t.ReliefRaw,t.TerrainCandidate,t.SurfaceCandidate)));
        Assert.Equal(old.Edges.ToArray(),reused.Edges.ToArray());
        Assert.Equal(old.SpillLevelsSumRaw.OrderBy(p=>p.Key.Value),reused.SpillLevelsSumRaw.OrderBy(p=>p.Key.Value));
        Assert.Equal(old.VertexLocalRunoffRaw.ToArray(),reused.VertexLocalRunoffRaw.ToArray());
        Assert.Equal(old.TileLiquidRunoffRaw.ToArray(),reused.TileLiquidRunoffRaw.ToArray());
        Assert.Equal(old.TotalLiquidRunoffRaw,reused.TotalLiquidRunoffRaw);
        SuefRetentionIntegratedCandidate Surface(SuefEdgeDrainageCandidate source)=>
            SuefRetentionIntegratedCandidate.Generate(source,options.Retention,options.RetentionLossRaw,
                overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
                gameplayTributaryCutoffRaw:8_000_000L,lakeReceivingMouths:true,lakeOceanConnectedCutoff:true,
                lakeEquilibrium:true,effectiveSoilMoisture:true);
        var x=Surface(old);var y=Surface(reused);
        Assert.Equal(x.Geometry.Geometry.ToArray(),y.Geometry.Geometry.ToArray());
        Assert.Equal(x.Geometry.Lakes.ToArray(),y.Geometry.Lakes.ToArray());
        Assert.Equal(x.Equilibrium!.Basins.ToArray(),y.Equilibrium!.Basins.ToArray());
        Assert.Equal(x.GameplayRivers.ToArray(),y.GameplayRivers.ToArray());
        Assert.Equal(x.EffectiveSoilMoisture!.ToArray(),y.EffectiveSoilMoisture!.ToArray());
        Assert.Equal(x.Loss.Flow.TotalAppliedLossRaw,y.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(x.Loss.Flow.CoastalRunoffRaw,y.Loss.Flow.CoastalRunoffRaw);
        var identity=SuefPhysicalGeographySignature.Compute(x);
        SuefPhysicalGeographySignature.RequireExact(identity,y);
        long samples=topology.Cells.Count+(long)topology.Vertices.Count+3L*topology.Edges.Count;
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_SAMPLE_REUSE seed={seed} avoided_procedural_samples={samples} cuts={b.OutletIncisions!.Count} reference_ms={oldMs} reuse_ms={reusedMs} physical_identity={identity.Sha256Hex}"));
    }
}
