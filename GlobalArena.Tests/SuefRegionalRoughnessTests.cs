using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefRegionalRoughnessTests
{
    [Theory]
    [InlineData(0,10,20,-1,0)]
    [InlineData(0,10,20,5,125000)]
    [InlineData(0,10,20,10,500000)]
    [InlineData(0,10,20,15,875000)]
    [InlineData(0,10,20,20,1000000)]
    [InlineData(0,0,10,5,750000)]
    [InlineData(0,10,10,5,250000)]
    [InlineData(10,10,10,10,0)]
    [InlineData(10,10,10,11,1000000)]
    public void WetTriangleFractionUsesLinearSurface(long a,long b,long c,long stage,int expected)
    {
        Assert.Equal(expected,SuefGeometricProductiveArea.WetAreaMicro(a,b,c,stage));
        Assert.Equal(expected,SuefGeometricProductiveArea.WetAreaMicro(c,a,b,stage));
    }

    [Theory]
    [InlineData(0,10,20,0,0)]
    [InlineData(0,10,20,5,125000)]
    [InlineData(0,10,20,10,500000)]
    [InlineData(0,10,20,15,875000)]
    [InlineData(0,10,20,20,1000000)]
    [InlineData(0,0,10,5,750000)]
    [InlineData(10,10,10,10,0)]
    [InlineData(10,10,10,11,1000000)]
    public void CandidateLakePolygonFollowsThePhysicalStage(long a,long b,long c,long level,int expected)
    {
        var polygon=SuefLakeWetFaceGeometry.Clip(a,b,c,level);
        Assert.Equal((decimal)expected,SuefLakeWetFaceGeometry.AreaFraction(polygon)*1_000_000m);
        Assert.All(polygon,p=>{
            Assert.InRange(p.U,0m,1m);
            Assert.InRange(p.V,0m,1m);
            Assert.InRange(p.U+p.V,0m,1m);
            Assert.True((decimal)a+(b-a)*p.U+(c-a)*p.V<=level);
        });
        if(expected==0)Assert.Empty(polygon);
        else Assert.InRange(polygon.Count,3,4);
    }

    [Fact]
    public void GeometricLakeAreaAndStorageFollowSameTriangle()
    {
        var face=new SuefLakeFaceHypsometry.Face(0,100,200,1_000_000);
        Assert.Equal(125_000L,face.AreaAt(50));
        Assert.Equal(2L,face.StorageAt(50));
        Assert.Equal(16L,face.StorageAt(100));
        Assert.Equal(52L,face.StorageAt(150));
        Assert.Equal(100L,face.StorageAt(200));
        Assert.Equal(200L,face.StorageAt(300));
        var flat=new SuefLakeFaceHypsometry.Face(50,50,50,1_000_000);
        Assert.Equal(0L,flat.AreaAt(50));
        Assert.Equal(10L,flat.StorageAt(60));
        for(int level=0;level<300;level++)
        {
            Assert.True(face.AreaAt(level+1)>=face.AreaAt(level));
            Assert.True(face.StorageAt(level+1)>=face.StorageAt(level));
        }
        var tiles=new[]{new SuefLakeFaceHypsometry.TileFaces(new StrategicCellId(1),1000,new[]{face})};
        var below=SuefLakeFaceHypsometry.Solve(500,200,tiles);
        Assert.Equal(100L,below.LevelSumRaw);
        Assert.Equal(500L,below.LossRaw);
        Assert.Equal(0L,below.OutletRaw);
        var spill=SuefLakeFaceHypsometry.Solve(1500,200,tiles);
        Assert.Equal(200L,spill.LevelSumRaw);
        Assert.Equal(1000L,spill.LossRaw);
        Assert.Equal(500L,spill.OutletRaw);
        var empty=SuefLakeFaceHypsometry.Solve(0,200,tiles);
        Assert.Equal(0L,empty.LevelSumRaw);
        Assert.Equal(0L,empty.StorageSumRaw);
    }

    [Fact]
    public void LakeConnectivityRequiresPositiveWetPassageAndMeasuresStageSplits()
    {
        // Opposing slopes: only a point in common at 50.
        Assert.False(SuefLakeStageConnectivity.WetOverlap(50,0,100,100,0));
        Assert.True(SuefLakeStageConnectivity.WetOverlap(51,0,100,100,0));
        Assert.True(SuefLakeStageConnectivity.WetOverlap(51,100,0,0,100));
        Assert.False(SuefLakeStageConnectivity.WetOverlap(50,0,100,100,100));
        Assert.False(SuefLakeStageConnectivity.WetOverlap(100,100,100,100,100));
        Assert.True(SuefLakeStageConnectivity.WetOverlap(101,100,100,100,100));

        var faces=new[]{new SuefLakeFaceHypsometry.Face(0,100,100,500_000),
            new SuefLakeFaceHypsometry.Face(0,100,100,500_000)};
        var passages=new[]{new SuefLakeStageConnectivity.Passage(0,1,100,100,100,100)};
        Assert.Equal(new[]{true,true},SuefLakeStageConnectivity.Reachable(faces,passages,new[]{0},150).ToArray());
        Assert.Equal(new[]{true,false},SuefLakeStageConnectivity.Reachable(faces,passages,new[]{0},100).ToArray());
        Assert.Equal(new[]{false,false},SuefLakeStageConnectivity.Reachable(faces,passages,new[]{0},0).ToArray());
        var full=SuefLakeStageConnectivity.Measure(faces,passages,150,150);
        Assert.Equal(1,full.Components);
        Assert.Equal(0,full.SplitSpillComponents);
        var low=SuefLakeStageConnectivity.Measure(faces,passages,150,50);
        Assert.Equal(2,low.Components);
        Assert.Equal(1,low.SplitSpillComponents);
        Assert.Equal(250_000L,low.AreaMicro);
        Assert.Equal(125_000L,low.SecondaryAreaMicro);
        Assert.Equal(low.StorageRaw/2,low.SecondaryStorageRaw);
        Assert.Equal(2,SuefLakeStageConnectivity.Measure(faces,passages,150,100).Components);
        Assert.Equal(1,SuefLakeStageConnectivity.Measure(faces,passages,150,101).Components);
        var empty=SuefLakeStageConnectivity.Measure(faces,passages,150,0);
        Assert.Equal(0,empty.Components);
        Assert.Equal(0L,empty.AreaMicro);
        var alreadySeparate=SuefLakeStageConnectivity.Measure(faces,Array.Empty<SuefLakeStageConnectivity.Passage>(),150,50);
        Assert.Equal(2,alreadySeparate.Components);
        Assert.Equal(0,alreadySeparate.SplitSpillComponents);
        Assert.Equal(0L,alreadySeparate.SecondaryAreaMicro);
    }

    [Fact]
    public void AllMorphologiesKeepIdentityForNeutralGainAndUseSeededContinuousGain()
    {
        const ulong seed=104729;
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var gain=SuefRegionalMaturityLab.CreateRoughnessGain(seed);
        var replay=SuefRegionalMaturityLab.CreateRoughnessGain(seed);
        var gains=geometry.Cells.Select(c=>gain(c.Center)).ToArray();
        Assert.All(gains,g=>Assert.InRange(g,0.25d,4d));
        Assert.Equal(gains,geometry.Cells.Select(c=>replay(c.Center)).ToArray());
        Assert.Contains(gains,g=>g!=1d);
        Assert.Contains(gains,g=>g==1d);
        foreach(var model in Enum.GetValues<SuefPlanetMorphologyLab.Model>())
        {
            var parent=SuefPlanetMorphologyLab.CreateSampler(seed,model);
            var neutral=SuefRegionalMaturityLab.CreateRoughnessSampler(seed,model,enabled:false);
            var candidate=SuefRegionalMaturityLab.CreateRoughnessSampler(seed,model);
            int changed=0;
            foreach(var cell in geometry.Cells)
            {
                var p=cell.Center;
                double a=parent(p),b=candidate(p);
                Assert.Equal(a,neutral(p));
                Assert.True(double.IsFinite(b));
                if(gain(p)==1d)Assert.Equal(a,b);
                if(a!=b)changed++;
            }
            Assert.True(changed>0);
            Console.WriteLine(FormattableString.Invariant($"GA_ROUGHNESS_FIELD model={model} seed={seed} gain_min={gains.Min():F6} gain_max={gains.Max():F6} changed={changed}"));
        }
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(314159UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void ComparePreparedRegionalReliefOnMatchedWorlds(ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var ordinary=SuefPreparedFaultWorld.Prepare(SuefNewGame.PrepareMorphologyAudit(config.World,model),true,calibration);
        long baseMs=clock.ElapsedMilliseconds;clock.Restart();
        var varied=SuefPreparedFaultWorld.Prepare(SuefNewGame.PrepareMorphologyAudit(config.World,model,regionalRoughness:true),true,calibration);
        long variedMs=clock.ElapsedMilliseconds;
        Assert.NotEqual(ordinary.Sha256Hex,varied.Sha256Hex);
        Assert.Equal(ordinary.Topology.Parameters,varied.Topology.Parameters);
        var gain=SuefRegionalMaturityLab.CreateRoughnessGain(seed);
        foreach(var (world,label,ms) in new[]{(ordinary,"control",baseMs),(varied,"regional",variedMs)})
        {
            Assert.Equal(world.Geography.Balance.InputRaw,world.Retention.Balance.InputRaw);
            Assert.Equal(world.Retention.Balance.InputRaw,world.Retention.Balance.CoastalRaw+world.Retention.Balance.LossRaw);
            Assert.Equal(world.Geography.Graph.Nodes.Count,world.Geography.Drainage.ReachedNodes);
            var land=world.GeometricTerrain.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
            Assert.NotEmpty(land);
            double area=land.Sum(t=>t.HorizontalArea);
            double Q(IEnumerable<double> values,double q)
            {
                var sorted=values.OrderBy(x=>x).ToArray();
                return sorted[(int)Math.Floor((sorted.Length-1)*q)];
            }
            double h(SuefGeometricTerrain.TileReading t)=>(world.Relief.Center(t.Cell)-world.Geography.SeaLevelRaw)/1_000_000d;
            int largestFlat=0;
            var flat=land.Where(t=>t.MaximumAngleDegrees<=10d).Select(t=>t.Cell).ToHashSet();
            while(flat.Count>0)
            {
                var first=flat.First();flat.Remove(first);
                var queue=new Queue<StrategicCellId>();queue.Enqueue(first);
                int n=0;
                while(queue.TryDequeue(out var at))
                {
                    n++;
                    foreach(var next in world.Topology.Cells[checked((int)at.Value-1)].AdjacentCellIds)
                        if(flat.Remove(next))queue.Enqueue(next);
                }
                largestFlat=Math.Max(largestFlat,n);
            }
            var production=SuefTierPrimaryProductionLab.Read(world,config.Rules.Production);
            var gains=land.Select(t=>gain(world.Geometry.GetCell(t.Cell).Center)).ToArray();
            Console.WriteLine(FormattableString.Invariant($"GA_ROUGHNESS_WORLD seed={seed} model={model} arm={label} land={land.Length} ocean={world.Geography.Ocean.Count} rivers={world.Rivers.Rivers.Count} runoff={world.Retention.Balance.InputRaw} loss={world.Retention.Balance.LossRaw} gain_min={gains.Min():F4} gain_max={gains.Max():F4} height50={Q(land.Select(h),.5):F4} height95={Q(land.Select(h),.95):F4} height_max={land.Max(h):F4} angle_max={land.Max(t=>t.MaximumAngleDegrees):F4} steep30={land.Count(t=>t.MaximumAngleDegrees>30)} steep45={land.Count(t=>t.MaximumAngleDegrees>45)} steep60={land.Count(t=>t.MaximumAngleDegrees>60)} mean_gradient90={Q(land.Select(t=>t.MeanGradient),.9):F4} rock_pct={100*land.Sum(t=>t.HorizontalArea*t.RockFraction)/area:F4} slope_loss_pct={100*land.Sum(t=>t.HorizontalArea*t.SlopeLossFraction)/area:F4} flat_largest={largestFlat} crops={production.Sum(t=>(decimal)t.Crops.Aggregate(0UL,(s,q)=>s+q))} wood={production.Sum(t=>(decimal)t.Wood)} stone={production.Sum(t=>(decimal)t.Stone)} prepare_ms={ms}"));
            _=new SuefPreparedFaultConsumers(world,config.Rules,100_000,allowVerifiedTierHydrology:true);
            AuditRetainedArea(world,label,seed,model);
            AuditGeometricBalance(world,label,seed,model,config.Rules);
            if(seed==104729UL&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
                AuditReportedFrozenShore(world,label);
        }
        int flips=ordinary.Topology.Cells.Count(c=>ordinary.SurfaceAt(c.Id)!=varied.SurfaceAt(c.Id));
        Console.WriteLine($"GA_ROUGHNESS_COMPARE seed={seed} model={model} surface_changed={flips} cells={ordinary.Topology.Cells.Count}");
    }

    private static void AuditGeometricBalance(SuefPreparedFaultWorld world,string arm,ulong seed,SuefPlanetMorphologyLab.Model model,SuefNewGameRules rules)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var comparison=SuefLakeFaceHypsometry.Compare(world);
        var previous=world.Retention.Balance;
        var candidate=comparison.Candidate;
        Assert.True(comparison.GeometricBasins>0);
        Assert.Equal(previous.InputRaw,candidate.InputRaw);
        Assert.Equal(candidate.InputRaw,candidate.LossRaw+candidate.CoastalRaw);
        Assert.Equal(previous.Flows.Count,candidate.Flows.Count);
        Assert.Equal(previous.Basins.Count,candidate.Basins.Count);
        var prior=previous.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        var spill=world.Geography.Basins.Basins.ToDictionary(b=>b.Id,b=>b.LevelSumRaw);
        foreach(var row in candidate.Basins)
        {
            var b=row.Balance;
            Assert.True(b.LevelSumRaw<=spill[row.Basin]);
            Assert.Equal(b.SupplyRaw,b.LossRaw+b.OutletRaw);
            Assert.InRange(b.LossRaw,0,b.PotentialLossRaw);
            Assert.True(b.AreaMicro>=0&&b.StorageSumRaw>=0);
            if(b.OutletRaw>0)Assert.Equal(spill[row.Basin],b.LevelSumRaw);
        }
        Console.WriteLine($"GA_LAKE_HYPSOMETRY seed={seed} model={model} arm={arm} basins={comparison.GeometricBasins} fringe_faces={comparison.FringeFaces} fringe_cells={comparison.FringeCells} old_area={comparison.PriorAreaMicro} geometric_area_at_old={comparison.GeometricAreaAtOldLevelsMicro} old_storage={comparison.PriorStorage} geometric_storage_at_old={comparison.GeometricStorageAtOldLevels} old_potential_loss={comparison.PriorPotentialLossRaw} geometric_potential_loss_at_old={comparison.GeometricPotentialLossAtOldLevelsRaw} changed_levels={candidate.Basins.Count(b=>b.Balance.LevelSumRaw!=prior[b.Basin].LevelSumRaw)} changed_outlets={candidate.Basins.Count(b=>b.Balance.OutletRaw!=prior[b.Basin].OutletRaw)} loss_old={previous.LossRaw} loss_candidate={candidate.LossRaw} coast_old={previous.CoastalRaw} coast_candidate={candidate.CoastalRaw} replay_ms={clock.ElapsedMilliseconds}");
        AuditExpandedSupport(world,comparison,arm,seed,model,rules);
        var consumers=comparison.Consumers;
        Assert.Equal(comparison.Connectivity.Sum(r=>r.AtCandidate.AreaMicro),consumers.CandidateAreaMicro);
        Assert.Equal(consumers.CandidateAreaMicro,consumers.SharedAreaMicro+consumers.SupportOnlyAreaMicro);
        Assert.InRange(consumers.OmittedWetlandCells,0,consumers.ModeledWetlandCells);
        Assert.InRange(consumers.SurfaceChanged,0,consumers.TerrainChanged);
        Assert.True(consumers.OmittedWetlandAreaMicro>=0&&consumers.ProjectionOnlyAreaMicro>=0);
        Console.WriteLine($"GA_LAKE_CONSUMER_REPLAY seed={seed} model={model} arm={arm} terrain_changed={consumers.TerrainChanged} surface_changed={consumers.SurfaceChanged} moisture_changed={consumers.MoistureChanged} incident_flow_changed={consumers.FlowChanged} rivers_added={consumers.RiversAdded} rivers_removed={consumers.RiversRemoved} river_flow_changed={consumers.RiverFlowChanged} modeled_wetlands={consumers.ModeledWetlandCells} omitted_wetlands={consumers.OmittedWetlandCells} omitted_wetland_area={consumers.OmittedWetlandAreaMicro} candidate_area={consumers.CandidateAreaMicro} shared_area={consumers.SharedAreaMicro} support_only_area={consumers.SupportOnlyAreaMicro} projection_only_area={consumers.ProjectionOnlyAreaMicro} other_owner_faces={consumers.OtherOwnerFaces} lake_tiles={consumers.LakeTiles} fringe_faces={consumers.FringeFaces} consumers_ms={consumers.ReplayMilliseconds}");
        var connectivity=comparison.Connectivity;
        Assert.Equal(comparison.GeometricBasins,connectivity.Count);
        Assert.Equal(comparison.GeometricAreaAtOldLevelsMicro,connectivity.Sum(r=>r.AtOld.AreaMicro));
        Assert.Equal(comparison.GeometricStorageAtOldLevels,connectivity.Sum(r=>r.AtOld.StorageRaw));
        var solved=candidate.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        foreach(var r in connectivity)
        {
            Assert.Equal(0,r.AtSpill.SplitSpillComponents);
            Assert.Equal(r.CandidateLevel,solved[r.Basin].LevelSumRaw);
            Assert.Equal(solved[r.Basin].AreaMicro,r.AtCandidate.AreaMicro);
            Assert.Equal(solved[r.Basin].StorageSumRaw,r.AtCandidate.StorageRaw);
            Assert.InRange(r.AtCandidate.SecondaryAreaMicro,0L,r.AtCandidate.AreaMicro);
            Assert.InRange(r.AtCandidate.SecondaryStorageRaw,0L,r.AtCandidate.StorageRaw);
            Assert.True(r.AtCandidate.AreaMicro<=r.AtSpill.AreaMicro);
            Assert.True(r.AtCandidate.StorageRaw<=r.AtSpill.StorageRaw);
            if(r.CandidateLevel==r.Spill)Assert.Equal(r.AtSpill,r.AtCandidate);
            if(r.AtSpill.Components>1||r.AtOld.SplitSpillComponents>0||r.AtCandidate.SplitSpillComponents>0||r.OldLevel!=r.CandidateLevel)
                Console.WriteLine($"GA_LAKE_STAGE_BASIN seed={seed} model={model} arm={arm} basin={r.Basin} spill={r.Spill} old={r.OldLevel} candidate={r.CandidateLevel} components_spill={r.AtSpill.Components} components_old={r.AtOld.Components} components_candidate={r.AtCandidate.Components} splits_old={r.AtOld.SplitSpillComponents} splits_candidate={r.AtCandidate.SplitSpillComponents} secondary_old={r.AtOld.SecondaryAreaMicro} secondary_candidate={r.AtCandidate.SecondaryAreaMicro} secondary_storage={r.AtCandidate.SecondaryStorageRaw}");
        }
        Console.WriteLine($"GA_LAKE_STAGE_CONNECTIVITY seed={seed} model={model} arm={arm} basins={connectivity.Count} multi_at_spill={connectivity.Count(r=>r.AtSpill.Components>1)} below_spill={connectivity.Count(r=>r.CandidateLevel<r.Spill)} split_old={connectivity.Count(r=>r.AtOld.SplitSpillComponents>0)} split_candidate={connectivity.Count(r=>r.AtCandidate.SplitSpillComponents>0)} area_candidate={connectivity.Sum(r=>r.AtCandidate.AreaMicro)} secondary_area_candidate={connectivity.Sum(r=>r.AtCandidate.SecondaryAreaMicro)} secondary_storage_candidate={connectivity.Sum(r=>r.AtCandidate.SecondaryStorageRaw)} comparison_ms={clock.ElapsedMilliseconds}");
        if(seed==104729UL&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
        {
            var basin=world.Retention.Retained.Single(r=>r.Cell==new StrategicCellId(20822)).Basin;
            var before=prior[basin];var after=candidate.Basins.Single(b=>b.Basin==basin).Balance;
            Console.WriteLine($"GA_LAKE_HYPSOMETRY_TARGET arm={arm} basin={basin} stage_old={before.LevelSumRaw} stage_candidate={after.LevelSumRaw} area_old={before.AreaMicro} area_candidate={after.AreaMicro} storage_old={before.StorageSumRaw} storage_candidate={after.StorageSumRaw} loss_old={before.LossRaw} loss_candidate={after.LossRaw}");
        }
    }

    private static void AuditExpandedSupport(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison baseline,
        string arm,ulong seed,SuefPlanetMorphologyLab.Model model,SuefNewGameRules rules)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var priorDigest=world.Sha256Hex;
        var prepared=world.PrepareConservedLakes();
        long preparationMs=clock.ElapsedMilliseconds;
        var lakes=prepared.ConservedLakes!;
        var expanded=lakes.Balance;
        var references=rules.Production;
        AuditIntegratedPreparation(world,prepared,rules,arm,seed,model,preparationMs);
        Assert.Equal(priorDigest,world.Sha256Hex);
        var support=expanded.Support;
        Assert.Equal(baseline.GeometricBasins,expanded.GeometricBasins);
        Assert.Equal(baseline.Candidate.InputRaw,expanded.Candidate.InputRaw);
        Assert.Equal(expanded.Candidate.InputRaw,expanded.Candidate.LossRaw+expanded.Candidate.CoastalRaw);
        Assert.True(expanded.GeometricAreaAtOldLevelsMicro>=baseline.GeometricAreaAtOldLevelsMicro);
        Assert.True(expanded.GeometricStorageAtOldLevels>=baseline.GeometricStorageAtOldLevels);
        Assert.Equal(expanded.Connectivity.Sum(r=>r.AtCandidate.AreaMicro),support.WetFaces.Values.Sum(r=>r.AreaMicro));
        Assert.Equal(expanded.Connectivity.Sum(r=>r.AtCandidate.StorageRaw),support.WetFaces.Values.Sum(r=>r.StorageSumRaw));
        Assert.Equal(expanded.Connectivity.Sum(r=>r.AtCandidate.WetFaces),support.WetFaces.Count);
        Assert.InRange(support.AddedWetFaces,0,support.AddedFaces);
        Assert.InRange(support.AddedAreaMicro,0L,expanded.Consumers.CandidateAreaMicro);
        var stages=expanded.Candidate.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        foreach(var row in support.WetFaces)
        {
            Assert.False(world.Geography.Ocean.Contains(row.Key.Cell));
            Assert.Equal(stages[row.Value.Basin].LevelSumRaw,row.Value.LevelSumRaw);
        }
        foreach(var row in expanded.Candidate.Basins)
        {
            var b=row.Balance;
            Assert.Equal(b.SupplyRaw,b.LossRaw+b.OutletRaw);
            Assert.InRange(b.LossRaw,0,b.PotentialLossRaw);
        }
        AuditCandidateProduction(world,expanded,references,arm,seed,model);
        AuditWetFaceGeometry(world,expanded,arm,seed,model);
        AuditLakeHydraulicReplay(world,expanded,arm,seed,model);
        var old=baseline.Candidate.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        Console.WriteLine($"GA_LAKE_SUPPORT_EXPANSION seed={seed} model={model} arm={arm} added_faces={support.AddedFaces} added_wet_faces={support.AddedWetFaces} added_area={support.AddedAreaMicro} added_storage={support.AddedStorageRaw} wet_faces={support.WetFaces.Count} area_old_support={baseline.Consumers.CandidateAreaMicro} area_expanded={expanded.Consumers.CandidateAreaMicro} omitted_before={baseline.Consumers.OmittedWetlandAreaMicro} omitted_after={expanded.Consumers.OmittedWetlandAreaMicro} support_only={expanded.Consumers.SupportOnlyAreaMicro} projection_only={expanded.Consumers.ProjectionOnlyAreaMicro} other_owner={expanded.Consumers.OtherOwnerFaces} split_basins={expanded.Connectivity.Count(r=>r.AtCandidate.SplitSpillComponents>0)} multi_spill={expanded.Connectivity.Count(r=>r.AtSpill.Components>1)} changed_levels={expanded.Candidate.Basins.Count(b=>b.Balance.LevelSumRaw!=old[b.Basin].LevelSumRaw)} loss_before={baseline.Candidate.LossRaw} loss_after={expanded.Candidate.LossRaw} replay_ms={clock.ElapsedMilliseconds}");
    }

    private static void AuditIntegratedPreparation(SuefPreparedFaultWorld prior,SuefPreparedFaultWorld prepared,
        SuefNewGameRules rules,string arm,ulong seed,SuefPlanetMorphologyLab.Model model,long preparationMs)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var lakes=prepared.ConservedLakes!;
        Assert.Null(prior.ConservedLakes);
        Assert.Equal(SuefPreparedFaultWorld.FormatVersion,prior.PhysicalFormatVersion);
        Assert.Equal(SuefPreparedFaultWorld.ConservedLakeFormatVersion,prepared.PhysicalFormatVersion);
        Assert.NotEqual(prior.Sha256Hex,prepared.Sha256Hex);
        Assert.Same(prior.Donor,prepared.Donor);
        Assert.Same(prior.Relief,prepared.Relief);
        Assert.Same(prior.Geography,prepared.Geography);
        Assert.Same(prior.SlopeLossMicro,prepared.SlopeLossMicro);
        Assert.Same(lakes.Balance.Consumers.Retention,prepared.Retention);
        Assert.Same(lakes.Balance.Consumers.Rivers,prepared.Rivers);
        Assert.Same(lakes.Balance.Consumers.Soil,prepared.Soil);
        Assert.Equal(prepared.Retention.Balance.InputRaw,prepared.Retention.Balance.LossRaw+prepared.Retention.Balance.CoastalRaw);
        foreach(var id in prepared.Geography.Ocean)
        {
            Assert.Equal(prior.Soil[checked((int)id.Value-1)],prepared.Soil[checked((int)id.Value-1)]);
            Assert.Same(prior.WaterGeometry.Tiles[id],prepared.WaterGeometry.Tiles[id]);
        }
        var composed=new SuefConservedLakeConsumers(prepared,rules,100_000);
        Assert.Same(prepared,composed.World);
        Assert.Equal(SuefRecomposedGeographyBinding.FromPrepared(prepared),composed.Binding);
        Assert.NotEqual(SuefRecomposedGeographyBinding.FromPrepared(prior),composed.Binding);
        Assert.Throws<InvalidOperationException>(()=>prepared.PrepareConservedLakes());
        Assert.Throws<InvalidOperationException>(()=>new SuefPreparedFaultConsumers(prepared,rules,100_000,true));
        var expected=SuefTierPrimaryProductionLab.ReadCandidate(prior,rules.Production,lakes.Balance,lakes.ProductiveArea);
        for(int i=0;i<expected.Count;i++)
        {
            Assert.Equal(expected[i].Crops.ToArray(),composed.Production[i].Crops.ToArray());
            Assert.Equal(expected[i].Wood,composed.Production[i].Wood);
            Assert.Equal(expected[i].Stone,composed.Production[i].Stone);
        }
        var eligible=composed.Navigation.Reaches.Where(r=>r.WholeEdgeCompatible).Select(r=>r.Link).ToHashSet();
        Assert.All(composed.Aquatic.Reaches.Values,r=>Assert.Contains(r.Geometry!.Value.Link,eligible));
        Assert.All(composed.Aquatic.WaterBorders,e=>Assert.True(prepared.WaterGeometry.Borders[e].DirectPassage));
        // One repeated alternate preparation on the identical immutable
        // input checks deterministic versioned digest, not a second planet.
        if(seed==104729UL&&arm=="control")
        {
            var repeat=prior.PrepareConservedLakes();
            Assert.Equal(prepared.Sha256Hex,repeat.Sha256Hex);
            Assert.Equal(composed.Binding,SuefRecomposedGeographyBinding.FromPrepared(repeat));
        }
        Console.WriteLine($"GA_LAKE_INTEGRATED_PREPARATION seed={seed} model={model} arm={arm} format={prepared.PhysicalFormatVersion} digest={prepared.Sha256Hex} wet_faces={lakes.WetGeometry.Faces.Count} ground_quotes={composed.Ground.Quotes.Count} unresolved_coasts={composed.Ground.UnresolvedCoasts.Count} aquatic_reaches={composed.Aquatic.Reaches.Count} unsupported={composed.Aquatic.Unsupported.Count} water_borders={composed.Aquatic.WaterBorders.Count} prepare_ms={preparationMs} consumers_ms={clock.ElapsedMilliseconds}");
    }

    [Fact]
    public void CandidateRiverClippingKeepsOnlyExposedIntervals()
    {
        Assert.Null(SuefLakeRiverReview.Wet(0,-1));
        Assert.Null(SuefLakeRiverReview.Wet(0,0));
        Assert.Equal(new SuefLakeRiverReview.Interval(0m,1m),SuefLakeRiverReview.Wet(0,10)!.Value);
        Assert.Equal(new SuefLakeRiverReview.Interval(.5m,1m),SuefLakeRiverReview.Wet(-10,10)!.Value);
        Assert.Equal(new SuefLakeRiverReview.Interval(0m,.5m),SuefLakeRiverReview.Wet(10,-10)!.Value);
        Assert.Equal(new[]{new SuefLakeRiverReview.Interval(0m,.25m),new SuefLakeRiverReview.Interval(.75m,1m)},
            SuefLakeRiverReview.Exposed(new[]{new SuefLakeRiverReview.Interval(.5m,.75m),new SuefLakeRiverReview.Interval(.25m,.625m)}).ToArray());
        Assert.Empty(SuefLakeRiverReview.Exposed(new[]{new SuefLakeRiverReview.Interval(0m,1m)}));
    }

    [Fact]
    public void CandidateRiverRegimesSeparateWaterBodiesAndPreserveFlowOrientation()
    {
        var lake=new SuefLakeRiverReview.WaterBody(false,7,100);
        var ocean=new SuefLakeRiverReview.WaterBody(true,null,0);
        var wet=new[]{
            new SuefLakeRiverReview.WetSpan(new(.25m,.625m),lake),
            new SuefLakeRiverReview.WetSpan(new(.5m,.75m),ocean),
            new SuefLakeRiverReview.WetSpan(new(.25m,.5m),lake)};
        var spans=SuefLakeRiverRegimes.Partition(wet,true);
        Assert.Equal(new[]{
            new SuefLakeRiverRegimes.Span(0m,.25m,SuefLakeRiverRegimes.Domain.River,null),
            new SuefLakeRiverRegimes.Span(.25m,.5m,SuefLakeRiverRegimes.Domain.Lake,lake),
            new SuefLakeRiverRegimes.Span(.5m,.625m,SuefLakeRiverRegimes.Domain.UnresolvedWater,null),
            new SuefLakeRiverRegimes.Span(.625m,.75m,SuefLakeRiverRegimes.Domain.Ocean,ocean),
            new SuefLakeRiverRegimes.Span(.75m,1m,SuefLakeRiverRegimes.Domain.River,null)},spans.ToArray());
        Assert.Equal(spans.Reverse().Select(p=>p with {Start=1m-p.End,End=1m-p.Start}).ToArray(),
            SuefLakeRiverRegimes.Partition(wet,false).ToArray());
        Assert.Equal(SuefLakeRiverRegimes.Domain.River,Assert.Single(
            SuefLakeRiverRegimes.Partition(Array.Empty<SuefLakeRiverReview.WetSpan>(),true)).Regime);
        Assert.Equal(SuefLakeRiverRegimes.Domain.Lake,Assert.Single(
            SuefLakeRiverRegimes.Partition(new[]{new SuefLakeRiverReview.WetSpan(new(0m,1m),lake)},false)).Regime);
    }

    [Fact]
    public void LiquidLakeFaceConnectivityRequiresPositiveCutsAndAdmittedFaces()
    {
        var cuts=new[]{
            new SuefLakeFaceNetwork.Cut(0,1,5L,false),
            new SuefLakeFaceNetwork.Cut(1,2,7L,true),
            new SuefLakeFaceNetwork.Cut(2,3,0L,false),
            new SuefLakeFaceNetwork.Cut(3,4,9L,true),
            new SuefLakeFaceNetwork.Cut(4,5,4L,false)};
        Assert.Equal(new[]{0,0,0,3,-1,5},SuefLakeFaceNetwork.ComponentsOf(6,cuts,
            new[]{true,true,true,true,false,true}));
        Assert.Equal(new[]{0,-1,2,3,-1,5},SuefLakeFaceNetwork.ComponentsOf(6,cuts,
            new[]{true,false,true,true,false,true}));
        Assert.Equal(new[]{0,0,0,3,3,3},SuefLakeFaceNetwork.ComponentsOf(6,cuts.Reverse(),
            new[]{true,true,true,true,true,true}));
    }

    private static void AuditLakeHydraulicReplay(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var replay=SuefLakeHydraulicReplay.Read(world,candidate);
        var reaches=candidate.Consumers.Rivers.Rivers.ToDictionary(r=>r.Flow.Link);
        var visual=SuefLakeRiverReview.Read(world,candidate);
        var graphForReview=world.Geography.Graph;
        Assert.Equal(visual.Reaches.Count,visual.Reaches.Select(r=>r.Edge).Distinct().Count());
        Assert.Equal(visual.Continuations,visual.Reaches.Count(r=>r.Continuation is not null));
        Assert.Equal(visual.EntirelyWet,visual.Reaches.Count(r=>r.Exposed.Count==0));
        Assert.Equal(visual.Partial,visual.Reaches.Count(r=>r.Exposed.Count>0&&
            !(r.Exposed.Count==1&&r.Exposed[0].Start==0m&&r.Exposed[0].End==1m)));
        foreach(var row in visual.Reaches)
        {
            var flow=reaches[row.Link].Flow;
            Assert.Equal(flow.Raw,row.FlowRaw);
            Assert.Equal(flow.From,graphForReview.CornerNodes![(graphForReview.Nodes[flow.From].Vertex,row.Bank)]);
            Assert.Equal(flow.To,graphForReview.CornerNodes![(graphForReview.Nodes[flow.To].Vertex,row.Bank)]);
            decimal end=0m;
            foreach(var interval in row.Exposed)
            {
                Assert.InRange(interval.Start,end,1m);
                Assert.InRange(interval.End,interval.Start,1m);
                Assert.True(interval.End>interval.Start);
                end=interval.End;
            }
            if(row.Continuation is { } terminal)
            {
                Assert.Contains(terminal,replay.Terminals);
                Assert.True(terminal.Approach.RequiresContinuation);
            }
        }
        var regimes=SuefLakeRiverRegimes.Read(world,candidate);
        var visualByLink=visual.Reaches.ToDictionary(r=>r.Link);
        var regimeByLink=regimes.Reaches.ToDictionary(r=>r.Link);
        Assert.Equal(visual.Reaches.Count,regimes.Reaches.Count);
        Assert.Equal(visual.EntirelyWet,regimes.Reaches.Count(r=>r.RiverFraction==0m));
        Assert.Equal(visual.Partial,regimes.Reaches.Count(r=>r.RiverFraction>0m&&r.RiverFraction<1m));
        Assert.Equal(visual.UnsupportedBanks,regimes.UnsupportedBanks);
        Assert.Equal(visual.ParallelEdges,regimes.ParallelEdges);
        int entries=0,exits=0,noSample=0,wetSamples=0;
        foreach(var row in regimes.Reaches)
        {
            var source=visualByLink[row.Link];var flow=reaches[row.Link].Flow;
            Assert.Equal(flow.Raw,row.RoutedFlowRaw);
            Assert.Equal(replay.Rivers[row.Link].LengthMicro,row.BankLengthMicro);
            Assert.Equal(source.Continuation,row.RadialApproach);
            Assert.Equal(source.Exposed.Sum(p=>p.End-p.Start),row.RiverFraction);
            var edge=world.Topology.Edges[checked((int)source.Edge.Value-1)];
            bool forward=graphForReview.Nodes[flow.From].Vertex==edge.IncidentVertexIds[0];
            var samples=replay.Sections is { } sec&&sec.Reaches.TryGetValue(row.Link,out var section)?
                section.Samples:Array.Empty<SuefRiverTransverseGeometry.Sample>();
            decimal end=0m;
            bool? priorRiver=null;
            foreach(var segment in row.Segments)
            {
                var span=segment.Span;
                Assert.Equal(end,span.Start);Assert.True(span.End>span.Start);end=span.End;
                bool river=span.Regime==SuefLakeRiverRegimes.Domain.River;
                if(priorRiver==true&&!river)entries++;
                if(priorRiver==false&&river)exits++;
                priorRiver=river;
                Assert.Equal(row.BankLengthMicro*(span.End-span.Start),segment.LengthMicro);
                if(!river)
                {
                    Assert.Empty(segment.Samples);Assert.Null(segment.LimitingSample);
                    if(span.Regime==SuefLakeRiverRegimes.Domain.Lake)
                        Assert.True(span.Body.HasValue&&!span.Body.Value.Ocean&&span.Body.Value.Basin.HasValue);
                    else if(span.Regime==SuefLakeRiverRegimes.Domain.Ocean)
                        Assert.True(span.Body.HasValue&&span.Body.Value.Ocean);
                    else Assert.Null(span.Body);
                    continue;
                }
                Assert.Null(span.Body);
                var expected=samples.Where(p=>{
                    decimal f=forward?p.Index/4m:1m-p.Index/4m;
                    return f>span.Start&&f<span.End;
                }).OrderBy(p=>forward?p.Index:-p.Index).ToArray();
                Assert.Equal(expected,segment.Samples.ToArray());
                if(expected.Length==0){noSample++;Assert.Null(segment.LimitingSample);}
            }
            Assert.Equal(1m,end);
            wetSamples+=samples.Count-row.Segments.Sum(p=>p.Samples.Count);
        }
        foreach(var j in regimes.Junctions)
        {
            Assert.Equal(j.Node,reaches[j.UpstreamLink].Flow.To);
            Assert.Equal(j.Node,reaches[j.DownstreamLink].Flow.From);
            Assert.Equal(regimeByLink[j.UpstreamLink].Segments[^1].Span.Regime,j.Incoming);
            Assert.Equal(regimeByLink[j.DownstreamLink].Segments[0].Span.Regime,j.Outgoing);
        }
        var wetGeometry=SuefLakeWetFaceGeometry.Read(world,candidate);
        var navigation=SuefLakeNavigationDomain.Read(world,candidate,regimes,wetGeometry);
        AuditLakeFaceNetwork(world,candidate,wetGeometry,navigation,arm,seed,model);
        AuditNominalWaterProjection(world,candidate,wetGeometry,arm,seed,model);
        Assert.Equal(regimes.Reaches.Count,navigation.Reaches.Count);
        var calibration=world.CalibratedAquatic;
        foreach(var row in navigation.Reaches)
        {
            var source=regimeByLink[row.Link];
            Assert.Equal(source.Segments.Count,row.Spans.Count);
            if(source.RiverFraction!=1m)
            {
                Assert.False(row.WholeEdgeCompatible);
                Assert.Null(row.WholeEdgeReferenceCargo);
            }
            for(int i=0;i<row.Spans.Count;i++)
            {
                var span=row.Spans[i];var segment=source.Segments[i];
                Assert.Equal(segment.Span,span.Span);
                if(span.Span.Regime!=SuefLakeRiverRegimes.Domain.River)
                    Assert.Equal(SuefLakeNavigationDomain.Status.WaterDomain,span.State);
                if(span.State==SuefLakeNavigationDomain.Status.RiverReference)
                {
                    Assert.NotNull(calibration);
                    Assert.NotNull(segment.LimitingSample);
                    Assert.Equal(segment.LimitingSample!.Value.Section.EffectiveWidthPico,span.WidthPico);
                    Assert.Equal((ulong?)SuefAquaticWidthCapacity.ForPreciseSection(
                        segment.LimitingSample.Value.Section,calibration!.CargoPerGaWidth),span.ReferenceCargo);
                    Assert.True(span.ReferenceCargo>0UL);
                }
                else
                {
                    Assert.Null(span.WidthPico);
                    Assert.Null(span.ReferenceCargo);
                }
            }
            if(row.WholeEdgeCompatible)
            {
                Assert.Equal(1m,source.RiverFraction);
                Assert.Equal(Assert.Single(row.Spans).ReferenceCargo,row.WholeEdgeReferenceCargo);
            }
        }
        foreach(var cut in navigation.LakeCuts)
        {
            if(cut.ReferenceCargo is { } cargo)
            {
                Assert.True(cut.Open);
                Assert.True(cargo>0UL);
                Assert.Equal(cut.Contact.Cut.EffectiveWidthPico,cut.WidthPico);
                Assert.Equal(SuefAquaticWidthCapacity.ForPreciseSection(cut.Contact.Cut,
                    calibration!.CargoPerGaWidth),cargo);
            }
            if(!cut.Open)Assert.Null(cut.ReferenceCargo);
        }
        Console.WriteLine($"GA_LAKE_NAVIGATION_DOMAIN seed={seed} model={model} arm={arm} whole_edge={navigation.Reaches.Count(r=>r.WholeEdgeCompatible)} mixed_edges={regimes.Reaches.Count(r=>r.RiverFraction>0m&&r.RiverFraction<1m)} entirely_water={regimes.Reaches.Count(r=>r.RiverFraction==0m)} river_references={navigation.Reaches.Sum(r=>r.Spans.Count(s=>s.State==SuefLakeNavigationDomain.Status.RiverReference))} uncalibrated={navigation.Reaches.Sum(r=>r.Spans.Count(s=>s.State==SuefLakeNavigationDomain.Status.Uncalibrated))} frozen_river_spans={navigation.Reaches.Sum(r=>r.Spans.Count(s=>s.State==SuefLakeNavigationDomain.Status.Frozen))} outside_approach={navigation.Reaches.Sum(r=>r.Spans.Count(s=>s.State==SuefLakeNavigationDomain.Status.OutsideApproach))} lake_cuts={navigation.LakeCuts.Count} open_references={navigation.LakeCuts.Count(c=>c.ReferenceCargo.HasValue)} nominal_land_contacts={navigation.LakeCuts.Count(c=>!c.NominalWaterPair&&c.ReferenceCargo.HasValue)}");
        Console.WriteLine($"GA_LAKE_RIVER_REGIMES seed={seed} model={model} arm={arm} reaches={regimes.Reaches.Count} entries={entries} exits={exits} junction_transitions={regimes.Junctions.Count(j=>j.Incoming!=j.Outgoing)} lake_spans={regimes.Reaches.Sum(r=>r.Segments.Count(s=>s.Span.Regime==SuefLakeRiverRegimes.Domain.Lake))} ocean_spans={regimes.Reaches.Sum(r=>r.Segments.Count(s=>s.Span.Regime==SuefLakeRiverRegimes.Domain.Ocean))} ambiguous_spans={regimes.Reaches.Sum(r=>r.Segments.Count(s=>s.Span.Regime==SuefLakeRiverRegimes.Domain.UnresolvedWater))} samples_excluded={wetSamples} river_spans_without_sample={noSample} radial_approaches={regimes.Reaches.Count(r=>r.RadialApproach is not null)}");
        Console.WriteLine($"GA_LAKE_RIVER_REVIEW seed={seed} model={model} arm={arm} reaches={visual.Reaches.Count} partial={visual.Partial} entirely_wet={visual.EntirelyWet} continuations={visual.Continuations} unsupported_banks={visual.UnsupportedBanks} parallel_edges={visual.ParallelEdges}");
        var stages=candidate.Candidate.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var wet=candidate.Support.WetFaces;
        Assert.Equal(reaches.Count,replay.Rivers.Count);
        foreach(var p in replay.Rivers)
        {
            Assert.Equal(reaches[p.Key].Flow.Raw,p.Value.FlowRaw);
            Assert.Equal(reaches[p.Key].Edge!.Value,p.Value.Edge);
            if(world.RiverGeometry.TryGetValue(p.Key,out var old)&&old.FlowRaw==p.Value.FlowRaw)
                Assert.Equal(old,p.Value);
        }
        if(replay.Sections is { } sections)
        {
            Assert.Equal(reaches.Count,sections.Reaches.Count+sections.UnsupportedLinks.Count);
            Assert.All(sections.Reaches,p=>Assert.Equal(reaches[p.Key].Flow.Raw,p.Value.FlowRaw));
        }
        Assert.Equal(replay.Terminals.Count,replay.Terminals.Select(t=>t.Link).Distinct().Count());
        foreach(var terminal in replay.Terminals)
        {
            var flow=reaches[terminal.Link].Flow;
            Assert.Equal(world.Geography.Graph.Nodes[flow.To].Vertex,terminal.Vertex);
            Assert.Equal(flow.To,world.Geography.Graph.CornerNodes![(terminal.Vertex,terminal.Receiver)]);
            Assert.True(terminal.Approach.HasPositiveWater);
            Assert.InRange(terminal.Approach.ShoreFraction!.Value,0m,1m);
            Assert.Equal(world.Geography.Ocean.Contains(terminal.Receiver),terminal.Ocean);
            if(terminal.Ocean)
                Assert.Equal(2L*world.Geography.SeaLevelRaw,terminal.LevelSumRaw);
            else
                Assert.Contains(stages.Values,h=>h==terminal.LevelSumRaw);
            if(terminal.NominalLand)
            {
                Assert.False(terminal.Ocean);
                Assert.Contains(wet,p=>p.Key.Cell==terminal.Receiver&&p.Value.LevelSumRaw==terminal.LevelSumRaw);
            }
        }
        foreach(var contact in replay.InlandBankContacts)
        {
            Assert.InRange(contact.FirstWetFraction,0m,1m);
            Assert.False(world.Geography.Ocean.Contains(contact.Bank));
            var flow=reaches[contact.Link].Flow;
            var graph=world.Geography.Graph;
            Assert.Equal(flow.From,graph.CornerNodes![(graph.Nodes[flow.From].Vertex,contact.Bank)]);
            Assert.Equal(flow.To,graph.CornerNodes![(graph.Nodes[flow.To].Vertex,contact.Bank)]);
            Assert.Contains(wet,p=>p.Key.Cell==contact.Bank&&p.Key.Edge==contact.Edge&&p.Value.Basin==contact.Basin);
        }
        Console.WriteLine($"GA_LAKE_HYDRAULIC_REPLAY seed={seed} model={model} arm={arm} rivers={replay.Rivers.Count} sections={replay.Sections?.Reaches.Count??0} unsupported={replay.Sections?.UnsupportedLinks.Count??0} terminals={replay.Terminals.Count} ocean={replay.Terminals.Count(t=>t.Ocean)} lake={replay.Terminals.Count(t=>!t.Ocean)} land_receivers={replay.Terminals.Count(t=>t.NominalLand)} continued={replay.Terminals.Count(t=>t.Approach.RequiresContinuation)} missing={replay.MissingReceiver} ambiguous={replay.AmbiguousReceiver} dry={replay.NoPositiveWater} inland_bank_contacts={replay.InlandBankContacts.Count} replay_ms={clock.ElapsedMilliseconds}");
    }

    private static void AuditNominalWaterProjection(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,SuefLakeWetFaceGeometry.Reading wet,
        string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var projected=SuefGeometricWater.ReadCandidateNominal(world,candidate,wet);
        var modeled=candidate.Connectivity.Select(b=>b.Basin).ToHashSet();
        var owners=candidate.Consumers.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)&&
            modeled.Contains(r.Basin)).ToDictionary(r=>r.Cell,r=>r.Basin);
        var support=candidate.Support.WetFaces;
        var certificates=wet.Contacts.ToDictionary(c=>(c.Edge,c.Quarter));
        var stages=candidate.Candidate.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var transit=new SuefInteriorWaterTransit(projected,world.CalibratedAquatic!.CargoPerGaWidth);
        int reused=0,nominal=0,zeroFaces=0,comparisons=0,passages=0,changedBorders=0;
        var direct=projected.Borders.Values.Where(b=>b.DirectPassage&&b.Wet.EffectiveWidthPico>0)
            .SelectMany(b=>new[]{(Cell:b.First,Border:b),(Cell:b.Second,Border:b)}).ToLookup(p=>p.Cell,p=>p.Border);
        foreach(var tile in projected.Tiles.Values)
        {
            var surface=SuefTerrainClassifier.Surface(candidate.Consumers.Soil[checked((int)tile.Cell.Value-1)].Terrain);
            Assert.NotEqual(FoundationFineSurfaceKind.Land,surface);
            if(world.WaterGeometry.Tiles.TryGetValue(tile.Cell,out var prior)&&ReferenceEquals(prior,tile))reused++;
            if(world.Geography.Ocean.Contains(tile.Cell))Assert.Same(world.WaterGeometry.Tiles[tile.Cell],tile);
            if(!owners.TryGetValue(tile.Cell,out int basin))continue;
            nominal++;Assert.Equal(stages[basin],tile.LevelSumRaw);
            Assert.Equal(world.Topology.Cells[checked((int)tile.Cell.Value-1)].IncidentEdgeIds.Count*4,tile.Faces.Count);
            Assert.Equal(tile.Faces.Count,tile.Seams.Count);
            foreach(var f in tile.Faces)
            {
                var key=new SuefRetainedLakeFringe.LakeFace(tile.Cell,f.Edge,f.Quarter);
                if(wet.Faces.TryGetValue(key,out var face)&&support[key].Basin==basin&&(!tile.Open||!face.Frozen))
                    Assert.Equal(face.Outer,f.Outer);
                else {Assert.Equal(0L,f.Outer.EffectiveWidthPico);zeroFaces++;}
            }
            var borders=direct[tile.Cell].OrderBy(b=>b.Edge.Value).ToArray();
            StrategicCellId Other(SuefGeometricWater.Border b)=>b.First==tile.Cell?b.Second:b.First;
            for(int i=0;i<borders.Length;i++)for(int j=i+1;j<borders.Length;j++)
            {
                var a=borders[i];var b=borders[j];
                bool reachable=transit.CanPass(Other(a),tile.Cell,Other(b));
                Assert.Equal(reachable,transit.CanPass(Other(b),tile.Cell,Other(a)));
                comparisons++;if(reachable)passages++;
                // Local max flow uses only the same masked cuts, with
                // no global all-pairs route computation.
                var quote=transit.Quote(Other(a),tile.Cell,Other(b));
                Assert.Equal(reachable,quote is not null);
                if(quote is { } q)
                {
                    Assert.InRange(q.Geometry.WidthQuanta,1L,Math.Min(a.Wet.EffectiveWidthPico!.Value,b.Wet.EffectiveWidthPico!.Value));
                    Assert.Equal(q.Geometry.WidthQuanta,q.Geometry.Channels.Sum(c=>c.WidthQuanta));
                }
            }
        }
        foreach(var border in projected.Borders.Values)
        {
            if(world.Geography.Ocean.Contains(border.First)&&world.Geography.Ocean.Contains(border.Second))
                Assert.Same(world.WaterGeometry.Borders[border.Edge],border);
            if(!owners.ContainsKey(border.First)&&!owners.ContainsKey(border.Second))continue;
            if(!world.WaterGeometry.Borders.TryGetValue(border.Edge,out var prior)||prior.Wet!=border.Wet||
                prior.DirectPassage!=border.DirectPassage)changedBorders++;
            for(int q=0;q<4;q++)
            {
                if(owners.TryGetValue(border.First,out int a)&&owners.TryGetValue(border.Second,out int b)&&a==b&&
                    certificates.TryGetValue((border.Edge,q),out var c)&&
                    support[new(border.First,border.Edge,q)].Basin==a&&
                    (!projected.Tiles[border.First].Open||!wet.Faces[new(border.First,border.Edge,q)].Frozen)&&
                    (!projected.Tiles[border.Second].Open||!wet.Faces[new(border.Second,border.Edge,q)].Frozen))
                    Assert.Equal(c.Cut,border.Quarters[q]);
                else Assert.Equal(0L,border.Quarters[q].EffectiveWidthPico);
            }
        }
        Console.WriteLine($"GA_LAKE_NOMINAL_WATER seed={seed} model={model} arm={arm} nominal_tiles={nominal} reused_tiles={reused} excluded_faces={zeroFaces} changed_borders={changedBorders} local_pairs={comparisons} connected_pairs={passages} projection_ms={clock.ElapsedMilliseconds}");
    }

    private static void AuditLakeFaceNetwork(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,SuefLakeWetFaceGeometry.Reading geometry,
        SuefLakeNavigationDomain.Reading navigation,string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var graph=SuefLakeFaceNetwork.Read(world,candidate,geometry,navigation);
        var wet=candidate.Support.WetFaces;
        Assert.Equal(geometry.Faces.Count,graph.Faces.Count);
        Assert.Equal(graph.Faces.Count,graph.ComponentIds.Count);
        Assert.Equal(graph.Faces.Count-graph.FrozenFaces,graph.Components.Sum(c=>c.Faces));
        Assert.Equal(graph.Cuts.Count,graph.Cuts.Select(c=>(c.First,c.Second)).Distinct().Count());
        Assert.Equal(graph.Components.Count,graph.ComponentIds.Where(i=>i>=0).Distinct().Count());
        var components=graph.Components.ToDictionary(c=>c.Id);
        var faceIndex=graph.Faces.Select((k,i)=>(k,i)).ToDictionary(p=>p.k,p=>p.i);
        for(int i=0;i<graph.Faces.Count;i++)
        {
            var key=graph.Faces[i];var root=graph.ComponentIds[i];
            if(geometry.Faces[key].Frozen)Assert.Equal(-1,root);
            else
            {
                Assert.InRange(root,0,i);
                Assert.Equal(root,graph.ComponentIds[root]);
                Assert.Equal(wet[key].Basin,components[root].Basin);
            }
        }
        foreach(var cut in graph.Cuts)
        {
            Assert.True(cut.WidthPico>0);
            var first=graph.Faces[cut.First];var second=graph.Faces[cut.Second];
            Assert.Equal(wet[first].Basin,wet[second].Basin);
            Assert.Equal(wet[first].LevelSumRaw,wet[second].LevelSumRaw);
            Assert.Equal(graph.ComponentIds[cut.First],graph.ComponentIds[cut.Second]);
            Assert.False(geometry.Faces[first].Frozen);Assert.False(geometry.Faces[second].Frozen);
            if(cut.Border)
            {
                Assert.NotEqual(first.Cell,second.Cell);
                Assert.Equal(first.Edge,second.Edge);Assert.Equal(first.Quarter,second.Quarter);
            }
            else Assert.Equal(first.Cell,second.Cell);
        }
        var positive=navigation.LakeCuts.Where(c=>c.ReferenceCargo.HasValue).ToArray();
        Assert.Equal(positive.Length,graph.Cuts.Count(c=>c.Border));
        Assert.Equal(positive.Length,graph.Borders.Sum(b=>b.Quarters));
        Assert.Equal(positive.Sum(c=>c.WidthPico!.Value),graph.Borders.Sum(b=>b.WidthPico));
        var borderCuts=positive.ToLookup(c=>c.Contact.Edge);
        foreach(var border in graph.Borders)
        {
            var group=borderCuts[border.Edge].ToArray();
            Assert.InRange(border.Quarters,1,4);
            Assert.Equal(group.Length,border.Quarters);
            Assert.Equal(group.Sum(c=>c.WidthPico!.Value),border.WidthPico);
            Assert.Equal(group.Select(c=>graph.ComponentIds[faceIndex[
                new(c.Contact.First,c.Contact.Edge,c.Contact.Quarter)]]).Distinct().Count(),border.Components);
            Assert.Equal(SuefAquaticWidthCapacity.ForQuanta(border.WidthPico,SuefGeometricWater.EffectiveScale,
                world.CalibratedAquatic!.CargoPerGaWidth),border.ReferenceCargo);
        }
        Assert.InRange(graph.NominalComponentsJoined,0,graph.Faces.Count);
        Console.WriteLine($"GA_LAKE_FACE_NETWORK seed={seed} model={model} arm={arm} faces={graph.Faces.Count} frozen={graph.FrozenFaces} liquid_components={graph.Components.Count} radial_cuts={graph.Cuts.Count(c=>!c.Border)} border_quarters={graph.Cuts.Count(c=>c.Border)} borders={graph.Borders.Count} land_borders={graph.Borders.Count(b=>!b.NominalWaterPair)} multi_component_borders={graph.Borders.Count(b=>b.Components>1)} river_overlap_borders={graph.Borders.Count(b=>b.SharesSelectedRiverEdge)} land_only_components={graph.Components.Count(c=>c.NominalWaterFaces==0)} land_faces_linked_to_nominal_water={graph.Components.Where(c=>c.NominalWaterFaces>0).Sum(c=>c.LandFaces)} nominal_components_joined={graph.NominalComponentsJoined} network_ms={clock.ElapsedMilliseconds}");
    }

    private static void AuditWetFaceGeometry(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var reading=SuefLakeWetFaceGeometry.Read(world,candidate);
        var wet=candidate.Support.WetFaces;
        Assert.Equal(wet.Count,reading.Faces.Count);
        Assert.Equal(wet.Values.Sum(r=>r.AreaMicro),reading.Faces.Values.Sum(r=>r.AreaMicro));
        long sea=checked(2L*world.Geography.SeaLevelRaw);
        int land=0,frozen=0;long maximumError=0;
        foreach(var p in reading.Faces)
        {
            var k=p.Key;var f=p.Value;var source=wet[k];
            Assert.Equal(source.LevelSumRaw-sea,f.RelativeLevelSumRaw);
            Assert.Equal(source.AreaMicro,f.AreaMicro);
            var bank=world.Relief.Bank(k.Edge,k.Cell);
            long a=checked(2L*world.Relief.Center(k.Cell)),b=checked(2L*bank.At(k.Quarter)),
                c=checked(2L*bank.At(k.Quarter+1));
            long exact=SuefGeometricProductiveArea.WetAreaMicro(a,b,c,source.LevelSumRaw);
            decimal fraction=SuefLakeWetFaceGeometry.AreaFraction(f.Polygon);
            long error=checked((long)decimal.Ceiling(Math.Abs(fraction*1_000_000m-exact)));
            maximumError=Math.Max(maximumError,error);
            Assert.InRange(error,0L,2L);
            Assert.InRange(f.Polygon.Count,3,4);
            Assert.True(f.Outer.WidthMicro>=0&&f.RadialStart.WidthMicro>=0&&f.RadialEnd.WidthMicro>=0);
            if(f.Frozen)frozen++;
            if(SuefTerrainClassifier.Surface(candidate.Consumers.Soil[checked((int)k.Cell.Value-1)].Terrain)==FoundationFineSurfaceKind.Land)land++;
        }
        foreach(var contact in reading.Contacts)
        {
            var a=new SuefRetainedLakeFringe.LakeFace(contact.First,contact.Edge,contact.Quarter);
            var b=new SuefRetainedLakeFringe.LakeFace(contact.Second,contact.Edge,contact.Quarter);
            Assert.Equal(wet[a].Basin,wet[b].Basin);
            Assert.Equal(wet[a].LevelSumRaw,wet[b].LevelSumRaw);
            Assert.InRange(contact.Cut.WidthMicro,0L,Math.Min(reading.Faces[a].Outer.WidthMicro,reading.Faces[b].Outer.WidthMicro));
            Assert.InRange(contact.Cut.MaximumDepthSumRaw,0L,Math.Min(reading.Faces[a].Outer.MaximumDepthSumRaw,reading.Faces[b].Outer.MaximumDepthSumRaw));
        }
        if(seed==104729UL&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
        {
            var ice=new StrategicCellId(20822);var shore=new StrategicCellId(20823);
            var edge=new StrategicEdgeId(62741);
            for(int q=0;q<4;q++)
            {
                var f=reading.Faces[new(shore,edge,q)];
                Assert.Equal(reading.Faces[new(ice,edge,q)].RelativeLevelSumRaw,f.RelativeLevelSumRaw);
            }
        }
        Console.WriteLine($"GA_LAKE_WET_GEOMETRY seed={seed} model={model} arm={arm} faces={reading.Faces.Count} land_faces={land} frozen_faces={frozen} contacts={reading.Contacts.Count} polygon_error_micro={maximumError} geometry_ms={watch.ElapsedMilliseconds}");
    }

    private static void AuditCandidateProduction(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,SuefPrimaryProductionReferences references,
        string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        const int scale=SuefGeometricProductiveArea.Scale;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var areas=SuefGeometricProductiveArea.ReadCandidateArea(world,candidate);
        var output=SuefTierPrimaryProductionLab.ReadCandidate(world,references,candidate,areas);
        var prior=SuefTierPrimaryProductionLab.Read(world,references);
        var wet=candidate.Support.WetFaces.GroupBy(p=>p.Key.Cell)
            .ToDictionary(g=>g.Key,g=>g.Sum(p=>p.Value.AreaMicro));
        int affected=0;long wetLand=0,cultivable=0;decimal cropsClimate=0,woodClimate=0,stoneClimate=0;
        for(int i=0;i<areas.Count;i++)
        {
            var t=world.Geography.Tiles[i];var soil=candidate.Consumers.Soil[i];var area=areas[i];
            bool land=SuefTerrainClassifier.Surface(soil.Terrain)==FoundationFineSurfaceKind.Land;
            var actual=output[i];
            if(!land)
            {
                Assert.Equal(default(SuefGeometricProductiveArea.AreaReading),area);
                Assert.All(actual.Crops,q=>Assert.Equal(0UL,q));
                Assert.Equal(0UL,actual.Wood);Assert.Equal(0UL,actual.Stone);
                continue;
            }
            Assert.Equal(wet.GetValueOrDefault(t.Cell), (long)area.WetMicro);
            Assert.Equal(scale,area.WetMicro+area.DryMicro);
            Assert.Equal(area.DryMicro,area.CultivableMicro+area.DrySlopeLossMicro);
            Assert.InRange(area.CultivableMicro,0,area.DryMicro);
            var climate=SuefTierPrimaryProductionLab.GeometricTile(references,t.TemperatureRaw,
                soil.EffectiveMoistureRaw,true,world.SlopeLossMicro[i]);
            cropsClimate+=climate.Crops.Sum(q=>(decimal)q);
            woodClimate+=climate.Wood;stoneClimate+=climate.Stone;
            if(area.WetMicro==0)
            {
                Assert.Equal(world.SlopeLossMicro[i],area.DrySlopeLossMicro);
                Assert.Equal(climate.Crops.ToArray(),actual.Crops.ToArray());
                Assert.Equal(climate.Wood,actual.Wood);
                Assert.Equal(climate.Stone,actual.Stone);
            }
            else affected++;
            wetLand+=area.WetMicro;cultivable+=area.CultivableMicro;
        }
        // The fully inundated land case must not create exposed stone.
        var first=world.Geography.Tiles[0];
        var flooded=SuefTierPrimaryProductionLab.GeometricTileWithArea(references,
            first.TemperatureRaw,first.MoistureRaw,true,new(scale,0,0,0));
        Assert.All(flooded.Crops,q=>Assert.Equal(0UL,q));
        Assert.Equal(0UL,flooded.Wood);Assert.Equal(0UL,flooded.Stone);
        decimal Crops(IReadOnlyList<SuefTierPrimaryProductionLab.Tile> rows)=>rows.Sum(t=>t.Crops.Sum(q=>(decimal)q));
        Console.WriteLine(FormattableString.Invariant($"GA_LAKE_PRODUCTIVE_AREA seed={seed} model={model} arm={arm} affected={affected} wet_land={wetLand} cultivable={cultivable} crops_prior={Crops(prior)} crops_climate={cropsClimate} crops_candidate={Crops(output)} wood_prior={prior.Sum(t=>(decimal)t.Wood)} wood_climate={woodClimate} wood_candidate={output.Sum(t=>(decimal)t.Wood)} stone_prior={prior.Sum(t=>(decimal)t.Stone)} stone_climate={stoneClimate} stone_candidate={output.Sum(t=>(decimal)t.Stone)} area_production_ms={clock.ElapsedMilliseconds}"));
    }

    private static void AuditRetainedArea(SuefPreparedFaultWorld world,string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        const int scale=SuefGeometricProductiveArea.Scale;
        var fringe=SuefRetainedLakeFringe.Read(world);
        var areas=SuefGeometricProductiveArea.ReadRetainedArea(world,fringe);
        var land=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        foreach(var cell in land)
        {
            int i=I(cell.Id);var a=areas[i];
            Assert.Equal(scale,a.WetMicro+a.DryMicro);
            Assert.Equal(a.DryMicro,a.CultivableMicro+a.DrySlopeLossMicro);
            Assert.InRange(a.WetMicro,0,scale);
            Assert.InRange(a.DrySlopeLossMicro,0,world.SlopeLossMicro[i]+1);
            Assert.InRange(a.CultivableMicro,0,scale-world.SlopeLossMicro[i]+1);
            if(a.WetMicro==0)Assert.InRange(a.CultivableMicro,scale-world.SlopeLossMicro[i]-1,scale-world.SlopeLossMicro[i]+1);
        }
        double total=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea);
        double wet=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea*areas[I(c.Id)].WetMicro/scale);
        double cultivable=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea*areas[I(c.Id)].CultivableMicro/scale);
        double prior=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea*(scale-world.SlopeLossMicro[I(c.Id)])/scale);
        Console.WriteLine(FormattableString.Invariant($"GA_RETAINED_AREA seed={seed} model={model} arm={arm} land={land.Length} fringe_faces={fringe.Count} affected={land.Count(c=>areas[I(c.Id)].WetMicro>0)} wet_pct={100*wet/total:F6} cultivable_before_pct={100*prior/total:F6} cultivable_after_pct={100*cultivable/total:F6}"));
        if(seed==104729UL&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
        {
            var id=new StrategicCellId(20823);int i=I(id);var a=areas[i];
            Assert.InRange(a.WetMicro,1,scale-1);
            Assert.Equal(SuefTerrainKind.FrozenMountain,world.Soil[i].Terrain);
            Console.WriteLine($"GA_RETAINED_AREA_TARGET arm={arm} tile=20823 wet={a.WetMicro} dry={a.DryMicro} cultivable={a.CultivableMicro} dry_slope_loss={a.DrySlopeLossMicro} prior_cultivable={scale-world.SlopeLossMicro[i]}");
        }
    }

    // Local reproduction from the user's exact two selected cells.
    // Read only, on both already-prepared A/B worlds. Do not equate a
    // dry-classified tile with an everywhere dry physical fan.
    private static void AuditReportedFrozenShore(SuefPreparedFaultWorld world,string arm)
    {
        var ice=new StrategicCellId(20822);
        var land=new StrategicCellId(20823);
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var topology=world.Topology;
        var edge=Assert.Single(topology.Cells[I(ice)].IncidentEdgeIds
            .Select(id=>topology.Edges[checked((int)id.Value-1)]),
            e=>e.IncidentCellIds.Contains(land));
        var geo=world.Geography;
        var retained=world.Retention.Retained.ToDictionary(r=>r.Cell);
        var spill=world.Retention.Spill.ToDictionary(r=>r.Cell);
        var basins=geo.Basins.Basins.ToDictionary(b=>b.Id);
        var owners=basins.Values.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id)))
            .ToDictionary(x=>x.Node,x=>x.Basin);
        var balances=world.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        var local=topology.Cells[I(ice)].AdjacentCellIds.Concat(topology.Cells[I(land)].AdjacentCellIds)
            .Append(ice).Append(land).Distinct().OrderBy(id=>id.Value).ToArray();
        string Foot(SuefTierRetentionFootprintLab.Footprint? row)=>row is null?"none":
            $"basin:{row.Basin},covered:{row.CoveredCorners},connected:{row.ConnectedCorners}/{row.TotalCorners},depth2:{row.DepthSumRaw},terrain:{row.Terrain}";
        Console.WriteLine($"GA_FROZEN_SHORE arm={arm} edge={edge.Id.Value} split={world.Relief.IsSplit(edge.Id)} sea={geo.SeaLevelRaw} min_lake_depth2={world.Donor.Surface.GeometryProfile.MinimumLakeDepthSumRaw}");
        foreach(var id in local)
        {
            var t=geo.Tiles[I(id)];
            string water=world.WaterGeometry.Tiles.TryGetValue(id,out var wet)?$"{wet.LevelSumRaw},open:{wet.Open}":"none";
            Console.WriteLine($"GA_FROZEN_TILE arm={arm} tile={id.Value} terrain={world.Soil[I(id)].Terrain} ocean={geo.Ocean.Contains(id)} center={world.Relief.Center(id)} temp={t.TemperatureRaw} stage2={water} retained={Foot(retained.GetValueOrDefault(id))} spill={Foot(spill.GetValueOrDefault(id))}");
        }
        foreach(var id in new[]{ice,land})
        {
            var profile=world.Relief.Bank(edge.Id,id);
            Console.WriteLine($"GA_FROZEN_BANK arm={arm} tile={id.Value} edge={edge.Id.Value} height={string.Join(",",Enumerable.Range(0,5).Select(profile.At))}");
            foreach(var v in topology.Cells[I(id)].IncidentVertexIds)
            {
                if(!geo.Graph.CornerNodes!.TryGetValue((v,id),out int node))continue;
                int owner=owners.GetValueOrDefault(node,-1);
                var n=geo.Graph.Nodes[node];
                Console.WriteLine($"GA_FROZEN_CORNER arm={arm} tile={id.Value} vertex={v.Value} node={node} floor2={n.FloorSumRaw} escape2={geo.Drainage.EscapeLevels[node]} basin={owner} coast={n.Coast}");
            }
        }
        var relevantBasins=local.SelectMany(id=>topology.Cells[I(id)].IncidentVertexIds
            .Where(v=>geo.Graph.CornerNodes!.ContainsKey((v,id)))
            .Select(v=>owners.GetValueOrDefault(geo.Graph.CornerNodes![(v,id)],-1)))
            .Where(id=>id>=0).Distinct().OrderBy(id=>id);
        foreach(int id in relevantBasins)
        {
            var b=basins[id];var balance=balances[id];var outlet=geo.Graph.Links[b.OutletLink];
            Console.WriteLine($"GA_FROZEN_BASIN arm={arm} basin={id} stage2={balance.LevelSumRaw} spill2={b.LevelSumRaw} outlet_sill2={outlet.SillSumRaw} supply={balance.SupplyRaw} loss={balance.LossRaw} outlet={balance.OutletRaw} area={balance.AreaMicro} storage={balance.StorageSumRaw}");
        }
        if(world.WaterGeometry.Tiles.TryGetValue(ice,out var waterTile))
        {
            long stage=waterTile.LevelSumRaw;
            var a=world.Relief.Bank(edge.Id,ice);var b=world.Relief.Bank(edge.Id,land);
            var da=Enumerable.Range(0,5).Select(i=>stage-2L*a.At(i)).ToArray();
            var db=Enumerable.Range(0,5).Select(i=>stage-2L*b.At(i)).ToArray();
            Console.WriteLine($"GA_FROZEN_BOUNDARY arm={arm} stage2={stage} ice_depth2={string.Join(",",da)} neighbor_depth2={string.Join(",",db)} both_below_samples={da.Zip(db,(x,y)=>x>0&&y>0).Count(x=>x)} neighbor_center_depth2={stage-2L*world.Relief.Center(land)}");
        }
    }

}
