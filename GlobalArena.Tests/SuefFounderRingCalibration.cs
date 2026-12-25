using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

internal static class SuefFounderRingCalibration
{
    internal static void Read(ulong seed,SuefPlanetMorphologyLab.Model model,
        SuefFounderDistributionProfile profile,int[][] neighbors,int[] sites,double[,] angles)
    {
        int n=sites.Length;
        var hop=new int[n,n];
        // One BFS per founder, reused for all prefixes. This is a
        // topological metric including water, not a travel-time estimate.
        var distance=new int[neighbors.Length];
        var queue=new int[neighbors.Length];
        for(int a=0;a<n-1;a++)
        {
            Array.Fill(distance,-1);
            int head=0,tail=0;
            int start=sites[a];distance[start]=0;queue[tail++]=start;
            while(head<tail)
            {
                int u=queue[head++];
                foreach(int v in neighbors[u])
                    if(distance[v]<0){distance[v]=distance[u]+1;queue[tail++]=v;}
            }
            for(int b=a+1;b<n;b++)hop[a,b]=hop[b,a]=distance[sites[b]];
        }

        foreach(int count in new[]{7,24,48,96})
        {
            var geo=new int[count,count];
            var steps=new int[count,count];
            for(int a=0;a<count;a++)
                for(int b=a+1;b<count;b++)
                {
                    geo[a,b]=geo[b,a]=Math.Max(1,(int)Math.Round(angles[a,b]*1000,MidpointRounding.AwayFromZero));
                    steps[a,b]=steps[b,a]=hop[a,b];
                }
            foreach(var (name,metric) in new[]{("geodesic",geo),("tiles",steps)})
            {
                var initial=SuefFounderRing.Order(metric,false);
                var ring=SuefFounderRing.Order(metric);
                Assert.Equal(Enumerable.Range(0,count).ToArray(),ring.OrderBy(i=>i).ToArray());
                long before=SuefFounderRing.Objective(metric,initial),after=SuefFounderRing.Objective(metric,ring);
                Assert.True(after<=before);
                var geodesicLinks=Enumerable.Range(0,count).Select(i=>angles[ring[i],ring[(i+1)%count]]).ToArray();
                var hopLinks=Enumerable.Range(0,count).Select(i=>steps[ring[i],ring[(i+1)%count]]).ToArray();
                var baselineLinks=Enumerable.Range(0,count).Select(i=>angles[i,(i+1)%count]).ToArray();
                // Compare actual neighbors in the ring to each civilization's
                // geographic nearest alternatives. Ties share the best rank.
                var ranks=new List<int>(2*count);
                for(int i=0;i<count;i++)
                {
                    int a=ring[i];
                    foreach(int b in new[]{ring[(i+count-1)%count],ring[(i+1)%count]})
                        ranks.Add(1+Enumerable.Range(0,count).Count(c=>c!=a&&geo[a,c]<geo[a,b]));
                }
                var nearest=Enumerable.Range(0,count).Select(a=>Enumerable.Range(0,count).Where(b=>a!=b).Min(b=>angles[a,b])).ToArray();
                Console.WriteLine(FormattableString.Invariant(
                    $"GA_FOUNDER_RING seed={seed} model={model} marine={profile.MarineMilli} barrier={profile.CoastBarrierMilli} count={count} metric={name} objective_before={before} objective_after={after} baseline_max_deg={baselineLinks.Max():F3} max_deg={geodesicLinks.Max():F3} mean_deg={geodesicLinks.Average():F3} min_deg={geodesicLinks.Min():F3} max_steps={hopLinks.Max()} mean_steps={hopLinks.Average():F2} closest_mean_deg={nearest.Average():F3} enemy_rank_mean={ranks.Average():F3} enemy_rank_max={ranks.Max()}"));
                if(count==24&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
                    Console.WriteLine($"GA_FOUNDER_RING_ORDER seed={seed} marine={profile.MarineMilli} barrier={profile.CoastBarrierMilli} metric={name} order={string.Join(",",ring.Select(i=>sites[i]+1))}");
            }
        }
    }
}
