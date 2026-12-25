using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefWeightedFounderPlacementTests
{
    private static int[][] Path(int count)=>Enumerable.Range(0,count)
        .Select(i=>new[]{i-1,i+1}.Where(j=>j>=0&&j<count).ToArray()).ToArray();

    [Fact]
    public void ReferenceIsDiscardedAndCanLaterBecomeAFounder()
    {
        var land=Enumerable.Repeat(true,5).ToArray();
        var crop=Enumerable.Repeat(1UL,5).ToArray();
        var profile=new SuefFounderDistributionProfile(125,0);
        Assert.Equal(new[]{4,0,2},SuefWeightedFounderPlacement.Select(Path(5),land,crop,crop,3,0,profile));
    }

    [Fact]
    public void HighProductivityExpandsTheLogicalSpace()
    {
        var land=Enumerable.Repeat(true,9).ToArray();
        var uniform=Enumerable.Repeat(100UL,9).ToArray();
        var crop=new ulong[]{400,400,400,400,400,100,100,100,100};
        var profile=new SuefFounderDistributionProfile(125,0);
        Assert.Equal(new[]{0,8,4},SuefWeightedFounderPlacement.Select(Path(9),land,uniform,uniform,3,8,profile));
        Assert.Equal(new[]{0,4,2},SuefWeightedFounderPlacement.Select(Path(9),land,crop,crop,3,8,profile));
    }

    [Fact]
    public void FertileNearbySiteCanDefeatDistantMarginalSiteButDistanceStillMatters()
    {
        var land=Enumerable.Repeat(true,5).ToArray();
        var crop=new ulong[]{100,100,100,400,100};
        var profile=new SuefFounderDistributionProfile(125,0);
        // From 0, tile 4 is farther than tile 3. Tile 3 wins by its local
        // fertility, not a distance tie. Next, separation favors tile 0.
        Assert.Equal(new[]{3,0},SuefWeightedFounderPlacement.Select(Path(5),land,crop,crop,2,0,profile));
        Assert.Equal(new[]{3,0,4},SuefWeightedFounderPlacement.Select(Path(5),land,crop,crop,3,0,profile));
    }

    [Fact]
    public void ProductUsesExactWideArithmeticAndStableFertilityTieBreak()
    {
        // All local outputs equal: ordinary distance and index order remain.
        var land=Enumerable.Repeat(true,5).ToArray();
        var crop=Enumerable.Repeat(ulong.MaxValue,5).ToArray();
        var profile=new SuefFounderDistributionProfile(125,0);
        Assert.Equal(new[]{4,0,2},SuefWeightedFounderPlacement.Select(Path(5),land,crop,crop,3,0,profile));
        // Symmetric path distances with equal products: prefer higher local
        // output, then index. The eligibility field is independent here
        // solely to construct an exact numerical tie in the unit fixture.
        var uniform=Enumerable.Repeat(100UL,5).ToArray();
        var eligible=new ulong[]{0,400,200,0,0};
        Assert.Equal(new[]{1,2},SuefWeightedFounderPlacement.Select(Path(5),land,uniform,eligible,2,0,profile));
    }

    [Fact]
    public void BarrenReferenceAndWaterAreNotRequiredToBeViable()
    {
        var land=new[]{true,true,false,true,true};
        var crop=new ulong[]{0,100,0,100,100};
        var eligible=new ulong[]{0,100,0,0,100};
        var profile=new SuefFounderDistributionProfile(125,0);
        Assert.Equal(new[]{4,1},SuefWeightedFounderPlacement.Select(Path(5),land,crop,eligible,2,0,profile));
        Assert.Throws<InvalidOperationException>(()=>SuefWeightedFounderPlacement.Select(Path(5),land,crop,eligible,3,0,profile));
        Assert.True(land[SuefWeightedFounderPlacement.Reference(land,104729)]);
        Assert.Equal(SuefWeightedFounderPlacement.Reference(land,104729),SuefWeightedFounderPlacement.Reference(land,104729));
    }

    [Fact]
    public void MarineAndCoastalWeightsAreIndependentAndSymmetric()
    {
        var p=new SuefFounderDistributionProfile(125,500);
        var w=SuefWeightedFounderPlacement.Weights(new[]{true,true,false,true},new ulong[]{100,100,0,0},p);
        Assert.Equal(new long[]{1000,1000,125,50},w);
        Assert.Equal(2000L,SuefWeightedFounderPlacement.EdgeWeight(w[0],w[1],true,true,p));
        Assert.Equal(250L,SuefWeightedFounderPlacement.EdgeWeight(w[2],w[2],false,false,p));
        Assert.Equal(2125L,SuefWeightedFounderPlacement.EdgeWeight(w[0],w[2],true,false,p));
        Assert.Equal(2125L,SuefWeightedFounderPlacement.EdgeWeight(w[2],w[0],false,true,p));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new SuefFounderDistributionProfile(0,0).RequireValid());
        Assert.Throws<ArgumentOutOfRangeException>(()=>new SuefFounderDistributionProfile(125,-1).RequireValid());
    }

    [Fact]
    public void DifferentMarineProfilesCanChangeTheDistribution()
    {
        // Two mainland ends (0,4) and a small island (7,8). The first
        // founder is always 4 or 8, but the final order depends on sea cost.
        var land=new[]{true,true,true,true,true,false,false,true,true};
        var crop=new ulong[]{100,100,100,100,100,0,0,100,100};
        var low= new SuefFounderDistributionProfile(25,0);
        var high=new SuefFounderDistributionProfile(1000,1000);
        var a=SuefWeightedFounderPlacement.Select(Path(9),land,crop,crop,3,4,low);
        var b=SuefWeightedFounderPlacement.Select(Path(9),land,crop,crop,3,4,high);
        Assert.Equal(3,a.Distinct().Count());
        Assert.Equal(3,b.Distinct().Count());
        Assert.False(a.SequenceEqual(b));
        Assert.All(a,i=>Assert.True(land[i]));
        Assert.All(b,i=>Assert.True(land[i]));
    }
}
