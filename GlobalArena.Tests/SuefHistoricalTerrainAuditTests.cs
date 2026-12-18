using System.Xml.Linq;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefHistoricalTerrainAuditTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void CompareRecoveredStrategicFieldAndExistingDetail(ulong seed)
    {
        var coarse=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(3,0));
        var strategic=SuefHistoricalTerrainAudit.HistoricalStrategicHeights(coarse,seed);
        Assert.Equal(92,strategic.Count);
        Console.WriteLine(FormattableString.Invariant($"GA_WG12A_STRATEGIC seed={seed} cells={strategic.Count} land_at_zero={strategic.Count(h=>h>0)} clipped={strategic.Count(h=>Math.Abs(h)==1_000_000)}"));
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        int I(ulong id)=>checked((int)id-1);
        const long cutoff=1_000_000;
        var profile=new SuefRetentionProjectionProfile(500_000,50_000);
        StrategicCellId? focus=null;
        SuefEdgeDrainageCandidate? control=null;
        foreach(var mode in Enum.GetValues<SuefHistoricalTerrainAudit.Mode>())
        {
            var drainage=SuefHistoricalTerrainAudit.Generate(topology,seed,mode);
            var world=drainage.World;var field=drainage.SharedRelief!;
            Assert.Equal(world.Tiles.Select(t=>t.ElevationRaw),field.Tiles.Select(t=>t.CenterRaw));
            if(control is null)control=drainage;
            Assert.True(control.World.Tiles.Select(t=>t.MoistureRaw).SequenceEqual(world.Tiles.Select(t=>t.MoistureRaw)));
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.CoastalRunoffRaw);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.VertexLocalRunoffRaw.Sum());
            Assert.All(field.Boundaries,e=>Assert.Equal(2L*e.MaximumSampleRaw,drainage.SillSumRaw(e.Id)));
            var replay=SuefConservativeFlowCandidate.Generate(drainage,new Dictionary<StrategicVertexId,long>());
            Assert.True(drainage.Edges.Select(e=>e.Flow).SequenceEqual(replay.Edges));
            var surface=SuefRetentionIntegratedCandidate.Generate(drainage,profile,500_000L);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
            var rivers=surface.MaterializedRivers(cutoff).Select(r=>r.Residual).ToArray();
            Assert.NotEmpty(rivers);
            bool Land(StrategicCellId id)=>world.Tiles[I(id.Value)].ElevationRaw>world.SeaLevelRaw;
            long H(StrategicCellId id)=>world.Tiles[I(id.Value)].ElevationRaw;
            if(focus is null)
            {
                var counts=new int[topology.Cells.Count];
                foreach(var river in rivers)
                    foreach(var bank in topology.Edges[I(river.Edge.Value)].IncidentCellIds)counts[I(bank.Value)]++;
                focus=topology.Cells.Where(c=>Land(c.Id))
                    .OrderByDescending(c=>counts[I(c.Id.Value)]+c.AdjacentCellIds.Sum(n=>counts[I(n.Value)]))
                    .ThenBy(c=>c.Id.Value).First().Id;
            }
            var byEdge=rivers.ToDictionary(r=>r.Edge);
            var directions=rivers.ToDictionary(r=>r.Edge,r=>{
                var a=geometry.GetVertex(r.From).Position;var b=geometry.GetVertex(r.To).Position;
                return new SphericalPoint3(b.X-a.X,b.Y-a.Y,b.Z-a.Z);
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
            var land=topology.Cells.Where(c=>Land(c.Id)).ToArray();
            var interior=land.Where(c=>c.AdjacentCellIds.All(Land)).ToArray();
            Assert.NotEmpty(interior);
            double curvature=interior.Average(c=>Math.Abs(H(c.Id)-c.AdjacentCellIds.Average(n=>(double)H(n))));
            int minima=interior.Count(c=>c.AdjacentCellIds.All(n=>H(n)>=H(c.Id)));
            var contrast=interior.Select(c=>H(c.Id)-c.AdjacentCellIds.Average(n=>(double)H(n))).ToArray();
            double peakContrast=contrast.Max(),pitContrast=-contrast.Min();
            int singleTileLakes=surface.Geometry.Lakes.Count(l=>l.TileCount==1);
            var incoming=rivers.GroupBy(r=>r.To).ToDictionary(g=>g.Key,g=>g.Count());
            Console.WriteLine(FormattableString.Invariant($"GA_WG12A seed={seed} mode={mode} land={land.Length} sea={world.SeaLevelRaw} sea_ties={world.Tiles.Count(t=>t.ElevationRaw==world.SeaLevelRaw)} curvature_raw={curvature:F3} minima={minima} peak_contrast={peakContrast:F3} pit_contrast={pitContrast:F3} single_tile_lakes={singleTileLakes} runoff={drainage.TotalLiquidRunoffRaw} visible={rivers.Length} heads={rivers.Count(r=>!incoming.ContainsKey(r.From))} joins={incoming.Values.Count(n=>n>1)} local_pairs={pairs} near_parallel_pairs={parallel} lakes={surface.Geometry.Lakes.Count}"));
            var directory=Environment.GetEnvironmentVariable("GA_WG09D_REVIEW_DIR");
            if(!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                var svg=surface.Render(focus.Value,10,cutoff);
                File.WriteAllText(Path.Combine(directory,$"{seed}-historical-{mode}-terrain.svg"),svg);
                var document=XDocument.Parse(svg);var root=document.Root!;
                XNamespace ns=root.Name.Namespace;
                foreach(var polygon in root.Elements(ns+"polygon"))
                {
                    var id=new StrategicCellId((ulong)polygon.Attribute("data-tile-id")!);
                    if(surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land)continue;
                    long h=H(id)-world.SeaLevelRaw;
                    int tone=(int)Math.Round(40+200*Math.Clamp(h/1_000_000.0,0,1));
                    polygon.SetAttributeValue("fill",$"#{tone:X2}{tone:X2}{tone:X2}");
                    polygon.SetAttributeValue("data-height-relative-raw",h);
                }
                File.WriteAllText(Path.Combine(directory,$"{seed}-historical-{mode}-altitude.svg"),document.ToString(SaveOptions.DisableFormatting));
            }
        }
    }

    [Fact]
    public void HistoricalHybridReplaysSharedSamples()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var a=SuefHistoricalTerrainAudit.Generate(topology,20261013UL,SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail);
        var b=SuefHistoricalTerrainAudit.Generate(topology,20261013UL,SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail);
        Assert.True(a.World.Tiles.SequenceEqual(b.World.Tiles));
        Assert.True(a.SharedRelief!.Boundaries.SequenceEqual(b.SharedRelief!.Boundaries));
        Assert.True(a.Edges.SequenceEqual(b.Edges));
    }
}
