using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPlanetMorphologyLabTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    [InlineData(104729UL)]
    [InlineData(314159265UL)]
    [InlineData(17UL)]
    [InlineData(271828UL)]
    [InlineData(65537UL)]
    [InlineData(123456789UL)]
    [InlineData(8675309UL)]
    [InlineData(4294967291UL)]
    [InlineData(42UL)]
    [InlineData(999983UL)]
    [InlineData(161803398UL)]
    [InlineData(20270101UL)]
    [InlineData(987654321UL)]
    [InlineData(18446744073709551557UL)]
    public void CompareMacroMorphologiesBeforeFullGeography(ulong seed)
    {
        // First screening only: cheaper G18 resolution. The current
        // parent is sampled before volcanic amplification and hydrology.
        // Every candidate sees the same spherical geometry and sea policy.
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        int varied=SuefPlanetMorphologyLab.VariedLandPercent(seed);
        Assert.InRange(varied,20,55);
        foreach(var model in Enum.GetValues<SuefPlanetMorphologyLab.Model>())
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var sample=SuefPlanetMorphologyLab.CreateSampler(seed,model);
            var heights=geometry.Cells.Select(c=>sample(c.Center)).ToArray();
            long elapsed=watch.ElapsedMilliseconds;
            Assert.Equal(topology.Cells.Count,heights.Length);
            Assert.All(heights,h=>Assert.True(double.IsFinite(h)));
            var replay=SuefPlanetMorphologyLab.CreateSampler(seed,model);
            for(int i=0;i<heights.Length;i+=137)
                Assert.Equal(heights[i],replay(geometry.Cells[i].Center));
            var sorted=heights.OrderBy(h=>h).ToArray();
            foreach(var (label,percent) in new[]{("fixed",35),("varied",varied)})
            {
                double sea=sorted[Math.Clamp((int)Math.Floor(sorted.Length*(100.0-percent)/100),0,sorted.Length-1)];
                var land=heights.Select(h=>h>sea).ToArray();
                int total=land.Count(v=>v);
                Assert.InRange(total,1,land.Length-1);
                int[] Components(bool isLand)
                {
                    var visited=new bool[land.Length];var sizes=new List<int>();
                    foreach(var c in topology.Cells)
                    {
                        int at=I(c.Id);
                        if(land[at]!=isLand||visited[at])continue;
                        var queue=new Queue<StrategicCellId>();
                        queue.Enqueue(c.Id);visited[at]=true;int n=0;
                        while(queue.TryDequeue(out var id))
                        {
                            n++;
                            foreach(var adjacent in topology.Cells[I(id)].AdjacentCellIds)
                            {
                                int j=I(adjacent);
                                if(land[j]!=isLand||visited[j])continue;
                                visited[j]=true;queue.Enqueue(adjacent);
                            }
                        }
                        sizes.Add(n);
                    }
                    return sizes.OrderByDescending(n=>n).ToArray();
                }
                var continents=Components(true);var waters=Components(false);
                Assert.Equal(total,continents.Sum());
                Assert.Equal(land.Length-total,waters.Sum());
                int coast=topology.Edges.Count(e=>e.IncidentCellIds.Count==2&&
                    land[I(e.IncidentCellIds[0])]!=land[I(e.IncidentCellIds[1])]);
                double largest=continents[0]/(double)total;
                double hhi=continents.Sum(n=>Math.Pow(n/(double)total,2));
                double islandShare=continents.Where(n=>n<=30).Sum()/(double)total;
                double ocean=waters[0]/(double)(land.Length-total);
                Console.WriteLine(FormattableString.Invariant(
                    $"GA_PLANET_MODEL seed={seed} model={model} datum={label} target={percent} land={total} components={continents.Length} largest_share={largest:F4} concentration={hhi:F4} top_sizes={string.Join(",",continents.Take(8))} small_islands={continents.Count(n=>n<=4)} medium_islands={continents.Count(n=>n>4&&n<=30)} island_share={islandShare:F4} coast_per_land={coast/(double)total:F4} water_components={waters.Length} largest_water_share={ocean:F4} raw_mean={heights.Average():F6} sample_ms={elapsed}"));
            }
        }
    }
}
