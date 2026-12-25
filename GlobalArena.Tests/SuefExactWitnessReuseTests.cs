using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefExactWitnessReuseTests
{
    [Fact]
    public void ExactPrefixRecordsAreSharedOnlyWithinOneSearchAndKeepWideCostAndOrder()
    {
        StrategicCellId Id(ulong n)=>new(n);
        FoundationMixedLocation Ground(ulong n)=>FoundationMixedLocation.Ground(Id(n));
        var nodes=Enumerable.Range(1,6).Select(i=>Ground((ulong)i)).ToArray();
        FoundationSpillMixedLink Link(ulong a,ulong b)=>new(Ground(a),Ground(b),
            FoundationMixedFreightLinkKind.Ground,1UL,1UL,1000UL);
        var links=new[]{Link(1,2),Link(2,3),Link(3,4),Link(3,5)};
        var search=new FoundationDirectAutonomyRoutePreview(nodes,links,new HashSet<FoundationAquaticBankAccess>(),
            true,100UL,_=>1UL,(_,_)=>0UL,
            exactRate:(a,b)=>new FoundationWideMoney(a.Ordinal==1&&b.Ordinal==2?ulong.MaxValue:7UL));
        var targets=new[]{Id(1),Id(2),Id(4),Id(5),Id(6)};
        var original=search.FindExactRoutes(Id(1),targets,true);
        var compact=search.FindExactRoutes(Id(1),targets);
        var repeat=search.FindExactRoutes(Id(1),targets.Reverse());
        foreach(var target in targets)
        {
            if(original[target] is not { } a)
            {Assert.Null(compact[target]);Assert.Null(repeat[target]);continue;}
            var b=compact[target]!;
            Assert.Equal(a.Cost,b.Cost);
            Assert.Equal(a.Steps.ToArray(),b.Steps.ToArray());
            Assert.Equal(a.ExpandedWaterLabels,b.ExpandedWaterLabels);
            Assert.Equal(a.ExaminedPhysicalArcs,b.ExaminedPhysicalArcs);
            Assert.Equal(a.AcceptedLabels,b.AcceptedLabels);
            Assert.Equal(a.Cost,repeat[target]!.Cost);
            Assert.Equal(a.Steps.ToArray(),repeat[target]!.Steps.ToArray());
        }
        Assert.Empty(compact[Id(1)]!.Steps);
        Assert.Null(compact[Id(6)]);
        Assert.Equal(new System.Numerics.BigInteger(ulong.MaxValue)+14,compact[Id(4)]!.Cost.Exact);
        var first=compact[Id(4)]!.Steps;
        var second=compact[Id(5)]!.Steps;
        Assert.Same(first[0],second[0]);
        Assert.Same(first[1],second[1]);
        Assert.NotSame(first[2],second[2]);
        Assert.NotSame(first[0],repeat[Id(4)]!.Steps[0]);
        Assert.NotSame(original[Id(4)]!.Steps[0],original[Id(5)]!.Steps[0]);
        Assert.Throws<NotSupportedException>(()=>((IList<FoundationExactAutonomyStep>)first)[0]=second[2]);
    }
}
