using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefExposedShoreMaterialTests
{
    [Fact]
    public void ReusedVertexBlendDoesNotRetainPreviousTileSamples()
    {
        var blend=new SuefExposedShoreMaterial.VertexBlend<int>();
        blend.Add(1,0.2);blend.Add(1,0.8);blend.Add(2,1);
        Assert.Equal(0.5f,blend.Read(1));
        blend.Clear();
        Assert.Throws<KeyNotFoundException>(()=>blend.Read(2));
        blend.Add(1,0.25);blend.Add(1,0.5);
        Assert.Equal(0.375f,blend.Read(1));
    }

    [Theory]
    [InlineData(0.0,0.0,false)]
    [InlineData(0.24,0.0,false)]
    [InlineData(0.25,0.0,false)]
    [InlineData(0.26,0.0,true)]
    [InlineData(0.2,0.2,true)]
    [InlineData(-0.3,0.0,true)]
    public void ClassifyActualGradientIndependentOfDatumAndOrientation(double b,double c,bool rock)
    {
        Assert.Equal(rock,SuefExposedShoreMaterial.IsRock(10,0,0,0,10,1,0,b,10,0,1,c));
        Assert.Equal(rock,SuefExposedShoreMaterial.IsRock(0,0,10,0,0,1,10,b,1,0,10,c));
        Assert.Equal(rock,SuefExposedShoreMaterial.IsRock(10,0,0,0,10,0,1,c,10,1,0,b));
        // A common translation in height cannot change the gradient.
        if(b!=0.25)Assert.Equal(rock,SuefExposedShoreMaterial.IsRock(10,0,0,1,10,1,0,1+b,10,0,1,1+c));
    }
}
