namespace GlobalArena.Simulation.Foundation;

// Detached deterministic circular ordering. Indices refer to the actual
// founding order, not to colors or mutable ownership. No diplomatic state
// is created here. The metric must be finite, positive and symmetric.
internal static class SuefFounderRing
{
    internal static int[] Order(int[,] distance,bool refine=true)
    {
        int n=distance.GetLength(0);
        if(n==0||distance.GetLength(1)!=n)
            throw new ArgumentException("Require a nonempty square founder distance matrix.");
        for(int i=0;i<n;i++)
        {
            if(distance[i,i]!=0)throw new ArgumentException("Founder self distance must be zero.");
            for(int j=i+1;j<n;j++)
                if(distance[i,j]<=0||distance[i,j]!=distance[j,i])
                    throw new ArgumentException("Founder distances must be positive and symmetric.");
        }
        long Cost(int a,int b)=>checked((long)distance[a,b]*distance[a,b]);
        var ring=new List<int>{0};
        if(n==1)return ring.ToArray();
        ring.Add(1);
        // Every interval is eligible, including the wraparound edge.
        // Stable first interval wins ties. The first founder stays anchored.
        for(int x=2;x<n;x++)
        {
            int best=0;long deltaBest=long.MaxValue;
            for(int i=0;i<ring.Count;i++)
            {
                int a=ring[i],b=ring[(i+1)%ring.Count];
                long delta=checked(Cost(a,x)+Cost(x,b)-Cost(a,b));
                if(delta<deltaBest){deltaBest=delta;best=i;}
            }
            ring.Insert(best+1,x);
        }
        // Bounded best-improvement 2-opt: replace two nonadjacent edges.
        // The quadratic objective disfavors long links, but does not
        // guarantee minimax fairness or a globally optimal cycle.
        if(refine)
            for(int pass=0;pass<n;pass++)
            {
                int bestI=-1,bestJ=-1;long bestDelta=0;
                for(int i=0;i<n-2;i++)
                    for(int j=i+2;j<n;j++)
                    {
                        if(i==0&&j==n-1)continue;
                        int a=ring[i],b=ring[i+1],c=ring[j],d=ring[(j+1)%n];
                        long delta=checked(Cost(a,c)+Cost(b,d)-Cost(a,b)-Cost(c,d));
                        if(delta<bestDelta){bestDelta=delta;bestI=i;bestJ=j;}
                    }
                if(bestI<0)break;
                ring.Reverse(bestI+1,bestJ-bestI);
            }
        return ring.ToArray();
    }

    internal static long Objective(int[,] distance,IReadOnlyList<int> ring)
    {
        if(ring.Count<=1)return 0;
        long sum=0;
        for(int i=0;i<ring.Count;i++)
        {
            long d=distance[ring[i],ring[(i+1)%ring.Count]];
            sum=checked(sum+d*d);
        }
        return sum;
    }
}
