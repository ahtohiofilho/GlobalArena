using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Predeclared, seed-independent measurement protocol. No worldgen feedback,
// target mountain count, or pass/fail aesthetic threshold.
public sealed class SuefMultiSeedGeographyAuditTests
{
    // Calibration seeds selected before measuring any candidate output.
    // Historical pair plus nonconsecutive, non-date numeric seeds.
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    [InlineData(104729UL)]
    [InlineData(314159265UL)]
    [InlineData(17UL)]
    [InlineData(271828UL)]
    [InlineData(65537UL)]
    [InlineData(123456789UL)]
    [InlineData(8675309UL)]
    [InlineData(4294967291UL)]
    [InlineData(42UL)]
    [InlineData(999983UL)]
    [InlineData(161803398UL)]
    [InlineData(20270101UL)]
    [InlineData(987654321UL)]
    [InlineData(18446744073709551557UL)]
    public void CalibrationPanel(ulong seed)=>Compare(seed,"calibration");

    // Not used to choose calibration parameters. Report separately.
    internal static readonly ulong[] HoldoutSeeds=[
        73UL,1009UL,8191UL,362881UL,7340033UL,271828182UL,
        982451653UL,20251231UL,20270219UL,1234567UL,7654321UL,
        2147483647UL,4294967311UL,1099511627791UL,
        987654321987UL,18446744073709551533UL];

    internal static void Compare(ulong seed,string panel)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic);
        var modes=new[]{SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic};
        foreach(var mode in modes)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var prepared=SuefNewGame.Prepare(config.World with {GeographyComparison=mode});
            long ms=clock.ElapsedMilliseconds;
            var surface=prepared.Surface;
            var world=surface.Source.World;
            var topology=world.PhysicalTopology;
            var field=surface.Source.SharedRelief!;
            var geometry=prepared.PhysicalGeometry;
            int I(StrategicCellId id)=>checked((int)id.Value-1);
            var land=topology.Cells.Where(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToArray();
            Assert.NotEmpty(land);
            var mountains=land.Where(id=>surface.TerrainAt(id) is SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain).ToHashSet();
            int mountainCount=mountains.Count;
            var pending=new HashSet<StrategicCellId>(mountains);
            int components=0,largest=0,substantial=0;
            while(pending.Count>0)
            {
                var start=pending.First();pending.Remove(start);
                var queue=new Queue<StrategicCellId>();queue.Enqueue(start);
                int count=0;
                while(queue.TryDequeue(out var id))
                {
                    count++;
                    foreach(var n in topology.Cells[I(id)].AdjacentCellIds)
                        if(pending.Remove(n))queue.Enqueue(n);
                }
                components++;largest=Math.Max(largest,count);
                if(count>=10)substantial++;
            }
            // Six signed 30-degree latitude bands, with actual land
            // denominator in each. No raw polar cell-count comparison.
            int Band(StrategicCellId id)
            {
                double lat=Math.Asin(Math.Clamp(geometry.Cells[I(id)].Center.Z,-1.0,1.0))*180.0/Math.PI;
                return Math.Clamp((int)Math.Floor((lat+90.0)/30.0),0,5);
            }
            var latLand=new int[6];var latMountain=new int[6];
            foreach(var id in land)latLand[Band(id)]++;
            foreach(var id in mountains)latMountain[Band(id)]++;
            var frozen=land.Where(id=>world.Tiles[I(id)].TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw).ToArray();
            var temperate=land.Where(id=>world.Tiles[I(id)].TemperatureRaw>SuefTerrainClassifier.FrozenLandTemperatureRaw).ToArray();
            long Q(IEnumerable<long> values,double p)
            {
                var sorted=values.Order().ToArray();
                return sorted.Length==0?-1L:sorted[(int)Math.Floor((sorted.Length-1)*p)];
            }
            long H(IEnumerable<StrategicCellId> ids,double p)=>Q(ids.Select(id=>world.Tiles[I(id)].ElevationRaw-world.SeaLevelRaw),p);
            long R(IEnumerable<StrategicCellId> ids,double p)=>Q(ids.Select(id=>field.Tiles[I(id)].ReliefRaw),p);
            var crossings=field.Boundaries.Where(e=>surface.SurfaceAt(e.First)==FoundationFineSurfaceKind.Land&&
                surface.SurfaceAt(e.Second)==FoundationFineSurfaceKind.Land).Select(e=>e.MinimumSampledVariationRaw).ToArray();
            var volcanic=world.Volcanism;
            int upliftLand=0,upliftSea=0;
            if(volcanic is not null)
            {
                for(int i=0;i<world.Tiles.Count;i++)
                {
                    if(volcanic.UpliftRaw[i]<=0)continue;
                    if(world.Tiles[i].ElevationRaw>world.SeaLevelRaw)upliftLand++;else upliftSea++;
                }
            }
            Assert.Equal(mode==SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic,volcanic is not null);
            Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Source.CoastalRunoffRaw);
            Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
            Assert.Equal(4_000_000L,surface.GameplayRiverCutoffRaw);
            Assert.Equal(8_000_000L,surface.GameplayTributaryCutoffRaw);
            Assert.Equal(16_000_000L,surface.GameplayMouthCutoffRaw);
            Assert.Equal(land.Length,latLand.Sum());Assert.Equal(mountainCount,latMountain.Sum());
            Assert.Equal(land.Length,frozen.Length+temperate.Length);
            Assert.True(largest<=mountainCount);
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_AUDIT panel={panel} seed={seed} mode={mode} land={land.Length} mountains={mountainCount} components={components} components_ge10={substantial} largest={largest} lat_land={string.Join(",",latLand)} lat_mountains={string.Join(",",latMountain)} frozen_land={frozen.Length} frozen_mountains={frozen.Count(mountains.Contains)} h50={H(land,0.5)} h90={H(land,0.9)} h99={H(land,0.99)} hmax={H(land,1)} relief50={R(land,0.5)} relief90={R(land,0.9)} relief99={R(land,0.99)} frozen_h90={H(frozen,0.9)} unfrozen_h90={H(temperate,0.9)} frozen_relief90={R(frozen,0.9)} unfrozen_relief90={R(temperate,0.9)} crossing50={Q(crossings,0.5)} crossing90={Q(crossings,0.9)} crossing99={Q(crossings,0.99)} crossing_max={Q(crossings,1)} uplift_land={upliftLand} uplift_sea={upliftSea} rivers={surface.GameplayRivers.Count} runoff={surface.Source.TotalLiquidRunoffRaw} lakes={surface.Geometry.Lakes.Count} prepare_ms={ms}"));
        }
    }
}

public sealed class SuefMultiSeedGeographyHoldoutTests
{
    public static IEnumerable<object[]> Seeds()=>SuefMultiSeedGeographyAuditTests.HoldoutSeeds.Select(s=>new object[]{s});
    [Theory]
    [MemberData(nameof(Seeds))]
    public void IndependentPanel(ulong seed)=>SuefMultiSeedGeographyAuditTests.Compare(seed,"holdout");
}
