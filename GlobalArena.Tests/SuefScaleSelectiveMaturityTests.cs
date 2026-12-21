using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefScaleSelectiveMaturityTests
{
    public static IEnumerable<object[]> Cases()=>SuefRegionalMaturityLabTests.Cases();

    [Theory]
    [MemberData(nameof(Cases))]
    public void CompareNativeFineBandAgainstBroadRelaxation(ulong seed,int resolution,SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var parent=SuefPlanetMorphologyLab.CreateSampler(seed,model);
        var disabled=SuefRegionalMaturityLab.CreateScaleSelectiveSampler(seed,model,false);
        var broad=SuefRegionalMaturityLab.Create(seed,parent);
        var mask=SuefRegionalMaturityLab.Create(seed,_=>0);
        var fine=SuefRegionalMaturityLab.CreateScaleSelectiveSampler(seed,model);
        var replay=SuefRegionalMaturityLab.CreateScaleSelectiveSampler(seed,model);
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var before=geometry.Cells.Select(c=>parent(c.Center)).ToArray();
        long parentMs=watch.ElapsedMilliseconds;
        watch.Restart();
        var selective=geometry.Cells.Select(c=>fine(c.Center)).ToArray();
        long selectiveMs=watch.ElapsedMilliseconds;
        var relaxed=geometry.Cells.Select((c,i)=>broad.Apply(c.Center,before[i]).Height).ToArray();
        var maturity=geometry.Cells.Select(c=>mask.Apply(c.Center,0).Maturity).ToArray();
        int changed=0;
        for(int i=0;i<before.Length;i++)
        {
            Assert.True(double.IsFinite(selective[i]));
            if(maturity[i]==0)Assert.Equal(before[i],selective[i]);
            if(selective[i]!=before[i])changed++;
            if(i%137==0)
            {
                Assert.Equal(before[i],disabled(geometry.Cells[i].Center));
                Assert.Equal(selective[i],replay(geometry.Cells[i].Center));
            }
        }
        Assert.True(changed>0);
        double Q(IEnumerable<double> values,double q)
        {
            var sorted=values.OrderBy(x=>x).ToArray();
            return sorted.Length==0?-1:sorted[(int)Math.Floor((sorted.Length-1)*q)];
        }
        double sea=Q(before,0.65);
        bool[] land=before.Select(h=>h>sea).ToArray();
        // Common baseline land sample, not a different population of
        // surviving land edges in each arm. Land flips reported separately.
        var edges=topology.Edges.Select(e=>(A:I(e.IncidentCellIds[0]),B:I(e.IncidentCellIds[1])))
            .Where(e=>land[e.A]&&land[e.B]).ToArray();
        var core=edges.Where(e=>Math.Min(maturity[e.A],maturity[e.B])>=0.5).ToArray();
        double Grad(double[] h,(int A,int B) e)=>Math.Abs(h[e.A]-h[e.B]);
        double cutoff=Q(edges.Select(e=>Grad(before,e)),0.25);
        int LargestFlat(double[] h)
        {
            var eligible=new bool[h.Length];
            foreach(var cell in topology.Cells)
            {
                int i=I(cell.Id);
                if(!land[i]||h[i]<=sea)continue;
                var adjacent=cell.AdjacentCellIds.Select(I).Where(j=>land[j]).ToArray();
                eligible[i]=adjacent.Length>0&&adjacent.All(j=>h[j]>sea&&Math.Abs(h[i]-h[j])<=cutoff);
            }
            int largest=0;var seen=new bool[h.Length];
            foreach(var cell in topology.Cells)
            {
                int i=I(cell.Id);
                if(!eligible[i]||seen[i])continue;
                var pending=new Queue<StrategicCellId>();pending.Enqueue(cell.Id);seen[i]=true;int n=0;
                while(pending.TryDequeue(out var id))
                {
                    n++;
                    foreach(var next in topology.Cells[I(id)].AdjacentCellIds)
                    {
                        int j=I(next);if(!eligible[j]||seen[j])continue;
                        seen[j]=true;pending.Enqueue(next);
                    }
                }
                largest=Math.Max(largest,n);
            }
            return largest;
        }
        foreach(var (arm,h,ms) in new[]{("parent",before,parentMs),("broad",relaxed,-1L),("fine",selective,selectiveMs)})
        {
            bool[] current=h.Select(v=>v>sea).ToArray();
            int coast=topology.Edges.Count(e=>current[I(e.IncidentCellIds[0])]!=current[I(e.IncidentCellIds[1])]);
            Console.WriteLine(FormattableString.Invariant(
                $"GA_SCALE_MATURITY seed={seed} resolution={resolution} model={model} arm={arm} core_edges={core.Length} land={current.Count(v=>v)} land_flip={land.Zip(current,(a,b)=>a!=b).Count(v=>v)} coast={coast} grad50={Q(edges.Select(e=>Grad(h,e)),0.5):F6} grad90={Q(edges.Select(e=>Grad(h,e)),0.9):F6} core50={Q(core.Select(e=>Grad(h,e)),0.5):F6} flat_largest={LargestFlat(h)} sample_ms={ms}"));
        }
    }
}
