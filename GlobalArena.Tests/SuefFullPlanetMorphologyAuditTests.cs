using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFullPlanetMorphologyAuditTests
{
    // Six calibration seeds, not the independent holdout. Give each
    // seed/model/datum its own test result so a failure cannot conceal
    // measurements from the other models.
    public static IEnumerable<object[]> Cases()
    {
        foreach(ulong seed in new[]{20261013UL,20261014UL,104729UL,987654321UL,271828UL,314159265UL})
        foreach(bool varied in new[]{false,true})
        foreach(var model in Enum.GetValues<SuefPlanetMorphologyLab.Model>())
            yield return new object[]{seed,varied,model};
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void FullPhysicalComparison(ulong seed,bool varied,SuefPlanetMorphologyLab.Model model)
        =>Measure(seed,varied,model,false);

    // Shared physical contract and telemetry for explicitly selected lab arms.
    internal static SuefPreparedWorldGeography Measure(ulong seed,bool varied,
        SuefPlanetMorphologyLab.Model model,bool broadRegionalMaturity)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {LandTargetPercent=varied?SuefPlanetMorphologyLab.VariedLandPercent(seed):35};
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var prepared=SuefNewGame.PrepareMorphologyAudit(options,model,broadRegionalMaturity);
        long elapsed=clock.ElapsedMilliseconds;
        var surface=prepared.Surface;
        var world=surface.Source.World;
        var topology=world.PhysicalTopology;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        Assert.Equal(23_042,topology.Cells.Count);
        Assert.True(world.UsesConnectedOcean);
        Assert.Equal(world.Tiles.Select(t=>t.ElevationRaw),surface.Source.SharedRelief!.Tiles.Select(t=>t.CenterRaw));
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,
            surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.All(surface.Equilibrium!.Basins,b=>Assert.Equal(b.Balance.SupplyRaw,b.Balance.LossRaw+b.Balance.OutletRaw));
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,surface);
        if(!broadRegionalMaturity&&seed==20261013UL&&!varied&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
            Assert.Equal(SuefNewGame.Prepare(options).PhysicalIdentity,prepared.PhysicalIdentity);

        var heights=world.Tiles.Select(t=>t.ElevationRaw).ToArray();
        var ocean=SuefOceanConnectivity.Read(topology,heights,world.SeaLevelRaw);
        bool[] land=topology.Cells.Select(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        int[] Components(bool[] mask)
        {
            var seen=new bool[mask.Length];var sizes=new List<int>();
            foreach(var c in topology.Cells)
            {
                int i=I(c.Id);if(!mask[i]||seen[i])continue;
                var queue=new Queue<StrategicCellId>();queue.Enqueue(c.Id);seen[i]=true;int count=0;
                while(queue.TryDequeue(out var id))
                {
                    count++;
                    foreach(var next in topology.Cells[I(id)].AdjacentCellIds)
                    {
                        int j=I(next);
                        if(mask[j]&&!seen[j]){seen[j]=true;queue.Enqueue(next);}
                    }
                }
                sizes.Add(count);
            }
            return sizes.OrderByDescending(n=>n).ToArray();
        }
        var raw=Components(heights.Select(h=>h>world.SeaLevelRaw).ToArray());
        var final=Components(land);
        int total=land.Count(v=>v);
        Assert.InRange(total,1,land.Length-1);
        Assert.Equal(total,final.Sum());
        // Area proxies: G18 cutoffs 4/30 cells scaled to G48.
        int small=28,medium=213;
        double largest=final[0]/(double)total;
        double islands=final.Where(n=>n<=medium).Sum()/(double)total;
        double concentration=final.Sum(n=>Math.Pow(n/(double)total,2));
        int coast=topology.Edges.Count(e=>e.IncidentCellIds.Count==2&&
            e.IncidentCellIds.Any(c=>land[I(c)])&&e.IncidentCellIds.Any(ocean.OceanTiles.Contains));
        var landIds=topology.Cells.Where(c=>land[I(c.Id)]).Select(c=>c.Id).ToArray();
        int mountains=landIds.Count(c=>surface.TerrainAt(c) is SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain);
        int frozen=landIds.Count(c=>world.Tiles[I(c)].TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw);
        var rates=new Dictionary<StrategicEdgeId,FoundationRiverDirectionalRate>();
        var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
        var flows=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual);
        long Head(StrategicEdgeId id)
        {
            var flow=flows[id];
            return checked(surface.Source.SpillLevelsSumRaw[flow.From]-surface.Source.SpillLevelsSumRaw[flow.To]);
        }
        foreach(var id in flows.Keys)
        {
            Assert.True(Head(id)>=0);
            if(freight.QuoteReach(id) is { } quote)rates.Add(id,quote);
        }
        // Flood from actual unfrozen ocean joins through the same
        // military-eligible river graph. This is physical connectivity,
        // not a promise of profitable travel, ownership or exploration.
        var mouths=new HashSet<StrategicEdgeId>();
        foreach(var id in rates.Keys)
        {
            var from=FoundationAquaticLocation.River(id);
            var flow=flows[id];
            var vertex=topology.Vertices[checked((int)flow.To.Value-1)];
            if(vertex.IncidentCellIds.Any(c=>ocean.OceanTiles.Contains(c)&&
                freight.IsMilitaryWater(FoundationAquaticLocation.Sea(c))&&
                freight.QuoteWaterLink(from,FoundationAquaticLocation.Sea(c)) is not null))
                mouths.Add(id);
        }
        var connected=mouths.ToHashSet();
        var pending=new Queue<StrategicEdgeId>(mouths.OrderBy(id=>id.Value));
        while(pending.TryDequeue(out var id))
        {
            var edge=topology.Edges[checked((int)id.Value-1)];
            foreach(var next in edge.IncidentVertexIds.SelectMany(v=>topology.Vertices[checked((int)v.Value-1)].IncidentEdgeIds).Distinct())
            {
                if(connected.Contains(next)||!rates.ContainsKey(next))continue;
                if(freight.QuoteWaterLink(FoundationAquaticLocation.River(id),FoundationAquaticLocation.River(next)) is null)continue;
                connected.Add(next);pending.Enqueue(next);
            }
        }
        double Q(IEnumerable<double> values,double p)
        {
            var sorted=values.OrderBy(v=>v).ToArray();
            return sorted.Length==0?-1:sorted[(int)Math.Floor((sorted.Length-1)*p)];
        }
        double sea=config.Rules.Logistics.SeaRate;
        Console.WriteLine(FormattableString.Invariant(
            $"GA_PLANET_FULL seed={seed} model={model} maturity={(broadRegionalMaturity?"broad":"off")} datum={(varied?"varied":"fixed")} target={options.LandTargetPercent} land={total} raw_components={raw.Length} final_components={final.Length} raw_largest_share={raw[0]/(double)raw.Sum():F4} largest_share={largest:F4} concentration={concentration:F4} top_sizes={string.Join(",",final.Take(8))} small_islands={final.Count(n=>n<=small)} medium_islands={final.Count(n=>n>small&&n<=medium)} island_share={islands:F4} ocean_tiles={ocean.OceanTiles.Count} inland_water_candidates={ocean.Components.Skip(1).Sum(c=>c.Tiles.Count)} coast_per_land={coast/(double)total:F4} mountains={mountains} frozen={frozen} lakes={surface.Geometry.Lakes.Count} rivers={flows.Count} quoted={rates.Count} ocean_mouths={mouths.Count} ocean_connected={connected.Count} head50={Q(flows.Keys.Select(id=>(double)Head(id)),0.5):F0} head90={Q(flows.Keys.Select(id=>(double)Head(id)),0.9):F0} down50={Q(rates.Values.Select(r=>r.DownstreamUnitCostMicro/sea),0.5):F3} down90={Q(rates.Values.Select(r=>r.DownstreamUnitCostMicro/sea),0.9):F3} up50={Q(rates.Values.Select(r=>r.UpstreamUnitCostMicro/sea),0.5):F3} up90={Q(rates.Values.Select(r=>r.UpstreamUnitCostMicro/sea),0.9):F3} prepare_ms={elapsed}"));
        return prepared;
    }
}
