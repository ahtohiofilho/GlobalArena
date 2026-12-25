using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached deterministic circular ordering. Indices refer to the actual
// founding order, not to colors or mutable ownership. No diplomatic state
// is created here. The metric must be finite, positive and symmetric.
internal static class SuefFounderRing
{
    // Compose from actual founder tiles, never color, region centroids or
    // a transient logistics quote. This uses the calibrated geodesic metric.
    internal static BaselineDiplomacyRuntimeState OpeningDiplomacy(StrategicSphericalGeometry geometry,
        PhysicalWorkerRuntimeState founders,CivilizationRuntimeState roster)
    {
        var workers=founders.Workers.OrderBy(w=>w.Owner.Value).ToArray();
        if(!founders.IsInitialized||!founders.HasAuthoritativeTacticalLocations||
            workers.Length==0||!workers.Select(w=>w.Owner).SequenceEqual(roster.Civilizations)||
            workers.Select(w=>w.TacticalTileId).Distinct().Count()!=workers.Length)
            throw new ArgumentException("Require exactly one distinct physical founder per civilization.");
        var points=workers.Select(w=>geometry.GetCell(w.TacticalTileId!.Value.FineStrategicCellId).Center).ToArray();
        var distance=new int[points.Length,points.Length];
        for(int i=0;i<points.Length;i++)
            for(int j=i+1;j<points.Length;j++)
            {
                var a=points[i];var b=points[j];
                double degrees=Math.Acos(Math.Clamp(a.X*b.X+a.Y*b.Y+a.Z*b.Z,-1d,1d))*180/Math.PI;
                distance[i,j]=distance[j,i]=Math.Max(1,(int)Math.Round(degrees*1000,MidpointRounding.AwayFromZero));
            }
        return BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(Order(distance).Select(i=>workers[i].Owner));
    }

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
