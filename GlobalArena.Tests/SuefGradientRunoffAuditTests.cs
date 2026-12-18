using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGradientRunoffAuditTests
{
    [Fact]
    public void LocalRunoffRetainsHistoricalAllocationAndExactGradientReplay()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var world=SuefFineTerrainCandidate.GenerateForAudit(topology,20261013UL,1.5,2,3,smoothRange:true,broadMacro:true);
        var thermal=FoundationThermalRunoffProfile.SnowTransitionAudit;
        var control=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world,thermal);
        var gradient=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world,thermal,gradientRunoff:true);
        int I(ulong id)=>checked((int)id-1);
        var expected=new long[topology.Vertices.Count];
        foreach(var cell in topology.Cells)
        {
            long water=control.TileLiquidRunoffRaw[I(cell.Id.Value)];
            var edges=cell.IncidentEdgeIds;
            for(int j=0;j<edges.Count;j++)
            {
                long share=water/edges.Count+(j<water%edges.Count?1:0);
                var ends=topology.Edges[I(edges[j].Value)].IncidentVertexIds;
                expected[I(ends[0].Value)]+=share/2+share%2;
                expected[I(ends[1].Value)]+=share/2;
            }
        }
        Assert.True(expected.SequenceEqual(control.VertexLocalRunoffRaw));
        Assert.False(expected.SequenceEqual(gradient.VertexLocalRunoffRaw));
        Assert.Equal(control.TotalLiquidRunoffRaw,gradient.VertexLocalRunoffRaw.Sum());
        Assert.Equal(control.TotalLiquidRunoffRaw,gradient.CoastalRunoffRaw);
        Assert.All(gradient.VertexLocalRunoffRaw,v=>Assert.True(v>=0));
        var replay=SuefConservativeFlowCandidate.Generate(gradient,new Dictionary<StrategicVertexId,long>());
        Assert.Equal(gradient.TotalLiquidRunoffRaw,replay.CoastalRunoffRaw);
        Assert.True(gradient.Edges.Select(e=>e.Flow).SequenceEqual(replay.Edges));
        var again=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world,thermal,gradientRunoff:true);
        Assert.True(again.VertexLocalRunoffRaw.SequenceEqual(gradient.VertexLocalRunoffRaw));
        Assert.True(again.Edges.SequenceEqual(gradient.Edges));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void CompareTerrainCurvatureAndDownslopeDirectionWithoutNewNoise(ulong seed)
    {
        var parameters=new GoldbergParameters(48,0);
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var generated=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,parameters));
        var topology=generated.StrategicTopology;
        var geometry=generated.StrategicSphericalGeometry;
        int I(ulong id)=>checked((int)id-1);
        foreach(var (label,micro) in new[]{("legacy",3.0),("continuous",3.0),("stronger_micro",4.5)})
        {
            var world=label=="legacy"?SuefFineTerrainCandidate.Generate(topology,seed):
                SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,micro,smoothRange:true,broadMacro:true);
            bool Land(StrategicCellId id)=>world.Tiles[I(id.Value)].ElevationRaw>world.SeaLevelRaw;
            long Height(StrategicCellId id)=>world.Tiles[I(id.Value)].ElevationRaw;
            static double Dot(SphericalPoint3 a,SphericalPoint3 b)=>Math.Clamp(a.X*b.X+a.Y*b.Y+a.Z*b.Z,-1.0,1.0);
            var directions=new Dictionary<StrategicCellId,SphericalPoint3>();
            int interior=0,minima=0,maxima=0;
            double curvature=0,slopeSum=0;
            foreach(var cell in topology.Cells)
            {
                if(!Land(cell.Id)||!cell.AdjacentCellIds.All(Land))continue;
                interior++;
                long center=Height(cell.Id);
                var neighbors=cell.AdjacentCellIds;
                if(neighbors.All(n=>Height(n)>=center))minima++;
                if(neighbors.All(n=>Height(n)<=center))maxima++;
                curvature+=Math.Abs(neighbors.Average(n=>(double)Height(n))-center);
                var p=geometry.GetCell(cell.Id).Center;
                double best=0;
                StrategicCellId? target=null;
                foreach(var n in neighbors)
                {
                    var q=geometry.GetCell(n).Center;
                    double slope=(center-Height(n))/Math.Acos(Dot(p,q));
                    if(slope>best){best=slope;target=n;}
                }
                slopeSum+=best;
                if(target is { } t)
                {
                    var q=geometry.GetCell(t).Center;
                    double d=Dot(p,q);
                    directions.Add(cell.Id,new SphericalPoint3(q.X-d*p.X,q.Y-d*p.Y,q.Z-d*p.Z));
                }
            }
            long pairs=0,aligned=0;
            double dotSum=0;
            foreach(var edge in topology.Edges)
            {
                if(!directions.TryGetValue(edge.IncidentCellIds[0],out var a)||
                    !directions.TryGetValue(edge.IncidentCellIds[1],out var b))continue;
                double dot=Dot(a,b);
                pairs++;dotSum+=dot;if(dot>=0.95)aligned++;
            }
            Assert.True(interior>0&&pairs>0);
            Assert.True(double.IsFinite(curvature)&&double.IsFinite(slopeSum)&&double.IsFinite(dotSum));
            Console.WriteLine(FormattableString.Invariant($"GA_WG10B_TERRAIN seed={seed} model={label} micro={micro:F1} interior_land={interior} minima={minima} maxima={maxima} mean_abs_neighbor_curvature_raw={curvature/interior:F3} mean_max_downslope_raw_per_rad={slopeSum/interior:F3} downhill_pairs={pairs} aligned_pairs={aligned} mean_direction_dot={dotSum/pairs:F6}"));
        }
    }
}
