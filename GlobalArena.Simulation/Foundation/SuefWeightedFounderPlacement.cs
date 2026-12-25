namespace GlobalArena.Simulation.Foundation;

// Detached opening-distribution metric, not a movement or trade tariff.
// All coefficients are experimental; 1000 represents mean positive crop output.
internal sealed record SuefFounderDistributionProfile(int MarineMilli,int CoastBarrierMilli)
{
    internal static IReadOnlyList<SuefFounderDistributionProfile> CalibrationCandidates { get; } =
        Array.AsReadOnly(new SuefFounderDistributionProfile[]
        {
            new(25,0),new(125,0),new(250,0),new(500,0),new(1000,0),
            new(125,500),new(125,1000)
        });

    internal void RequireValid()
    {
        if(MarineMilli<=0 || CoastBarrierMilli<0)
            throw new ArgumentOutOfRangeException(nameof(MarineMilli),"Positive water distance and nonnegative coast barrier required.");
    }
}

internal static class SuefWeightedFounderPlacement
{
    // Use integral weights for reproducibility. A land cell with no crop
    // potential still has positive distance; water has its own coefficient.
    internal static long[] Weights(bool[] land,ulong[] crop,SuefFounderDistributionProfile profile)
    {
        profile.RequireValid();
        if(land.Length!=crop.Length)throw new ArgumentException("Mismatched founder metric fields.");
        decimal sum=0;int count=0;
        for(int i=0;i<land.Length;i++)
            if(land[i]&&crop[i]>0){sum+=crop[i];count++;}
        decimal mean=count==0?1m:sum/count;
        var weights=new long[land.Length];
        for(int i=0;i<land.Length;i++)
            weights[i]=land[i]?Math.Max(50L,(long)decimal.Round(1000m*crop[i]/mean,0,MidpointRounding.AwayFromZero)):profile.MarineMilli;
        return weights;
    }

    // Twice the mean endpoint weight, plus twice the coast barrier if
    // applicable. The common factor of two avoids rounding on every edge.
    internal static long EdgeWeight(long a,long b,bool landA,bool landB,SuefFounderDistributionProfile profile)
        =>checked(a+b+(landA!=landB?2L*profile.CoastBarrierMilli:0L));

    internal static int Reference(bool[] land,ulong seed)
    {
        var indices=Enumerable.Range(0,land.Length).Where(i=>land[i]).ToArray();
        if(indices.Length==0)throw new InvalidOperationException("No terrestrial founder reference.");
        // SplitMix64 finalizer: a reproducible seed-derived draw, independent
        // of other opening systems' random streams.
        ulong mixed;
        unchecked
        {
            mixed=seed+0x9E3779B97F4A7C15UL;
            mixed=(mixed^(mixed>>30))*0xBF58476D1CE4E5B9UL;
            mixed=(mixed^(mixed>>27))*0x94D049BB133111EBUL;
            mixed^=mixed>>31;
        }
        return indices[(int)(mixed%(ulong)indices.Length)];
    }

    // The adjacency graph includes water, with positive symmetric weights.
    // Eligible output is zero for a forbidden founding site. Otherwise
    // maximize local best-crop output times the minimum weighted distance.
    // Equal scores prefer higher local output, then the stable tile index.
    internal static int[] Select(IReadOnlyList<int[]> neighbors,bool[] land,ulong[] crop,
        ulong[] eligibleOutput,int count,int reference,SuefFounderDistributionProfile profile)
    {
        int n=land.Length;
        if(neighbors.Count!=n||crop.Length!=n||eligibleOutput.Length!=n||count<=0||
            reference<0||reference>=n||!land[reference])
            throw new ArgumentException("Invalid founder placement inputs.");
        var candidates=Enumerable.Range(0,n).Where(i=>land[i]&&eligibleOutput[i]>0)
            .OrderByDescending(i=>eligibleOutput[i]).ThenBy(i=>i).ToArray();
        if(candidates.Length<count)throw new InvalidOperationException("Insufficient distinct agricultural founder tiles.");
        var weights=Weights(land,crop,profile);
        var distance=Enumerable.Repeat(long.MaxValue,n).ToArray();
        var selected=new bool[n];

        void Include(int start)
        {
            var queue=new PriorityQueue<int,long>();
            distance[start]=0;queue.Enqueue(start,0);
            while(queue.TryDequeue(out int node,out long current))
            {
                if(current!=distance[node])continue;
                foreach(int next in neighbors[node])
                {
                    long trial=checked(current+EdgeWeight(weights[node],weights[next],land[node],land[next],profile));
                    if(trial>=distance[next])continue;
                    distance[next]=trial;queue.Enqueue(next,trial);
                }
            }
        }

        Include(reference);
        var result=new int[count];
        for(int k=0;k<count;k++)
        {
            int chosen=-1;UInt128 best=0;
            foreach(int i in candidates)
            {
                if(selected[i])continue;
                if(distance[i]==long.MaxValue)throw new InvalidOperationException("Disconnected founder metric graph.");
                // Exact product: no floating rounding, extra coefficient or
                // overflow of a 64-bit product. Distances are nonnegative.
                UInt128 score=(UInt128)eligibleOutput[i]*(ulong)distance[i];
                if(chosen>=0&&score<=best)continue;
                chosen=i;best=score;
            }
            if(chosen<0)throw new InvalidOperationException("No remaining founder site.");
            result[k]=chosen;selected[chosen]=true;
            // The reference is not a founder and must not influence the
            // subsequent max-min distances. It remains eligible if viable.
            if(k==0)Array.Fill(distance,long.MaxValue);
            if(k+1<count)Include(chosen);
        }
        return result;
    }
}
