using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefDrainageTopologyAuditTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void CompareIdenticalFieldWithAndWithoutInteriorPaths(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        var source=SuefErosionAudit.Generate(topology,seed,0);
        int I(ulong id)=>checked((int)id-1);
        const long cutoff=1_000_000;
        SuefDrainageTopologyAudit? control=null;
        SuefDrainageTopologyAudit? paths=null;
        StrategicCellId? focus=null;
        foreach(var mode in Enum.GetValues<SuefDrainageTopologyAudit.Mode>())
        {
            var audit=SuefDrainageTopologyAudit.Generate(source,mode);
            Assert.Equal(source.TotalLiquidRunoffRaw,audit.CoastalRunoffRaw);
            Assert.Equal(source.TotalLiquidRunoffRaw,audit.LocalRunoffRaw.Sum());
            Assert.All(audit.LocalRunoffRaw,h=>Assert.True(h>=0));
            var outgoing=audit.Segments.ToDictionary(s=>s.From);
            var incoming=audit.Segments.GroupBy(s=>s.To).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.FlowRaw));
            for(int i=0;i<audit.Positions.Count;i++)
            {
                long input=audit.LocalRunoffRaw[i]+incoming.GetValueOrDefault(i);
                if(outgoing.TryGetValue(i,out var s))
                {
                    Assert.Equal(input,s.FlowRaw);
                    Assert.Equal(0L,audit.CoastalReceiptsRaw[i]);
                    Assert.True(audit.EscapeLevelsRaw[s.From]>=s.SillRaw);
                    Assert.True(audit.EscapeLevelsRaw[s.From]>=audit.EscapeLevelsRaw[s.To]);
                }
                else Assert.Equal(input,audit.CoastalReceiptsRaw[i]);
            }
            // Independently prove acyclicity, not just non-increasing levels.
            var done=new bool[audit.Positions.Count];
            foreach(int start in outgoing.Keys)
            {
                var visiting=new HashSet<int>();int at=start;
                while(!done[at]&&outgoing.TryGetValue(at,out var s))
                {Assert.True(visiting.Add(at));at=s.To;}
                foreach(int i in visiting)done[i]=true;
            }
            if(mode==SuefDrainageTopologyAudit.Mode.BoundaryOnly)
            {
                control=audit;
                Assert.True(source.VertexLocalRunoffRaw.SequenceEqual(audit.LocalRunoffRaw));
                foreach(var (id,level) in source.SpillLevelsSumRaw)
                    Assert.Equal(level,audit.EscapeLevelsRaw[I(id.Value)]);
                Assert.All(audit.Segments,s=>Assert.NotNull(s.SecondBank));
            }
            else
            {
                Assert.NotNull(control);
                for(int i=0;i<audit.VertexCount;i++)
                    Assert.True(audit.EscapeLevelsRaw[i]<=control!.EscapeLevelsRaw[i]);
                if(mode==SuefDrainageTopologyAudit.Mode.InteriorPaths)
                {
                    paths=audit;
                    Assert.True(source.VertexLocalRunoffRaw.SequenceEqual(audit.LocalRunoffRaw.Take(audit.VertexCount)));
                    Assert.All(audit.LocalRunoffRaw.Skip(audit.VertexCount),v=>Assert.Equal(0L,v));
                }
                else
                {
                    Assert.NotNull(paths);
                    Assert.True(paths!.EscapeLevelsRaw.SequenceEqual(audit.EscapeLevelsRaw));
                    Assert.True(paths.Segments.Select(s=>(s.From,s.To)).SequenceEqual(audit.Segments.Select(s=>(s.From,s.To))));
                    Assert.True(source.TileLiquidRunoffRaw.SequenceEqual(audit.LocalRunoffRaw.Skip(audit.VertexCount)));
                    Assert.All(audit.LocalRunoffRaw.Take(audit.VertexCount),v=>Assert.Equal(0L,v));
                }
            }
            var visible=audit.Segments.Where(s=>s.FlowRaw>=cutoff).ToArray();
            Assert.NotEmpty(visible);
            IEnumerable<StrategicCellId> Banks(SuefDrainageTopologyAudit.Segment s)
                =>s.SecondBank is { } b?new[]{s.FirstBank,b}:new[]{s.FirstBank};
            var byBank=visible.SelectMany((s,i)=>Banks(s).Select(b=>(Bank:b,Index:i)))
                .GroupBy(x=>x.Bank).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Index).ToArray());
            if(focus is null)
                focus=topology.Cells.Where(c=>source.World.Tiles[I(c.Id.Value)].ElevationRaw>source.World.SeaLevelRaw)
                    .OrderByDescending(c=>byBank.GetValueOrDefault(c.Id)?.Length??0)
                    .ThenBy(c=>c.Id.Value).First().Id;
            var directions=visible.Select(s=>{
                var a=audit.Positions[s.From];var b=audit.Positions[s.To];
                return new SphericalPoint3(b.X-a.X,b.Y-a.Y,b.Z-a.Z);
            }).ToArray();
            long pairs=0,parallel=0;
            double length=0;
            for(int i=0;i<visible.Length;i++)
            {
                var s=visible[i];var p=audit.Positions[s.From];var q=audit.Positions[s.To];
                length+=Math.Acos(Math.Clamp(p.X*q.X+p.Y*q.Y+p.Z*q.Z,-1.0,1.0));
                var banks=Banks(s).ToArray();
                var neighbors=banks.Concat(banks.SelectMany(b=>topology.Cells[I(b.Value)].AdjacentCellIds)).Distinct();
                foreach(int j in neighbors.SelectMany(b=>byBank.GetValueOrDefault(b)??Array.Empty<int>()).Distinct())
                {
                    if(j<=i)continue;
                    var o=visible[j];
                    if(s.From==o.From||s.From==o.To||s.To==o.From||s.To==o.To)continue;
                    var a=directions[i];var b=directions[j];
                    pairs++;
                    if(Math.Abs(a.X*b.X+a.Y*b.Y+a.Z*b.Z)>=0.95)parallel++;
                }
            }
            var joins=visible.GroupBy(s=>s.To).Count(g=>g.Count()>1);
            var ends=visible.Select(s=>s.To).ToHashSet();
            var heads=visible.Count(s=>!ends.Contains(s.From));
            int interior=visible.Count(s=>s.SecondBank is null);
            long topTen=audit.CoastalReceiptsRaw.OrderByDescending(v=>v).Take(10).Sum();
            int wetOutlets=audit.CoastalReceiptsRaw.Count(v=>v>0);
            Assert.True(pairs>0);
            Console.WriteLine(FormattableString.Invariant($"GA_WG11B seed={seed} mode={mode} runoff={audit.CoastalRunoffRaw} visible={visible.Length} interior_segments={interior} length_rad={length:F6} heads={heads} joins={joins} local_pairs={pairs} near_parallel_pairs={parallel} wet_outlets={wetOutlets} top10_outlet_share={topTen/(double)audit.CoastalRunoffRaw:F6}"));
            var directory=Environment.GetEnvironmentVariable("GA_WG09D_REVIEW_DIR");
            if(!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory,$"{seed}-topology-{mode}.svg"),audit.Render(focus.Value,10,cutoff));
            }
        }
    }

    [Fact]
    public void InteriorGraphReplaysDeterministically()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var source=SuefErosionAudit.Generate(topology,20261013UL,0);
        var a=SuefDrainageTopologyAudit.Generate(source,SuefDrainageTopologyAudit.Mode.InteriorSources);
        var b=SuefDrainageTopologyAudit.Generate(source,SuefDrainageTopologyAudit.Mode.InteriorSources);
        Assert.True(a.Segments.SequenceEqual(b.Segments));
        Assert.True(a.EscapeLevelsRaw.SequenceEqual(b.EscapeLevelsRaw));
        Assert.True(a.CoastalReceiptsRaw.SequenceEqual(b.CoastalReceiptsRaw));
    }
}
