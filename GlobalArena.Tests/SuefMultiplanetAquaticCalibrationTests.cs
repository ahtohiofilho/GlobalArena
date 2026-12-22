using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

/// <summary>Calibration evidence only. Every case uses the same candidate
/// references, never a percentile-based adjustment of a particular world.
/// No economic turn is advanced and no capacity is activated here.</summary>
public sealed class SuefMultiplanetAquaticCalibrationTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return new object[]{104729UL,35,SuefPlanetMorphologyLab.Model.CurrentParent};
        yield return new object[]{104729UL,35,SuefPlanetMorphologyLab.Model.EllipticalMultiscale};
        yield return new object[]{20261013UL,35,SuefPlanetMorphologyLab.Model.BalancedMultiscale};
        yield return new object[]{20261013UL,35,SuefPlanetMorphologyLab.Model.RiftedMultiscale};
        yield return new object[]{20261014UL,45,SuefPlanetMorphologyLab.Model.ArcBelts};
        yield return new object[]{20261014UL,25,SuefPlanetMorphologyLab.Model.IslandChains};
    }

    private static long Quantile(long[] sorted,int percent)
        =>sorted.Length==0?-1:sorted[(int)((long)(sorted.Length-1)*percent/100)];

    private static string Distribution(long[] sorted)
        =>string.Join(",",new[]{0,10,50,90,100}.Select(p=>Quantile(sorted,p)));

    private static string RateDistribution(string[] rates)
    {
        var finite=rates.Where(v=>v!="overflow"&&v!="unresolved")
            .Select(v=>ulong.Parse(v,System.Globalization.CultureInfo.InvariantCulture)).OrderBy(v=>v).ToArray();
        return finite.Length==0?"none":string.Join(",",new[]{0,50,100}.Select(p=>
            finite[(int)((long)(finite.Length-1)*p/100)]));
    }

    // Return exact target rate or a visible numerical-domain witness.
    // No clamping, no substitution of an infinite/zero-price corridor.
    private static string Rate(ulong free,long width,ulong density,ulong load,uint sensitivity)
    {
        if(width<=0)return "unresolved";
        try
        {
            ulong capacity=SuefAquaticWidthCapacity.ForWidth(width,density);
            return FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                free,load,capacity,sensitivity).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch(OverflowException){return "overflow";}
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void SamePhysicalReferencesAcrossPlanets(ulong seed,int land,SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=land},model);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        long prepareMs=watch.ElapsedMilliseconds;
        Assert.Equal(23_042,world.Topology.Cells.Count);
        var policy=config.Rules.Logistics;
        var quotes=new SuefTierAquaticQuoteLab(world.Topology,world.Relief,world.Geography,world.Retention,
            world.Rivers,world.Soil,policy,world.WaterGeometry,world.RiverGeometry);
        var open=world.WaterGeometry.Borders.Values.Where(b=>b.DirectPassage).ToArray();
        Assert.NotEmpty(open);
        ulong cargo=policy.RiverReferenceCargo;
        uint sensitivity=policy.Sensitivity.RiverMicro;
        var cases=new[]{
            (Name:"smaller",W:5_000L,D:500L,D0:10_000L),
            (Name:"base",W:10_000L,D:1_000L,D0:10_000L),
            (Name:"larger",W:20_000L,D:2_000L,D0:10_000L),
            (Name:"shallow_ref",W:10_000L,D:1_000L,D0:5_000L),
            (Name:"deep_ref",W:10_000L,D:1_000L,D0:20_000L)};
        // Rebuild detached water cuts once per depth reference, not for
        // every river geometry/cargo scale. No mutation of prepared world.
        foreach(var depthGroup in cases.GroupBy(c=>c.D0))
        {
            long before=watch.ElapsedMilliseconds;
            var weighted=SuefGeometricWater.Read(world.Topology,world.Geometry,world.Relief,
                world.Geography,world.Retention,world.Soil,depthGroup.Key);
            long readMs=watch.ElapsedMilliseconds-before;
            Assert.Equal(world.WaterGeometry.Borders.Count,weighted.Borders.Count);
            var ocean=new List<long>();var inland=new List<long>();
            foreach(var b in open)
            {
                var section=weighted.Borders[b.Edge].Wet;
                long value=section.EffectiveWidthMicro!.Value;
                Assert.InRange(value,0L,b.Wet.WidthMicro);
                var target=world.Geography.Ocean.Contains(b.First)&&world.Geography.Ocean.Contains(b.Second)?ocean:inland;
                target.Add(value);
            }
            var sea=ocean.OrderBy(v=>v).ToArray();var lakes=inland.OrderBy(v=>v).ToArray();
            var seams=weighted.Tiles.Values.Where(t=>t.Open).SelectMany(t=>t.Seams)
                .Where(s=>s.Cut.WidthMicro>0).Select(s=>s.Cut.EffectiveWidthMicro!.Value).OrderBy(v=>v).ToArray();
            var physicalCuts=weighted.Tiles.Values.Where(t=>t.Open).SelectMany(t=>t.Seams)
                .Where(s=>s.Cut.WidthMicro>0).Select(s=>s.Cut).ToArray();
            Assert.All(physicalCuts,s=>Assert.True(s.EffectiveWidthPico!.Value>=
                s.EffectiveWidthMicro!.Value*SuefGeometricWater.PicoPerMicro));
            int recovered=physicalCuts.Count(s=>s.EffectiveWidthMicro==0&&s.EffectiveWidthPico>0);
            int unresolved=physicalCuts.Count(s=>s.EffectiveWidthPico==0);
            int zeroPreciseBorder=open.Count(b=>weighted.Borders[b.Edge].Wet.EffectiveWidthPico==0);
            long minPico=physicalCuts.Where(s=>s.EffectiveWidthPico>0)
                .Min(s=>s.EffectiveWidthPico!.Value);
            Assert.Equal(seams.Count(v=>v==0),recovered+unresolved);
            // Stress the actual narrowest positive cut and border with
            // the same pilot density and the approved exact law. These
            // are arithmetic witnesses, not committed market loads.
            if(depthGroup.Key==10_000)
            {
                foreach(var (kind,width) in new[]{("seam",minPico),
                    ("border",open.Min(b=>weighted.Borders[b.Edge].Wet.EffectiveWidthPico!.Value))})
                {
                    Assert.True(width>0);
                    var fraction=SuefAquaticWidthCapacity.ExactForQuanta(width,SuefGeometricWater.EffectiveScale,checked(cargo*100UL));
                    ulong free=kind=="seam"?policy.SeaRate:checked(2UL*policy.SeaRate);
                    ulong stress=checked(cargo*100UL);
                    var exactRate=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(free,stress,fraction,sensitivity);
                    var surcharge=FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,default,stress,fraction,sensitivity,1);
                    Assert.Equal(exactRate.Exact-free,surcharge.Exact);
                    Assert.Equal(default,FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(
                        free,surcharge,0UL,fraction,sensitivity,1));
                    Console.WriteLine($"GA_WIDE_PLANET seed={seed} model={model} kind={kind} width_pico={width} cap_num={fraction.Numerator} cap_den={fraction.Denominator} rate={exactRate.Exact} tier={exactRate.Tier}");
                }
            }
            Console.WriteLine($"GA_PRECISE_PLANET seed={seed} model={model} d0={depthGroup.Key} recovered={recovered} unresolved={unresolved} zero_border={zeroPreciseBorder} min_pico={minPico}");
            Assert.Equal(open.Length,sea.Length+lakes.Length);
            Assert.NotEmpty(sea);
            Console.WriteLine($"GA_AQUATIC_PLANET_WATER seed={seed} model={model} target_land={land} d0={depthGroup.Key} sea_count={sea.Length} sea_width_q={Distribution(sea)} lake_count={lakes.Length} lake_width_q={Distribution(lakes)} seams={seams.Length} seam_width_q={Distribution(seams)} zero_border={sea.Count(v=>v==0)+lakes.Count(v=>v==0)} zero_seam={seams.Count(v=>v==0)} prepare_ms={prepareMs} weighted_ms={readMs}");
            foreach(var candidate in depthGroup)
            {
                var river= SuefRiverTransverseGeometry.Read(world,new(candidate.W,candidate.D,candidate.D0));
                Assert.Equal(world.Rivers.Rivers.Count,river.Reaches.Count+river.UnsupportedLinks.Count);
                var operating=quotes.Reaches.Values.Select(q=>
                {
                    Assert.True(q.Geometry.HasValue);
                    Assert.True(river.Reaches.ContainsKey(q.Geometry.Value.Link));
                    var section=river.Reaches[q.Geometry.Value.Link];
                    return (Reach:section,Rate:Math.Max(q.Rate.DownstreamUnitCostMicro,q.Rate.UpstreamUnitCostMicro),
                        Width:section.Limiting.Section.EffectiveWidthMicro!.Value);
                }).ToArray();
                var widths=operating.Select(v=>v.Width).OrderBy(v=>v).ToArray();
                var rawWidths=river.Reaches.Values.Select(v=>v.MinimumWidthMicro).OrderBy(v=>v).ToArray();
                var depths=river.Reaches.Values.Select(v=>v.Limiting.DepthMicro).OrderBy(v=>v).ToArray();
                Assert.All(operating,v=>Assert.InRange(v.Width,0L,v.Reach.MinimumWidthMicro));
                long minSea=Quantile(sea,0),medianSea=Quantile(sea,50);
                int widerThanNarrowSea=widths.Count(v=>v>minSea);
                int widerThanMedianSea=widths.Count(v=>v>medianSea);
                Console.WriteLine($"GA_AQUATIC_PLANET_RIVER seed={seed} model={model} target_land={land} candidate={candidate.Name} w0={candidate.W} depth0={candidate.D} d0={candidate.D0} materialized={river.Reaches.Count} operating={operating.Length} unsupported={river.UnsupportedLinks.Count} unsupported_quote={quotes.Unsupported.Count} outside={river.Reaches.Values.Count(r=>!r.WithinApproachSpan)} zero={widths.Count(v=>v==0)} width_q={Distribution(rawWidths)} depth_q={Distribution(depths)} effective_q={Distribution(widths)} above_min_sea={widerThanNarrowSea} above_median_sea={widerThanMedianSea}");
                // Standardized cargo stress, not predicted market flow.
                // Compare all candidate densities at exactly the same
                // physical profiles and the already existing reference.
                foreach(ulong densityFactor in new[]{1UL,10UL,100UL,1000UL})
                {
                    ulong density=checked(cargo*densityFactor);
                    var riverRates=operating.Select(v=>Rate(v.Rate,v.Width,density,cargo,sensitivity)).ToArray();
                    var riverHeavy=operating.Select(v=>Rate(v.Rate,v.Width,density,checked(cargo*100UL),sensitivity)).ToArray();
                    long riverMedian=Quantile(widths,50);
                    ulong medianCapacity=riverMedian>0?SuefAquaticWidthCapacity.ForWidth(riverMedian,density):0UL;
                    var stressMin=Rate(checked(2UL*policy.SeaRate),minSea,density,checked(100UL*cargo),sensitivity);
                    var stressSeam=Rate(policy.SeaRate,Quantile(seams,0),density,checked(100UL*cargo),sensitivity);
                    // No assertion of zero overflows: measure actual
                    // numerical blockers before choosing/activating k.
                    Console.WriteLine($"GA_AQUATIC_PLANET_STRESS seed={seed} model={model} candidate={candidate.Name} density_factor={densityFactor} cargo_ref={cargo} median_river_capacity={medianCapacity} median_sea_capacity={SuefAquaticWidthCapacity.ForWidth(medianSea,density)} river_rate_q_1={RateDistribution(riverRates)} river_rate_q_100={RateDistribution(riverHeavy)} river_unresolved={riverRates.Count(v=>v=="unresolved")} river_overflow_1={riverRates.Count(v=>v=="overflow")} river_overflow_100={riverHeavy.Count(v=>v=="overflow")} narrow_sea_rate_100={stressMin} narrow_seam_rate_100={stressSeam}");
                }
            }
        }
    }
}
