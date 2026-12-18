using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefHydrographicSpacingAuditTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void CompareLakeMouthWitnessesAndNearbyIndependentChannels(ulong seed)
    {
        foreach(var mode in new[]{SuefHistoricalTerrainAudit.Mode.DenseMicroReliefTighterRivers,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountains,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains})
        {
            var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
                geographyComparison:mode);
            var surface=SuefNewGame.Prepare(config.World).Surface;
            var flow=surface.Loss.Flow;
            var outgoing=surface.Edges.ToDictionary(e=>e.Residual.From);
            var byId=surface.Edges.ToDictionary(e=>e.Residual.Edge);
            var canonical=surface.GameplayRivers.ToDictionary(e=>e.Residual.Edge);
            var topology=surface.Source.World.PhysicalTopology;
            IWorldGenerator generator=new DeterministicWorldGenerator();
            var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
            int I(ulong id)=>checked((int)id-1);

            // First direct terrestrial entry into newly retained water.
            // Stop on ambiguous shore/submerged/contact edges instead of
            // assigning upstream rivers to a possibly unrelated downstream lake.
            SuefIntegratedRiverReading? FirstLakeInlet(SuefIntegratedRiverReading start)
            {
                var current=start;
                for(int hops=0;hops<=outgoing.Count;hops++)
                {
                    if(current.Role==SuefRetentionEdgeRole.LakeInlet)return current;
                    if(current.Role!=SuefRetentionEdgeRole.TerrestrialRiver)return null;
                    if(!outgoing.TryGetValue(current.Residual.To,out var next))return null;
                    current=next;
                }
                throw new InvalidOperationException("Cycle in conserved drainage.");
            }
            var witnesses=surface.GameplayRivers.Select(r=>(Reach:r,Inlet:FirstLakeInlet(r)))
                .Where(x=>x.Inlet.HasValue).Select(x=>(x.Reach,Inlet:x.Inlet!.Value)).ToArray();
            var localCut=surface.GameplayRiverCutoffRaw!.Value;
            var branchCut=surface.GameplayTributaryCutoffRaw!.Value;
            var mouthCut=surface.GameplayMouthCutoffRaw!.Value;
            Assert.All(witnesses,x=>Assert.Equal(SuefRetentionEdgeRole.LakeInlet,x.Inlet.Role));
            Assert.All(witnesses,x=>Assert.True(surface.TerminalDischargeByEdge[x.Reach.Residual.Edge]>=mouthCut));
            var belowLocal=witnesses.Where(x=>x.Inlet.Residual.FlowRaw<localCut).ToArray();
            var belowBranch=witnesses.Where(x=>x.Inlet.Residual.FlowRaw<branchCut).ToArray();
            var belowMouth=witnesses.Where(x=>x.Inlet.Residual.FlowRaw<mouthCut).ToArray();
            Assert.True(belowLocal.Length<=belowBranch.Length&&belowBranch.Length<=belowMouth.Length);
            bool Reaches(SuefIntegratedRiverReading start,StrategicEdgeId target)
            {
                var current=start;
                for(int hops=0;hops<=outgoing.Count;hops++)
                {
                    if(current.Residual.Edge==target)return true;
                    if(!outgoing.TryGetValue(current.Residual.To,out var next))return false;
                    current=next;
                }
                throw new InvalidOperationException("Cycle in conserved drainage.");
            }
            double Alignment(StrategicEdgeId first,StrategicEdgeId second)
            {
                (double X,double Y,double Z) Direction(StrategicEdgeId id)
                {
                    var edge=topology.Edges[I(id.Value)];
                    var a=geometry.Vertices[I(edge.IncidentVertexIds[0].Value)].Position;
                    var b=geometry.Vertices[I(edge.IncidentVertexIds[1].Value)].Position;
                    double x=b.X-a.X,y=b.Y-a.Y,z=b.Z-a.Z;
                    double n=Math.Sqrt(x*x+y*y+z*z);
                    return(x/n,y/n,z/n);
                }
                var a=Direction(first);var b=Direction(second);
                return Math.Clamp(Math.Abs(a.X*b.X+a.Y*b.Y+a.Z*b.Z),0.0,1.0);
            }
            int forest=0,forestMulti=0,forestIndependent=0;
            var alignments=new List<double>();
            foreach(var tile in topology.Cells)
            {
                if(surface.TerrainAt(tile.Id) is not (SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill))continue;
                forest++;
                var edges=tile.IncidentEdgeIds.Where(canonical.ContainsKey).ToArray();
                if(edges.Length<2)continue;
                forestMulti++;
                bool independent=false;
                for(int i=0;i<edges.Length;i++)
                for(int j=i+1;j<edges.Length;j++)
                {
                    var a=byId[edges[i]];var b=byId[edges[j]];
                    if(a.Residual.From==b.Residual.From||a.Residual.From==b.Residual.To||
                       a.Residual.To==b.Residual.From||a.Residual.To==b.Residual.To)continue;
                    // Exclude two segments of the same downstream course.
                    if(Reaches(a,b.Residual.Edge)||Reaches(b,a.Residual.Edge))continue;
                    independent=true;
                    alignments.Add(Alignment(edges[i],edges[j]));
                }
                if(independent)forestIndependent++;
            }
            Assert.InRange(forestIndependent,0,forestMulti);
            Assert.InRange(forestMulti,0,forest);
            Assert.Equal(surface.Source.TotalLiquidRunoffRaw,flow.CoastalRunoffRaw+flow.TotalAppliedLossRaw);
            var ordered=alignments.OrderBy(x=>x).ToArray();
            double p90=ordered.Length==0?0:ordered[(int)Math.Floor((ordered.Length-1)*0.9)];
            int Unique(IEnumerable<(SuefIntegratedRiverReading Reach,SuefIntegratedRiverReading Inlet)> rows)
                =>rows.Select(x=>x.Inlet.Residual.Edge).Distinct().Count();
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN13C seed={seed} mode={mode} rivers={canonical.Count} lakes={surface.Geometry.Lakes.Count} lake_reaches={witnesses.Length} lake_mouths={Unique(witnesses)} below_local={belowLocal.Length}/{Unique(belowLocal)} below_branch={belowBranch.Length}/{Unique(belowBranch)} below_primary={belowMouth.Length}/{Unique(belowMouth)} forest={forest} forest_multi={forestMulti} forest_independent={forestIndependent} pairs={ordered.Length} alignment_mean={(ordered.Length==0?0:ordered.Average()):F4} alignment_p90={p90:F4} runoff={surface.Source.TotalLiquidRunoffRaw}"));
        }
    }
}
