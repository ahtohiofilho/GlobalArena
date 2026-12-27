using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Measurement only. No new temperature, snow, production, or hydrology
// rules. Preserve the predeclared multi-seed panel and distinguish the
// reported G96 witness from the lower-cost G48 screening population.
public sealed class SuefClimateEnvelopeAuditTests
{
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
    public void ScreeningPanel(ulong seed)=>Measure(seed,48,"screen");

    [Theory]
    [InlineData(1618033UL)]
    [InlineData(555555555UL)]
    public void ActualResolutionWitness(ulong seed)=>Measure(seed,96,"witness");

    private sealed class Bucket
    {
        internal int Land,Partial,Full,DryFull,Water,Ice;
        internal double LandArea,SnowArea,FullArea,WaterArea,IceArea,CultivableArea,ThermalCultivableArea;
        internal void AddLand(double area,int snow,long moisture,int cultivable,int thermal)
        {
            Land++;LandArea+=area;
            SnowArea+=area*snow/1_000_000d;
            if(snow==1_000_000)
            {
                Full++;FullArea+=area;
                if(moisture<=200_000)DryFull++;
            }
            else if(snow>0)Partial++;
            CultivableArea+=area*cultivable/1_000_000d;
            ThermalCultivableArea+=area*cultivable/1_000_000d*thermal/1_000_000d;
        }
        internal void AddWater(double area,bool ice)
        {
            Water++;WaterArea+=area;
            if(ice){Ice++;IceArea+=area;}
        }
        internal string Report()=>FormattableString.Invariant(
            $"land={Land} partial={Partial} full={Full} dry_full={DryFull} water={Water} ice={Ice} land_area={LandArea:F6} snow_eq_area={SnowArea:F6} full_area={FullArea:F6} water_area={WaterArea:F6} ice_area={IceArea:F6} cultivable_area={CultivableArea:F6} thermal_cultivable_eq={ThermalCultivableArea:F6}");
    }

    private static void Measure(ulong seed,int physical,string panel)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var geography=world.Geography;var areas=world.ConservedLakes!.ProductiveArea;
        var total=new Bucket();
        var lat=Enumerable.Range(0,6).Select(_=>new Bucket()).ToArray();
        var heights=Enumerable.Range(0,5).Select(_=>new Bucket()).ToArray();
        var cross=new Bucket[6,5];
        for(int i=0;i<6;i++)for(int j=0;j<5;j++)cross[i,j]=new Bucket();
        var landHeights=new List<long>();
        int saturatedCold=0;
        foreach(var t in geography.Tiles)
        {
            int i=checked((int)t.Cell.Value-1);
            var p=world.Geometry.Cells[i].Center;
            double latitude=Math.Asin(Math.Clamp(p.Z,-1d,1d))*180d/Math.PI;
            int band=Math.Clamp((int)(Math.Abs(latitude)/15d),0,5);
            double area=world.GeometricTerrain[i].HorizontalArea;
            Assert.True(double.IsFinite(area)&&area>0d);
            Assert.InRange(t.TemperatureRaw,-1_000_000L,1_000_000L);
            var surface=world.SurfaceAt(t.Cell);
            if(surface!=FoundationFineSurfaceKind.Land)
            {
                bool ice=surface==FoundationFineSurfaceKind.FirmSeaIce;
                total.AddWater(area,ice);lat[band].AddWater(area,ice);
                continue;
            }
            long height=t.ElevationRaw-geography.SeaLevelRaw;
            int h=height<500_000?0:height<1_000_000?1:height<2_000_000?2:height<4_000_000?3:4;
            int snow=FoundationLandClimateResponse.SnowCoverageMicro(t.TemperatureRaw);
            int thermal=FoundationLandClimateResponse.AgricultureFactorMicro(t.TemperatureRaw);
            long moisture=world.EffectiveMoistureAt(t.Cell);
            int cultivable=areas[i].CultivableMicro;
            Assert.Equal(1_000_000,snow+thermal);
            Assert.InRange(cultivable,0,1_000_000);
            total.AddLand(area,snow,moisture,cultivable,thermal);
            lat[band].AddLand(area,snow,moisture,cultivable,thermal);
            heights[h].AddLand(area,snow,moisture,cultivable,thermal);
            cross[band,h].AddLand(area,snow,moisture,cultivable,thermal);
            landHeights.Add(height);
            if(t.TemperatureRaw==-1_000_000L)saturatedCold++;
        }
        Assert.Equal(geography.Tiles.Count,total.Land+total.Water);
        Assert.Equal(total.Land,lat.Sum(b=>b.Land));
        Assert.Equal(total.Land,heights.Sum(b=>b.Land));
        Assert.Equal(total.Water,lat.Sum(b=>b.Water));
        Assert.NotEmpty(landHeights);
        landHeights.Sort();
        long Q(int percent)=>landHeights[(landHeights.Count-1)*percent/100];
        string key=$"panel={panel} seed={seed} physical={physical}";
        Console.WriteLine($"GA_CLIMATE22_TOTAL {key} {total.Report()} h50={Q(50)} h90={Q(90)} h99={Q(99)} hmax={Q(100)} saturated_cold_land={saturatedCold} sea_raw={geography.SeaLevelRaw} hash={world.Sha256Hex}");
        for(int i=0;i<6;i++)
            Console.WriteLine($"GA_CLIMATE22_LAT {key} band={i} {lat[i].Report()}");
        for(int j=0;j<5;j++)
            Console.WriteLine($"GA_CLIMATE22_HEIGHT {key} band={j} {heights[j].Report()}");
        for(int i=0;i<6;i++)for(int j=0;j<5;j++)
            if(cross[i,j].Land>0)
                Console.WriteLine($"GA_CLIMATE22_CROSS {key} lat={i} height={j} {cross[i,j].Report()}");
    }
}
