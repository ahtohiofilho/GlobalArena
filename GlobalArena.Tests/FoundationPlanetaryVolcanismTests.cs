using System.Globalization;
using System.Text;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationPlanetaryVolcanismTests
{
    private readonly ITestOutputHelper _output;
    public FoundationPlanetaryVolcanismTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void SeedStableSphericalChainsHaveBoundedIndependentGeologicalProperties()
    {
        var counts=new HashSet<int>();
        foreach(ulong seed in Enumerable.Range(0,64).Select(i=>20261012UL+(ulong)i))
        {
            var a=FoundationPlanetaryVolcanism.Generate(seed);
            var b=FoundationPlanetaryVolcanism.Generate(seed);
            Assert.Equal(a.Foci.ToArray(),b.Foci.ToArray());
            Assert.False(a.Foci.SequenceEqual(FoundationPlanetaryVolcanism.Generate(seed+1UL).Foci));
            counts.Add(a.Foci.Count);
            Assert.InRange(a.Foci.Count,27,144);
            Assert.Equal(a.Foci.Count,a.Foci.Select(f=>(f.Origin,f.Chain,f.Ordinal)).Distinct().Count());
            Assert.Equal(3,a.Foci.Select(f=>f.Origin).Distinct().Count());
            foreach(var f in a.Foci)
            {
                long squared=(long)f.X*f.X+(long)f.Y*f.Y+(long)f.Z*f.Z;
                Assert.InRange(squared,999_996L*999_996L,1_000_004L*1_000_004L);
                Assert.InRange(f.AgeMicro,0,1_000_000);
                Assert.InRange(f.RadiusMicro,1,100_000);
                Assert.InRange(f.PeakUpliftRaw,1,900_000);
                Assert.InRange(f.HeatMicro,1,1_000_000);
                Assert.InRange(f.SubsidenceRaw,15_000,80_000);
            }
            foreach(var chain in a.Foci.Where(f=>f.Origin==FoundationVolcanicOrigin.Hotspot).GroupBy(f=>f.Chain))
            {
                var rows=chain.OrderBy(f=>f.Ordinal).ToArray();
                Assert.InRange(rows.Length,3,7);
                Assert.All(rows.Zip(rows.Skip(1)),p=>Assert.True(p.First.AgeMicro<p.Second.AgeMicro));
                Assert.True(rows[0].HeatMicro>rows[^1].HeatMicro);
            }
        }
        Assert.True(counts.Count>10);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void ActualFineWorldComposesVolcanismBeforeClimateAndHydrology(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        var geometry=new DeterministicWorldGenerator().Generate(new WorldGenerationRequest(
            new WorldSeed(seed),WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var original=WorldGenerationV2PhysicalComposition.Generate(geometry,seed);
        Assert.Null(original.Volcanism);
        var world=SuefFineTerrainCandidate.Generate(topology,seed,35,true);
        var volcanism=Assert.IsType<FoundationVolcanicProjection>(world.Volcanism);
        var final=world.Tiles.Select(t=>t.ElevationRaw).ToArray();
        Assert.Equal(volcanism.Compose(original.Elevation).ToArray(),final);
        Assert.Equal(original.Moisture.ToArray(),world.Tiles.Select(t=>t.MoistureRaw).ToArray());
        Assert.Equal(ExperimentalIceTemperatureComposer.Generate(geometry,final,original.Moisture).ToArray(),
            world.Tiles.Select(t=>t.TemperatureRaw).ToArray());
        var repeated=volcanism.Field.Project(geometry);
        Assert.Equal(volcanism.UpliftRaw.ToArray(),repeated.UpliftRaw.ToArray());
        Assert.Equal(volcanism.DepressionRaw.ToArray(),repeated.DepressionRaw.ToArray());
        Assert.Equal(volcanism.GeothermalMicro.ToArray(),repeated.GeothermalMicro.ToArray());
        Assert.Equal(final.Order().ElementAt((int)Math.Floor(final.Length*0.65)),world.SeaLevelRaw);
        Assert.All(final,h=>Assert.InRange(h,-1_000_000L,1_000_000L));
        Assert.All(volcanism.GeothermalMicro,h=>Assert.InRange(h,0,1_000_000));
        Assert.Contains(volcanism.UpliftRaw,h=>h>0);
        Assert.Contains(volcanism.DepressionRaw,h=>h>0);
        Assert.Contains(Enumerable.Range(0,final.Length),i=>volcanism.UpliftRaw[i]==0 && volcanism.GeothermalMicro[i]>0);
        Assert.Contains(Enumerable.Range(0,final.Length),i=>volcanism.UpliftRaw[i]>0 && final[i]>world.SeaLevelRaw);
        Assert.Contains(Enumerable.Range(0,final.Length),i=>volcanism.UpliftRaw[i]>0 && final[i]<=world.SeaLevelRaw);
        var drainage=SuefEdgeDrainageCandidate.Generate(world);
        Assert.Same(world,drainage.World);
        Assert.True(drainage.TotalLiquidRunoffRaw>0);
        Assert.Equal(drainage.TotalLiquidRunoffRaw,drainage.CoastalRunoffRaw);
        var surface=SuefRetentionIntegratedCandidate.Generate(drainage,new SuefRetentionProjectionProfile(500_000,50_000),500_000L);
        var identity=SuefPhysicalGeographySignature.Compute(surface);
        Assert.Equal(SuefPhysicalGeographySignature.VolcanicFormatVersion,identity.FormatVersion);
        SuefPhysicalGeographySignature.RequireExact(identity,surface);
        var prepared=SuefPreparedWorldGeography.Prepare(surface,new GoldbergParameters(8,0));
        var natural=prepared.NaturalEnergy;
        Assert.Same(natural,prepared.NaturalEnergy);
        Assert.Equal(final.Length,natural.Tiles.Count);
        for(int i=0;i<final.Length;i++)
        {
            var site=natural.At(world.Tiles[i].Id);
            Assert.InRange(site.SolarMicro,0,1_000_000);
            Assert.InRange(site.WindMicro,0,1_000_000);
            if(surface.SurfaceAt(world.Tiles[i].Id.FineStrategicCellId)==FoundationFineSurfaceKind.Land)
                Assert.Equal(volcanism.GeothermalMicro[i],site.GeothermalMicro!.Value);
            else
            {
                Assert.Equal(0,site.SolarMicro);Assert.Equal(0,site.WindMicro);
                Assert.Equal(0,site.GeothermalMicro!.Value);
            }
        }
        Assert.True(natural.Tiles.Select(s=>s.SolarMicro).Distinct().Count()>100);
        Assert.True(natural.Tiles.Select(s=>s.WindMicro).Distinct().Count()>100);
        Assert.NotEmpty(natural.Rivers);
        var byEdge=surface.Edges.ToDictionary(r=>r.Residual.Edge);
        foreach(var river in natural.Rivers)
        {
            var source=byEdge[river.Edge];
            Assert.True(source.IsRiver);
            Assert.Equal(source.Residual.FlowRaw,river.FlowRaw);
            Assert.True(river.HeadRaw>0);
            Assert.InRange(river.PotentialMicro,1,1_000_000);
            Assert.Equal(river,natural.RiverAt(new PhysicalTacticalEdgeId(topology.Parameters,river.Edge))!.Value);
        }
        int emerged=Enumerable.Range(0,final.Length).Count(i=>original.Elevation[i]<=original.SeaLevel && final[i]>world.SeaLevelRaw && volcanism.UpliftRaw[i]>0);
        int submerged=Enumerable.Range(0,final.Length).Count(i=>volcanism.UpliftRaw[i]>0 && final[i]<=world.SeaLevelRaw);
        _output.WriteLine($"WORLDGEN_VOLCANIC seed={seed} tiles={final.Length} foci={volcanism.Field.Foci.Count} emerged_uplift_tiles={emerged} submerged_uplift_tiles={submerged} uplift_max={volcanism.UpliftRaw.Max()} geothermal_max={volcanism.GeothermalMicro.Max()} sea_before={original.SeaLevel} sea_after={world.SeaLevelRaw}");
        var output=Environment.GetEnvironmentVariable("GA_VOLCANIC_REVIEW_DIR");
        if(!string.IsNullOrWhiteSpace(output))
        {
            Directory.CreateDirectory(output);
            RenderReview(Path.Combine(output,$"volcanic-{seed}.svg"),geometry,original,world,surface,volcanism);
        }
    }

    [Theory]
    [InlineData(SuefCandidateSaveFile.VolcanicRecipeVersion)]
    [InlineData(SuefCandidateSaveFile.NaturalGenerationRecipeVersion)]
    public void VolcanicSaveRecipeReconstructsTheAcceptedWorldAndKeepsPriorRecipe(uint version)
    {
        var recipe=new SuefCandidateRecipe(20261013UL,48,2,version);
        var historical=recipe with {Version=SuefCandidateSaveFile.ElectricalRecipeVersion};
        Assert.False(historical.Compose().World.VolcanicGeography);
        Assert.True(recipe.Compose().World.VolcanicGeography);
        Assert.Equal(version==SuefCandidateSaveFile.NaturalGenerationRecipeVersion,recipe.Compose().Rules.Electrical!.NaturalGeneration);
        var game=SuefCandidateGame.Start(recipe);
        Assert.NotNull(game.Game.Geography.Surface.Source.World.Volcanism);
        var player=game.Game.Player;
        var worker=Assert.Single(player.Snapshot().Workers);
        var foreign=Assert.Single(game.Game.Session.Current.Workers.Workers,w=>w.Owner!=player.Owner);
        Assert.Null(player.ElectricalSite(foreign.Id));
        var local=Assert.IsType<SuefPlayerElectricalSite>(player.ElectricalSite(worker.Worker));
        Assert.Equal(game.Game.Geography.NaturalEnergy.At(worker.Tile),local.Natural);
        Assert.All(local.KnownRivers,r=>Assert.True(game.Game.Session.IsKnownConstructionSite(
            player.Owner,new PhysicalTacticalEdgeId(worker.Tile.FineGoldbergParameters,r.Edge),worker.Tile)));
        var accepted=player.AdvanceWithReceipt().Publication;
        if(version==SuefCandidateSaveFile.NaturalGenerationRecipeVersion)
        {
            // Use the actual atlas river and both physical banks to verify
            // global uniqueness, independent of the generator's owner/node.
            var atlas=game.Game.Geography.NaturalEnergy;
            var river=atlas.Rivers.First();
            var topology=game.Game.Geography.Surface.Source.World.PhysicalTopology;
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,river.Edge);
            var banks=topology.Edges[checked((int)river.Edge.Value-1)].IncidentCellIds;
            var node=new PhysicalTacticalTileId(topology.Parameters,banks[0]);
            var other=new PhysicalTacticalTileId(topology.Parameters,banks[1]);
            var refs=Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1_000_000UL,1_000_000UL));
            var fleet=new FoundationGeneratorFleet(topology.Parameters,refs).Reserve(player.Owner,node,FoundationGeneratorFamily.Hydro,1UL,edge);
            var plant=fleet.Projects.Single();
            Assert.Equal((ulong)river.PotentialMicro,SuefNaturalGeneration.Available(fleet,plant,atlas));
            Assert.Throws<ArgumentException>(()=>fleet.Reserve(foreign.Owner,other,FoundationGeneratorFamily.Hydro,1UL,edge));
            Assert.Throws<ArgumentException>(()=>fleet.Reserve(player.Owner,node,FoundationGeneratorFamily.Solar,1UL,edge));
            Assert.Equal(0,SuefNaturalGeneration.Factor(FoundationGeneratorFamily.Hydro,node,null,atlas));
        }
        var folder=Path.Combine(Path.GetTempPath(),"ga-volcanic-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path=Path.Combine(folder,"volcanic.gasuef");
            game.Save(path);
            var restored=SuefCandidateGame.Load(path);
            Assert.Equal(recipe,restored.Recipe);
            Assert.Equal(game.Game.Geography.Sha256Hex,restored.Game.Geography.Sha256Hex);
            Assert.Equal(accepted.Hash,restored.Game.Session.LatestAccepted!.Hash);
            Assert.Equal(game.Game.Geography.NaturalEnergy.Tiles.ToArray(),restored.Game.Geography.NaturalEnergy.Tiles.ToArray());
            Assert.Equal(game.Game.Geography.NaturalEnergy.Rivers.ToArray(),restored.Game.Geography.NaturalEnergy.Rivers.ToArray());
            Assert.Equal(game.Game.Geography.Surface.Source.World.Volcanism!.Field.Foci.ToArray(),
                restored.Game.Geography.Surface.Source.World.Volcanism!.Field.Foci.ToArray());
        }
        finally {Directory.Delete(folder,true);}
    }

    // QA-only visualization of the actual fine cells. All panels use the same
    // equirectangular coordinates; point sampling is not the game renderer.
    private static void RenderReview(string path,StrategicSphericalGeometry geometry,
        WorldGenerationV2PhysicalComposition original,SuefFineTerrainCandidate world,
        SuefRetentionIntegratedCandidate surface,FoundationVolcanicProjection volcanic)
    {
        const int width=900,height=450;
        var svg=new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"900\" height=\"1440\" viewBox=\"0 0 900 1440\">");
        svg.Append("<rect width=\"900\" height=\"1440\" fill=\"#101820\"/><g font-family=\"sans-serif\" font-size=\"18\" fill=\"#ffffff\">");
        string[] titles={"Original relief / sea level","Volcanic relief / final land and water","Geothermal potential (dark = low; yellow = high)"};
        for(int panel=0;panel<3;panel++)
        {
            int top=panel*480+28;
            svg.Append($"<text x=\"12\" y=\"{top-8}\">Seed {world.Seed} | {titles[panel]}</text>");
            svg.Append($"<rect x=\"0\" y=\"{top}\" width=\"900\" height=\"450\" fill=\"#152b43\"/>");
            var colors=new Dictionary<string,StringBuilder>();
            for(int i=0;i<geometry.Cells.Count;i++)
            {
                var center=geometry.Cells[i].Center;
                int x=(int)Math.Clamp((Math.Atan2(center.Y,center.X)+Math.PI)/(2*Math.PI)*width,0,width-1);
                int y=top+(int)Math.Clamp((0.5-Math.Asin(Math.Clamp(center.Z,-1.0,1.0))/Math.PI)*height,0,height-1);
                long h=panel==0?original.Elevation[i]-original.SeaLevel:world.Tiles[i].ElevationRaw-world.SeaLevelRaw;
                bool land=panel==0?h>0:surface.SurfaceAt(world.Tiles[i].Id.FineStrategicCellId)==FoundationFineSurfaceKind.Land;
                string color;
                if(panel==2)
                {
                    int heat=volcanic.GeothermalMicro[i]/100_000;
                    color=heat switch {0=>land?"#303d35":"#152b43",<=2=>"#673345",<=4=>"#a04543",<=6=>"#d66a35",<=8=>"#f9a23e",_=>"#fff18a"};
                }
                else color=!land?"#24537b":h switch {<100_000=>"#507f54",<250_000=>"#81a062",<400_000=>"#b8a06c",<600_000=>"#a47b5a",_=>"#e3dbce"};
                if(!colors.TryGetValue(color,out var data))colors[color]=data=new StringBuilder();
                data.Append(CultureInfo.InvariantCulture,$"M{x} {y}h4v4h-4z");
            }
            foreach(var row in colors)
                svg.Append($"<path fill=\"{row.Key}\" d=\"{row.Value}\"/>");
            if(panel==1)
            {
                foreach(var focus in volcanic.Field.Foci)
                {
                    double longitude=Math.Atan2(focus.Y,focus.X);
                    int x=(int)((longitude+Math.PI)/(2*Math.PI)*width);
                    int y=top+(int)((0.5-Math.Asin(Math.Clamp(focus.Z/1_000_000.0,-1.0,1.0))/Math.PI)*height);
                    string stroke=focus.Origin switch {FoundationVolcanicOrigin.Belt=>"#ff795c",FoundationVolcanicOrigin.Hotspot=>"#ffdf6f",_=>"#ffffff"};
                    svg.Append($"<circle cx=\"{x}\" cy=\"{y}\" r=\"4\" fill=\"none\" stroke=\"{stroke}\" stroke-width=\"1.2\"/>");
                }
            }
        }
        svg.Append("</g></svg>");
        File.WriteAllText(path,svg.ToString());
    }
}
