using System.Xml.Linq;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefErosionAuditTests
{
    [Fact]
    public void FeedbackIsDeterministicAndZeroIsIdentity()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var baseline=SuefErosionAudit.Generate(topology,20261013UL,0);
        Assert.Same(baseline,SuefErosionAudit.Apply(baseline,0));
        var a=SuefErosionAudit.Apply(baseline,80_000);
        var b=SuefErosionAudit.Apply(baseline,80_000);
        Assert.True(a.World.Tiles.SequenceEqual(b.World.Tiles));
        Assert.True(a.SharedRelief!.Boundaries.SequenceEqual(b.SharedRelief!.Boundaries));
        Assert.True(a.SharedRelief.VertexElevationRaw.SequenceEqual(b.SharedRelief.VertexElevationRaw));
        Assert.True(a.Edges.SequenceEqual(b.Edges));
        Assert.Throws<ArgumentException>(()=>SuefErosionAudit.Apply(a,80_000));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void CompareBoundedIncisionOnSameSeedAndSeaLevel(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        int I(ulong id)=>checked((int)id-1);
        const long cutoff=1_000_000;
        var baseline=SuefErosionAudit.Generate(topology,seed,0);
        var original=baseline.SharedRelief!;
        var profile=new SuefRetentionProjectionProfile(500_000,50_000);
        StrategicCellId? focus=null;
        foreach(long depth in new[]{0L,40_000L,80_000L})
        {
            var drainage=SuefErosionAudit.Apply(baseline,depth);
            var world=drainage.World;
            var relief=drainage.SharedRelief!;
            Assert.Equal(baseline.World.SeaLevelRaw,world.SeaLevelRaw);
            Assert.Equal(baseline.World.Tiles.Select(t=>t.MoistureRaw),world.Tiles.Select(t=>t.MoistureRaw));
            Assert.Equal(world.Tiles.Select(t=>t.ElevationRaw),relief.Tiles.Select(t=>t.CenterRaw));
            long Check(long before,long after)
            {
                Assert.InRange(before-after,0L,depth);
                Assert.InRange(after,-1_000_000L,1_000_000L);
                return before-after;
            }
            var incision=world.Tiles.Select((t,i)=>Check(original.Tiles[i].CenterRaw,t.ElevationRaw)).ToArray();
            for(int i=0;i<relief.VertexElevationRaw.Count;i++)
                Check(original.VertexElevationRaw[i],relief.VertexElevationRaw[i]);
            for(int i=0;i<relief.Boundaries.Count;i++)
            {
                var a=original.Boundaries[i];var b=relief.Boundaries[i];
                Check(a.Quarter.HeightRaw,b.Quarter.HeightRaw);
                Check(a.Midpoint.HeightRaw,b.Midpoint.HeightRaw);
                Check(a.ThreeQuarter.HeightRaw,b.ThreeQuarter.HeightRaw);
                Assert.Equal(2L*b.MaximumSampleRaw,drainage.SillSumRaw(b.Id));
            }
            if(depth>0)Assert.True(incision.Any(v=>v>0));
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.CoastalRunoffRaw);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.VertexLocalRunoffRaw.Sum());
            var replay=SuefConservativeFlowCandidate.Generate(drainage,new Dictionary<StrategicVertexId,long>());
            Assert.True(drainage.Edges.Select(e=>e.Flow).SequenceEqual(replay.Edges));
            var surface=SuefRetentionIntegratedCandidate.Generate(drainage,profile,500_000L);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
            var rivers=surface.MaterializedRivers(cutoff).Select(r=>r.Residual).ToArray();
            Assert.NotEmpty(rivers);
            if(focus is null)
            {
                var counts=new int[topology.Cells.Count];
                foreach(var river in rivers)
                    foreach(var bank in topology.Edges[I(river.Edge.Value)].IncidentCellIds)counts[I(bank.Value)]++;
                focus=topology.Cells.Where(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land)
                    .OrderByDescending(c=>counts[I(c.Id.Value)]+c.AdjacentCellIds.Sum(n=>counts[I(n.Value)]))
                    .ThenBy(c=>c.Id.Value).First().Id;
            }
            var byEdge=rivers.ToDictionary(r=>r.Edge);
            var directions=rivers.ToDictionary(r=>r.Edge,r=>{
                var p=geometry.GetVertex(r.From).Position;var q=geometry.GetVertex(r.To).Position;
                return new SphericalPoint3(q.X-p.X,q.Y-p.Y,q.Z-p.Z);
            });
            long pairs=0,parallel=0;
            foreach(var r in rivers)
            {
                var banks=topology.Edges[I(r.Edge.Value)].IncidentCellIds;
                var nearby=banks.Concat(banks.SelectMany(c=>topology.Cells[I(c.Value)].AdjacentCellIds)).Distinct()
                    .SelectMany(c=>topology.Cells[I(c.Value)].IncidentEdgeIds).Distinct();
                foreach(var id in nearby)
                {
                    if(id.Value<=r.Edge.Value||!byEdge.TryGetValue(id,out var other))continue;
                    if(r.From==other.From||r.From==other.To||r.To==other.From||r.To==other.To)continue;
                    var a=directions[r.Edge];var b=directions[id];
                    pairs++;
                    if(Math.Abs(a.X*b.X+a.Y*b.Y+a.Z*b.Z)>=0.95)parallel++;
                }
            }
            var incoming=rivers.GroupBy(r=>r.To).ToDictionary(g=>g.Key,g=>g.Count());
            var land=world.Tiles.Where(t=>t.ElevationRaw>world.SeaLevelRaw).ToArray();
            double curvature=0;int interiors=0;
            foreach(var c in topology.Cells)
            {
                if(world.Tiles[I(c.Id.Value)].ElevationRaw<=world.SeaLevelRaw||
                    c.AdjacentCellIds.Any(n=>world.Tiles[I(n.Value)].ElevationRaw<=world.SeaLevelRaw))continue;
                interiors++;
                curvature+=Math.Abs(world.Tiles[I(c.Id.Value)].ElevationRaw-c.AdjacentCellIds.Average(n=>(double)world.Tiles[I(n.Value)].ElevationRaw));
            }
            Assert.True(interiors>0&&pairs>0);
            Console.WriteLine(FormattableString.Invariant($"GA_WG11A seed={seed} depth={depth} land={land.Length} lowered_tiles={incision.Count(v=>v>0)} mean_incision_raw={incision.Average():F2} max_incision_raw={incision.Max()} curvature_raw={curvature/interiors:F2} source_runoff={drainage.TotalLiquidRunoffRaw} lakes={surface.Geometry.Lakes.Count} lake_loss={surface.Loss.Flow.TotalAppliedLossRaw} visible_rivers={rivers.Length} heads={rivers.Count(r=>!incoming.ContainsKey(r.From))} joins={incoming.Values.Count(n=>n>1)} local_pairs={pairs} near_parallel_pairs={parallel}"));
            var directory=Environment.GetEnvironmentVariable("GA_WG09D_REVIEW_DIR");
            if(!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                var svg=surface.Render(focus.Value,10,cutoff);
                File.WriteAllText(Path.Combine(directory,$"{seed}-erosion-{depth}-terrain.svg"),svg);
                // Same fixed physical altitude scale across all three arms,
                // rather than a categorical height palette.
                var document=XDocument.Parse(svg);var root=document.Root!;
                XNamespace ns=root.Name.Namespace;
                foreach(var polygon in root.Elements(ns+"polygon"))
                {
                    var id=new StrategicCellId((ulong)polygon.Attribute("data-tile-id")!);
                    if(surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land)continue;
                    long h=world.Tiles[I(id.Value)].ElevationRaw-world.SeaLevelRaw;
                    int tone=(int)Math.Round(40+200*Math.Clamp(h/1_000_000.0,0,1));
                    polygon.SetAttributeValue("fill",$"#{tone:X2}{tone:X2}{tone:X2}");
                    polygon.SetAttributeValue("data-height-relative-raw",h);
                }
                File.WriteAllText(Path.Combine(directory,$"{seed}-erosion-{depth}-altitude.svg"),document.ToString(SaveOptions.DisableFormatting));
            }
        }
    }
}
