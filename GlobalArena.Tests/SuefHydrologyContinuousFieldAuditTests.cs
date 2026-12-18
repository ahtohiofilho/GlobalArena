using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefHydrologyContinuousFieldAuditTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void CompareSameDrainageAndRetentionOnOriginalAndContinuousTerrain(ulong seed)
    {
        var parameters=new GoldbergParameters(48,0);
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var generated=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),WorldGenerationVersion.Initial,parameters));
        var topology=generated.StrategicTopology;
        var geometry=generated.StrategicSphericalGeometry;
        int I(ulong id)=>checked((int)id-1);
        const long cutoff=1_000_000;
        // Match the playable geography retention profile and river cutoff.
        var profile=new SuefRetentionProjectionProfile(500_000,50_000);
        StrategicCellId? denseFocus=null,coldFocus=null;
        var historical=FoundationThermalRunoffProfile.R243Q;
        SuefEdgeDrainageCandidate? sampledControl=null;
        SuefEdgeDrainageCandidate? thermalControl=null;
        var transition=FoundationThermalRunoffProfile.SnowTransitionAudit;
        var onset=FoundationThermalRunoffProfile.SnowOnsetAudit;
        var gradientControls=new Dictionary<double,SuefEdgeDrainageCandidate>();
        foreach(var (continuous,sampled,thermal,gradient,micro,downhill) in new[]{
            (false,false,historical,false,3.0,false),(true,false,historical,false,3.0,false),(true,true,historical,false,3.0,false),
            (true,true,transition,false,3.0,false),(true,true,onset,false,3.0,false),(true,true,transition,true,3.0,false),
            (true,true,transition,true,4.5,false),(true,true,transition,true,3.0,true),(true,true,transition,true,4.5,true)})
        {
            var world=continuous?SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,micro,smoothRange:true,broadMacro:true)
                :SuefFineTerrainCandidate.Generate(topology,seed);
            var drainage=sampled?SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world,thermal,gradient,micro,downhill):SuefEdgeDrainageCandidate.Generate(world);
            Assert.Equal(gradient,drainage.UsesGradientRunoff);
            if(sampled&&thermal==FoundationThermalRunoffProfile.SnowTransitionAudit&&!gradient)thermalControl=drainage;
            Assert.Equal(downhill,drainage.PrefersDownhill);
            if(gradient&&!downhill)gradientControls.Add(micro,drainage);
            if(downhill)
            {
                var control=gradientControls[micro];
                Assert.True(control.TileLiquidRunoffRaw.SequenceEqual(drainage.TileLiquidRunoffRaw));
                Assert.True(control.VertexLocalRunoffRaw.SequenceEqual(drainage.VertexLocalRunoffRaw));
                Assert.True(control.SpillLevelsSumRaw.OrderBy(x=>x.Key.Value).SequenceEqual(drainage.SpillLevelsSumRaw.OrderBy(x=>x.Key.Value)));
                var replay=SuefConservativeFlowCandidate.Generate(drainage,new Dictionary<StrategicVertexId,long>());
                Assert.True(drainage.Edges.Select(e=>e.Flow).SequenceEqual(replay.Edges));
            }
            if(gradient&&micro==3.0&&!downhill)
            {
                Assert.NotNull(thermalControl);
                Assert.Equal(thermalControl!.TileLiquidRunoffRaw.ToArray(),drainage.TileLiquidRunoffRaw.ToArray());
                Assert.False(thermalControl.VertexLocalRunoffRaw.SequenceEqual(drainage.VertexLocalRunoffRaw));
                Assert.Equal(thermalControl.TotalLiquidRunoffRaw,drainage.TotalLiquidRunoffRaw);
                Assert.True(thermalControl.Edges.Select(e=>(e.Flow.Edge,e.Flow.From,e.Flow.To)).SequenceEqual(drainage.Edges.Select(e=>(e.Flow.Edge,e.Flow.From,e.Flow.To))));
            }
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.VertexLocalRunoffRaw.Sum());
            Assert.Equal(thermal,drainage.ThermalProfile);
            if(sampled&&thermal==historical)sampledControl=drainage;
            if(sampled&&thermal!=historical&&micro==3.0&&!downhill)
            {
                Assert.NotNull(sampledControl);
                Assert.True(sampledControl!.Edges.Select(e=>(e.Flow.Edge,e.Flow.From,e.Flow.To)).SequenceEqual(drainage.Edges.Select(e=>(e.Flow.Edge,e.Flow.From,e.Flow.To))));
                Assert.True(sampledControl.SpillLevelsSumRaw.OrderBy(x=>x.Key.Value).SequenceEqual(drainage.SpillLevelsSumRaw.OrderBy(x=>x.Key.Value)));
                Assert.True(drainage.TotalLiquidRunoffRaw<=sampledControl.TotalLiquidRunoffRaw);
                Assert.All(Enumerable.Range(0,world.Tiles.Count),i=>Assert.InRange(drainage.TileLiquidRunoffRaw[i],0L,sampledControl.TileLiquidRunoffRaw[i]));
            }
            Assert.Equal(sampled,drainage.UsesSampledBoundaries);
            foreach(var row in drainage.Edges)
            {
                Assert.Equal(drainage.SillSumRaw(row.Flow.Edge),row.BankSillSumRaw);
                Assert.True(drainage.SpillLevelsSumRaw[row.Flow.From]>=row.BankSillSumRaw);
                Assert.True(drainage.SpillLevelsSumRaw[row.Flow.From]>=drainage.SpillLevelsSumRaw[row.Flow.To]);
            }
            var surface=SuefRetentionIntegratedCandidate.Generate(drainage,profile,500_000L);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.CoastalRunoffRaw);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
            bool Frozen(StrategicCellId id)=>world.Tiles[I(id.Value)].TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw
                && surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
            var land=world.Tiles.Where(t=>t.SurfaceCandidate==FoundationFineSurfaceKind.Land).ToArray();
            var frozen=land.Where(t=>t.TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw).ToArray();
            long liquid=frozen.Sum(t=>drainage.TileLiquidRunoffRaw[I(t.Id.FineStrategicCellId.Value)]);
            long warmMoisture=land.Where(t=>t.TemperatureRaw>=0).Sum(t=>t.MoistureRaw);
            long warmLiquid=land.Where(t=>t.TemperatureRaw>=0).Sum(t=>drainage.TileLiquidRunoffRaw[I(t.Id.FineStrategicCellId.Value)]);
            long moisture=frozen.Sum(t=>t.MoistureRaw);
            var original=drainage.Edges.ToDictionary(r=>r.Flow.Edge);
            var final=surface.MaterializedRivers(cutoff);
            Assert.NotEmpty(final);
            if(!continuous)
            {
                var bankCounts=new int[topology.Cells.Count];
                foreach(var row in final)
                    foreach(var bank in topology.Edges[I(row.Residual.Edge.Value)].IncidentCellIds)bankCounts[I(bank.Value)]++;
                denseFocus=topology.Cells.Where(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land)
                    .OrderByDescending(c=>bankCounts[I(c.Id.Value)]+c.AdjacentCellIds.Sum(id=>bankCounts[I(id.Value)]))
                    .ThenBy(c=>c.Id.Value).First().Id;
                coldFocus=topology.Cells.Where(c=>Frozen(c.Id))
                    .OrderByDescending(c=>bankCounts[I(c.Id.Value)]+c.AdjacentCellIds.Sum(id=>bankCounts[I(id.Value)]))
                    .ThenBy(c=>world.Tiles[I(c.Id.Value)].TemperatureRaw).ThenBy(c=>c.Id.Value)
                    .Select(c=>(StrategicCellId?)c.Id).FirstOrDefault()??denseFocus;
            }
            foreach(long threshold in new[]{cutoff,2*cutoff})
            {
                var rivers=surface.MaterializedRivers(threshold).Select(r=>r.Residual).ToArray();
                var byEdge=rivers.ToDictionary(r=>r.Edge);
                var outgoing=rivers.ToDictionary(r=>r.From);
                var incoming=rivers.GroupBy(r=>r.To).ToDictionary(g=>g.Key,g=>g.Count());
                long coldBanks=0,bothCold=0,ties=0,parallel=0,pairs=0;
                double alignmentSum=0;
                var directions=rivers.ToDictionary(r=>r.Edge,r=>
                {
                    var a=geometry.GetVertex(r.From).Position;var b=geometry.GetVertex(r.To).Position;
                    return new SphericalPoint3(b.X-a.X,b.Y-a.Y,b.Z-a.Z);
                });
                foreach(var r in rivers)
                {
                    var prior=original[r.Edge].Flow;
                    Assert.Equal(prior.From,r.From);Assert.Equal(prior.To,r.To);
                    Assert.InRange(r.FlowRaw,threshold,prior.FlowRaw);
                    var banks=topology.Edges[I(r.Edge.Value)].IncidentCellIds;
                    if(banks.Any(Frozen))coldBanks++;
                    if(banks.All(Frozen))bothCold++;
                    if(drainage.SpillLevelsSumRaw[r.From]==drainage.SpillLevelsSumRaw[r.To])ties++;
                    // Local alignment of disjoint segments in a common tile
                    // or its one-ring neighbors. Same mesh in all arms.
                    // This measures orientation only, not naturalness.
                    var neighbors=banks.Concat(banks.SelectMany(c=>topology.Cells[I(c.Value)].AdjacentCellIds)).Distinct();
                    var nearby=neighbors.SelectMany(c=>topology.Cells[I(c.Value)].IncidentEdgeIds).Distinct();
                    foreach(var id in nearby)
                    {
                        if(id.Value<=r.Edge.Value||!byEdge.TryGetValue(id,out var other))continue;
                        if(r.From==other.From||r.From==other.To||r.To==other.From||r.To==other.To)continue;
                        var a=directions[r.Edge];var b=directions[id];
                        double cos=Math.Min(1.0,Math.Abs(a.X*b.X+a.Y*b.Y+a.Z*b.Z));
                        pairs++;alignmentSum+=cos;if(cos>=0.95)parallel++;
                    }
                }
                int heads=rivers.Count(r=>!incoming.ContainsKey(r.From));
                int ends=rivers.Count(r=>!outgoing.ContainsKey(r.To));
                int joins=incoming.Values.Count(n=>n>1);
                Console.WriteLine(FormattableString.Invariant($"GA_WG09D1 seed={seed} continuous={continuous} sampled={sampled} thermal={thermal} gradient={gradient} micro={micro:F1} downhill={downhill} warm_moisture={warmMoisture} warm_liquid={warmLiquid} cutoff={threshold} land={land.Length} frozen_land={frozen.Length} frozen_moisture={moisture} frozen_liquid={liquid} source_runoff={drainage.TotalLiquidRunoffRaw} lake_loss={surface.Loss.Flow.TotalAppliedLossRaw} lakes={surface.Geometry.Lakes.Count} pre_retention={drainage.MaterializedEdges(threshold).Count} visible_rivers={rivers.Length} frozen_bank_edges={coldBanks} both_frozen_banks={bothCold} equal_spill={ties} heads={heads} ends={ends} joins={joins} local_pairs={pairs} near_parallel_pairs={parallel} alignment_mean={(pairs==0?0:alignmentSum/pairs):F6}"));
            }
            var directory=Environment.GetEnvironmentVariable("GA_WG09D_REVIEW_DIR");
            if(!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                foreach(var (label,focus) in new[]{("dense",denseFocus!.Value),("cold",coldFocus!.Value)})
                {
                    var svg=surface.Render(focus,10,cutoff);
                    File.WriteAllText(Path.Combine(directory,$"{seed}-{(sampled?"sampled":continuous?"continuous":"baseline")}-{thermal}-{(gradient?"gradient":"uniform")}-m{micro:F1}-d{downhill}-{label}.svg"),svg);
                }
            }
        }
    }
}
