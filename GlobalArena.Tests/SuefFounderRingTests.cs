using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefFounderRingTests
{
    [Fact]
    public void SmallRostersHaveNoDuplicateMembers()
    {
        Assert.Equal(new[]{0},SuefFounderRing.Order(new int[1,1]));
        Assert.Equal(new[]{0,1},SuefFounderRing.Order(new[,]{{0,4},{4,0}}));
        Assert.Equal(32L,SuefFounderRing.Objective(new[,]{{0,4},{4,0}},new[]{0,1}));
        var triangle=new[,]{{0,2,3},{2,0,4},{3,4,0}};
        Assert.Equal(new[]{0,2,1},SuefFounderRing.Order(triangle));
    }

    [Fact]
    public void OppositeFirstFoundersAreSeparatedByInsertion()
    {
        // Four points on a square, initially opposite pairs.
        var matrix=new[,]{{0,14,10,10},{14,0,10,10},{10,10,0,14},{10,10,14,0}};
        var ring=SuefFounderRing.Order(matrix);
        Assert.Equal(0,ring[0]);
        Assert.Equal(400L,SuefFounderRing.Objective(matrix,ring));
        Assert.Equal(ring,SuefFounderRing.Order(matrix));
    }

    [Fact]
    public void RefinementImprovesAConcreteInsertionAndPreservesPermutation()
    {
        // Symmetric Manhattan distances for a deliberately scrambled set.
        var points=new[]{(0,0),(8,8),(0,8),(7,1),(3,2),(2,7),(8,4),(5,5)};
        int n=points.Length;
        var matrix=new int[n,n];
        for(int i=0;i<n;i++)for(int j=0;j<n;j++)
            matrix[i,j]=Math.Abs(points[i].Item1-points[j].Item1)+Math.Abs(points[i].Item2-points[j].Item2);
        var initial=SuefFounderRing.Order(matrix,false);
        var result=SuefFounderRing.Order(matrix);
        Assert.Equal(Enumerable.Range(0,n).ToArray(),result.OrderBy(i=>i).ToArray());
        Assert.Equal(0,result[0]);
        Assert.True(SuefFounderRing.Objective(matrix,result)<=SuefFounderRing.Objective(matrix,initial));
        Assert.Equal(result,SuefFounderRing.Order(matrix));
    }

    [Fact]
    public void InvalidDistancesAreRejected()
    {
        Assert.Throws<ArgumentException>(()=>SuefFounderRing.Order(new int[0,0]));
        Assert.Throws<ArgumentException>(()=>SuefFounderRing.Order(new int[2,3]));
        Assert.Throws<ArgumentException>(()=>SuefFounderRing.Order(new[,]{{0,2},{3,0}}));
        Assert.Throws<ArgumentException>(()=>SuefFounderRing.Order(new[,]{{0,0},{0,0}}));
    }
}
