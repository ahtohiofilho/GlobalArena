using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRegionalMaturityLabTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach(ulong seed in new[]{104729UL,271828UL})
        foreach(var model in Enum.GetValues<SuefPlanetMorphologyLab.Model>())
            yield return new object[]{seed,18,model};
        yield return new object[]{314159265UL,48,SuefPlanetMorphologyLab.Model.EllipticalMultiscale};
        yield return new object[]{987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains};
    }

    [Fact]
    public void ConstantParentAndDisabledModeRemainUnchanged()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(104729UL),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var lab=SuefRegionalMaturityLab.Create(104729UL,_=>0.5);
        var disabled=SuefRegionalMaturityLab.Create(104729UL,_=>0.5,false);
        Assert.Equal(0,disabled.RegionCount);
        bool active=false,unaffected=false;
        foreach(var cell in geometry.Cells)
        {
            var p=cell.Center;
            var row=lab.Apply(p,0.5);
            Assert.Equal(0.5,row.Height);
            Assert.InRange(row.Maturity,0,1);
            active|=row.Maturity>0;unaffected|=row.Maturity==0;
            Assert.Equal((p.Z,0.0),disabled.Apply(p,p.Z));
            // Affine contraction around exactly the same regional references.
            double a=lab.Apply(p,0).Height,b=lab.Apply(p,1).Height;
            Assert.InRange(Math.Abs((b-a)-(1-row.Maturity)),0,1e-12);
        }
        Assert.True(active);
        Assert.True(unaffected);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void CompareMaturityOnMatchedMorphologies(ulong seed,int resolution,SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var parent=SuefPlanetMorphologyLab.CreateSampler(seed,model);
        var lab=SuefRegionalMaturityLab.Create(seed,parent);
        var replay=SuefRegionalMaturityLab.Create(seed,parent);
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var before=geometry.Cells.Select(c=>parent(c.Center)).ToArray();
        long parentMs=clock.ElapsedMilliseconds;
        clock.Restart();
        var after=geometry.Cells.Select((c,i)=>lab.Apply(c.Center,before[i])).ToArray();
        long extraMs=clock.ElapsedMilliseconds;
        Assert.InRange(lab.RegionCount,3,8);
        for(int i=0;i<after.Length;i++)
        {
            Assert.True(double.IsFinite(after[i].Height));
            Assert.InRange(after[i].Maturity,0,1);
            if(after[i].Maturity==0)Assert.Equal(before[i],after[i].Height);
            if(i%137==0)Assert.Equal(after[i],replay.Apply(geometry.Cells[i].Center,before[i]));
        }
        Assert.Contains(after,r=>r.Maturity>0);
        Assert.Contains(after,r=>r.Maturity==0);
        double Q(IEnumerable<double> values,double q)
        {
            var a=values.OrderBy(x=>x).ToArray();
            return a.Length==0?-1:a[(int)Math.Floor((a.Length-1)*q)];
        }
        double sea=Q(before,0.65);
        bool[] land=before.Select(h=>h>sea).ToArray();
        bool[] changedLand=after.Select(h=>h.Height>sea).ToArray();
        var edges=topology.Edges.Where(e=>e.IncidentCellIds.All(id=>land[I(id)]&&changedLand[I(id)]))
            .Select(e=>
            {
                int a=I(e.IncidentCellIds[0]),b=I(e.IncidentCellIds[1]);
                return (Before:Math.Abs(before[a]-before[b]),
                    After:Math.Abs(after[a].Height-after[b].Height),
                    Maturity:Math.Min(after[a].Maturity,after[b].Maturity));
            }).ToArray();
        // Report shared-land gradients at the same datum. The high-maturity
        // subset is descriptive, not a quota or an aesthetic pass/fail.
        var core=edges.Where(e=>e.Maturity>=0.5).ToArray();
        double low=Q(edges.Select(e=>e.Before),0.25);
        int coastBefore=topology.Edges.Count(e=>land[I(e.IncidentCellIds[0])]!=land[I(e.IncidentCellIds[1])]);
        int coastAfter=topology.Edges.Count(e=>changedLand[I(e.IncidentCellIds[0])]!=changedLand[I(e.IncidentCellIds[1])]);
        int largestLowRelief(double[] heights)
        {
            var flat=new bool[heights.Length];
            foreach(var cell in topology.Cells)
            {
                int i=I(cell.Id);
                if(!land[i]||!changedLand[i])continue;
                var neighbours=cell.AdjacentCellIds.Select(I).Where(j=>land[j]&&changedLand[j]).ToArray();
                flat[i]=neighbours.Length>0&&neighbours.All(j=>Math.Abs(heights[i]-heights[j])<=low);
            }
            int largest=0;
            var seen=new bool[flat.Length];
            foreach(var cell in topology.Cells)
            {
                int i=I(cell.Id);
                if(!flat[i]||seen[i])continue;
                var pending=new Queue<StrategicCellId>();pending.Enqueue(cell.Id);seen[i]=true;
                int size=0;
                while(pending.TryDequeue(out var id))
                {
                    size++;
                    foreach(var next in topology.Cells[I(id)].AdjacentCellIds)
                    {
                        int j=I(next);
                        if(!flat[j]||seen[j])continue;
                        seen[j]=true;pending.Enqueue(next);
                    }
                }
                largest=Math.Max(largest,size);
            }
            return largest;
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_REGIONAL_MATURITY seed={seed} resolution={resolution} model={model} regions={lab.RegionCount} active={after.Count(r=>r.Maturity>0)} core_edges={core.Length} land_before={land.Count(x=>x)} land_after={changedLand.Count(x=>x)} land_flip={land.Zip(changedLand,(a,b)=>a!=b).Count(x=>x)} coast_before={coastBefore} coast_after={coastAfter} gradient50_before={Q(edges.Select(e=>e.Before),0.5):F6} gradient50_after={Q(edges.Select(e=>e.After),0.5):F6} gradient90_before={Q(edges.Select(e=>e.Before),0.9):F6} gradient90_after={Q(edges.Select(e=>e.After),0.9):F6} core50_before={Q(core.Select(e=>e.Before),0.5):F6} core50_after={Q(core.Select(e=>e.After),0.5):F6} flat_largest_before={largestLowRelief(before)} flat_largest_after={largestLowRelief(after.Select(r=>r.Height).ToArray())} parent_ms={parentMs} extra_ms={extraMs}"));
    }
}
