using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFullRegionalMaturityTests
{
    public static IEnumerable<object[]> Cases()
    {
        // Same two calibration seeds across the six approved parents.
        // The independent holdout is reserved for later validation.
        foreach(ulong seed in new[]{104729UL,271828UL})
        foreach(var model in Enum.GetValues<SuefPlanetMorphologyLab.Model>())
            yield return new object[]{seed,model};
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void CompareBroadMaturityAfterVolcanismDrainageAndHydrology(ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var before=SuefFullPlanetMorphologyAuditTests.Measure(seed,false,model,false);
        var after=SuefFullPlanetMorphologyAuditTests.Measure(seed,false,model,true);
        Assert.NotEqual(before.PhysicalIdentity,after.PhysicalIdentity);
        var first=before.Surface;var second=after.Surface;
        var topology=first.Source.World.PhysicalTopology;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        long[] Elevation(SuefPreparedWorldGeography p)=>p.Surface.Source.World.Tiles
            .Select(t=>checked(t.ElevationRaw-p.Surface.Source.World.SeaLevelRaw)).ToArray();
        bool[] Land(SuefPreparedWorldGeography p)=>topology.Cells
            .Select(c=>p.Surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        var h0=Elevation(before);var h1=Elevation(after);
        var l0=Land(before);var l1=Land(after);
        Assert.Equal(h0.Length,h1.Length);
        var edges=topology.Edges.Select(e=>(A:I(e.IncidentCellIds[0]),B:I(e.IncidentCellIds[1])))
            .Where(e=>l0[e.A]&&l0[e.B]&&l1[e.A]&&l1[e.B]).ToArray();
        Assert.NotEmpty(edges);
        long Grad(long[] h,(int A,int B) edge)=>Math.Abs(h[edge.A]-h[edge.B]);
        long Q(IEnumerable<long> values,double fraction)
        {
            var sorted=values.OrderBy(x=>x).ToArray();
            return sorted.Length==0?-1:sorted[(int)Math.Floor((sorted.Length-1)*fraction)];
        }
        long cutoff=Q(edges.Select(e=>Grad(h0,e)),0.25);
        long altitudeMedian=Q(h0.Where((_,i)=>l0[i]),0.5);
        // A single diagnostic cutoff, at actual G48 physical scale.
        // Split the flat-land population at the baseline land median
        // solely to report whether low relief occurs at multiple heights.
        (int Count,int Largest,long MedianHeight) Flat(long[] h,bool[] land,bool high)
        {
            var eligible=new bool[h.Length];
            foreach(var cell in topology.Cells)
            {
                int i=I(cell.Id);
                if(!land[i]||(h[i]>=altitudeMedian)!=high)continue;
                var adjacent=cell.AdjacentCellIds.Select(I).Where(j=>land[j]).ToArray();
                eligible[i]=adjacent.Length>0&&adjacent.All(j=>Math.Abs(h[i]-h[j])<=cutoff);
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
                        int j=I(next);
                        if(!eligible[j]||seen[j])continue;
                        seen[j]=true;pending.Enqueue(next);
                    }
                }
                largest=Math.Max(largest,n);
            }
            return (eligible.Count(v=>v),largest,Q(h.Where((_,i)=>eligible[i]),0.5));
        }
        var low0=Flat(h0,l0,false);var low1=Flat(h1,l1,false);
        var high0=Flat(h0,l0,true);var high1=Flat(h1,l1,true);
        // Both arms recalibrate their own sea level using the existing
        // full physical pipeline and requested land target, unlike 14E/F.
        Console.WriteLine(FormattableString.Invariant(
            $"GA_MATURITY_FULL seed={seed} model={model} land_flip={l0.Zip(l1,(a,b)=>a!=b).Count(v=>v)} shared_land_edges={edges.Length} gradient_cutoff={cutoff} altitude_split={altitudeMedian} datum_before={first.Source.World.SeaLevelRaw} datum_after={second.Source.World.SeaLevelRaw} grad50_before={Q(edges.Select(e=>Grad(h0,e)),0.5)} grad50_after={Q(edges.Select(e=>Grad(h1,e)),0.5)} grad90_before={Q(edges.Select(e=>Grad(h0,e)),0.9)} grad90_after={Q(edges.Select(e=>Grad(h1,e)),0.9)} low_count_before={low0.Count} low_count_after={low1.Count} low_largest_before={low0.Largest} low_largest_after={low1.Largest} low_height_before={low0.MedianHeight} low_height_after={low1.MedianHeight} high_count_before={high0.Count} high_count_after={high1.Count} high_largest_before={high0.Largest} high_largest_after={high1.Largest} high_height_before={high0.MedianHeight} high_height_after={high1.MedianHeight}"));
    }
}
