using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefContinuousVolcanismTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    [InlineData(104729UL)]
    [InlineData(314159265UL)]
    public void VolcanismSharesPhysicalSamplesAndNativeGeography(ulong seed)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic);
        var control=SuefNewGame.Prepare(config.World with {GeographyComparison=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains});
        long controlMs=clock.ElapsedMilliseconds;
        var prepared=SuefNewGame.Prepare(config.World);
        long volcanicMs=clock.ElapsedMilliseconds-controlMs;
        var a=control.Surface;
        var b=prepared.Surface;
        var world=b.Source.World;
        var old=a.Source.World;
        var projection=Assert.IsType<FoundationVolcanicProjection>(world.Volcanism);
        Assert.Null(old.Volcanism);
        Assert.Equal(FoundationPlanetaryVolcanism.Generate(seed).Foci.ToArray(),projection.Field.Foci.ToArray());
        var geometry=prepared.PhysicalGeometry;
        var sample=projection.Field.CreateSampler();
        var p=a.Source.SharedRelief!;
        var q=b.Source.SharedRelief!;
        int emerged=0,submerged=0,landUplift=0,changed=0;
        for(int i=0;i<world.Tiles.Count;i++)
        {
            var v=sample(geometry.Cells[i].Center);
            Assert.Equal(v.UpliftRaw,projection.UpliftRaw[i]);
            Assert.Equal(v.DepressionRaw,projection.DepressionRaw[i]);
            Assert.Equal(v.GeothermalMicro,projection.GeothermalMicro[i]);
            long h=old.Tiles[i].ElevationRaw+v.UpliftRaw-v.DepressionRaw;
            Assert.Equal(h,world.Tiles[i].ElevationRaw);
            Assert.Equal(h,q.Tiles[i].CenterRaw);
            Assert.Equal(old.Tiles[i].MoistureRaw,world.Tiles[i].MoistureRaw);
            if(h!=old.Tiles[i].ElevationRaw)changed++;
            if(v.UpliftRaw>0)
            {
                if(h<=world.SeaLevelRaw)submerged++;
                else
                {
                    landUplift++;
                    if(old.Tiles[i].ElevationRaw<=old.SeaLevelRaw)emerged++;
                }
            }
            var site=prepared.NaturalEnergy.At(world.Tiles[i].Id);
            Assert.Equal(b.SurfaceAt(world.Tiles[i].Id.FineStrategicCellId)==FoundationFineSurfaceKind.Land?v.GeothermalMicro:0,site.GeothermalMicro!.Value);
        }
        Assert.True(changed>0);
        Assert.Equal(world.Tiles.Select(t=>t.ElevationRaw).Order().ElementAt((int)Math.Floor(world.Tiles.Count*0.65)),world.SeaLevelRaw);
        for(int i=0;i<geometry.Vertices.Count;i++)
        {
            var v=sample(geometry.Vertices[i].Position);
            Assert.Equal(p.VertexElevationRaw[i]+v.UpliftRaw-v.DepressionRaw,q.VertexElevationRaw[i]);
        }
        Assert.Equal(4_000_000L,b.GameplayRiverCutoffRaw);
        Assert.Equal(8_000_000L,b.GameplayTributaryCutoffRaw);
        Assert.Equal(16_000_000L,b.GameplayMouthCutoffRaw);
        Assert.Equal(b.Source.TotalLiquidRunoffRaw,b.Source.CoastalRunoffRaw);
        Assert.Equal(b.Source.TotalLiquidRunoffRaw,b.Loss.Flow.CoastalRunoffRaw+b.Loss.Flow.TotalAppliedLossRaw);
        Assert.All(prepared.NaturalEnergy.Rivers,r=>Assert.True(b.HasGameplayRiver(r.Edge)));
        var identity=SuefPhysicalGeographySignature.Compute(b);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(a),identity);
        SuefPhysicalGeographySignature.RequireExact(identity,b);
        // Existing terrain categories are measurement only, not quotas.
        (int land,int mountain,int components,int largest) Stats(SuefRetentionIntegratedCandidate s)
        {
            var topology=s.Source.World.PhysicalTopology;
            var mountains=topology.Cells.Where(c=>s.TerrainAt(c.Id) is SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain)
                .Select(c=>c.Id).ToHashSet();
            int total=mountains.Count,components=0,largest=0;
            while(mountains.Count>0)
            {
                var start=mountains.First();
                mountains.Remove(start);
                var pending=new Queue<StrategicCellId>();pending.Enqueue(start);
                int size=0;
                while(pending.TryDequeue(out var id))
                {
                    size++;
                    foreach(var n in topology.Cells[checked((int)id.Value-1)].AdjacentCellIds)
                        if(mountains.Remove(n))pending.Enqueue(n);
                }
                components++;largest=Math.Max(largest,size);
            }
            return (topology.Cells.Count(c=>s.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land),total,components,largest);
        }
        var x=Stats(a);var y=Stats(b);
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_V3 seed={seed} foci={projection.Field.Foci.Count} changed={changed} emerged_uplift_tiles={emerged} land_uplift_tiles={landUplift} submerged_uplift_tiles={submerged} land={x.land}/{y.land} mountain_tiles={x.mountain}/{y.mountain} components={x.components}/{y.components} largest={x.largest}/{y.largest} rivers={a.GameplayRivers.Count}/{b.GameplayRivers.Count} sea={old.SeaLevelRaw}/{world.SeaLevelRaw} prepare_ms={controlMs}/{volcanicMs}"));
        // Native end-to-end smoke on the historical pair; extra seeds
        // broaden physical comparison without four full economic runs.
        if(seed is 20261013UL or 20261014UL)
        {
            var game=config.Start();
            Assert.Equal(prepared.Sha256Hex,game.Geography.Sha256Hex);
            var normal=game.Player.Map(1_000_000L);
            var review=game.Player.ReviewGeography(1_000_000L,normal);
            Assert.Equal(b.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
            game.Player.Advance();
            Assert.Equal(1UL,game.Player.Snapshot().Turn);
        }
    }
}
