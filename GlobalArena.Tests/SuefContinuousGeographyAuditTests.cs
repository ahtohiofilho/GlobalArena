using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefContinuousGeographyAuditTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void MeasureMacroWeightWithUnchangedFineDrainage(ulong seed)
    {
        var fine=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        var coarse=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var fg=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,new GoldbergParameters(48,0))).StrategicSphericalGeometry;
        var cg=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,new GoldbergParameters(12,0))).StrategicSphericalGeometry;
        var baseline=SuefFineTerrainCandidate.Generate(fine,seed);
        foreach(var (macro,smooth,broad) in new[]{(0.5,false,false),(1.5,false,false),(3.0,false,false),(1.5,true,false),(1.5,true,true),(3.0,true,true)})
        {
            var timer=Stopwatch.StartNew();
            var world=SuefFineTerrainCandidate.GenerateForAudit(fine,seed,macro,2.0,3.0,smoothRange:smooth,broadMacro:broad);
            var reference=SuefFineTerrainCandidate.GenerateForAudit(coarse,seed,macro,2.0,3.0,smoothRange:smooth,broadMacro:broad);
            if(macro==0.5)
            {
                Assert.Equal(baseline.SeaLevelRaw,world.SeaLevelRaw);
                Assert.True(baseline.Tiles.SequenceEqual(world.Tiles));
            }
            int C(StrategicCellId id)=>checked((int)id.Value-1);
            bool Land(SuefFineTerrainCandidate.Tile t)=>t.ElevationRaw>world.SeaLevelRaw;
            var land=world.Tiles.Where(Land).ToArray();
            Assert.NotEmpty(land);
            int sameClass=0,sameClassDifferentHeight=0,equalLand=0;
            var deltas=new List<long>();
            foreach(var e in fine.Edges)
            {
                var a=world.Tiles[C(e.IncidentCellIds[0])];var b=world.Tiles[C(e.IncidentCellIds[1])];
                if(!Land(a)||!Land(b))continue;
                long delta=Math.Abs(a.ElevationRaw-b.ElevationRaw);
                deltas.Add(delta);
                if(delta==0)equalLand++;
                if(a.TerrainCandidate==b.TerrainCandidate)
                {sameClass++;if(delta>0)sameClassDifferentHeight++;}
            }
            Assert.NotEmpty(deltas);deltas.Sort();
            long Q(double p)=>deltas[(int)((deltas.Count-1)*p)];
            int clippedHigh=world.Tiles.Count(t=>t.ElevationRaw==1_000_000);
            int clippedLow=world.Tiles.Count(t=>t.ElevationRaw==-1_000_000);
            if(smooth)Assert.Equal(0,clippedHigh+clippedLow);
            var seaTies=world.Tiles.Count(t=>t.ElevationRaw==world.SeaLevelRaw);
            var drainage=SuefEdgeDrainageCandidate.Generate(world);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.CoastalRunoffRaw);
            var rivers=drainage.Edges.Where(e=>e.Flow.FlowRaw>=1_000_000L).ToArray();
            int spillTies=rivers.Count(e=>drainage.SpillLevelsSumRaw[e.Flow.From]==drainage.SpillLevelsSumRaw[e.Flow.To]);
            int confluences=rivers.GroupBy(e=>e.Flow.To).Count(g=>g.Count()>1);
            var outgoing=rivers.ToDictionary(e=>e.Flow.From);
            // Count river heads and exits in the thresholded pre-retention graph.
            var receiving=rivers.Select(e=>e.Flow.To).ToHashSet();
            int heads=rivers.Count(e=>!receiving.Contains(e.Flow.From));
            int exits=rivers.Count(e=>!outgoing.ContainsKey(e.Flow.To));
            // Sparse cross-resolution comparison of the same field, not a
            // claim to have recovered the old strategic generator.
            int samples=0,landAgreement=0;
            double absoluteHeightDifference=0;
            for(int i=0;i<fg.Cells.Count;i+=Math.Max(1,fg.Cells.Count/256))
            {
                var p=fg.Cells[i].Center;
                int best=0;double score=double.NegativeInfinity;
                for(int j=0;j<cg.Cells.Count;j++)
                {
                    var q=cg.Cells[j].Center;double dot=p.X*q.X+p.Y*q.Y+p.Z*q.Z;
                    if(dot>score){score=dot;best=j;}
                }
                var t=world.Tiles[i];var c=reference.Tiles[best];
                if(Land(t)==(c.ElevationRaw>reference.SeaLevelRaw))landAgreement++;
                absoluteHeightDifference+=Math.Abs((double)(t.ElevationRaw-world.SeaLevelRaw)-(c.ElevationRaw-reference.SeaLevelRaw));
                samples++;
            }
            var frozen=land.Where(t=>t.TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw).ToArray();
            Console.WriteLine(FormattableString.Invariant($"GA_WG09A seed={seed} macro={macro:F1} smooth={smooth} broad={broad} sea_ties={seaTies} tiles={world.Tiles.Count} land={land.Length} unique_heights={land.Select(t=>t.ElevationRaw).Distinct().Count()} clipped_high={clippedHigh} clipped_low={clippedLow} land_edges={deltas.Count} equal_land_edges={equalLand} same_class={sameClass} same_class_distinct_height={sameClassDifferentHeight} delta_p10={Q(0.1)} delta_p50={Q(0.5)} delta_p90={Q(0.9)} delta_p99={Q(0.99)} sea={world.SeaLevelRaw} frozen_land={frozen.Length} river_edges_pre_retention={rivers.Length} equal_spill_edges={spillTies} heads={heads} confluences={confluences} exits={exits} retention_components={drainage.Basins.Count} runoff={drainage.TotalLiquidRunoffRaw} coarse_land_agreement={landAgreement}/{samples} coarse_mean_abs_height_delta={absoluteHeightDifference/samples:F1} elapsed_ms={timer.ElapsedMilliseconds}"));
        }
    }
}
