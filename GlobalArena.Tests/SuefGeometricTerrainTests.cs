using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGeometricTerrainTests
{
    [Theory]
    [InlineData(0d,0d)]
    [InlineData(0.375d,0d)]
    [InlineData(0.57735d,0d)]
    [InlineData(0.788675d,0.5d)]
    [InlineData(1d,1d)]
    [InlineData(1.7320508075688772d,1d)]
    public void MeasurePlaneInCommonLengthUnits(double slope,double rock)
    {
        var a=SuefGeometricTerrain.Measure(10,0,0,0,10,1,0,slope,10,0,1,0);
        var b=SuefGeometricTerrain.Measure(0,0,10,2,0,1,10,2+slope,1,0,10,2);
        Assert.Equal(slope,a.Gradient,12);
        Assert.Equal(0.5d,a.HorizontalArea,12);
        Assert.Equal(Math.Sqrt(1+slope*slope)/2d,a.SurfaceArea,12);
        Assert.Equal(Math.Atan(slope)*180d/Math.PI,a.AngleDegrees,12);
        Assert.Equal(rock,a.RockCoverage,12);
        Assert.Equal(a.Gradient,b.Gradient,12);
        Assert.Equal(a.HorizontalArea,b.HorizontalArea,12);
        double shoreT=Math.Clamp((slope-0.125d)/0.25d,0d,1d);
        Assert.Equal(shoreT*shoreT*(3d-2d*shoreT),
            SuefExposedShoreMaterial.RockCoverage(10,0,0,0,10,1,0,slope,10,0,1,0),12);
        var smaller=SuefGeometricTerrain.Measure(10,0,0,0,10,0.5,0,slope,10,0,0.5,0);
        Assert.Equal(2*slope,smaller.Gradient,12);
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(250000,3906)]
    [InlineData(500000,62500)]
    [InlineData(750000,316406)]
    [InlineData(1000000,1000000)]
    [InlineData(1732050,1000000)]
    public void FixedPointSlopeLossUsesContinuousFourthPower(int gradient,int loss)
    {
        Assert.Equal(loss,SuefGeometricProductiveArea.LossMicro(gradient));
        Assert.InRange(Math.Abs(loss/1_000_000d-SuefGeometricTerrain.ProductiveLoss(gradient/1_000_000d)),0d,0.0000011d);
    }

    [Fact]
    public void GeometricProductivityUsesOnlyAvailableSoilAndExposedRock()
    {
        var refs=new SuefPrimaryProductionReferences(1_000_000,1_000_000,1_000_000);
        var flat=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,true,0);
        var half=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,true,500_000);
        var rock=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,true,1_000_000);
        Assert.Equal(flat.Crops.Select(q=>q/2).ToArray(),half.Crops.ToArray());
        Assert.All(rock.Crops,q=>Assert.Equal(0UL,q));
        Assert.Equal(1_000_000UL,flat.Wood);Assert.Equal(500_000UL,half.Wood);Assert.Equal(0UL,rock.Wood);
        Assert.Equal(500_000UL,flat.Stone);Assert.Equal(750_000UL,half.Stone);Assert.Equal(1_000_000UL,rock.Stone);
        var snow=SuefTierPrimaryProductionLab.GeometricTile(refs,-700_000,750_000,true,1_000_000);
        Assert.Equal(400_000UL,snow.Stone);Assert.Equal(0UL,snow.Wood);Assert.All(snow.Crops,q=>Assert.Equal(0UL,q));
        var water=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,false,1_000_000);
        Assert.Equal(0UL,water.Wood);Assert.Equal(0UL,water.Stone);Assert.All(water.Crops,q=>Assert.Equal(0UL,q));
    }

    [Fact]
    public void GeometricCrossingMeasuresGradeLengthAndReversesWithoutNewWallCharge()
    {
        var flat=new SuefGeometricCrossing.Reading(1,new(500_000,0),0,new(500_000,0));
        var steep=new SuefGeometricCrossing.Reading(1,new(500_000,500_000),0,new(500_000,-500_000));
        var shortSlope=steep with {First=new(250_000,500_000)};
        Assert.Equal(0L,flat.ResistanceRaw(100_000));
        Assert.Equal(1_000_000L,steep.GradeIndexRaw);
        Assert.Equal(1_414_212L,steep.PathLengthMicro);
        Assert.True(shortSlope.ResistanceRaw(100_000)>steep.ResistanceRaw(100_000));
        var wall=steep with {JumpRaw=100_000};
        Assert.Equal(1_200_000L,wall.ResistanceRaw(100_000));
        Assert.Equal(wall.AscentRaw,wall.Reverse().DescentRaw);
        Assert.Equal(wall.Reverse().Reverse(),wall);
        Assert.Equal(wall.PathLengthMicro,wall.Reverse().PathLengthMicro);
        var op=new FoundationNaturalLogisticsCostPreview(250_000,250_000,100_000,100_000,125_000,true)
            {SampledCrossingRelief=true};
        var capital=new FoundationMonetaryConstructionPolicy(100,200,100,1000,true){SampledLandRelief=true};
        var a=SuefFaultLogisticsQuoteLab.Ground(op,capital,flat,100_000,0,1_000_000,0,1_000_000,0);
        var b=SuefFaultLogisticsQuoteLab.Ground(op,capital,steep,100_000,0,1_000_000,0,1_000_000,0);
        var c=SuefFaultLogisticsQuoteLab.Ground(op,capital,wall,100_000,0,1_000_000,0,1_000_000,0);
        Assert.Equal(250_000UL,a.Rate);Assert.Equal(100UL,a.CapitalReference);
        Assert.Equal(500_000UL,b.Rate);Assert.Equal(1100UL,b.CapitalReference);
        Assert.Equal(550_000UL,c.Rate);Assert.Equal(1310UL,c.CapitalReference);
        Assert.Equal(c,SuefFaultLogisticsQuoteLab.Ground(op,capital,wall.Reverse(),100_000,0,1_000_000,0,1_000_000,0));
    }

    [Fact]
    public void WaterSectionsClipBothBanksAndExcludePointContact()
    {
        Assert.Equal(new SuefGeometricWater.Section(1_000_000,2_000_000,1_000_000),
            SuefGeometricWater.Measure(1_000_000,2_000_000,2_000_000));
        Assert.Equal(new SuefGeometricWater.Section(500_000,2_000_000,250_000),
            SuefGeometricWater.Measure(1_000_000,2_000_000,-2_000_000));
        Assert.Equal(new SuefGeometricWater.Section(1_000_000,1_000_000,250_000),
            SuefGeometricWater.Measure(1_000_000,2_000_000,0,0,2_000_000));
        Assert.Equal(default(SuefGeometricWater.Section),
            SuefGeometricWater.Measure(1_000_000,2_000_000,-2_000_000,-2_000_000,2_000_000));
        Assert.Equal(default(SuefGeometricWater.Section),SuefGeometricWater.Measure(1_000_000,0,0));
    }

    [Fact]
    public void InteriorCutsLimitWideEntrancesAndKeepParallelChannelsSeparate()
    {
        var entry=new StrategicEdgeId(1UL);var exit=new StrategicEdgeId(2UL);
        SuefGeometricWater.Section Cut(long width)=>new(width,width,width);
        var faces=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Face(i,i<4?entry:exit,i%4,Cut(100))).ToArray();
        var seams=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Seam(i,(i+1)%8,Cut(i==3?10:i==7?20:100))).ToArray();
        var tile=new SuefGeometricWater.Tile(new StrategicCellId(1UL),0,true,faces,seams);
        var mouth=Enumerable.Repeat(Cut(100),4).ToArray();
        Assert.Equal(30L,tile.CorridorWidthMicro(entry,mouth,exit,mouth));
        Assert.Equal(30L,tile.CorridorWidthMicro(exit,mouth,entry,mouth));
        seams[3]=seams[3] with {Cut=default};
        Assert.Equal(20L,tile.CorridorWidthMicro(entry,mouth,exit,mouth));
        seams[7]=seams[7] with {Cut=default};
        Assert.Equal(0L,tile.CorridorWidthMicro(entry,mouth,exit,mouth));
        Assert.Equal(0L,(tile with {Open=false}).CorridorWidthMicro(entry,mouth,exit,mouth));
    }

    [Fact]
    public void RiverHeadRespondsToPhysicalLengthAndWidthProxyToSquareRootOfFlow()
    {
        var edge=new StrategicEdgeId(1UL);
        var normal=SuefRiverHydraulicGeometry.Measure(0,edge,1_000_000,1_000_000,200_000);
        var shortReach=SuefRiverHydraulicGeometry.Measure(0,edge,500_000,4_000_000,200_000);
        var flat=SuefRiverHydraulicGeometry.Measure(0,edge,500_000,1_000_000,0);
        Assert.Equal(100_000L,normal.GradientMicro);
        Assert.Equal(200_000L,shortReach.GradientMicro);
        Assert.Equal(1_000_000L,normal.WidthIndexMicro);
        Assert.Equal(2_000_000L,shortReach.WidthIndexMicro);
        Assert.Equal(0L,flat.GradientMicro);
        Assert.Throws<ArgumentException>(()=>SuefRiverHydraulicGeometry.Measure(0,edge,0,1,0));
        Assert.Throws<ArgumentException>(()=>SuefRiverHydraulicGeometry.Measure(0,edge,1,1,-1));
        var a=FoundationRiverDirectionalFreightPreview.Quote(25_000,normal.UnitLengthHeadSumRaw);
        var b=FoundationRiverDirectionalFreightPreview.Quote(25_000,shortReach.UnitLengthHeadSumRaw);
        Assert.True(b.UpstreamUnitCostMicro>a.UpstreamUnitCostMicro);
        Assert.True(b.DownstreamUnitCostMicro<a.DownstreamUnitCostMicro);
    }

    [Fact]
    public void CommonWidthCapacityPreservesSeaArithmeticAndMakesRiverCalibrationExplicit()
    {
        var edge=new StrategicEdgeId(1UL);
        var one=SuefRiverHydraulicGeometry.Measure(0,edge,600_000,1_000_000,0);
        var four=SuefRiverHydraulicGeometry.Measure(0,edge,600_000,4_000_000,0);
        var reference=new SuefAquaticWidthCapacity.Calibration(10_000,1_000);
        var a=SuefAquaticWidthCapacity.CandidateSection(one,reference);
        var b=SuefAquaticWidthCapacity.CandidateSection(four,reference);
        Assert.Equal(new SuefGeometricWater.Section(10_000,2_000,10),a);
        Assert.Equal(new SuefGeometricWater.Section(20_000,4_000,40),b);
        Assert.Equal(10_000UL,SuefAquaticWidthCapacity.ForWidth(a.WidthMicro,1_000_000UL));
        Assert.Equal(20_000UL,SuefAquaticWidthCapacity.ForWidth(b.WidthMicro,1_000_000UL));
        Assert.Equal(4_000_000L,SuefAquaticWidthCapacity.LegacyEquivalentWidth(four.FlowRaw,1_000_000));
        var comparison=SuefAquaticWidthCapacity.Compare(four,600_000,1_000_000);
        Assert.Equal(300_000L,comparison.ReferenceWidthAtSpanMicro);
        Assert.True(comparison.LegacyEquivalentWidthMicro>comparison.TransverseSpanMicro);
        Assert.Equal(600_000L,SuefAquaticWidthCapacity.CandidateSection(four,
            new(comparison.ReferenceWidthAtSpanMicro,1_000)).WidthMicro);
        Assert.Equal(1UL,SuefAquaticWidthCapacity.ForWidth(1,1UL));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefAquaticWidthCapacity.ForWidth(0,1UL));
        Assert.Throws<ArgumentException>(()=>SuefAquaticWidthCapacity.CandidateSection(one,new(0,1_000)));
    }

    [Fact]
    public void EffectiveWidthDistinguishesEqualAreaAndIntegratesVariableDepth()
    {
        const long d0=1_000_000;
        var wide=SuefGeometricWater.MeasureEffective(1_000_000,200_000,200_000,d0);
        var deep=SuefGeometricWater.MeasureEffective(100_000,2_000_000,2_000_000,d0);
        Assert.Equal(wide.AreaMicro,deep.AreaMicro);
        Assert.Equal(90_909L,wide.EffectiveWidthMicro!.Value);
        Assert.Equal(50_000L,deep.EffectiveWidthMicro!.Value);
        var uneven=SuefGeometricWater.MeasureEffective(1_000_000,0,4_000_000,d0);
        var uniform=SuefGeometricWater.MeasureEffective(1_000_000,2_000_000,2_000_000,d0);
        Assert.Equal(uneven.AreaMicro,uniform.AreaMicro);
        Assert.Equal(450_693L,uneven.EffectiveWidthMicro!.Value);
        Assert.Equal(500_000L,uniform.EffectiveWidthMicro!.Value);
        Assert.Equal(uneven,SuefGeometricWater.MeasureEffective(1_000_000,4_000_000,0,d0));
        var split=SuefGeometricWater.MeasureEffective(1_000_000,0,4_000_000,4_000_000,0,d0);
        Assert.Equal(306_852L,split.EffectiveWidthMicro!.Value);
        Assert.Equal(0L,SuefGeometricWater.MeasureEffective(1_000_000,2,-2,-2,2,d0).EffectiveWidthMicro!.Value);
        Assert.Equal(0L,SuefGeometricWater.MeasureEffective(1_000_000,0,0,d0).EffectiveWidthMicro!.Value);
        Assert.Equal(999_999L,SuefGeometricWater.MeasureEffective(1_000_000,2_000_000_000_000,2_000_000_000_000,d0).EffectiveWidthMicro!.Value);
        Assert.Equal(450_693UL,SuefAquaticWidthCapacity.ForSection(uneven,1_000_000UL));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefGeometricWater.MeasureEffective(1,1,1,0));
        // Small gradient exercises the stable midpoint branch.
        var near=SuefGeometricWater.MeasureEffective(1_000_000,2_000_000,2_000_002,d0);
        Assert.Equal(500_000L,near.EffectiveWidthMicro!.Value);
        // Extremely shallow and clipped against a dry bank.
        Assert.Equal(0L,SuefGeometricWater.MeasureEffective(1_000_000,1,1,d0).EffectiveWidthMicro!.Value);
        var clipped=SuefGeometricWater.MeasureEffective(1_000_000,2_000_000,-2_000_000,d0);
        Assert.Equal(153_426L,clipped.EffectiveWidthMicro!.Value);
    }

    [Fact]
    public void PicoWidthRetainsSubMicroPassagesAndDryPointRemainsZero()
    {
        var shallow=SuefGeometricWater.MeasureEffective(1_000_000,1,1,1_000_000);
        Assert.Equal(0L,shallow.EffectiveWidthMicro!.Value);
        Assert.Equal(499_999L,shallow.EffectiveWidthPico!.Value);
        var dry=SuefGeometricWater.MeasureEffective(1_000_000,2,-2,-2,2,1_000_000);
        Assert.Equal(0L,dry.EffectiveWidthPico!.Value);
        var a=new StrategicEdgeId(1UL);var b=new StrategicEdgeId(2UL);
        var full=SuefGeometricWater.MeasureEffective(100,2_000_000,2_000_000,1_000_000);
        var faces=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Face(i,i<4?a:b,i%4,full)).ToArray();
        // Two actual sub-micro positive cuts in parallel.
        var tiny=SuefGeometricWater.MeasureEffective(100,1,1,1_000_000);
        Assert.Equal(0L,tiny.EffectiveWidthMicro!.Value);
        Assert.Equal(49L,tiny.EffectiveWidthPico!.Value);
        var seams=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Seam(i,(i+1)%8,i==3||i==7?tiny:full)).ToArray();
        var tile=new SuefGeometricWater.Tile(new StrategicCellId(1UL),0,true,faces,seams);
        var quarters=Enumerable.Repeat(full,4).ToArray();
        Assert.Equal(0L,tile.EffectiveCorridor(a,quarters,b,quarters).WidthMicro);
        var precise=tile.PreciseEffectiveCorridor(a,quarters,b,quarters);
        Assert.Equal(98L,precise.WidthQuanta);
        Assert.Equal(SuefGeometricWater.EffectiveScale,precise.WidthScale);
        Assert.Equal(98L,precise.Channels.Sum(x=>x.WidthQuanta));
        var reverse=tile.PreciseEffectiveCorridor(b,quarters,a,quarters);
        Assert.Equal(precise.WidthQuanta,reverse.WidthQuanta);
        Assert.Equal(precise.WidthScale,reverse.WidthScale);
        Assert.Equal(49L,(tiny+tiny).EffectiveWidthPico!.Value/2);
        // The existing integer cargo profile boundary still rounds up:
        // keep this explicit until fractional capacity is integrated.
        Assert.Equal(1UL,SuefAquaticWidthCapacity.ForPreciseSection(tiny,100_000_000UL));
    }

    [Fact]
    public void EffectiveMinCutCanBeDifferentFromPhysicalWidthBottleneck()
    {
        var entry=new StrategicEdgeId(1UL);var exit=new StrategicEdgeId(2UL);
        SuefGeometricWater.Section Cut(long width,long effective)=>new(width,100,100){EffectiveWidthMicro=effective};
        var faces=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Face(i,i<4?entry:exit,i%4,Cut(100,80))).ToArray();
        var seams=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Seam(i,(i+1)%8,
            i==3?Cut(40,4):i==7?Cut(20,15):Cut(100,80))).ToArray();
        var tile=new SuefGeometricWater.Tile(new StrategicCellId(1UL),0,true,faces,seams);
        var mouth=Enumerable.Repeat(Cut(100,80),4).ToArray();
        Assert.Equal(60L,tile.CorridorWidthMicro(entry,mouth,exit,mouth));
        var transit=tile.EffectiveCorridor(entry,mouth,exit,mouth);
        Assert.Equal(19L,transit.WidthMicro);
        Assert.Equal(new long[]{4,15},transit.Channels.Select(c=>c.WidthMicro).OrderBy(w=>w).ToArray());
        var reverse=tile.EffectiveCorridor(exit,mouth,entry,mouth);
        Assert.Equal(transit.WidthMicro,reverse.WidthMicro);
        Assert.All(transit.Channels.Zip(reverse.Channels),p=>Assert.Equal(p.First.Faces.Reverse().ToArray(),p.Second.Faces.ToArray()));
    }

    [Fact]
    public void RiverTransverseSectionConservesAreaAndRespondsToValleyShape()
    {
        var reference=new SuefRiverTransverseGeometry.Reference(100_000,10_000,10_000);
        var flat=new SuefRiverTransverseGeometry.Bank(500_000,0);
        var steep=new SuefRiverTransverseGeometry.Bank(500_000,200_000);
        var normal=SuefRiverTransverseGeometry.Measure(1,1_000_000,flat,flat,reference);
        var larger=SuefRiverTransverseGeometry.Measure(1,4_000_000,flat,flat,reference);
        var valley=SuefRiverTransverseGeometry.Measure(1,1_000_000,steep,steep,reference);
        var asymmetric=SuefRiverTransverseGeometry.Measure(1,1_000_000,steep,flat,reference);
        var reversed=SuefRiverTransverseGeometry.Measure(1,1_000_000,flat,steep,reference);
        Assert.InRange(normal.Section.WidthMicro,99_998L,100_000L);
        Assert.InRange(normal.DepthMicro,9_999L,10_000L);
        Assert.InRange(normal.Section.AreaMicro,498L,500L);
        Assert.InRange(larger.Section.WidthMicro,199_998L,200_000L);
        Assert.InRange(larger.DepthMicro,19_999L,20_000L);
        Assert.InRange(larger.Section.AreaMicro,1998L,2000L);
        Assert.True(valley.DepthMicro>normal.DepthMicro);
        Assert.True(valley.Section.WidthMicro<normal.Section.WidthMicro);
        Assert.InRange(valley.Section.AreaMicro,498L,500L);
        Assert.True(valley.Section.EffectiveWidthMicro!.Value<normal.Section.EffectiveWidthMicro!.Value);
        Assert.True(asymmetric.FirstWidthMicro<asymmetric.SecondWidthMicro);
        Assert.Equal(asymmetric.FirstWidthMicro,reversed.SecondWidthMicro);
        Assert.Equal(asymmetric.Section,reversed.Section);
        Assert.Equal(asymmetric.DepthMicro,reversed.DepthMicro);
        Assert.True(normal.WithinApproachSpan);
        var confined=SuefRiverTransverseGeometry.Measure(1,1_000_000,new(1_000,0),new(1_000,0),reference);
        Assert.False(confined.WithinApproachSpan);
        Assert.Equal(normal.Section,confined.Section); // diagnostic, no artificial clamp
        var reach=new SuefRiverTransverseGeometry.Reach(0,new StrategicEdgeId(1UL),1_000_000,
            new[]{normal,valley with {Index=2},asymmetric with {Index=3}});
        Assert.Equal(2,reach.Limiting.Index);
        Assert.Throws<ArgumentException>(()=>SuefRiverTransverseGeometry.Measure(1,1_000_000,flat,flat,new(0,10_000,10_000)));
    }

    [Fact]
    public void ActualPreparedFaultFanProducesAreaWeightedImmutableMetrics()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World,SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var read=world.GeometricTerrain;
        Assert.Same(read,world.GeometricTerrain);
        Assert.Equal(read.Count,world.SlopeLossMicro.Count);
        Assert.Equal(world.SlopeLossMicro.ToArray(),SuefGeometricProductiveArea.Read(world.Topology,world.Geometry,world.Relief).ToArray());
        for(int i=0;i<read.Count;i++)
        {
            Assert.InRange(world.SlopeLossMicro[i],0,SuefGeometricProductiveArea.Scale);
            Assert.InRange(Math.Abs(read[i].SlopeLossFraction-world.SlopeLossMicro[i]/1_000_000d),0d,0.00002d);
        }
        // Paired comparison on the same actual land fan and climate.
        // Old rock response is reconstructed only for this audit, not a
        // second selectable economic policy in the runtime.
        var refs=new SuefPrimaryProductionReferences(1_000_000,1_000_000,1_000_000);
        double oldCovered=0d,newCovered=0d,logicalLoss=0d,landArea=0d;
        ulong oldCrops=0,newCrops=0,oldWood=0,newWood=0,oldStone=0,newStone=0,visualOnlyCrops=0;
        int rockyBefore=0,rockyAfter=0,landTiles=0;
        foreach(var landCell in world.Topology.Cells)
        {
            if(world.SurfaceAt(landCell.Id)!=FoundationFineSurfaceKind.Land)continue;
            int i=checked((int)landCell.Id.Value-1);
            double covered=0d,area=0d;
            foreach(var edgeId in landCell.IncidentEdgeIds)
            {
                var edge=world.Topology.Edges[checked((int)edgeId.Value-1)];
                for(int segment=0;segment<4;segment++)
                {
                    var face=SuefGeometricTerrain.Face(world.Geometry,world.Relief,landCell.Id,edgeId,
                        edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],segment);
                    covered+=face.HorizontalArea*SuefExposedShoreMaterial.Coverage(face.Gradient);
                    area+=face.HorizontalArea;
                }
            }
            int before=(int)Math.Round(1_000_000d*covered/area);
            int after=world.SlopeLossMicro[i];
            // The quartic loss begins below the old visual onset, so
            // no pointwise ordering of the two distinct responses is assumed.
            landTiles++;
            if(before>0)rockyBefore++;
            if(read[i].RockFraction>0d)rockyAfter++;
            oldCovered+=covered;newCovered+=area*read[i].RockFraction;
            logicalLoss+=area*after/1_000_000d;landArea+=area;
            var temperature=world.Geography.Tiles[i].TemperatureRaw;
            var moisture=world.Soil[i].EffectiveMoistureRaw;
            var oldTile=SuefTierPrimaryProductionLab.GeometricTile(refs,temperature,moisture,true,before);
            var newTile=SuefTierPrimaryProductionLab.GeometricTile(refs,temperature,moisture,true,after);
            int visual=(int)Math.Round(1_000_000d*read[i].RockFraction);
            visualOnlyCrops+=SuefTierPrimaryProductionLab.GeometricTile(refs,temperature,moisture,true,visual).Crops.Aggregate(0UL,(sum,q)=>sum+q);
            oldCrops+=oldTile.Crops.Aggregate(0UL,(sum,q)=>sum+q);
            newCrops+=newTile.Crops.Aggregate(0UL,(sum,q)=>sum+q);
            oldWood+=oldTile.Wood;newWood+=newTile.Wood;
            oldStone+=oldTile.Stone;newStone+=newTile.Stone;
        }
        Assert.True(rockyAfter>0&&rockyAfter<rockyBefore&&newCovered<oldCovered);
        Assert.True(newCrops>oldCrops&&newWood>oldWood&&newStone<oldStone);
        Assert.True(logicalLoss>newCovered&&newCrops<visualOnlyCrops);
        Console.WriteLine(FormattableString.Invariant($"GA_LAND_ROCK_AB land={landTiles} tiles_old={rockyBefore} tiles_new={rockyAfter} rock_old_pct={100*oldCovered/landArea:F6} rock_new_pct={100*newCovered/landArea:F6} slope_loss_pct={100*logicalLoss/landArea:F6} crops_old={oldCrops} crops_visual_only={visualOnlyCrops} crops_new={newCrops} wood_old={oldWood} wood_new={newWood} stone_old={oldStone} stone_new={newStone}"));
        using var digest=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach(int value in world.SlopeLossMicro)
        {
            var bytes=new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes,value);
            digest.AppendData(bytes);
        }
        // Historical CI marker now signs the economic slope-loss rows, not texture weights.
        Console.WriteLine("GA_GEOMETRIC_ROCK_DIGEST "+Convert.ToHexString(digest.GetHashAndReset()));
        using var paths=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        int crossings=0;
        foreach(var edge in world.Topology.Edges)
        {
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            if(world.SurfaceAt(a)!=FoundationFineSurfaceKind.Land||world.SurfaceAt(b)!=FoundationFineSurfaceKind.Land)continue;
            var p=SuefGeometricCrossing.Ground(world.Geometry,world.Relief,a,b,edge.Id,
                edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],100_000);
            var q=SuefGeometricCrossing.Ground(world.Geometry,world.Relief,b,a,edge.Id,
                edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],100_000);
            Assert.Equal(p.Reverse(),q);
            crossings++;
            foreach(long value in new[]{(long)p.Sample,p.First.RunMicro,p.First.DeltaRaw,p.JumpRaw,p.Second.RunMicro,p.Second.DeltaRaw,p.ResistanceRaw(100_000)})
            {
                var bytes=new byte[8];
                System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes,value);
                paths.AppendData(bytes);
            }
        }
        Assert.True(crossings>0);
        Console.WriteLine($"GA_GEOMETRIC_CROSSING_DIGEST {Convert.ToHexString(paths.GetHashAndReset())} crossings={crossings}");


        Assert.NotEmpty(world.RiverGeometry);
        Assert.Equal(world.Rivers.Rivers.Count,world.RiverGeometry.Count);
        Assert.All(world.RiverGeometry.Values,r=>
        {
            Assert.True(r.LengthMicro>0&&r.FlowRaw>0&&r.HeadSumRaw>=0&&r.WidthIndexMicro>0);
            Assert.Equal(r,SuefRiverHydraulicGeometry.Measure(r.Link,r.Edge,r.LengthMicro,r.FlowRaw,r.HeadSumRaw));
        });
        Console.WriteLine($"GA_RIVER_HYDRAULIC_GEOMETRY reaches={world.RiverGeometry.Count} min_length={world.RiverGeometry.Values.Min(r=>r.LengthMicro)} max_length={world.RiverGeometry.Values.Max(r=>r.LengthMicro)} max_gradient={world.RiverGeometry.Values.Max(r=>r.GradientMicro)} min_width_index={world.RiverGeometry.Values.Min(r=>r.WidthIndexMicro)} max_width_index={world.RiverGeometry.Values.Max(r=>r.WidthIndexMicro)}");
        var water=world.WaterGeometry;
        // One explicit diagnostic reference; no change to the active
        // physical digest or economic profiles. Audit the actual cut
        // depths rather than using their mean or maximum depth.
        const long diagnosticDepth=10_000;
        var calibrated=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,diagnosticDepth),100_000_000UL));
        Assert.NotEqual(world.Sha256Hex,calibrated.Sha256Hex);
        Assert.Throws<InvalidOperationException>(()=>SuefRecomposedGeographyBinding.FromPrepared(world)
            .RequireExact(SuefRecomposedGeographyBinding.FromPrepared(calibrated)));
        Console.WriteLine($"GA_CALIBRATED_WORLD_DIGEST {calibrated.Sha256Hex.ToUpperInvariant()}");
        var weighted=calibrated.WaterGeometry;
        Assert.Equal(water.Borders.Count,weighted.Borders.Count);
        long minEffective=long.MaxValue,maxEffective=0;
        int reduced=0;
        using var weightedDigest=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        void Sign(long value)
        {
            var bytes=new byte[8];
            System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes,value);
            weightedDigest.AppendData(bytes);
        }
        Sign(diagnosticDepth);
        foreach(var border in weighted.Borders.Values.OrderBy(b=>b.Edge.Value))
        {
            var original=water.Borders[border.Edge];
            Assert.Equal(original.Wet,border.Wet with {EffectiveWidthMicro=null,EffectiveWidthPico=null});
            Assert.Equal(original.DirectPassage,border.DirectPassage);
            long effective=border.Wet.EffectiveWidthMicro!.Value;
            Assert.InRange(effective,0L,border.Wet.WidthMicro);
            Sign((long)border.Edge.Value);
            foreach(var q in border.Quarters)Sign(q.EffectiveWidthMicro!.Value);
            if(!border.DirectPassage)continue;
            minEffective=Math.Min(minEffective,effective);maxEffective=Math.Max(maxEffective,effective);
            if(effective<border.Wet.WidthMicro)reduced++;
        }
        int recovered=0,unresolved=0;
        long minimumPositive=long.MaxValue;
        foreach(var tile in weighted.Tiles.Values.OrderBy(t=>t.Cell.Value))
        {
            Sign((long)tile.Cell.Value);
            foreach(var f in tile.Faces)Sign(f.Outer.EffectiveWidthMicro!.Value);
            foreach(var seam in tile.Seams)
            {
                Sign(seam.Cut.EffectiveWidthMicro!.Value);
                long pico=seam.Cut.EffectiveWidthPico!.Value;
                Assert.True(pico>=seam.Cut.EffectiveWidthMicro!.Value*SuefGeometricWater.PicoPerMicro);
                if(!tile.Open||seam.Cut.WidthMicro<=0)continue;
                if(pico>0)minimumPositive=Math.Min(minimumPositive,pico);
                if(seam.Cut.EffectiveWidthMicro==0L&&pico>0)recovered++;
                if(pico==0L)unresolved++;
            }
        }
        Assert.True(reduced>0&&maxEffective>0);
        Assert.True(recovered>0);
        Console.WriteLine($"GA_PRECISE_CUTS recovered={recovered} unresolved={unresolved} minimum_pico={minimumPositive} scale={SuefGeometricWater.EffectiveScale}");
        // Explicit physical candidate, not an active default. Reuse
        // the same reference depth as the actual ocean cut diagnostic.
        var riverSections=calibrated.RiverSections!;
        Assert.NotEmpty(riverSections.Reaches);
        Assert.Equal(world.Rivers.Rivers.Count,riverSections.Reaches.Count+riverSections.UnsupportedLinks.Count);
        int outside=0,asymmetric=0;
        using var riverDigest=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        void RiverSign(long value)
        {
            var bytes=new byte[8];
            System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes,value);
            riverDigest.AppendData(bytes);
        }
        RiverSign(riverSections.Calibration.WidthMicro);RiverSign(riverSections.Calibration.DepthMicro);
        RiverSign(riverSections.Calibration.NavigationDepthMicro);
        foreach(var reach in riverSections.Reaches.Values.OrderBy(r=>r.Link))
        {
            Assert.Equal(world.RiverGeometry[reach.Link].FlowRaw,reach.FlowRaw);
            Assert.Equal(3,reach.Samples.Count);
            if(!reach.WithinApproachSpan)outside++;
            RiverSign(reach.Link);RiverSign((long)reach.Edge.Value);RiverSign(reach.FlowRaw);
            foreach(var s in reach.Samples)
            {
                Assert.Equal(s.FirstWidthMicro+s.SecondWidthMicro,s.Section.WidthMicro);
                Assert.Equal(2L*s.DepthMicro,s.Section.MaximumDepthSumRaw);
                Assert.InRange(s.Section.EffectiveWidthMicro!.Value,1L,s.Section.WidthMicro);
                decimal target=(decimal)riverSections.Calibration.WidthMicro*riverSections.Calibration.DepthMicro*reach.FlowRaw/
                    (2m*SuefRiverTransverseGeometry.Scale*FoundationSpillNavigation.NavigationReferenceFlowRaw);
                decimal quantization=2m+(s.Section.WidthMicro+2m*s.DepthMicro+2m)/(2m*SuefRiverTransverseGeometry.Scale);
                Assert.InRange(target-s.Section.AreaMicro,0m,quantization);
                Assert.Equal((ulong)s.Section.EffectiveWidthMicro.Value,
                    SuefAquaticWidthCapacity.ForSection(s.Section,1_000_000UL));

                if(s.FirstWidthMicro!=s.SecondWidthMicro)asymmetric++;
                foreach(long value in new[]{(long)s.Index,s.First.RunMicro,s.First.RiseRaw,s.Second.RunMicro,s.Second.RiseRaw,
                    s.FirstWidthMicro,s.SecondWidthMicro,s.DepthMicro,s.Section.AreaMicro,s.Section.EffectiveWidthMicro!.Value})
                    RiverSign(value);
            }
            Assert.Equal(reach.Samples.Min(s=>s.Section.EffectiveWidthPico!.Value),reach.Limiting.Section.EffectiveWidthPico!.Value);
        }
        foreach(int id in riverSections.UnsupportedLinks)RiverSign(id);
        Console.WriteLine($"GA_RIVER_SECTION_DIGEST {Convert.ToHexString(riverDigest.GetHashAndReset())} reaches={riverSections.Reaches.Count} unsupported={riverSections.UnsupportedLinks.Count} outside_span={outside} asymmetric_samples={asymmetric} min_width={riverSections.Reaches.Values.Min(r=>r.MinimumWidthMicro)} max_depth={riverSections.Reaches.Values.Max(r=>r.Samples.Max(s=>s.DepthMicro))} min_effective={riverSections.Reaches.Values.Min(r=>r.Limiting.Section.EffectiveWidthMicro!.Value)} max_effective={riverSections.Reaches.Values.Max(r=>r.Limiting.Section.EffectiveWidthMicro!.Value)}");

        Console.WriteLine($"GA_EFFECTIVE_WATER_DIGEST {Convert.ToHexString(weightedDigest.GetHashAndReset())} d0={diagnosticDepth} min={minEffective} max={maxEffective} reduced={reduced}");

        Assert.Same(water,world.WaterGeometry);
        Assert.NotEmpty(water.Tiles);Assert.NotEmpty(water.Borders);
        int narrow=0,closed=0,interior=0,checkedPairs=0;
        var book=new SuefInteriorWaterTransit(water);
        foreach(var border in water.Borders.Values)
        {
            Assert.InRange(border.Wet.WidthMicro,0L,border.FullWidthMicro);
            Assert.True(border.Wet.AreaMicro>=0L);
            if(border.DirectPassage&&border.Wet.WidthMicro<border.FullWidthMicro)narrow++;
            if(!border.DirectPassage)closed++;
        }
        // Prioritize genuinely coastal/constricted water fans in the
        // bounded sample instead of the first tiles in ordinal order.
        var nearNarrow=water.Borders.Values.Where(b=>b.DirectPassage&&b.Wet.WidthMicro<b.FullWidthMicro)
            .SelectMany(b=>new[]{b.First,b.Second}).ToHashSet();
        foreach(var t in water.Tiles.Values.OrderByDescending(t=>nearNarrow.Contains(t.Cell)).ThenBy(t=>t.Cell.Value))
        {
            Assert.Equal(t.Faces.Count,t.Seams.Count);
            Assert.All(t.Seams,s=>Assert.True(s.Cut.WidthMicro>=0L&&s.Cut.AreaMicro>=0L));
            if(!t.Open||checkedPairs>=200)continue;
            var contacts=t.Faces.Select(f=>f.Edge).Distinct().Where(id=>water.Borders.TryGetValue(id,out var b)&&b.DirectPassage)
                .Select(id=>water.Borders[id]).ToArray();
            for(int i=0;i<contacts.Length;i++)
                for(int j=i+1;j<contacts.Length;j++)
                {
                    var a=contacts[i];var b=contacts[j];
                    long limit=Math.Min(a.Wet.WidthMicro,b.Wet.WidthMicro);
                    long capacity=t.CorridorWidthMicro(a.Edge,a.Quarters,b.Edge,b.Quarters);
                    Assert.InRange(capacity,0L,limit);
                    var weightedTile=weighted.Tiles[t.Cell];var wa=weighted.Borders[a.Edge];var wb=weighted.Borders[b.Edge];
                    var effective=weightedTile.EffectiveCorridor(a.Edge,wa.Quarters,b.Edge,wb.Quarters);
                    Assert.InRange(effective.WidthMicro,0L,capacity);
                    Assert.InRange(effective.WidthMicro,0L,Math.Min(wa.Wet.EffectiveWidthMicro!.Value,wb.Wet.EffectiveWidthMicro!.Value));
                    Assert.Equal(effective.WidthMicro,weightedTile.EffectiveCorridor(b.Edge,wb.Quarters,a.Edge,wa.Quarters).WidthMicro);
                    var precise=weightedTile.PreciseEffectiveCorridor(a.Edge,wa.Quarters,b.Edge,wb.Quarters);
                    Assert.InRange(precise.WidthQuanta,effective.WidthMicro*SuefGeometricWater.PicoPerMicro,
                        Math.Min(wa.Wet.EffectiveWidthPico!.Value,wb.Wet.EffectiveWidthPico!.Value));
                    Assert.Equal(precise.WidthQuanta,weightedTile.PreciseEffectiveCorridor(b.Edge,wb.Quarters,a.Edge,wa.Quarters).WidthQuanta);

                    var previous=a.First==t.Cell?a.Second:a.First;
                    var following=b.First==t.Cell?b.Second:b.First;
                    Assert.Equal(capacity>0,book.CanPass(previous,t.Cell,following));
                    Assert.Equal(capacity>0,book.CanPass(following,t.Cell,previous));
                    Assert.Equal(capacity,t.CorridorWidthMicro(b.Edge,b.Quarters,a.Edge,a.Quarters));
                    if(capacity<limit)
                    {
                        interior++;
                        var from=a.First==t.Cell?a.Second:a.First;
                        var to=b.First==t.Cell?b.Second:b.First;
                        var passage=book.Quote(from,t.Cell,to);
                        if(capacity==0)
                        {
                            Assert.Null(passage);
                        }
                        else
                        {
                            Assert.NotNull(passage);
                            Assert.Equal(capacity,passage.Geometry.WidthMicro);
                            Assert.Equal(capacity,passage.Geometry.Channels.Sum(p=>p.WidthMicro));
                            var reverse=book.Quote(to,t.Cell,from)!;
                            var forwardCargo=book.Allocate(passage,(ulong)capacity);
                            var reverseCargo=book.Allocate(reverse,(ulong)capacity);
                            var loads=book.Project(new[]{forwardCargo,reverseCargo});
                            Assert.NotEmpty(loads);
                            Assert.All(loads,p=>Assert.InRange(p.CargoMicro,1UL,checked(2UL*(ulong)p.WidthMicro)));
                            Console.WriteLine($"GA_WATER_INTERIOR_WITNESS tile={t.Cell.Value} entry={a.Edge.Value} exit={b.Edge.Value} width={capacity} border_limit={limit} channels={passage.Geometry.Channels.Count} shared_seams={loads.Count}");
                        }
                    }
                    checkedPairs++;
                }
        }
        Assert.True(narrow>0&&checkedPairs>0&&interior>0);
        Console.WriteLine($"GA_GEOMETRIC_WATER_DIGEST {world.Sha256Hex.ToUpperInvariant()} tiles={water.Tiles.Count} borders={water.Borders.Count} narrow={narrow} closed={closed} interior_limited={interior} pairs={checkedPairs}");
        Assert.Equal(world.Topology.Cells.Count,read.Count);
        Assert.All(read,t=>
        {
            Assert.True(t.HorizontalArea>0d);
            Assert.True(t.SurfaceArea+1e-12>=t.HorizontalArea);
            Assert.InRange(t.MeanGradient,0d,t.MaximumGradient+1e-12);
            Assert.InRange(t.RockFraction,0d,1d);
            Assert.Equal(t,world.GeometricTile(t.Cell));
        });
        var land=read.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
        Assert.NotEmpty(land);
        var steep=land.OrderByDescending(t=>t.MaximumGradient).First();
        var gentle=land.OrderBy(t=>t.MeanGradient).First();
        Assert.True(steep.MaximumGradient>gentle.MaximumGradient);
        var cell=world.Topology.Cells[checked((int)steep.Cell.Value-1)];
        var faces=cell.IncidentEdgeIds.SelectMany(id=>
        {
            var e=world.Topology.Edges[checked((int)id.Value-1)];
            return Enumerable.Range(0,4).Select(i=>SuefGeometricTerrain.Face(world.Geometry,world.Relief,
                cell.Id,id,e.IncidentVertexIds[0],e.IncidentVertexIds[1],i));
        }).ToArray();
        Assert.Equal(faces.Sum(f=>f.HorizontalArea),steep.HorizontalArea,10);
        Assert.Equal(faces.Sum(f=>f.SurfaceArea),steep.SurfaceArea,10);
        Assert.Equal(faces.Max(f=>f.Gradient),steep.MaximumGradient,12);
        Assert.Equal(faces.Sum(f=>f.HorizontalArea*f.RockCoverage)/faces.Sum(f=>f.HorizontalArea),steep.RockFraction,12);
        Assert.Equal(faces.Sum(f=>f.HorizontalArea*f.SlopeLoss)/faces.Sum(f=>f.HorizontalArea),steep.SlopeLossFraction,12);
        Assert.Equal(read.ToArray(),SuefGeometricTerrain.Read(world.Topology,world.Geometry,world.Relief).ToArray());
        Console.WriteLine(FormattableString.Invariant($"GA_GEOMETRIC_TERRAIN tiles={read.Count} land={land.Length} max_angle={steep.MaximumAngleDegrees:F3} steep_tile={steep.Cell.Value} rock_fraction={steep.RockFraction:F4} land_faces_over_60_tile_count={land.Count(t=>t.MaximumAngleDegrees>60d)}"));
    }

    [Fact]
    public void RiverMouthContinuationClipsActualFanAtDatum()
    {
        var exposed=SuefRiverMouthApproach.Measure(600_000,-200_000,400_000);
        Assert.True(exposed.RequiresContinuation);
        Assert.True(exposed.HasPositiveWater);
        Assert.Equal(200_000L,exposed.ExposedRunMicro!.Value);
        Assert.Equal(200_000L,exposed.ExposedDropSumRaw);
        Assert.Equal(1m/3m,exposed.ShoreFraction!.Value);
        var longer=SuefRiverMouthApproach.Measure(900_000,-200_000,400_000);
        Assert.Equal(300_000L,longer.ExposedRunMicro!.Value);
        Assert.Equal(exposed.ShoreFraction,longer.ShoreFraction);
        var shallow=SuefRiverMouthApproach.Measure(600_000,-200_000,100_000);
        Assert.Equal(400_000L,shallow.ExposedRunMicro!.Value);
        var direct=SuefRiverMouthApproach.Measure(600_000,10_000,400_000);
        Assert.False(direct.RequiresContinuation);
        Assert.Equal(0L,direct.ExposedRunMicro!.Value);
        var datum=SuefRiverMouthApproach.Measure(600_000,0,400_000);
        Assert.False(datum.RequiresContinuation);
        Assert.True(datum.HasPositiveWater);
        Assert.Equal(0m,datum.ShoreFraction!.Value);
        var point=SuefRiverMouthApproach.Measure(600_000,-200_000,0);
        Assert.True(point.RequiresContinuation);
        Assert.False(point.HasPositiveWater);
        Assert.Null(point.ShoreFraction);
        Assert.Null(point.ExposedRunMicro);
        var dry=SuefRiverMouthApproach.Measure(600_000,-200_000,-100_000);
        Assert.False(dry.HasPositiveWater);
        Assert.Null(dry.ExposedRunMicro);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefRiverMouthApproach.Measure(0,-1,1));
    }

    [Fact]
    public void MouthHydraulicPartitionConservesHeadAcrossDirectAndExplicitSeaContact()
    {
        var approach=SuefRiverMouthApproach.Measure(600_000,-200_000,400_000);
        var implicitRoot=SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,100_000,300_000,100_000,approach);
        Assert.Equal(SuefRiverMouthHydraulicPartition.Status.Resolved,implicitRoot.Kind);
        var p=implicitRoot.Geometry!.Value;
        Assert.Equal(600_000L,p.OldEdgeHeadSumRaw);
        Assert.Equal(0L,p.ExistingTerminalHeadSumRaw);
        Assert.Equal(400_000L,p.EdgeHeadSumRaw);
        Assert.Equal(200_000L,p.MouthHeadSumRaw);
        Assert.Equal(800_000L,p.TotalRunMicro);
        Assert.Equal(666_667L,p.EdgeUnitHeadSumRaw);
        Assert.Equal(1_000_000L,p.MouthUnitHeadSumRaw);
        Assert.Equal(750_000L,p.TotalUnitHeadSumRaw);
        var explicitContact=SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,300_000,300_000,100_000,approach);
        var q=explicitContact.Geometry!.Value;
        Assert.Equal(200_000L,q.ExistingTerminalHeadSumRaw);
        Assert.Equal(p.EdgeHeadSumRaw,q.EdgeHeadSumRaw);
        Assert.Equal(p.MouthHeadSumRaw,q.MouthHeadSumRaw);
        Assert.Equal(p.TotalHeadSumRaw,q.TotalHeadSumRaw);
        var intermediate=SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,200_000,300_000,100_000,approach);
        Assert.Equal(p.TotalHeadSumRaw,intermediate.Geometry!.Value.TotalHeadSumRaw);
        Assert.Equal(p.EdgeHeadSumRaw,intermediate.Geometry.Value.EdgeHeadSumRaw);
        Assert.Equal(SuefRiverMouthHydraulicPartition.Status.UnresolvedHead,
            SuefRiverMouthHydraulicPartition.Measure(600_000,250_000,100_000,300_000,100_000,approach).Kind);
        Assert.Equal(SuefRiverMouthHydraulicPartition.Status.UnresolvedHead,
            SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,400_000,300_000,100_000,approach).Kind);
        Assert.Equal(SuefRiverMouthHydraulicPartition.Status.UnresolvedStage,
            SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,100_000,300_000,110_000,approach).Kind);
        Assert.Equal(SuefRiverMouthHydraulicPartition.Status.DirectWater,
            SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,100_000,90_000,100_000,
                SuefRiverMouthApproach.Measure(600_000,10_000,400_000)).Kind);
        Assert.Equal(SuefRiverMouthHydraulicPartition.Status.BelowRunResolution,
            SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,100_000,100_001,100_000,
                SuefRiverMouthApproach.Measure(1,-1,400_000)).Kind);
    }

    [Fact]
    public void MouthDirectionalWorkInheritsOneGradientWithoutAddingSeaDistance()
    {
        var approach=SuefRiverMouthApproach.Measure(600_000,-200_000,400_000);
        var partition=SuefRiverMouthHydraulicPartition.Measure(600_000,700_000,100_000,300_000,100_000,approach).Geometry!.Value;
        Assert.Equal(800_000L,partition.TotalRunMicro);
        Assert.Equal(600_000L,partition.TotalHeadSumRaw);
        Assert.Equal(750_000L,partition.TotalUnitHeadSumRaw);
        var uniform=new FoundationRiverDirectionalRate(25_000,25_000);
        var flat=SuefMouthDirectionalWork.SplitAtShoreline(approach,uniform,25_000);
        Assert.Equal(50_000UL,flat.DownHalfMicro);
        Assert.Equal(flat.DownHalfMicro,flat.UpHalfMicro);
        Assert.Equal(400_000L,flat.OceanDistanceNumerator);
        Assert.Equal(600_000L,flat.OceanDistanceDenominator);
        var fractional=SuefMouthDirectionalWork.SplitAtShoreline(approach,new(25_001,25_002),25_000);
        Assert.Equal(50_002UL,fractional.DownHalfMicro);
        Assert.Equal(50_003UL,fractional.UpHalfMicro);
    }

    [Fact]
    public void MouthReceivingCorridorSharesOneApertureAndRespectsWetCuts()
    {
        SuefGeometricWater.Section Cut(long width)=>new(width,100,1)
            {EffectiveWidthPico=width,EffectiveWidthMicro=width};
        var edge=new StrategicEdgeId(1);
        var cell=new StrategicCellId(1);
        var exit=new SuefGeometricWater.Border(edge,cell,new(2),true,true,100,
            new[]{Cut(80),Cut(80),Cut(0),Cut(0)});
        var faces=new[]{
            new SuefGeometricWater.Face(0,new(2),0,Cut(0)),
            new SuefGeometricWater.Face(1,new(2),1,Cut(0)),
            new SuefGeometricWater.Face(2,edge,0,Cut(80)),
            new SuefGeometricWater.Face(3,edge,1,Cut(80))};
        var tile=new SuefGeometricWater.Tile(cell,0,true,faces,
            new[]{new SuefGeometricWater.Seam(0,2,Cut(80)),new(1,3,Cut(80))});
        Assert.Equal(100L,SuefMouthReceivingWater.Corridor(tile,new[]{0,1},exit,100));
        Assert.Equal(100L,SuefMouthReceivingWater.Corridor(tile,new[]{1,0},exit,100));
        var narrowed=tile with {Seams=new[]{new SuefGeometricWater.Seam(0,2,Cut(20)),new(1,3,Cut(15))}};
        Assert.Equal(35L,SuefMouthReceivingWater.Corridor(narrowed,new[]{0,1},exit,100));
        Assert.Equal(0L,SuefMouthReceivingWater.Corridor(tile with {Seams=Array.Empty<SuefGeometricWater.Seam>()},new[]{0,1},exit,100));
        Assert.Equal(0L,SuefMouthReceivingWater.Corridor(tile with {Open=false},new[]{0,1},exit,100));
        Assert.Equal(0L,SuefMouthReceivingWater.Corridor(tile,new[]{0,1},exit with {EqualDatum=false},100));
        Assert.Equal(80L,SuefMouthReceivingWater.Corridor(tile,new[]{2},exit,100));
        Assert.Throws<ArgumentException>(()=>SuefMouthReceivingWater.Corridor(tile,new[]{0,0},exit,100));
        var finite=new Dictionary<int,long>{{0,30},{1,40}};
        Assert.Equal(70L,SuefMouthReceivingWater.Corridor(tile,finite,exit,100));
        Assert.Equal(35L,SuefMouthReceivingWater.Corridor(narrowed,finite,exit,100));
        var bottleneck=SuefMouthReceivingWater.Certify(narrowed,finite,exit,100);
        Assert.Equal(35L,bottleneck.WidthPico);
        Assert.Equal(35L,bottleneck.Channels.Sum(ch=>ch.WidthQuanta));
        Assert.All(bottleneck.Channels,ch=>Assert.Equal(SuefGeometricWater.EffectiveScale,ch.WidthScale));
        var natural=new SuefGeometricWater.Reading(
            new Dictionary<StrategicCellId,SuefGeometricWater.Tile>{{cell,narrowed}},
            new Dictionary<StrategicEdgeId,SuefGeometricWater.Border>{{edge,exit}});
        var book=new SuefInteriorWaterTransit(natural,100_000_000UL);
        var downstream=book.AllocateShoreline(cell,new(2),finite,100,101,true)!;
        var upstream=book.AllocateShoreline(cell,new(2),finite,100,101,false)!;
        Assert.Equal(35L,downstream.WidthPico);
        Assert.Equal(101UL,downstream.Channels.Aggregate(0UL,(sum,ch)=>sum+ch.CargoMicro));
        Assert.Equal(downstream.OceanLoads.ToArray(),upstream.OceanLoads.ToArray());
        Assert.Equal(new[]{20L,15L},downstream.OceanLoads.Select(l=>l.WidthQuanta).ToArray());
        Assert.All(downstream.OceanLoads,load=>{
            var ocean=book.Profile(load,1_000_000,500_000,25_000);
            Assert.Equal(FoundationLogisticsResourceKind.InteriorWaterSeam,ocean.Resource.Kind);
            Assert.Equal(25_000UL,ocean.ForwardFreeHalfMicro);
            Assert.Equal(ocean.ForwardFreeHalfMicro,ocean.ReverseFreeHalfMicro);
        });
        Assert.Equal(new[]{20L,15L},bottleneck.Cut.Where(p=>p.WidthPico>0).Select(p=>p.WidthPico).ToArray());
        Assert.All(bottleneck.Cut,p=>Assert.Equal(SuefMouthReceivingWater.CutKind.InteriorSeam,p.Kind));
        var contactLimit=SuefMouthReceivingWater.Certify(tile,finite,exit,100);
        Assert.Equal(70L,contactLimit.WidthPico);
        Assert.All(contactLimit.Cut,p=>Assert.Equal(SuefMouthReceivingWater.CutKind.FaceContact,p.Kind));
        var sourceLimit=SuefMouthReceivingWater.Certify(tile,finite,exit,25);
        Assert.Equal(25L,sourceLimit.WidthPico);
        Assert.Equal(SuefMouthReceivingWater.CutKind.Aperture,Assert.Single(sourceLimit.Cut).Kind);
        var borderLimit=SuefMouthReceivingWater.Certify(tile,finite,exit with
            {Quarters=new[]{Cut(10),Cut(12),Cut(0),Cut(0)}},100);
        Assert.Equal(22L,borderLimit.WidthPico);
        Assert.All(borderLimit.Cut,p=>Assert.Equal(SuefMouthReceivingWater.CutKind.BorderQuarter,p.Kind));
        var opposite=tile with {Seams=tile.Seams.Reverse().Select(s=>s with
            {First=s.Second,Second=s.First}).ToArray()};
        var reversed=SuefMouthReceivingWater.Certify(opposite,finite,exit,100);
        Assert.Equal(contactLimit.Cut.ToArray(),reversed.Cut.ToArray());
        Assert.Equal(25L,SuefMouthReceivingWater.Corridor(tile,finite,exit,25));
        Assert.Equal(0L,SuefMouthReceivingWater.Corridor(tile,new Dictionary<int,long>(),exit,100));
        // A finite aperture that physically reaches an additional face
        // can bypass a narrow seam, without increasing the shared gate.
        var widerFootprint=new Dictionary<int,long>{{0,30},{1,40},{2,25}};
        Assert.Equal(60L,SuefMouthReceivingWater.Corridor(narrowed,widerFootprint,exit,100));
        Assert.Throws<ArgumentException>(()=>SuefMouthReceivingWater.Corridor(tile,new Dictionary<int,long>{{0,-1}},exit,100));
    }

    [Fact]
    public void MouthCommercialWorkStopsExactlyAtShoreline()
    {
        var edge=new FoundationRiverDirectionalRate(20_000,40_000);
        var approach=new SuefRiverMouthApproach.Reading(100,-30,70);
        var split=SuefMouthDirectionalWork.SplitAtShoreline(approach,edge,25_000);
        Assert.Equal(70L,split.OceanDistanceNumerator);
        Assert.Equal(100L,split.OceanDistanceDenominator);
        Assert.Equal(17_500UL,split.OceanHalfMicro);
        Assert.Equal(26_000UL,split.RiverDownHalfMicro);
        Assert.Equal(52_000UL,split.RiverUpHalfMicro);
        var other=SuefMouthDirectionalWork.SplitAtShoreline(approach,new(1,1),25_000);
        Assert.Equal(split.OceanHalfMicro,other.OceanHalfMicro);
        var direct=SuefMouthDirectionalWork.SplitAtShoreline(new(100,1,70),edge,25_000);
        Assert.Equal(25_000UL,direct.OceanHalfMicro);
        Assert.Equal(edge.DownstreamUnitCostMicro,direct.RiverDownHalfMicro);
        Assert.Equal(1L,direct.OceanDistanceNumerator);
        Assert.Equal(1L,direct.OceanDistanceDenominator);
        Assert.Throws<ArgumentException>(()=>SuefMouthDirectionalWork.SplitAtShoreline(new(100,-30,0),edge,25_000));
    }

    [Fact]
    public void FractionalSeaDistancePreservesOriginalAutonomyLaw()
    {
        const ulong q=FoundationMaritimeAutonomyPreview.DistanceScale;
        const ulong f=FoundationMaritimeAutonomyPreview.CapabilityScale;
        var both=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
        var rate=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly;
        foreach(var law in new[]{both,rate})
        foreach(ulong capability in new[]{f,2*f})
        foreach(ulong d in new[]{0UL,1UL,2UL,17UL,100UL})
            Assert.Equal(FoundationMaritimeAutonomyPreview.Quote(25_000,d,10,capability,law),
                FoundationMaritimeAutonomyPreview.QuoteFractional(25_000,d*q,10,capability,law));
        Assert.Equal(13_125UL,FoundationMaritimeAutonomyPreview.QuoteFractional(25_000,q/2,10,f,both));
        Assert.Equal(6_407UL,FoundationMaritimeAutonomyPreview.QuoteFractional(25_000,q/2,10,2*f,both));
        Assert.Equal(6_563UL,FoundationMaritimeAutonomyPreview.QuoteFractional(25_000,q/2,10,2*f,rate));
        Assert.True(FoundationMaritimeAutonomyPreview.QuoteFractional(25_000,3*q/2,10,f,both)>
            FoundationMaritimeAutonomyPreview.QuoteFractional(25_000,q/2,10,f,both)+
            FoundationMaritimeAutonomyPreview.Quote(25_000,1,10,f,both));
    }

    [Fact]
    public void TwoShorelineContactsUseOnlySharedNaturalOceanSeams()
    {
        SuefGeometricWater.Section Cut(long width)=>new(width,100,1)
            {EffectiveWidthPico=width,EffectiveWidthMicro=width};
        var water=new StrategicCellId(1);
        var firstRiver=new StrategicEdgeId(7);
        var secondRiver=new StrategicEdgeId(8);
        var faces=new[]{
            new SuefGeometricWater.Face(0,new(2),0,Cut(0)),
            new SuefGeometricWater.Face(1,new(2),1,Cut(0)),
            new SuefGeometricWater.Face(2,new(3),0,Cut(0)),
            new SuefGeometricWater.Face(3,new(3),1,Cut(0))};
        var tile=new SuefGeometricWater.Tile(water,0,true,faces,
            new[]{new SuefGeometricWater.Seam(0,2,Cut(20)),new(1,3,Cut(15))});
        var first=new Dictionary<int,long>{{0,30},{1,40}};
        var second=new Dictionary<int,long>{{2,40},{3,30}};
        var certificate=SuefMouthReceivingWater.CertifyBetween(tile,first,100,second,100);
        Assert.Equal(35L,certificate.WidthPico);
        Assert.Equal(35L,certificate.Cut.Sum(p=>p.WidthPico));
        Assert.Equal(35L,certificate.Channels.Sum(p=>p.WidthQuanta));
        Assert.Equal(12L,SuefMouthReceivingWater.CertifyBetween(tile,first,100,second,12).WidthPico);
        Assert.Equal(SuefMouthReceivingWater.CutKind.DestinationAperture,
            Assert.Single(SuefMouthReceivingWater.CertifyBetween(tile,first,100,second,12).Cut).Kind);
        Assert.Equal(0L,SuefMouthReceivingWater.CertifyBetween(tile,first,100,new Dictionary<int,long>(),100).WidthPico);
        Assert.Equal(0L,SuefMouthReceivingWater.CertifyBetween(tile with {Open=false},first,100,second,100).WidthPico);
        Assert.Equal(0L,SuefMouthReceivingWater.CertifyBetween(tile with
            {Seams=Array.Empty<SuefGeometricWater.Seam>()},first,100,second,100).WidthPico);
        // Same-face contact does not fabricate a serial ocean seam.
        var same= SuefMouthReceivingWater.CertifyBetween(tile,new Dictionary<int,long>{{0,10}},20,
            new Dictionary<int,long>{{0,8}},20);
        Assert.Equal(8L,same.WidthPico);
        Assert.Single(Assert.Single(same.Channels).Faces);
        var geometry=new SuefGeometricWater.Reading(
            new Dictionary<StrategicCellId,SuefGeometricWater.Tile>{{water,tile}},
            new Dictionary<StrategicEdgeId,SuefGeometricWater.Border>());
        var book=new SuefInteriorWaterTransit(geometry,100_000_000UL);
        var forward=book.AllocateShoreline(water,certificate,101,true);
        var reverse=book.AllocateShoreline(water,certificate,101,false);
        Assert.Equal(101UL,forward.Channels.Aggregate(0UL,(sum,ch)=>sum+ch.CargoMicro));
        Assert.Equal(forward.OceanLoads.ToArray(),reverse.OceanLoads.ToArray());
        foreach(var pair in forward.Channels.Zip(reverse.Channels))
            Assert.Equal(pair.First.Faces.ToArray(),pair.Second.Faces.Reverse().ToArray());
        var mouths=new Dictionary<(ulong,ulong),SuefPreparedAquaticFreight.ShorelineResource>
        {
            {(firstRiver.Value,water.Value),new(new(10,20,5,1,2),new(firstRiver,new(1)),100,first)},
            {(secondRiver.Value,water.Value),new(new(10,20,5,1,2),new(secondRiver,new(2)),100,second)}
        };
        var quotes=forward.OceanLoads.Select(load=>new FoundationLogisticsResourceQuote(
            book.Profile(load,1_000_000,500_000,25_000),1,load.CargoMicro,100,100)).ToArray();
        var transit=new SuefShorelineTransit(book,mouths,quotes);
        var a=FoundationMixedLocation.Water(FoundationAquaticLocation.River(firstRiver));
        var b=FoundationMixedLocation.Water(FoundationAquaticLocation.River(secondRiver));
        var at=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(water));
        Assert.True(transit.Allows(a,at,b));
        Assert.True(transit.Allows(b,at,a));
        Assert.False(transit.Allows(a,at,a));
        Assert.Equal(new FoundationWideMoney(100),transit.Price(a,at,b));
        Assert.Equal(transit.Price(a,at,b),transit.Price(b,at,a));
        FoundationMixedDirectedStep Step(FoundationMixedLocation from,FoundationMixedLocation to)=>
            new(from,to,FoundationMixedFreightLinkKind.Aquatic,null,null,null,null,1,0);
        FoundationMixedDeliveryReceipt Delivery(FoundationMixedLocation from,FoundationMixedLocation to)=>
            new(1,new(1U),101,from,to,new[]{Step(from,at),Step(at,to)},0,0);
        var downstream=Assert.Single(transit.ReadReceipts(new[]{Delivery(a,b)}));
        var upstream=Assert.Single(transit.ReadReceipts(new[]{Delivery(b,a)}));
        Assert.Equal(firstRiver,downstream.River);
        Assert.Equal(secondRiver,downstream.OtherRiver!.Value);
        Assert.False(downstream.Other.IsValid);
        Assert.True(downstream.TowardOcean);
        Assert.False(upstream.TowardOcean);
        Assert.Equal(forward.OceanLoads.ToArray(),downstream.Allocation.OceanLoads.ToArray());
        Assert.Equal(downstream.Allocation.OceanLoads.ToArray(),upstream.Allocation.OceanLoads.ToArray());
        mouths.Remove((secondRiver.Value,water.Value));
        var missing=new SuefShorelineTransit(book,mouths,quotes);
        Assert.False(missing.Allows(a,at,b));
        Assert.False(missing.Allows(b,at,a));
        Assert.Throws<InvalidOperationException>(()=>missing.ReadReceipts(new[]{Delivery(a,b)}));
    }
}
