using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedIndustrialConstructionTests
{
    [Theory]
    [InlineData(false,104729UL,48,false)]
    [InlineData(true,104729UL,48,false)]
    [InlineData(true,1618033UL,96,false)]
    [InlineData(true,1618033UL,96,true)]
    public void FourMilitaryFamiliesUseAcceptedCapitalWorkerTimeAndReplayWithoutUnits(bool maintenance,ulong seed,int physical,bool combined)
    {
        var modern=physical==96;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=modern},
            modern?SuefPlanetMorphologyLab.Model.GeologicalHistory:SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=modern?new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL):null;
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration);
        if(modern)world=world.PrepareConservedLakes();
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,
            allowVerifiedTierHydrology:modern,allowConservedLakes:modern);
        var electrical=new SuefElectricalPolicy(world.Topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,950_000U),1000UL,4,128L,true);
        var basket=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military
            .SelectMany(f=>new[]{new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL),
                new SuefIndustrialMaintenanceCoefficient(f,FoundationElectricityCommodity.Item,1_000_000_000UL)}));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
            new SuefCapitalDegradationResponse.Inertia(1UL,4UL),maintenanceOnly:true);
        var extensions=EnergyExtensions();
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true,industrialConstructionRate:2UL,
            industrialMaintenance:maintenance?basket:null,industrialEffects:maintenance?effects:null,
            electricalProductivityBonusMicro:combined?extensions.ProductivityBonusMicro:null,
            electricalFuel:combined?extensions.Fuel:null,dryCoolingFactorMicro:combined?extensions.DryCoolingFactorMicro:null,
            electricalMaintenance:combined?extensions.Maintenance:null);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var original=founders.Workers.Single(w=>w.Owner==config.Human);
        var occupied=founders.Workers.Where(w=>w.Owner!=config.Human).Select(w=>w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
        // Deliberate trusted test opening on actual ocean-facing land;
        // not a new founder policy or a grant of money, knowledge or capital.
        var coal=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Coal);
        // A full-profile fixture needs a food-producing hinterland. The
        // sole builder cannot feed himself while spending whole turns on work.
        // Select only actual adjacent land and natural productive quotes.
        (PhysicalTacticalTileId Tile,CommodityId Item,ulong Output)[] FoodNeighbors(PhysicalTacticalTileId site)
            =>world.Topology.Cells[checked((int)site.FineStrategicCellId.Value-1)].IncidentEdgeIds
                .Where(id=>provider.Logistics.HasFinanceableEdge(new(world.Topology.Parameters,id)))
                .Select(id=>world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Single(n=>n!=site.FineStrategicCellId))
                .Where(n=>world.SurfaceAt(n)==FoundationFineSurfaceKind.Land&&!occupied.Contains(n))
                .Select(n=>{
                    var tile=new PhysicalTacticalTileId(world.Topology.Parameters,n);
                    var best=provider.Primary.Crops.Values.Select(item=>(Item:item,
                        Output:provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput))
                        .OrderByDescending(q=>q.Output).ThenBy(q=>q.Item.Value).First();
                    return (Tile:tile,best.Item,best.Output);
                }).Where(q=>q.Output>0UL).OrderByDescending(q=>q.Output)
                .ThenBy(q=>q.Tile.FineStrategicCellId.Value).ToArray();

        var coast=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land&&!occupied.Contains(c.Id))
            .Where(c=>c.IncidentEdgeIds.Any(id=>provider.Logistics.HasFinanceableEdge(new(world.Topology.Parameters,id))&&
                world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Any(n=>
                    world.Geography.Ocean.Contains(n)&&world.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater)))
            // Full-profile fixture uses a real coastal coal deposit, not
            // an injected fuel lot. Preserve ordinary founder selection outside QA.
            .Where(c=>!combined||provider.Primary.Quote(new(world.Topology.Parameters,c.Id),
                PhysicalWorkerOccupation.Mining,coal).WholeTurnOutput>0UL)
            .Select(c=>{
                var tile=new PhysicalTacticalTileId(world.Topology.Parameters,c.Id);
                var best=provider.Primary.Crops.Values.Select(item=>(Item:item,
                    Output:provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput))
                    .OrderByDescending(q=>q.Output).ThenBy(q=>q.Item.Value).First();
                return (Tile:tile,best.Item,best.Output);
            }).Where(c=>!combined||FoodNeighbors(c.Tile).Length>0)
            .OrderByDescending(c=>c.Output).ThenBy(c=>c.Tile.FineStrategicCellId.Value).First();
        Assert.True(coast.Output>0UL);
        var province=donor.Boards.First(b=>b.Value.Contains(coast.Tile.FineStrategicCellId)).Key;
        var worker=new PhysicalWorkerRuntimeRecord(original.Id,original.Owner,province,coast.Item,coast.Output,
            PhysicalWorkerActivity.Producing,1_000_000U,coast.Tile,PhysicalWorkerOccupation.Agriculture,coast.Tile);
        var census=founders.Workers.Select(w=>w.Owner==config.Human?worker:w).ToList();
        if(combined)
        {
            var food=FoodNeighbors(coast.Tile);
            Assert.NotEmpty(food);
            ulong lastId=census.Max(w=>w.Id.Value);
            // Two physical producers, on separate adjacent plots when
            // available. No food grants, invented receipts or neutral H.
            for(int i=0;i<2;i++)
            {
                var plot=food[Math.Min(i,food.Length-1)];
                var region=donor.Boards.First(b=>b.Value.Contains(plot.Tile.FineStrategicCellId)).Key;
                census.Add(new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(checked(++lastId)),config.Human,
                    region,plot.Item,plot.Output,PhysicalWorkerActivity.Producing,1_000_000U,plot.Tile,
                    PhysicalWorkerOccupation.Agriculture,plot.Tile));
            }
        }
        var genesis=WorldState.SuefGenesisExploration.CreateRecomposed(world,config.Roster,
            new PhysicalWorkerRuntimeState(census,true,true),rules.Nutrition);
        var none=Array.Empty<SuefFounderStep>();
        var cycle=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=modern};
        if(maintenance&&!modern)
            VerifyCoupledProvinceIndustry(genesis,rules.Time,provider,rules.Settlement,cycle,worker,coast.Tile);
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,rules.Time,provider,rules.Settlement,cycle);
        if(maintenance)
        {
            // Actual solar construction before factories; no injected energy
            // or fabricated cash. Output remains subject to local geography.
            first=first.Advance(none,electricalFunding:new[]{new SuefElectricalFundingOrder(config.Human,coast.Tile,null,FoundationGeneratorFamily.Solar,1UL)},
                electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,1UL,null)});
            Assert.True(Assert.Single(first.State.Treasury.SuefElectricalProjects).Activated);
            Assert.Empty(first.Maintenance!.IndustrialElectricityShares);
        }
        var host=new SuefRecomposedCivilianHost(first,config.Human,new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4));
        var player=new SuefRecomposedPlayerSession(host);
        var foreign=first.State.Workers.Workers.First(w=>w.Owner!=config.Human);
        var families=SuefIndustrialFamilies.Military.ToArray();
        var funding=families.Select((f,i)=>new SuefIndustrialFundingOrder(config.Human,coast.Tile,f,i==0?3UL:1UL)).ToArray();
        var work=new SuefIndustrialWorkOrder(worker.Id,1UL);
        Assert.All(families,f=>Assert.True(SuefMilitaryIndustry.IsRecomposedSite(first.Fork(),provider,config.Human,coast.Tile,f)));
        Assert.True(first.State.Treasury.Get(config.Human).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(6UL));
        Assert.Empty(player.MilitaryIndustryCapacity());
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,industrialFunding:new[]{funding[0] with {Owner=foreign.Owner}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,industrialFunding:funding,industrialWork:new[]{work with {Worker=foreign.Id}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,industrialFunding:funding,industrialWork:new[]{work,work}));
        Assert.Throws<InvalidOperationException>(()=>player.Submit(first.Hash,none,industrialFunding:new[]{funding[0] with {Family=SuefIndustrialFamily.Metallurgy}}));
        Assert.Same(first,host.Current);
        var view=player.Submit(first.Hash,none,industrialFunding:funding,industrialWork:new[]{work});
        var pending=host.Current;
        Assert.Equal(4,view.Snapshot.OwnIndustrialProjects.Count);
        Assert.All(pending.State.Treasury.SuefIndustrialProjects,p=>Assert.False(p.Activated));
        Assert.Empty(player.MilitaryIndustryCapacity());
        var pendingReport=Assert.IsType<SuefPlayerIndustrialCapacityReport>(view.Snapshot.IndustrialCapacityReport);
        Assert.Empty(pendingReport.Nodes);Assert.Empty(pendingReport.Provinces);Assert.Empty(pendingReport.Families);
        var project=Assert.Single(pending.State.Treasury.SuefIndustrialProjects,p=>p.Id==1UL);
        Assert.Equal(1_500_000UL,project.RequiredWorkMicro);
        Assert.Equal(1_000_000UL,project.CompletedWorkMicro);
        var slice=Assert.Single(pending.Close.Physical.Timeline,s=>s.Worker==worker.Id);
        Assert.Equal(1UL,slice.IndustrialProjectId);Assert.Equal(1_000_000U,slice.DurationMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(6UL),
            pending.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled-
            first.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(first.Hash,none,industrialWork:new[]{work}));
        Assert.Empty(pending.Maintenance!.IndustrialElectricityShares);
        for(ulong id=1;id<=4;id++)
        {
            var opening=host.Current;
            player.Submit(opening.Hash,none,industrialWork:new[]{new SuefIndustrialWorkOrder(worker.Id,id)});
            if(maintenance)VerifyMaintenance(opening,host.Current,basket,effects);
        }
        if(maintenance)
        {
            var opening=host.Current;
            player.Submit(opening.Hash,none);
            VerifyMaintenance(opening,host.Current,basket,effects);
            var operated=host.Current;
            VerifyProvincialConsequences(opening,operated,provider,rules.Settlement,combined);
            var shares=operated.Maintenance!.IndustrialElectricityShares;
            Assert.Equal(4,shares.Count);
            Assert.All(shares,q=>Assert.True(q.MaintainedNumerator>0&&q.UnmetNumerator>0));
            Assert.DoesNotContain(operated.Sustainability!.Materials,m=>m.Asset.Industry.HasValue&&m.Item==FoundationElectricityCommodity.Item);
            var readiness=operated.ReadIndustrialOperatingCapacity(config.Human);
            Assert.Equal(4,readiness.Count);
            foreach(var row in readiness)
            {
                var power=Assert.Single(shares,q=>q.Asset.Industry==row.Installed.Family&&q.Asset.Node==row.Installed.Node);
                Assert.Equal(power.MaintainedNumerator,row.FulfilledNumerator);
                Assert.Equal((BigInteger)power.Asset.DemandMicro*power.Denominator,row.FulfilledDenominator);
                Assert.Equal(row.Installed.SurvivingMoneyMicro*row.FulfilledNumerator/row.FulfilledDenominator,row.Available);
                if(row.Installed.SurvivingMoneyMicro>0)Assert.True(row.Available<row.Installed.SurvivingMoneyMicro);
            }
            Console.WriteLine($"GA_OPERATING_MAINTENANCE01_READY installed={readiness.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.Installed.SurvivingMoneyMicro)} available={readiness.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.Available)} power_not_loss=true");
            Console.WriteLine($"GA_INDUSTRY07 grid_shares={shares.Count} surviving={player.MilitaryIndustryCapacity().Sum(p=>(long)p.SurvivingMoneyMicro)} exact_finance=true");
        }
        var built=host.Current;
        Assert.All(built.State.Treasury.SuefIndustrialProjects,p=>Assert.True(p.Activated));
        Assert.Equal(families,player.MilitaryIndustryCapacity().Select(c=>c.Family).ToArray());
        var surviving=player.MilitaryIndustryCapacity().Aggregate(BigInteger.Zero,(sum,c)=>sum+c.SurvivingMoneyMicro);
        if(maintenance)Assert.InRange(surviving,BigInteger.One,new BigInteger(6));
        else Assert.Equal(new BigInteger(6),surviving);
        Assert.Empty(built.ReadPlayer(foreign.Owner).Snapshot.OwnIndustrialProjects);
        var report=Assert.IsType<SuefPlayerIndustrialCapacityReport>(player.Read().Snapshot.IndustrialCapacityReport);
        Assert.Equal(built.State.Revision,report.SourceCycle);
        Assert.Equal(player.MilitaryIndustryCapacity().ToArray(),report.Nodes.ToArray());
        Assert.Equal(4,report.Families.Count);Assert.Equal(4,report.Provinces.Count);
        foreach(var row in report.Families)
        {
            var site=Assert.Single(report.Nodes,n=>n.Family==row.Family);
            var regional=Assert.Single(report.Provinces,p=>p.Capacity.Family==row.Family);
            Assert.Equal(row,regional.Capacity);
            Assert.Equal(built.ProvincePresence!.ProvinceOf(site.Node),regional.Province);
            Assert.Equal(site.SurvivingMoneyMicro,row.SurvivingMoneyMicro);
            Assert.Equal(site.FundedMoneyMicro,row.FundedMoneyMicro);
        }
        var foreignReport=Assert.IsType<SuefPlayerIndustrialCapacityReport>(built.ReadPlayer(foreign.Owner).Snapshot.IndustrialCapacityReport);
        Assert.Empty(foreignReport.Nodes);Assert.Empty(foreignReport.Families);Assert.Empty(foreignReport.Provinces);
        Assert.Empty(built.State.Warfare.Units);
        Assert.Equal(pending.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled,
            built.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        // Read-only batch planning from real surviving stock, never a
        // unit purchase. Exact budget is shared by two catalogue types.
        VerifyThroughput(built,config.Human,coast.Tile,province);
        if(!maintenance)
        {
            var extra=new SuefIndustrialFundingOrder(config.Human,coast.Tile,SuefIndustrialFamily.Infantry,3UL);
            var partly=built.Advance(none,industrialFunding:new[]{extra},
                industrialWork:new[]{new SuefIndustrialWorkOrder(worker.Id,5UL)});
            Assert.False(partly.State.Treasury.SuefIndustrialProjects.Single(p=>p.Id==5UL).Activated);
            Assert.Equal(new BigInteger(3),SuefMilitaryIndustry.Read(partly.State.Treasury,config.Human)
                .Single(c=>c.Family==SuefIndustrialFamily.Infantry).SurvivingMoneyMicro);
            var pooled=partly.Advance(none,industrialWork:new[]{new SuefIndustrialWorkOrder(worker.Id,5UL)});
            Assert.Equal(new BigInteger(6),SuefMilitaryIndustry.Read(pooled.State.Treasury,config.Human)
                .Single(c=>c.Family==SuefIndustrialFamily.Infantry).SurvivingMoneyMicro);
            VerifyThroughput(pooled,config.Human,coast.Tile,province);
            Assert.Empty(pooled.State.Warfare.Units);
        }
        var final=combined?ExerciseCombinedEnergy(built,provider,world,worker,config.Human,coast.Tile,coal,extensions,basket,effects):built;
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,final);stream.Position=0;
        var replay=SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,provider,rules.Settlement,cycle);
        Assert.Equal(final.Hash,replay.Hash);
        Assert.Equal(final.State.Treasury.SuefIndustrialProjects.ToArray(),replay.State.Treasury.SuefIndustrialProjects.ToArray());
        Assert.Equal(final.State.Treasury.SuefElectricalProjects.ToArray(),replay.State.Treasury.SuefElectricalProjects.ToArray());
        Assert.Equal(final.ReadIndustrialOperatingCapacity(config.Human).ToArray(),replay.ReadIndustrialOperatingCapacity(config.Human).ToArray());
        if(combined)
        {
            stream.Position=0;
            var missingUpkeep=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
                electricalConstruction:electrical,electricalOperation:true,industrialConstructionRate:2UL,
                industrialMaintenance:basket,industrialEffects:effects,electricalProductivityBonusMicro:extensions.ProductivityBonusMicro,
                electricalFuel:extensions.Fuel,dryCoolingFactorMicro:extensions.DryCoolingFactorMicro);
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,missingUpkeep,rules.Settlement,cycle));
            Console.WriteLine($"GA_ECONOMY_INTEGRATION03 physical={physical} cycle={final.State.Revision} plants={final.State.Treasury.SuefElectricalProjects.Count(p=>p.GeneratorId!=0UL)} lines={final.State.Treasury.SuefElectricalProjects.Count(p=>p.GeneratorId==0UL)} families=4 replay=true no_units=true");
        }
        Assert.Equal(0UL,genesis.Current.Revision);
        stream.Position=0;
        var disabled=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,disabled,rules.Settlement,cycle));
        if(maintenance)
        {
            stream.Position=0;
            var constructionOnly=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
                electricalConstruction:electrical,electricalOperation:true,industrialConstructionRate:2UL);
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,constructionOnly,rules.Settlement,cycle));
        }
        Console.WriteLine($"GA_INDUSTRY06 families={families.Length} projects={built.State.Treasury.SuefIndustrialProjects.Count} units={built.State.Warfare.Units.Count} replay=true");
        Console.WriteLine($"GA_ECONOMY_INTEGRATION02 seed={seed} physical={physical} regional=12 maintenance={maintenance} cycle={built.State.Revision} families={report.Families.Count} provincial_rows={report.Provinces.Count} replay=true");
    }

    private static SuefRecomposedEnergyExtensions EnergyExtensions()=>new(500_000U,
        new SuefElectricalFuelPolicy(new[]{
            new SuefElectricalFuelReference(FoundationGeneratorFamily.Thermal,
                FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Coal),1_000_000UL),
            new SuefElectricalFuelReference(FoundationGeneratorFamily.Nuclear,
                FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Uranium),1_000_000UL)}),
        500_000U,new SuefElectricalMaintenancePolicy(new CommodityId(2U),1_000_000UL,new(1UL,100UL)));

    private static SuefRecomposedFirstPublication ExerciseCombinedEnergy(SuefRecomposedFirstPublication built,
        SuefRecomposedCalendarProvider provider,SuefPreparedFaultWorld world,PhysicalWorkerRuntimeRecord worker,
        CivilizationId owner,PhysicalTacticalTileId node,CommodityId coal,SuefRecomposedEnergyExtensions extensions,
        SuefIndustrialMaintenancePolicy basket,SuefIndustrialEffectsPolicy effects)
    {
        var none=Array.Empty<SuefFounderStep>();
        var edge=built.Fork().KnownLand(owner).Crossings.Where(c=>c.A==node||c.B==node)
            .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First().Edge;
        var current=built.Advance(none,electricalFunding:new SuefElectricalFundingOrder[]{
            new(owner,node,null,FoundationGeneratorFamily.Thermal,1UL),
            new(owner,node,null,FoundationGeneratorFamily.Nuclear,1UL),
            new(owner,null,edge,null,1UL)},electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,2UL,null)});
        CheckClose(built,current);
        Assert.Empty(current.Close.Physical.ElectricalFuelDemand);
        var before=current;
        current=before.Advance(none,electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,3UL,null)});
        CheckClose(before,current);
        Assert.Single(current.Close.Physical.ElectricalFuelDemand);
        before=current;
        current=before.Advance(none,electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,null,edge)});
        CheckClose(before,current);
        Assert.Equal(2,current.Close.Physical.ElectricalFuelDemand.Count);
        Assert.Empty(current.Close.Electrical!.Close.Balance.Lines);
        before=current;
        var h=before.State.HumanEfficiency!.ReadProductionEfficiency(
            before.State.Workers.Workers.Single(w=>w.Id==worker.Id),before.State.Revision);
        var naturalCoal=provider.Primary.Quote(node,PhysicalWorkerOccupation.Mining,coal).WholeTurnOutput;
        Console.WriteLine($"GA_ECONOMY03_MINER_OPENING cycle={before.State.Revision} efficiency={h} natural_coal={naturalCoal} workers={before.State.Workers.Workers.Count}");
        Assert.True(h>0,"The actual preceding food market must sustain the future miner.");
        current=before.Advance(none,occupationOrders:new[]{new SuefLocalOccupationOrder(owner,worker.Id,node,PhysicalWorkerOccupation.Mining,coal)});
        CheckClose(before,current);
        Assert.Contains(current.Close.Physical.Calendar.Production,p=>p.Owner==owner&&p.Commodity==coal&&p.ProducedMicro>0UL);
        Assert.Contains(current.Close.Physical.Calendar.Production,p=>p.Owner==owner&&p.SliceOccupation==PhysicalWorkerOccupation.Agriculture&&p.ProducedMicro>0UL);
        var receipt=Assert.Single(current.Maintenance!.Buckets.SelectMany(b=>b.Shares),s=>s.Asset.FuelGeneratorId==2UL);
        Assert.True(receipt.MaintainedNumerator>0);
        before=current;
        current=before.Advance(none);
        CheckClose(before,current);
        var thermal=before.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==2UL);
        ulong cooled=1000UL*thermal.SurvivingMoneyMicro/thermal.FundedMoneyMicro*
            provider.ElectricalCooling!.Factor(node)/1_000_000UL;
        var available=(BigInteger)cooled*receipt.MaintainedNumerator/(receipt.Asset.DemandMicro*(BigInteger)receipt.Denominator);
        Assert.True(available>0);
        Assert.Single(current.Close.Electrical!.Close.Balance.Lines);
        Assert.All(current.State.Treasury.SuefElectricalProjects,p=>Assert.True(p.Activated));
        Assert.Contains(current.State.Treasury.SuefElectricalProjects,p=>!p.LossResidual.IsZero);
        Assert.Empty(current.State.Warfare.Units);
        Console.WriteLine($"GA_ECONOMY03_FUEL delivered_numerator={receipt.MaintainedNumerator} denominator={receipt.Denominator} thermal_available={available} exact_finance=true");
        return current;

        void CheckClose(SuefRecomposedFirstPublication opening,SuefRecomposedFirstPublication closed)
        {
            VerifyMaintenance(opening,closed,basket,effects);
            var claims=extensions.Maintenance.Project(opening.State.Treasury,world.Topology);
            Assert.Equal(claims,closed.Close.Physical.ElectricalMaintenanceDemand.ToArray());
            Assert.Equal(extensions.Maintenance.Close(opening.State.Treasury,closed.Close.Physical.Ending.Treasury,closed.Maintenance!),
                closed.State.Treasury.SuefElectricalProjects.ToArray());
            var actual=Assert.Single(closed.Close.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Owner==owner&&s.Supply.Site.Node==node);
            var priorFuel=opening.Maintenance!.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.FuelGeneratorId.HasValue)
                .ToDictionary(s=>s.Asset.FuelGeneratorId!.Value);
            var expected=opening.State.Treasury.SuefElectricalProjects.Where(p=>p.Activated&&p.GeneratorId!=0UL)
                .Aggregate(BigInteger.Zero,(sum,p)=>
                {
                    ulong natural=1000UL*(ulong)SuefNaturalGeneration.Factor((FoundationGeneratorFamily)p.Family,node,p.Edge,world.NaturalEnergy)/1_000_000UL;
                    natural=natural*p.SurvivingMoneyMicro/p.FundedMoneyMicro;
                    if(p.Family==(uint)FoundationGeneratorFamily.Thermal||p.Family==(uint)FoundationGeneratorFamily.Nuclear)
                    {
                        natural=natural*provider.ElectricalCooling!.Factor(node)/1_000_000UL;
                        if(!priorFuel.TryGetValue(p.GeneratorId,out var share))natural=0UL;
                        else natural=(ulong)((BigInteger)natural*share.MaintainedNumerator/(share.Asset.DemandMicro*(BigInteger)share.Denominator));
                    }
                    return sum+natural;
                });
            Assert.Equal(expected,new BigInteger(actual.Supply.AvailableMicro));
            Assert.Equal(closed.Close.Physical.Calendar.TotalProductionMicro,closed.Close.Physical.Market.TotalActiveCapacityMicroPerTurn);
        }
    }

    private static void VerifyThroughput(SuefRecomposedFirstPublication accepted,CivilizationId owner,
        PhysicalTacticalTileId node,StrategicCellId province)
    {
        var opening=accepted.State;
        var capacity=SuefMilitaryIndustry.Read(opening.Treasury,owner)
            .Single(c=>c.Node==node&&c.Family==SuefIndustrialFamily.Infantry).SurvivingMoneyMicro;
        if(capacity<2)
        {
            // Actual material loss can now be higher or lower than the
            // old mixed basket. Do not assume at least two surviving units.
            var unavailable=new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,2UL,
                new[]{new SuefMilitaryUnitNeed(new CommodityId(3U),1UL)});
            Assert.Throws<InvalidOperationException>(()=>SuefMilitaryIndustry.PlanOpeningThroughput(opening,
                new Dictionary<uint,SuefMilitaryUnitDefinition>{{1U,unavailable}},
                new[]{new SuefMilitaryPurchaseOrder(owner,node,province,1U)}));
            return;
        }
        SuefMilitaryUnitDefinition Type(uint id,ulong required)=>new(id,SuefIndustrialFamily.Infantry,1UL,required,
            new[]{new SuefMilitaryUnitNeed(new CommodityId(3U),1UL)});
        var definitions=new[]{Type(1,1UL),Type(2,checked((ulong)capacity-1UL))}.ToDictionary(d=>d.Id);
        var orders=new[]{new SuefMilitaryPurchaseOrder(owner,node,province,1U),
            new SuefMilitaryPurchaseOrder(owner,node,province,2U)};
        var plan=SuefMilitaryIndustry.PlanOpeningThroughput(opening,definitions,orders);
        var pool=Assert.Single(plan);
        Assert.Equal(capacity,pool.Available);Assert.Equal(capacity,pool.Committed);
        Assert.Equal(BigInteger.Zero,pool.Remaining);
        Assert.Equal(plan.ToArray(),SuefMilitaryIndustry.PlanOpeningThroughput(opening,definitions,orders.Reverse().ToArray()).ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryIndustry.PlanOpeningThroughput(opening,definitions,orders.Append(orders[0]).ToArray()));
        Assert.Same(opening,accepted.State);
        Assert.Empty(opening.Warfare.Units);
        var ready=accepted.ReadIndustrialOperatingCapacity(owner).Single(x=>x.Installed.Node==node&&x.Installed.Family==SuefIndustrialFamily.Infantry);
        if(ready.Available<capacity)
            Assert.Throws<InvalidOperationException>(()=>accepted.PlanIndustrialOperatingThroughput(definitions,orders));
        else Assert.Equal(plan.ToArray(),accepted.PlanIndustrialOperatingThroughput(definitions,orders).ToArray());
        Console.WriteLine($"GA_INDUSTRY08 available={capacity} pooled=true no_units=true");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitIndustrialStartupUsesExistingRulesAndRestoresWithoutMilitaryActivation(bool combined)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)},
            Rules=config.Rules with {Cycle=config.Rules.Cycle with {ExactCivilianMarket=true}}};
        var automation=new SuefRecomposedCollectiveDiscoveryRequest(Array.Empty<SuefRecomposedDiscoveryRequest>(),4);
        Assert.Throws<ArgumentException>(()=>config.StartRecomposedCivilian(SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000L,
            automation,industrialOperation:true));
        var extensions=combined?EnergyExtensions():null;
        var host=config.StartRecomposedCivilian(SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000L,
            automation,electricalOperation:true,industrialOperation:true,energyExtensions:extensions);
        var first=host.Current;
        Assert.True(first.IndustrialConstructionEnabled);
        Assert.NotNull(first.Close.Electrical);
        Assert.NotNull(first.Close.Physical.IndustrialDemand);
        Assert.Empty(first.State.Warfare.Units);
        var worker=first.State.Workers.Workers.Single(w=>w.Owner==config.Human);
        var none=Array.Empty<SuefFounderStep>();
        var next=first.Advance(none,industrialFunding:new[]{new SuefIndustrialFundingOrder(config.Human,worker.TacticalTileId!.Value,SuefIndustrialFamily.Infantry,1UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(worker.Id,1UL)});
        Assert.True(Assert.Single(next.State.Treasury.SuefIndustrialProjects).Activated);
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,next);stream.Position=0;
        var restored=config.RestoreRecomposedCivilian(stream,SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000L,
            electricalOperation:true,industrialOperation:true,energyExtensions:extensions);
        Assert.Equal(next.Hash,restored.Hash);
        if(combined)
        {
            stream.Position=0;
            Assert.Throws<InvalidDataException>(()=>config.RestoreRecomposedCivilian(stream,SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000L,
                electricalOperation:true,industrialOperation:true));
        }
        Assert.Empty(restored.State.Warfare.Units);
    }

    // Actual installed industry and solar grid, with an accepted prior
    // opening. The native result is comparison only, not a market input.
    private static void VerifyProvincialConsequences(SuefRecomposedFirstPublication opening,
        SuefRecomposedFirstPublication accepted,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,bool combined)
    {
        var physical=accepted.Close.Physical;
        ulong cycle=accepted.State.Revision;
        var logistics=physical.CaptureRecomposedSettlementLogistics(provider.Logistics,opening);
        var local=SuefProvinceLocalEconomy.Prepare(cycle,physical.Market,opening.ProvincePresence!.ProvinceOf,
            logistics.Land.Values.Select(SuefProvinceGroundAdmission.From));
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var graph=SuefProvinceGroundCorridors.Prepare(local,
            logistics.Land.Values.Select(SuefProvinceGroundCostAdmission.From),
            history:SuefProvinceConsumptionHistory.Capture(opening),sharedDemand:shared);
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,graph.TransitQuotes,
            graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var taxes=settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
        var plan=SuefProvinceSharedMarket.Clear(cycle,graph.AccessQuotes,shared.Pools,graph.PoolAccess,
            network,settlement.Cargo,taxes,boundedCapacity:true);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,physical.Market,plan.Market,settlement.Cargo,true);
        var flow=graph.AuditGroundFlows(plan,endpoints);
        SuefProvinceFinancialClose close;
        try{close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);}
        catch(InvalidOperationException e) when(combined&&e.Message.StartsWith("Provincial close blocked:",StringComparison.Ordinal))
        {
            Console.WriteLine($"GA_PROVINCE_ECON07E8_INSTALLED physical={provider.World.Topology.Parameters.M} status={e.Message.Replace(' ','_')}");
            return;
        }
        var grid=accepted.Close.Electrical!;
        var consequence=SuefProvinceConsequences.Read(physical,plan.Market,endpoints,close,provider,settlement.Demand,grid);
        var replay=SuefProvinceConsequences.Read(physical,plan.Market,endpoints,close,provider,settlement.Demand,grid);
        var oldTracking=SuefRecomposedMaintenance.Advance(physical,cycle,provider,consequence.Consumption.Maintenance);
        var oldFinance=SuefRecomposedMaintenance.ReadFinance(physical,cycle,consequence.Credits,grid,consequence.Consumption.Maintenance!);
        Assert.Equal(oldTracking!.Entries.ToArray(),consequence.CapitalTracking!.Entries.ToArray());
        Assert.Equal(oldFinance.Materials.ToArray(),consequence.Sustainability!.Materials.ToArray());
        Assert.Equal(oldFinance.Finances.ToArray(),consequence.Sustainability.Finances.ToArray());
        Assert.Equal(cycle,consequence.SourceCycle);
        Assert.Equal(consequence.CapitalTracking!.Entries.ToArray(),replay.CapitalTracking!.Entries.ToArray());
        var industrialLoss=consequence.IndustrialLoss??throw new InvalidOperationException("Expected actual industrial loss proposal.");
        Assert.Equal(industrialLoss.ToArray(),replay.IndustrialLoss!.ToArray());
        Assert.Equal(consequence.Sustainability!.Finances.ToArray(),replay.Sustainability!.Finances.ToArray());
        Assert.Equal(consequence.Sustainability.Materials.ToArray(),replay.Sustainability.Materials.ToArray());
        Assert.Equal(accepted.Maintenance!.IndustrialElectricityShares.ToArray(),
            consequence.Consumption.Maintenance!.IndustrialElectricityShares.ToArray());
        Assert.DoesNotContain(consequence.Sustainability.Materials,m=>m.Asset.Industry.HasValue&&m.Item==FoundationElectricityCommodity.Item);
        Assert.Equal(physical.Beginning.Treasury.SuefIndustrialProjects.Count,industrialLoss.Count);
        Assert.Equal(close.GrossScaled-close.FreightScaled+grid.Close.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.CreditScaled),
            consequence.Credits.Values.Aggregate(BigInteger.Zero,(sum,c)=>sum+c));
        foreach(var finance in consequence.Sustainability.Finances)
            Assert.Equal(consequence.Consumption.Maintenance.Buckets.Where(b=>b.Owner==finance.Owner)
                .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled)+grid.Close.Finances.Single(f=>f.Owner==finance.Owner).BurdenScaled,finance.BurdenScaled);
        if(provider.ElectricalMaintenance is not null)
        {
            Assert.NotNull(consequence.ElectricalLoss);
            Assert.Equal(consequence.ElectricalLoss!.ToArray(),replay.ElectricalLoss!.ToArray());
        }
        Assert.Equal(opening.Hash,new CanonicalWorldStateHasher().Compute(physical.Beginning));
        Assert.Equal(accepted.Hash,new CanonicalWorldStateHasher().Compute(accepted.State));
        Console.WriteLine($"GA_PROVINCE_ECON07E8_INSTALLED physical={provider.World.Topology.Parameters.M} industrial={industrialLoss.Count} electrical={consequence.ElectricalLoss?.Count??0} power_shares={consequence.Consumption.Maintenance.IndustrialElectricityShares.Count} local_searches={graph.LocalSearches} coarse_searches={plan.CoarseSearches} status=qualified");
    }

    private static void VerifyMaintenance(SuefRecomposedFirstPublication opening,SuefRecomposedFirstPublication closed,
        SuefIndustrialMaintenancePolicy basket,SuefIndustrialEffectsPolicy effects)
    {
        var expected=basket.Project(opening.State.Treasury);
        var actual=closed.Close.Physical.IndustrialDemand!;
        Assert.Equal(expected.Contributions.ToArray(),actual.Contributions.ToArray());
        var reading=closed.Maintenance!;
        var shares=reading.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.Industry.HasValue)
            .Concat(reading.IndustrialElectricityShares).ToArray();
        Assert.Equal(expected.Contributions.Count(c=>c.DemandMicro>0),shares.Length);
        foreach(var c in expected.Contributions.Where(c=>c.DemandMicro>0))
        {
            var share=Assert.Single(shares,s=>s.Asset.Owner==c.Owner&&s.Asset.Node==c.Node&&s.Asset.Industry==c.Family&&s.Asset.Item==c.Item);
            Assert.Equal(c.DemandMicro,share.Asset.DemandMicro);
            Assert.Equal((BigInteger)c.DemandMicro*share.Denominator,share.MaintainedNumerator+share.UnmetNumerator);
        }
        var grid=closed.Close.Electrical!.Close;
        foreach(var finance in closed.Sustainability!.Finances)
        {
            var cargo=reading.Buckets.Where(b=>b.Owner==finance.Owner).Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
            var electricity=grid.Finances.Single(f=>f.Owner==finance.Owner).BurdenScaled;
            Assert.Equal(cargo+electricity,finance.BurdenScaled);
            Assert.Equal(finance.BurdenScaled,closed.State.Treasury.Get(finance.Owner).TotalSuefMaintenanceDebitsScaled-
                opening.State.Treasury.Get(finance.Owner).TotalSuefMaintenanceDebitsScaled);
        }
        Assert.DoesNotContain(closed.Sustainability.Materials,m=>m.Asset.Industry.HasValue&&m.Item==FoundationElectricityCommodity.Item);
        var losses=effects.Close(opening.State,closed.Close.Physical.Ending,closed.Sustainability.Materials);
        Assert.Equal(losses,closed.State.Treasury.SuefIndustrialProjects.ToArray());
        foreach(var p in closed.State.Treasury.SuefIndustrialProjects)
        {
            var prior=opening.State.Treasury.SuefIndustrialProjects.Single(a=>a.Id==p.Id);
            if(!prior.Activated){Assert.Equal(0UL,p.LostMoneyMicro);Assert.Equal(BigInteger.Zero,p.LossResidual);}
            Assert.Equal(prior.FundedMoneyMicro,p.FundedMoneyMicro);
        }
    }

    // Same real coast and explicit small policy as the native G48
    // fixture. Entirely independent provincial cash, grid and history.
    private static void VerifyCoupledProvinceIndustry(WorldState.SuefGenesisExploration genesis,
        SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        PhysicalWorkerRuntimeRecord worker,PhysicalTacticalTileId site)
    {
        var owner=worker.Owner;
        var first=SuefProvinceStationaryPublication.Publish(genesis,time,provider,settlement,policy,4096);
        Assert.Empty(first.ReadIndustrialOperatingCapacity(owner));
        var solar=first.Advance(electricalFunding:new[]{new SuefElectricalFundingOrder(owner,site,null,FoundationGeneratorFamily.Solar,1UL)},
            electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,1UL,null)});
        Assert.True(Assert.Single(solar.State.Treasury.SuefElectricalProjects).Activated);
        Assert.Empty(solar.Consequences.Consumption.Maintenance!.IndustrialElectricityShares);
        VerifyIndustryFinance(first,solar,owner,1UL);
        var families=SuefIndustrialFamilies.Military.ToArray();
        Assert.All(families,f=>Assert.True(SuefMilitaryIndustry.IsRecomposedSite(solar.Fork(),provider,owner,site,f)));
        // Fund all families at once; each needs half a worker-turn.
        // The unspent half produces as before. No injected food or cash.
        var orders=families.Select(f=>new SuefIndustrialFundingOrder(owner,site,f,1UL)).ToArray();
        var current=solar.Advance(industrialFunding:orders);
        var player=new SuefProvincePlayerSession(solar,owner);
        var openingView=player.Read();
        var other=genesis.Current.Civilizations.Civilizations.First(o=>o!=owner);
        Assert.Throws<ArgumentException>(()=>player.Submit(solar.Hash,Array.Empty<SuefFounderStep>(),
            industrialFunding:new[]{new SuefIndustrialFundingOrder(other,site,families[0],1UL)}));
        Assert.Same(openingView,player.Read());
        Assert.Equal(current.Hash,player.Submit(solar.Hash,Array.Empty<SuefFounderStep>(),industrialFunding:orders).OpeningHash);
        Assert.Equal(4,player.Read().Snapshot.OwnIndustrialProjects.Count);
        Assert.Equal(4,current.State.Treasury.SuefIndustrialProjects.Count);
        Assert.All(current.State.Treasury.SuefIndustrialProjects,p=>Assert.False(p.Activated));
        Assert.Empty(current.ReadIndustrialOperatingCapacity(owner));
        VerifyIndustryFinance(solar,current,owner,4UL);
        for(ulong id=1;id<=4;id++)
        {
            var opening=current;
            var assignment=new SuefIndustrialWorkOrder(worker.Id,id);
            current=opening.Advance(industrialWork:new[]{assignment});
            Assert.Equal(current.Hash,player.Submit(opening.Hash,Array.Empty<SuefFounderStep>(),industrialWork:new[]{assignment}).OpeningHash);
            Assert.Equal(current.Hash,opening.Advance(industrialWork:new[]{assignment}).Hash);
            var built=current.State.Treasury.SuefIndustrialProjects.Single(p=>p.Id==id);
            Assert.True(built.Activated);
            Assert.Equal(500_000UL,built.CompletedWorkMicro);
            Assert.Equal(1UL,built.SurvivingMoneyMicro);
            Assert.DoesNotContain(current.Consequences.Consumption.Maintenance!.IndustrialElectricityShares,
                s=>s.Asset.Industry==built.Family);
            Assert.Equal(BigInteger.Zero,current.ReadIndustrialOperatingCapacity(owner).Single(r=>r.Installed.Family==built.Family).Available);
            VerifyIndustryFinance(opening,current,owner,0UL);
        }
        var operated=current.Advance();
        Assert.Equal(operated.Hash,current.Advance().Hash);
        var maintenance=operated.Consequences.Consumption.Maintenance!;
        var shares=maintenance.IndustrialElectricityShares;
        Assert.Equal(4,shares.Count);
        Assert.All(shares,s=>Assert.True(s.MaintainedNumerator>0&&s.UnmetNumerator>0));
        var claims=provider.IndustrialMaintenance!.Project(current.State.Treasury).Contributions.Where(c=>c.DemandMicro>0UL).ToArray();
        var attributed=maintenance.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.Industry.HasValue)
            .Concat(shares).ToArray();
        Assert.Equal(claims.Length,attributed.Length);
        foreach(var claim in claims)
        {
            var receipt=Assert.Single(attributed,s=>s.Asset.Owner==claim.Owner&&s.Asset.Node==claim.Node&&
                s.Asset.Industry==claim.Family&&s.Asset.Item==claim.Item);
            Assert.Equal(claim.DemandMicro,receipt.Asset.DemandMicro);
            Assert.Equal((BigInteger)claim.DemandMicro*receipt.Denominator,receipt.MaintainedNumerator+receipt.UnmetNumerator);
        }
        var sustainability=operated.Consequences.Sustainability!;
        Assert.DoesNotContain(sustainability.Materials,m=>m.Asset.Industry.HasValue&&m.Item==FoundationElectricityCommodity.Item);
        Assert.Equal(provider.IndustrialEffects!.Close(current.State,operated.State,sustainability.Materials),
            operated.State.Treasury.SuefIndustrialProjects.ToArray());
        var capacity=operated.ReadIndustrialOperatingCapacity(owner);
        Assert.Equal(4,capacity.Count);
        Assert.All(capacity,r=>
        {
            var share=Assert.Single(shares,s=>s.Asset.Industry==r.Installed.Family);
            Assert.Equal(share.MaintainedNumerator,r.FulfilledNumerator);
            Assert.Equal((BigInteger)share.Asset.DemandMicro*share.Denominator,r.FulfilledDenominator);
            Assert.Equal(r.Installed.SurvivingMoneyMicro*r.FulfilledNumerator/r.FulfilledDenominator,r.Available);
            if(r.Installed.SurvivingMoneyMicro>0)Assert.True(r.Available<r.Installed.SurvivingMoneyMicro);
        });
        Assert.Empty(operated.State.Warfare.Units);
        Assert.Empty(operated.ReadIndustrialOperatingCapacity(genesis.Current.Civilizations.Civilizations.First(o=>o!=owner)));
        VerifyIndustryFinance(current,operated,owner,0UL);
        Assert.Throws<InvalidOperationException>(()=>operated.Advance(industrialWork:new[]{new SuefIndustrialWorkOrder(worker.Id,1UL)}));
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(first.State));
        Assert.Equal(0UL,genesis.Current.Revision);
        Console.WriteLine($"GA_PROVINCE_ECON07F6_INDUSTRY cycle={operated.State.Revision} families={capacity.Count} installed={capacity.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Installed.SurvivingMoneyMicro)} available={capacity.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Available)} power_shares={shares.Count} power_not_loss=true own_cash=true replay=true");
    }

    private static void VerifyIndustryFinance(SuefProvinceStationaryPublication opening,
        SuefProvinceStationaryPublication accepted,CivilizationId investor,ulong funding)
    {
        var grid=accepted.Electrical!.Close;
        foreach(var finance in accepted.Consequences.Sustainability!.Finances)
        {
            var owner=finance.Owner;
            var prior=opening.State.Treasury.Get(owner);
            var account=accepted.State.Treasury.Get(owner);
            var power=grid.Finances.Single(f=>f.Owner==owner);
            var goods=accepted.Finance.Treasuries.Where(t=>t.Owner==owner).Aggregate(BigInteger.Zero,(sum,t)=>sum+t.TotalScaled);
            var material=accepted.Consequences.Consumption.Maintenance!.Buckets.Where(b=>b.Owner==owner)
                .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
            var debit=owner==investor?GlobalArenaMoneyScale.FromMoneyMicro(funding):BigInteger.Zero;
            Assert.Equal(goods+power.CreditScaled,accepted.Consequences.Credits[owner]);
            Assert.Equal(material+power.BurdenScaled,finance.BurdenScaled);
            Assert.Equal(prior.CashScaled+goods+power.CreditScaled-debit-finance.BurdenScaled,account.CashScaled);
            Assert.Equal(finance.NetBalanceScaled,account.CashScaled);
            Assert.Equal(prior.TotalInfrastructureInvestmentScaled+debit,account.TotalInfrastructureInvestmentScaled);
            Assert.Equal(prior.TotalSuefMaintenanceDebitsScaled+finance.BurdenScaled,account.TotalSuefMaintenanceDebitsScaled);
        }
        Assert.Equal(accepted.Hash,new CanonicalWorldStateHasher().Compute(accepted.Fork().Current));
    }
}
