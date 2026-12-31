using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLaborGenesisGrowthTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EarnedCashPurchasesWorkersWithoutDuplicatingLocalExplorationTime(bool explicitAdmission)
    {
        const ulong seed=104729UL,u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(u,u/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:explicitAdmission,
            wildConstructionCollection:explicitAdmission,wildTravelCollection:explicitAdmission);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var initial=new CanonicalWorldStateHasher().Compute(genesis);
        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids);
        Assert.True(first.State.PurchasedDemography.IsInitialized);
        Assert.Empty(first.GrowthReservations);
        Assert.All(first.State.PurchasedDemography.Accounts,row=>Assert.Equal(0UL,row.PurchasedWorkers));
        var unit=new BigInteger(rules.Growth.InitialMoneyMicro);
        var debit=unit*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var opening=first;
        if(explicitAdmission)
        {
            // Commissioning is not a production order. Admit all founders
            // immediately on the next close so earned savings are genuine
            // and there is no deliberate idle/starvation close.
            var orders=first.State.Workers.Workers.Select(w=>
            {
                var tile=w.TacticalTileId!.Value;
                var crop=provider.Primary.Crops.Values.OrderByDescending(c=>
                    provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                    .ThenBy(c=>c.Value).First();
                return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
            }).ToArray();
            var calendar=SuefPhysicalCalendar.EvaluateRecomposed(first.Fork(),Array.Empty<SuefFounderStep>(),time,
                rules.Settlement.Demand,provider,first,occupationOrders:orders);
            Assert.Contains(calendar.Calendar.Production,r=>r.ProducedMicro>0UL);
            // Detached audit on actual verified ordinary production.
            // This G48 profile is a test scale only; #2092 qualifies G96.
            var fullArea=world.Topology.Cells.Aggregate(BigInteger.Zero,(sum,c)=>
                sum+SuefGeometricProductiveArea.HorizontalFanWeightForAudit(world,c.Id)*SuefGeometricProductiveArea.Scale)/world.Topology.Cells.Count;
            var trial=SuefTerritorialTrialCalibration.PlanAForAudit(fullArea);
            var auditHash=new CanonicalWorldStateHasher().Compute(first.State);
            var territorial=SuefTerritorialClaimAudit.Read(calendar,provider,trial);
            Assert.NotEmpty(territorial);
            int parity=0,conflicts=0;
            foreach(var tile in territorial)
            {
                var group=Assert.Single(tile.Groups);
                Assert.Equal(first.State.ProductiveInfrastructure.Read(group.Asset.Target).ActivatedCapitalMoneyMicro,group.Asset.Commissioned);
                var effort=calendar.Timeline.Where(r=>r.Node==tile.Node&&r.Activity==PhysicalWorkerActivity.Producing)
                    .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.DurationMicro);
                Assert.Equal(effort,group.Claim.EffortMicro);
                if(tile.Gradual is null){conflicts++;continue;}
                var actual=calendar.Calendar.Production.Where(r=>r.Node==tile.Node&&r.Owner==group.Asset.Owner)
                    .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ProducedMicro);
                Assert.Equal(actual,Assert.Single(tile.Gradual.Sites).OutputMicro);
                Assert.Equal(actual,Assert.Single(tile.Scarcity!.Sites).OutputMicro);
                parity++;
            }
            Assert.True(parity>0);
            Assert.Equal(auditHash,new CanonicalWorldStateHasher().Compute(first.State));
            Console.WriteLine($"GA_TERRITORIAL05_NATIVE_PASS groups={territorial.Count} parity={parity} conflicts={conflicts} readonly=true");

            // Revised detached quote on exactly the same verified calendar.
            // G48 reference is a resolution-specific test, not a G96 constant.
            var revised= SuefLevelTerritorialClaimAudit.Read(calendar,provider,ladder,fullArea);
            Assert.Equal(territorial.Count,revised.Count);
            int revisedFeasible=0,revisedConflicts=0;
            foreach(var revisedTile in revised)
            {
                var asset=Assert.Single(revisedTile.Groups);
                var priorGroup=Assert.Single(territorial.Single(t=>t.Node==revisedTile.Node).Groups);
                Assert.Equal(priorGroup.Asset,asset.Stock);
                Assert.Equal(priorGroup.Claim.EffortMicro,asset.Asset.Effort);
                Assert.Equal(priorGroup.Claim.WorkNumerator,asset.Asset.Work);
                if(revisedTile.Response is null)
                {
                    revisedConflicts++;
                    Assert.Empty(revisedTile.Workers);
                    continue;
                }
                var quote=Assert.Single(revisedTile.Response.Sites);
                var creditedWorker=Assert.Single(revisedTile.Workers);
                Assert.Equal(asset.Asset.Work,creditedWorker.Work);
                Assert.Equal(asset.Asset.Effort,new BigInteger(creditedWorker.Effort));
                Assert.Equal(quote.Output,creditedWorker.Goods);
                revisedFeasible++;
            }
            Assert.True(revisedFeasible>0);
            Assert.Equal(auditHash,new CanonicalWorldStateHasher().Compute(first.State));
            Console.WriteLine($"GA_TERRITORIAL09_NATIVE groups={revised.Count} feasible={revisedFeasible} conflicts={revisedConflicts} readonly=true attributed=true");
            var densityOne= SuefLevelTerritorialClaimAudit.ReadAtDensity(calendar,provider,ladder,fullArea,1,500_000);
            Assert.Equal(revised.Count,densityOne.Count);
            int densityOneFeasible=0,densityOneConflicts=0;
            foreach(var densityOneTile in densityOne)
            {
                var densityOneGroup=Assert.Single(densityOneTile.Groups);
                var baselineGroup=Assert.Single(revised.Single(t=>t.Node==densityOneTile.Node).Groups);
                Assert.Equal(baselineGroup.Stock,densityOneGroup.Stock);
                Assert.Equal(baselineGroup.Asset,densityOneGroup.Asset);
                Assert.True(densityOneGroup.Claim.InstalledArea>=baselineGroup.Claim.InstalledArea);
                if(densityOneTile.Response is null)
                {
                    densityOneConflicts++;
                    Assert.Empty(densityOneTile.Workers);
                    continue;
                }
                densityOneFeasible++;
                Assert.Equal(Assert.Single(densityOneTile.Response.Sites).Output,
                    densityOneTile.Workers.Aggregate(BigInteger.Zero,(sum,w)=>sum+w.Goods));
            }
            Assert.Equal(densityOne.Count,densityOneFeasible+densityOneConflicts);
            Assert.Equal(auditHash,new CanonicalWorldStateHasher().Compute(first.State));
            Console.WriteLine($"GA_TERRITORIAL10_NATIVE groups={densityOne.Count} feasible={densityOneFeasible} conflicts={densityOneConflicts} readonly=true");


            var continuous=SuefContinuousTerritorialClaimAudit.Read(calendar,provider,ladder,fullArea,
                FoundationTerritorialProductionPolicy.SurfaceCandidate());
            Assert.Equal(territorial.Count,continuous.Count);
            BigInteger oldGoods=0,newGoods=0;
            foreach(var pressureTile in continuous)
            {
                var pressureGroup=Assert.Single(pressureTile.Groups);
                var oldGroup=Assert.Single(territorial.Single(t=>t.Node==pressureTile.Node).Groups);
                Assert.Equal(oldGroup.Asset,pressureGroup.Stock);
                Assert.Equal(oldGroup.Claim.EffortMicro,pressureGroup.Use.Asset.Effort);
                Assert.Equal(oldGroup.Claim.WorkNumerator,pressureGroup.Use.Asset.Work);
                var quote=Assert.Single(pressureTile.Response.Sites);
                var attributed=Assert.Single(pressureTile.Workers);
                Assert.Equal(quote.Output,attributed.Goods);
                Assert.Equal(pressureGroup.Use.Asset.Work,attributed.Work);
                Assert.True(quote.Output<=quote.TechnicalOutput);
                var priorGoods=calendar.Calendar.Production.Where(r=>r.Node==pressureTile.Node)
                    .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ProducedMicro);
                oldGoods+=priorGoods;
                newGoods+=quote.Output;
                Console.WriteLine($"GA_TERRITORIAL12_FOUNDER tile={pressureTile.Node.FineStrategicCellId.Value} pressure_bp={pressureTile.Response.TotalPressureNumerator*10000/pressureTile.Response.PressureDenominator} old_goods={priorGoods} revised_goods={quote.Output}");
            }
            Assert.True(oldGoods>0&&newGoods>0);
            Assert.Equal(auditHash,new CanonicalWorldStateHasher().Compute(first.State));
            Console.WriteLine($"GA_TERRITORIAL12_NATIVE groups={continuous.Count} old_goods={oldGoods} new_goods={newGoods} readonly=true attributed=true");

            opening=first.Advance(occupationOrders:orders);
            Assert.Equal(opening.Hash,first.Advance(occupationOrders:orders).Hash);
        }
        // Use an actual affordable two-worker batch, no grants or altered
        // growth price. Select the first eligible close, then stable owner.
        for(int t=0;t<40&&!opening.State.Treasury.Accounts.Any(a=>a.CashScaled>=3*debit);t++)
            opening=opening.Advance();
        var owner=opening.State.Treasury.Accounts.Where(a=>a.CashScaled>=3*debit)
            .OrderBy(a=>a.Civilization.Value).First().Civilization;
        var parent=opening.State.Workers.Workers.Single(w=>w.Owner==owner);
        var node=parent.TacticalTileId!.Value;
        var before=opening.Hash;
        var names=SuefPersonalNameAssignment.Workers(opening.State,world);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,ulong.MaxValue)}));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        var baseline=opening.Advance();
        var bought=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,2UL)});
        var split=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL),new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(bought.Hash,split.Hash);
        Assert.Equal(bought.Hash,new CanonicalWorldStateHasher().Compute(bought.State));
        Assert.Equal(baseline.Finance.GrossScaled,bought.Finance.GrossScaled);
        Assert.Equal(baseline.Finance.FreightScaled,bought.Finance.FreightScaled);
        Assert.Equal(baseline.Finance.Treasuries.ToArray(),bought.Finance.Treasuries.ToArray());
        Assert.Equal(baseline.Consequences.Consumption.Nutrition!.Records.ToArray(),bought.Consequences.Consumption.Nutrition!.Records.ToArray());
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-3*debit,bought.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(3*debit,bought.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(2UL,bought.State.PurchasedDemography.Get(owner).PurchasedWorkers);
        var reservation=Assert.Single(bought.GrowthReservations);
        Assert.Equal(3*unit,reservation.MoneyMicro);Assert.Equal(2,reservation.Parents.Count);
        Assert.All(reservation.Parents,p=>{Assert.Equal(parent.Id,p.Worker);Assert.Equal(node,p.Node);});
        var children=bought.State.Workers.Workers.Skip(genesis.Workers.Workers.Count).ToArray();
        Assert.Equal(2,children.Length);
        Assert.Equal(genesis.Workers.Workers.Count,bought.Consequences.Consumption.Nutrition.Records.Count);
        var afterNames=SuefPersonalNameAssignment.Workers(bought.State,world);
        Assert.All(names,p=>Assert.Equal(p.Value,afterNames[p.Key]));
        foreach(var child in children)
        {
            Assert.Equal(owner,child.Owner);Assert.Equal(node,child.TacticalTileId!.Value);
            Assert.Equal(PhysicalWorkerActivity.Other,child.Activity);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned,child.Occupation!.Value);
            Assert.Equal(names[parent.Id].Matrix,afterNames[child.Id].Matrix);
            var inherited=bought.State.HumanEfficiency!.Inherited.Single(r=>r.Worker==child.Id);
            Assert.Equal(parent.Id,inherited.Origin);
            Assert.Equal(bought.State.HumanEfficiency.Records.Single(r=>r.Worker==parent.Id).EfficiencyMicro,inherited.EfficiencyMicro);
            Assert.Single(bought.State.SuefExploration!.Observations.Single(r=>r.Worker==child.Id).VisitedTiles);
        }
        ulong Age(WorldState state)=>state.SuefExploration!.Passive!.Clocks.Single(c=>c.Origin.Owner==owner&&c.Origin.Tile==node).AgeMicro;
        Assert.Equal(Age(opening.State)+u,Age(bought.State));
        Assert.Equal(Age(baseline.State),Age(bought.State));
        Assert.Equal(baseline.State.SuefExploration!.KnownByOwner(owner).ToArray(),bought.Fork().Knowledge(owner).KnownTiles.ToArray());
        var nextPhysical=SuefPhysicalCalendar.EvaluateRecomposed(bought.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,bought);
        foreach(var child in children)
        {
            Assert.Equal(u,nextPhysical.Timeline.Where(r=>r.Worker==child.Id).Aggregate(0UL,(sum,r)=>checked(sum+r.DurationMicro)));
            Assert.Contains(nextPhysical.Calendar.Presence.WorkerDemandContributions!,r=>r.Worker==child.Id);
            if(explicitAdmission)
            {
                Assert.Contains(node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(bought.State));
                Assert.DoesNotContain(nextPhysical.Calendar.Production,r=>r.Worker==child.Id);
                Assert.DoesNotContain(nextPhysical.NaturalCollection,r=>r.Worker==child.Id);
                Assert.All(nextPhysical.Timeline.Where(r=>r.Worker==child.Id),r=>Assert.Equal(PhysicalWorkerActivity.Other,r.Activity));
            }
        }
        var next=bought.Advance();
        Assert.Equal(next.Hash,bought.Advance().Hash);
        Assert.Equal(Age(bought.State)+u,Age(next.State));
        Assert.Empty(next.State.HumanEfficiency!.Inherited);
        Assert.All(children,c=>Assert.Contains(next.State.HumanEfficiency.Records,r=>r.Worker==c.Id));
        Assert.Equal(4*unit,rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit)!.Value);
        Assert.Null(rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit-1));
        Assert.Equal(next.Finance.GrossScaled,next.Finance.FreightScaled+
            next.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        // Read-only owner evidence must not expose a foreign worker or
        // mistake an inherited birth efficiency for observed food intake.
        {
            var scoped=new SuefProvincePlayerSession(bought,owner);
            var beforeEvidence=scoped.Read().OpeningHash;
            var account=bought.State.Treasury.Get(owner);
            var evidence=Assert.IsType<SuefOwnCloseEvidence>(scoped.ReadOwnCloseEvidence());
            Assert.Equal(bought.State.Revision,evidence.Turn);
            Assert.Equal(account.CashScaled,evidence.CashScaled);
            Assert.Equal(bought.Consequences.Credits[owner],evidence.CreditScaled);
            Assert.Equal(account.TotalInfrastructureInvestmentScaled,evidence.InvestmentTotalScaled);
            Assert.Equal(account.TotalSuefMaintenanceDebitsScaled,evidence.MaintenanceTotalScaled);
            Assert.Equal(account.TotalDemographicPurchaseDebitsScaled,evidence.GrowthDebitsTotalScaled);
            var dispatches=bought.Finance.Producers.Where(r=>r.Dispatch.Lot.Owner==owner).ToArray();
            Assert.Equal(dispatches.Length,evidence.DispatchCount);
            var report=Assert.IsType<SuefOwnCloseReport>(scoped.ReadOwnCloseReport());
            var maintenance=bought.Consequences.Sustainability?.Finances.Single(r=>r.Owner==owner).BurdenScaled??BigInteger.Zero;
            Assert.Equal(evidence,report.Close);
            Assert.Equal(maintenance,report.RealizedMaintenanceScaled);
            Assert.Equal(bought.SettlesMaintenance?maintenance:BigInteger.Zero,report.BookedMaintenanceScaled);
            Assert.Equal(evidence.CreditScaled-report.BookedMaintenanceScaled,report.OperatingResultScaled);
            Assert.Equal(dispatches.Select(r=>r.Dispatch.Lot.Commodity).Distinct().OrderBy(item=>item.Value).ToArray(),
                report.Sales.Select(r=>r.Commodity).ToArray());
            foreach(var sale in report.Sales)
            {
                var rows=dispatches.Where(r=>r.Dispatch.Lot.Commodity==sale.Commodity).ToArray();
                Assert.Equal(rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GoodsMicro),sale.SoldMicro);
                Assert.Equal(rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GrossScaled),sale.GrossScaled);
                Assert.Equal(rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled),sale.NetScaled);
            }
            foreach(var commodity in Enumerable.Range(1,8).Select(i=>new CommodityId((uint)i)))
                Assert.Equal(dispatches.Where(r=>r.Dispatch.Lot.Commodity==commodity)
                    .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GoodsMicro),scoped.ReadOwnSoldGoods(commodity));
            Assert.Equal(dispatches.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GrossScaled),evidence.GrossScaled);
            Assert.Equal(dispatches.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled),evidence.ProducerNetScaled);
            Assert.Equal(evidence.GrossScaled,evidence.ProducerNetScaled+evidence.TaxScaled+evidence.FreightAndTollScaled);
            var observed=Assert.IsType<SuefOwnNutritionEvidence>(scoped.ReadOwnNutritionEvidence(parent.Id));
            Assert.False(observed.Inherited);
            Assert.Equal(bought.State.Revision,observed.Cycle);
            Assert.Equal(bought.State.HumanEfficiency!.Records.Single(r=>r.Worker==parent.Id).EfficiencyMicro,observed.EfficiencyMicro);
            var expectedFood=bought.Consequences.Consumption.Nutrition!.Intake.Where(r=>r.Worker==parent.Id)
                .GroupBy(r=>r.Commodity).OrderBy(g=>g.Key.Value)
                .Select(g=>new SuefOwnFoodReceipt(g.Key,g.Aggregate(BigInteger.Zero,(sum,r)=>sum+(BigInteger)r.ConsumedMicro))).ToArray();
            Assert.Equal(expectedFood,observed.Food.ToArray());
            foreach(var child in children)
            {
                var inheritedEvidence=Assert.IsType<SuefOwnNutritionEvidence>(scoped.ReadOwnNutritionEvidence(child.Id));
                Assert.True(inheritedEvidence.Inherited);
                Assert.Equal(observed.EfficiencyMicro,inheritedEvidence.EfficiencyMicro);
                Assert.Empty(inheritedEvidence.Food);
            }
            var prospects=scoped.ReadPrimaryProspects(parent.Id);
            Assert.NotEmpty(prospects);
            Assert.Contains(prospects,row=>row.Tile==node);
            Assert.Equal(prospects.Count,prospects.Select(row=>row.Tile).Distinct().Count());
            var authorized=scoped.MoveChoices(parent.Id).Append(node).ToHashSet();
            var known=bought.State.SuefExploration!.KnownByOwner(owner).ToHashSet();
            foreach(var row in prospects)
            {
                Assert.Contains(row.Tile,authorized);Assert.Contains(row.Tile,known);
                var best=provider.Primary.Crops.Values.Select(item=>provider.Primary.Quote(row.Tile,PhysicalWorkerOccupation.Agriculture,item))
                    .OrderByDescending(q=>q.WholeTurnOutput).ThenBy(q=>q.Commodity.Value).First();
                Assert.Equal(best.Commodity,row.BestCrop);Assert.Equal(best.WholeTurnOutput,row.CropMicro);
                Assert.Equal(provider.Primary.Quote(row.Tile,PhysicalWorkerOccupation.Forestry,provider.Primary.Wood).WholeTurnOutput,row.WoodMicro);
                Assert.Equal(provider.Primary.Quote(row.Tile,PhysicalWorkerOccupation.Mining,provider.Primary.Stone).WholeTurnOutput,row.StoneMicro);
            }
            foreach(var row in prospects)
                Assert.Equal(row,scoped.ReadPrimaryTerrain(row.Tile));
            var undisclosed=bought.State.Workers.Workers.Where(w=>w.Owner!=owner)
                .Select(w=>w.TacticalTileId!.Value).First(t=>!known.Contains(t));
            Assert.Null(scoped.ReadPrimaryTerrain(undisclosed));
            Assert.Null(scoped.ReadPrimaryTerrain(default));
            // Terrain information is scoped by disclosure, not by the
            // position or occupation of the worker being inspected.
            foreach(var tile in known.Take(12))
            {
                var row=Assert.IsType<SuefPrimaryProspect>(scoped.ReadPrimaryTerrain(tile));
                var crop=provider.Primary.Crops.Values.Select(item=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item))
                    .OrderByDescending(q=>q.WholeTurnOutput).ThenBy(q=>q.Commodity.Value).First();
                Assert.Equal(tile,row.Tile);Assert.Equal(crop.Commodity,row.BestCrop);
                Assert.Equal(crop.WholeTurnOutput,row.CropMicro);
                Assert.Equal(provider.Primary.Quote(tile,PhysicalWorkerOccupation.Forestry,provider.Primary.Wood).WholeTurnOutput,row.WoodMicro);
                Assert.Equal(provider.Primary.Quote(tile,PhysicalWorkerOccupation.Mining,provider.Primary.Stone).WholeTurnOutput,row.StoneMicro);
            }
            Assert.Equal(prospects.ToArray(),scoped.ReadPrimaryProspects(parent.Id).ToArray());
            var foreign=bought.State.Workers.Workers.First(w=>w.Owner!=owner);
            Assert.Null(scoped.ReadOwnNutritionEvidence(foreign.Id));
            Assert.Empty(scoped.ReadPrimaryProspects(foreign.Id));
            Assert.Empty(scoped.ReadPrimaryProspects(default));
            Assert.Null(scoped.ReadOwnNutritionEvidence(default));
            Assert.Equal(beforeEvidence,scoped.Read().OpeningHash);
            Assert.Equal(bought.Hash,new CanonicalWorldStateHasher().Compute(bought.State));
            Console.WriteLine("GA_ECON_GROWTH30_EVIDENCE_PASS scope=true exact=true nutrition=true inherited=true readonly=true");
        }
        if(explicitAdmission)
        {
            // The same accepted purchase can branch into an explicit order
            // or an idle close. Only the selected child joins the established
            // crop; the other remains unassigned and still demands goods.
            var selected=children[0];var waiting=children[1];
            var crop=bought.Specialization.Read(node)!.Item;
            var order=new SuefLocalOccupationOrder(owner,selected.Id,node,PhysicalWorkerOccupation.Agriculture,crop);
            var ordered=SuefPhysicalCalendar.EvaluateRecomposed(bought.Fork(),Array.Empty<SuefFounderStep>(),time,
                rules.Settlement.Demand,provider,bought,occupationOrders:new[]{order});
            var childProduction=Assert.Single(ordered.Calendar.Production,r=>r.Worker==selected.Id);
            Assert.Equal(u,(ulong)childProduction.EffortMicro);
            Assert.Equal(crop,childProduction.Commodity);
            Assert.DoesNotContain(ordered.Calendar.Production,r=>r.Worker==waiting.Id);
            Assert.Contains(ordered.Calendar.Production,r=>r.Worker==parent.Id);
            var assigned=bought.Advance(occupationOrders:new[]{order});
            var workerHost=new SuefProvincePlayerSession(bought,owner);
            var chosen=Assert.Single(workerHost.WorkerContextChoices(selected.Id),c=>c.Action==SuefWorkerContextAction.Produce);
            Assert.Equal(crop,chosen.Commodity);
            Assert.Equal(assigned.Hash,workerHost.SubmitWorkerContext(bought.Hash,chosen).OpeningHash);

            // The upgrade choice is an exact tier increment, not a free
            // text monetary amount. Verify real debit and actual project.
            var upgradeHost=new SuefProvincePlayerSession(opening,owner);
            var upgrade=Assert.Single(upgradeHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.Upgrade&&c.Target.Activity==FoundationProductiveActivity.Agriculture);
            Assert.Equal(2,upgrade.NextLevel);Assert.Equal(u,upgrade.MoneyMicro);Assert.True(upgrade.Affordable);
            Assert.Throws<ArgumentException>(()=>upgradeHost.SubmitWorkerContext(opening.Hash,upgrade with {MoneyMicro=u-1}));
            Assert.Equal(opening.Hash,upgradeHost.Read().OpeningHash);
            var upgraded=upgradeHost.SubmitWorkerContext(opening.Hash,upgrade);
            var funding=new SuefProductiveFundingOrder(owner,upgrade.Target,upgrade.MoneyMicro);
            var projectId=checked(opening.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
            var directUpgrade=opening.Advance(productiveFunding:new[]{funding},
                productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(parent.Id,projectId)});
            Assert.Equal(directUpgrade.Hash,upgraded.OpeningHash);
            Assert.Equal(PhysicalWorkerActivity.Other,upgraded.Snapshot.Workers.Single(w=>w.Worker==parent.Id).Activity);
            Assert.Null(upgradeHost.ActiveProductiveOrder(parent.Id));
            Assert.Equal(directUpgrade.Advance().Hash,upgradeHost.Submit(upgraded.OpeningHash,Array.Empty<SuefFounderStep>()).OpeningHash);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),directUpgrade.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Console.WriteLine($"GA_ECON_GROWTH12_UPGRADE owner={owner.Value} tier={upgrade.NextLevel} paid={upgrade.MoneyMicro} work={upgrade.WorkMicro} replay=true");

            // Same earned opening, no grants. A road is a typed edge,
            // not productive tile capital. Build from the wild bank to
            // force a second close under the automatic subsistence split.
            var roadOriginHost=new SuefProvincePlayerSession(opening,owner);
            var occupied=opening.State.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,node);
            var roadOptions=roadOriginHost.WorkerContextChoices(parent.Id)
                .Where(c=>c.Action==SuefWorkerContextAction.BuildRoad&&c.Affordable&&c.RoadNeighbor.HasValue&&
                    !occupied.Contains(c.RoadNeighbor.Value)&&scout.KnownLandEdgeAt(node,c.RoadNeighbor.Value).HasValue&&
                    time.DurationPhysicalMicro(provider.GroundEffort(c.RoadEdge!.Value))<u&&
                    provider.Primary.Crops.Values.Any(cropId=>provider.Primary.Quote(c.RoadNeighbor.Value,
                        PhysicalWorkerOccupation.Agriculture,cropId).WholeTurnOutput>0UL))
                .OrderBy(c=>c.RoadEdge!.Value.FineStrategicEdgeId.Value).ToArray();
            Assert.NotEmpty(roadOptions);
            var outbound=roadOptions[0];var edge=outbound.RoadEdge!.Value;var wild=outbound.RoadNeighbor!.Value;
            Assert.Equal(1,outbound.NextLevel);Assert.Equal(u,outbound.MoneyMicro);Assert.Equal(u,outbound.WorkMicro);
            var capitalizedRoad=roadOriginHost.SubmitWorkerContext(opening.Hash,outbound);
            Assert.True(Assert.Single(capitalizedRoad.Snapshot.OwnGroundProjects).IsActivated);
            Assert.Null(roadOriginHost.ActiveRoadOrder(parent.Id));
            Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(capitalizedRoad.Snapshot.Workers).Activity);

            // Opt-in temporary work continuation must be identical to
            // the manual construction and explicit prior production flow.
            foreach(var temporary in new[]{upgrade,outbound})
            {
                var auto=new SuefProvincePlayerSession(opening,owner,autoCultivationProduction:true);
                var manual=new SuefProvincePlayerSession(opening,owner);
                var completedAuto=auto.SubmitWorkerContext(opening.Hash,temporary);
                var completedManual=manual.SubmitWorkerContext(opening.Hash,temporary);
                Assert.Equal(completedManual.OpeningHash,completedAuto.OpeningHash);
                Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(completedAuto.Snapshot.Workers).Activity);
                var resume=Assert.IsType<SuefWorkerContextChoice>(auto.PendingProductionFollowup(parent.Id));
                Assert.Equal(parent.Commodity,resume.Commodity);
                Assert.Equal(parent.Occupation,resume.Occupation);
                Assert.Equal(node,resume.Target.Node);
                Assert.Throws<InvalidOperationException>(()=>auto.SubmitWorkerContexts(opening.Hash,Array.Empty<SuefWorkerContextChoice>()));
                Assert.Equal(resume,auto.PendingProductionFollowup(parent.Id));
                var resumed=auto.SubmitWorkerContexts(completedAuto.OpeningHash,Array.Empty<SuefWorkerContextChoice>());
                Assert.Equal(manual.SubmitWorkerContext(completedManual.OpeningHash,resume).OpeningHash,resumed.OpeningHash);
                Assert.Null(auto.PendingProductionFollowup(parent.Id));
                Assert.Equal(PhysicalWorkerActivity.Producing,Assert.Single(resumed.Snapshot.Workers).Activity);
                var overrideHost=new SuefProvincePlayerSession(opening,owner,autoCultivationProduction:true);
                var overrideBuilt=overrideHost.SubmitWorkerContext(opening.Hash,temporary);
                var manualOverride=new SuefProvincePlayerSession(opening,owner);
                var manualBuilt=manualOverride.SubmitWorkerContext(opening.Hash,temporary);
                var departure=new SuefFounderStep(owner,parent.Id,node,wild);
                Assert.Equal(manualOverride.Submit(manualBuilt.OpeningHash,new[]{departure}).OpeningHash,
                    overrideHost.Submit(overrideBuilt.OpeningHash,new[]{departure}).OpeningHash);
                Assert.Null(overrideHost.PendingProductionFollowup(parent.Id));
            }
            Console.WriteLine("GA_PLAYABILITY05_RESUME road=true upgrade=true parity=true override=true rollback=true");
            var away=opening.Advance(new[]{new SuefFounderStep(owner,parent.Id,node,wild)});
            Assert.DoesNotContain(wild,SuefProductiveInfrastructureAdmission.CapitalizedTiles(away.State));
            var roadHost=new SuefProvincePlayerSession(away,owner);
            var road=Assert.Single(roadHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.BuildRoad&&c.RoadEdge==edge);
            Assert.True(road.Affordable);Assert.Equal(node,road.RoadNeighbor);
            Assert.Throws<ArgumentException>(()=>roadHost.SubmitWorkerContext(away.Hash,road with {MoneyMicro=u-1}));
            Assert.Equal(away.Hash,roadHost.Read().OpeningHash);
            var reservedRoad=roadHost.SubmitWorkerContext(away.Hash,road);
            var pendingRoad=Assert.Single(reservedRoad.Snapshot.OwnGroundProjects);
            Assert.False(pendingRoad.IsActivated);Assert.Equal(u/2,pendingRoad.CompletedWorkMicro);
            Assert.Equal(pendingRoad.Id,roadHost.ActiveRoadOrder(parent.Id));
            Assert.Throws<InvalidOperationException>(()=>roadHost.SubmitWorkerContext(away.Hash,road));
            Assert.Equal(pendingRoad.Id,roadHost.ActiveRoadOrder(parent.Id));
            var roadFunding=new SuefEdgeFundingOrder(owner,edge,u);
            var roadWork=new FoundationConstructionWorkerAssignment(parent.Id,pendingRoad.Id);
            var directRoad=away.Advance(edgeFunding:new[]{roadFunding},edgeConstruction:new[]{roadWork});
            Assert.Equal(directRoad.Hash,reservedRoad.OpeningHash);
            var continuation=Assert.Single(roadHost.WorkerContextChoices(parent.Id),c=>c.Action==SuefWorkerContextAction.ContinueRoad&&c.RoadEdge==edge);
            Assert.Equal(u/2,continuation.WorkMicro);Assert.Equal(0UL,continuation.MoneyMicro);
            var physicalRoad=SuefPhysicalCalendar.EvaluateRecomposed(directRoad.Fork(),Array.Empty<SuefFounderStep>(),time,
                rules.Settlement.Demand,provider,directRoad,edgeConstruction:new[]{roadWork});
            var workSlice=Assert.Single(physicalRoad.Timeline,s=>s.Worker==parent.Id&&s.ProjectId==pendingRoad.Id);
            Assert.Equal(u/2,(ulong)workSlice.DurationMicro);
            Assert.Equal(u,physicalRoad.Timeline.Where(s=>s.Worker==parent.Id).Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
            // Calendar.Production is the market's unified supply: it
            // includes verified natural collection, not just ordinary work.
            Assert.DoesNotContain(physicalRoad.Timeline,s=>s.Worker==parent.Id&&s.Activity==PhysicalWorkerActivity.Producing);
            var collection=Assert.Single(physicalRoad.NaturalCollection,r=>r.Worker==parent.Id);
            Assert.Equal(wild,collection.Node);
            Assert.Equal(u/2,(ulong)collection.StartMicro);
            Assert.Equal(u/2,(ulong)collection.DurationMicro);
            Assert.Equal(SuefNaturalFoodCollection.Quantity(collection.NaturalWholeTurnOutputMicro,
                collection.DurationMicro,collection.EfficiencyMicro),collection.CollectedMicro);
            var supply=Assert.Single(physicalRoad.Calendar.Production,r=>r.Worker==parent.Id);
            Assert.Equal(collection.Node,supply.Node);
            Assert.Equal(collection.Commodity,supply.Commodity);
            Assert.Equal(collection.DurationMicro,supply.EffortMicro);
            Assert.Equal(collection.CollectedMicro,supply.ProducedMicro);
            Console.WriteLine($"GA_ECON_GROWTH17_SUBSISTENCE work={workSlice.DurationMicro} collection_time={collection.DurationMicro} collected={collection.CollectedMicro} ordinary=false");
            var completedRoad=roadHost.Submit(reservedRoad.OpeningHash,Array.Empty<SuefFounderStep>());
            var directCompleted=directRoad.Advance(edgeConstruction:new[]{roadWork});
            Assert.Equal(directCompleted.Hash,completedRoad.OpeningHash);
            Assert.True(Assert.Single(completedRoad.Snapshot.OwnGroundProjects).IsActivated);
            Assert.Null(roadHost.ActiveRoadOrder(parent.Id));
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),directCompleted.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.DoesNotContain(wild,SuefProductiveInfrastructureAdmission.CapitalizedTiles(directCompleted.State));
            Console.WriteLine($"GA_ECON_GROWTH17_ROAD owner={owner.Value} edge={edge.FineStrategicEdgeId.Value} paid={u} capitalized_closes=1 wild_closes=2 first_work={pendingRoad.CompletedWorkMicro} completed={directCompleted.State.Revision} replay=true");

            // Purchase just one worker from the same earned opening.
            // Keep the founder on the farm while the child moves to the
            // known wild bank. No synthetic cash, population or projects.
            var pair=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
            var builder=pair.State.Workers.Workers.Single(w=>w.Owner==owner&&w.Id!=parent.Id);
            var pairOpening=pair.Advance(new[]{new SuefFounderStep(owner,builder.Id,node,wild)});
            Assert.Equal(wild,pairOpening.State.Workers.Workers.Single(w=>w.Id==builder.Id).TacticalTileId!.Value);
            Assert.Equal(PhysicalWorkerActivity.Producing,pairOpening.State.Workers.Workers.Single(w=>w.Id==parent.Id).Activity);
            Assert.True(pairOpening.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(2*u));

            // Reproduce the accepted road assignment in separate sessions
            // so the exact same pending project admits alternative orders.
            SuefProvincePlayerSession StartPairRoad()
            {
                var host=new SuefProvincePlayerSession(pairOpening,owner);
                var choice=Assert.Single(host.WorkerContextChoices(builder.Id),c=>
                    c.Action==SuefWorkerContextAction.BuildRoad&&c.RoadEdge==edge);
                Assert.True(choice.Affordable);
                host.SubmitWorkerContext(pairOpening.Hash,choice);
                return host;
            }
            var parallelHost=StartPairRoad();
            var parallelPending=parallelHost.Read();
            var sharedRoad=Assert.Single(parallelPending.Snapshot.OwnGroundProjects);
            Assert.Equal(u/2,sharedRoad.CompletedWorkMicro);
            Assert.Equal(sharedRoad.Id,parallelHost.ActiveRoadOrder(builder.Id));
            Assert.Null(parallelHost.ActiveRoadOrder(parent.Id));
            var sharedWork=new FoundationConstructionWorkerAssignment(builder.Id,sharedRoad.Id);
            var directPairPending=pairOpening.Advance(edgeFunding:new[]{roadFunding},edgeConstruction:new[]{sharedWork});
            Assert.Equal(directPairPending.Hash,parallelPending.OpeningHash);
            var farmUpgrade=Assert.Single(parallelHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.Upgrade&&c.Target.Activity==FoundationProductiveActivity.Agriculture);
            Assert.True(farmUpgrade.Affordable);
            Assert.Equal(u,farmUpgrade.MoneyMicro);
            var farmFunding=new SuefProductiveFundingOrder(owner,farmUpgrade.Target,farmUpgrade.MoneyMicro);
            var farmProjectId=checked(directPairPending.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
            var farmWork=new FoundationProductiveWorkerAssignment(parent.Id,farmProjectId);
            var parallelPhysical=SuefPhysicalCalendar.EvaluateRecomposed(directPairPending.Fork(),Array.Empty<SuefFounderStep>(),
                time,rules.Settlement.Demand,provider,directPairPending,
                productiveFunding:new[]{farmFunding},productiveConstruction:new[]{farmWork},edgeConstruction:new[]{sharedWork});
            Assert.Equal(u,(ulong)Assert.Single(parallelPhysical.Timeline,s=>s.Worker==parent.Id&&s.ProductiveProjectId==farmProjectId).DurationMicro);
            Assert.Equal(u/2,(ulong)Assert.Single(parallelPhysical.Timeline,s=>s.Worker==builder.Id&&s.ProjectId==sharedRoad.Id).DurationMicro);
            Assert.Equal(u/2,(ulong)Assert.Single(parallelPhysical.NaturalCollection,r=>r.Worker==builder.Id).DurationMicro);
            Assert.DoesNotContain(parallelPhysical.NaturalCollection,r=>r.Worker==parent.Id);
            Assert.DoesNotContain(parallelPhysical.Timeline,s=>(s.Worker==parent.Id||s.Worker==builder.Id)&&s.Activity==PhysicalWorkerActivity.Producing);
            // A rejected new order cannot discard the child's accepted assignment.
            Assert.Throws<ArgumentException>(()=>parallelHost.SubmitWorkerContext(parallelPending.OpeningHash,farmUpgrade with {MoneyMicro=u-1}));
            Assert.Same(parallelPending,parallelHost.Read());
            Assert.Equal(sharedRoad.Id,parallelHost.ActiveRoadOrder(builder.Id));
            var parallel=parallelHost.SubmitWorkerContext(parallelPending.OpeningHash,farmUpgrade);
            var directParallel=directPairPending.Advance(productiveFunding:new[]{farmFunding},
                productiveConstruction:new[]{farmWork},edgeConstruction:new[]{sharedWork});
            Assert.Equal(directParallel.Hash,parallel.OpeningHash);
            Assert.True(Assert.Single(parallel.Snapshot.OwnGroundProjects).IsActivated);
            Assert.True(Assert.Single(parallel.Snapshot.OwnProductiveProjects,p=>p.Id==farmProjectId).IsActivated);
            Assert.Null(parallelHost.ActiveRoadOrder(builder.Id));
            Assert.Null(parallelHost.ActiveProductiveOrder(parent.Id));
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2*u),directParallel.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.Equal(directParallel.Finance.GrossScaled,directParallel.Finance.FreightScaled+
                directParallel.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));

            // Alternative: cooperate on the same road from opposite banks.
            // Only the remaining 0.5 worker-turn can be spent in total.
            var teamHost=StartPairRoad();
            Assert.Equal(parallelPending.OpeningHash,teamHost.Read().OpeningHash);
            var join=Assert.Single(teamHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.ContinueRoad&&c.RoadEdge==edge);
            Assert.Equal(0UL,join.MoneyMicro);Assert.Equal(u/2,join.WorkMicro);
            var joinWork=new FoundationConstructionWorkerAssignment(parent.Id,sharedRoad.Id);
            var teamWork=new[]{sharedWork,joinWork};
            var teamPhysical=SuefPhysicalCalendar.EvaluateRecomposed(directPairPending.Fork(),Array.Empty<SuefFounderStep>(),
                time,rules.Settlement.Demand,provider,directPairPending,edgeConstruction:teamWork);
            foreach(var member in new[]{parent.Id,builder.Id})
            {
                Assert.Equal(u/4,(ulong)Assert.Single(teamPhysical.Timeline,s=>s.Worker==member&&s.ProjectId==sharedRoad.Id).DurationMicro);
                Assert.Equal(u,teamPhysical.Timeline.Where(s=>s.Worker==member).Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
            }
            Assert.Equal(3*u/4,(ulong)Assert.Single(teamPhysical.NaturalCollection,r=>r.Worker==builder.Id).DurationMicro);
            Assert.DoesNotContain(teamPhysical.NaturalCollection,r=>r.Worker==parent.Id);
            var team=teamHost.SubmitWorkerContext(parallelPending.OpeningHash,join);
            var directTeam=directPairPending.Advance(edgeConstruction:teamWork);
            Assert.Equal(directTeam.Hash,team.OpeningHash);
            // The existing command digest records submission order.
            // Compare physical allocation, not hashes of different journals.
            var reversedTeam=SuefPhysicalCalendar.EvaluateRecomposed(directPairPending.Fork(),Array.Empty<SuefFounderStep>(),
                time,rules.Settlement.Demand,provider,directPairPending,edgeConstruction:teamWork.Reverse().ToArray());
            Assert.Equal(teamPhysical.Timeline.OrderBy(s=>s.Worker.Value).ThenBy(s=>s.StartMicro).ToArray(),
                reversedTeam.Timeline.OrderBy(s=>s.Worker.Value).ThenBy(s=>s.StartMicro).ToArray());
            Assert.Equal(directTeam.Hash,directPairPending.Advance(edgeConstruction:teamWork).Hash);
            Assert.True(Assert.Single(team.Snapshot.OwnGroundProjects).IsActivated);
            Assert.Null(teamHost.ActiveRoadOrder(parent.Id));
            Assert.Null(teamHost.ActiveRoadOrder(builder.Id));
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),directTeam.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Console.WriteLine($"GA_ECON_GROWTH18_CONCURRENT owner={owner.Value} road_worker={builder.Id.Value} farm_worker={parent.Id.Value} road_work={u/2} farm_work={u} paid={2*u} cooperative_each={u/4} cooperative_paid={u} replay=true");

            // Two NEW orders, one opening and one close. The prior
            // experiment started the road one turn earlier; here both
            // funding decisions are submitted atomically.
            var batchHost=new SuefProvincePlayerSession(pairOpening,owner);
            var batchOpening=batchHost.Read();
            var newRoad=Assert.Single(batchHost.WorkerContextChoices(builder.Id),c=>
                c.Action==SuefWorkerContextAction.BuildRoad&&c.RoadEdge==edge);
            var newFarm=Assert.Single(batchHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.Upgrade&&c.Target.Activity==FoundationProductiveActivity.Agriculture);
            Assert.True(newRoad.Affordable);Assert.True(newFarm.Affordable);
            var otherBank=Assert.Single(batchHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.BuildRoad&&c.RoadEdge==edge);
            Assert.Throws<ArgumentException>(()=>batchHost.SubmitWorkerContexts(batchOpening.OpeningHash,new[]{newRoad,otherBank}));
            Assert.Throws<ArgumentException>(()=>batchHost.SubmitWorkerContexts(batchOpening.OpeningHash,new[]{newRoad,newRoad}));
            Assert.Throws<ArgumentException>(()=>batchHost.SubmitWorkerContexts(batchOpening.OpeningHash,
                new[]{newRoad,newFarm with {MoneyMicro=u-1}}));
            Assert.Throws<InvalidOperationException>(()=>batchHost.SubmitWorkerContexts(batchOpening.OpeningHash,
                new[]{newRoad,newFarm},purchases:ulong.MaxValue));
            Assert.Same(batchOpening,batchHost.Read());
            Assert.Null(batchHost.ActiveRoadOrder(builder.Id));
            Assert.Null(batchHost.ActiveProductiveOrder(parent.Id));
            var batch= batchHost.SubmitWorkerContexts(batchOpening.OpeningHash,new[]{newRoad,newFarm});
            Assert.Equal(batchOpening.Snapshot.Turn+1UL,batch.Snapshot.Turn);
            var batchRoad=Assert.Single(batch.Snapshot.OwnGroundProjects);
            Assert.False(batchRoad.IsActivated);Assert.Equal(u/2,batchRoad.CompletedWorkMicro);
            var batchFarm=Assert.Single(batch.Snapshot.OwnProductiveProjects,p=>p.Id==farmProjectId);
            Assert.True(batchFarm.IsActivated);
            Assert.Equal(batchRoad.Id,batchHost.ActiveRoadOrder(builder.Id));
            Assert.Null(batchHost.ActiveProductiveOrder(parent.Id));
            var batchDirect=pairOpening.Advance(productiveFunding:new[]{farmFunding},productiveConstruction:new[]{farmWork},
                edgeFunding:new[]{roadFunding},edgeConstruction:new[]{new FoundationConstructionWorkerAssignment(builder.Id,batchRoad.Id)});
            Assert.Equal(batchDirect.Hash,batch.OpeningHash);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2*u),batchDirect.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.Throws<InvalidOperationException>(()=>batchHost.SubmitWorkerContexts(batchOpening.OpeningHash,new[]{newRoad,newFarm}));
            var batchFinished=batchHost.SubmitWorkerContexts(batch.OpeningHash,Array.Empty<SuefWorkerContextChoice>());
            Assert.True(Assert.Single(batchFinished.Snapshot.OwnGroundProjects).IsActivated);
            Assert.Null(batchHost.ActiveRoadOrder(builder.Id));
            Assert.Equal(batchDirect.Advance(edgeConstruction:new[]{new FoundationConstructionWorkerAssignment(builder.Id,batchRoad.Id)}).Hash,
                batchFinished.OpeningHash);
            // Combine distinct move and production intents in one close.
            var mixedHost=new SuefProvincePlayerSession(bought,owner);
            var move=new SuefFounderStep(owner,waiting.Id,node,wild);
            var mixed=mixedHost.SubmitWorkerContexts(bought.Hash,new[]{chosen},new[]{move});
            var mixedDirect=bought.Advance(new[]{move},occupationOrders:new[]{order});
            Assert.Equal(mixedDirect.Hash,mixed.OpeningHash);
            Assert.Equal(bought.State.Revision+1UL,mixed.Snapshot.Turn);
            Assert.Equal(PhysicalWorkerActivity.Producing,mixed.Snapshot.Workers.Single(w=>w.Worker==selected.Id).Activity);
            Assert.Equal(wild,mixed.Snapshot.Workers.Single(w=>w.Worker==waiting.Id).Tile);
            // The contextual menu also offers the active productive
            // activity. Reaffirming it must be a legal, idempotent intent,
            // including when a different worker moves in the same close.
            var reaffirmHost=new SuefProvincePlayerSession(bought,owner);
            var reaffirm=Assert.Single(reaffirmHost.WorkerContextChoices(parent.Id),c=>c.Action==SuefWorkerContextAction.Produce);
            Assert.Equal(parent.Commodity,reaffirm.Commodity);
            var reaffirmOrder=new SuefLocalOccupationOrder(owner,parent.Id,node,reaffirm.Occupation,reaffirm.Commodity);
            var reaffirmed=reaffirmHost.SubmitWorkerContexts(bought.Hash,new[]{reaffirm},new[]{move});
            var directReaffirmed=bought.Advance(new[]{move},occupationOrders:new[]{reaffirmOrder});
            Assert.Equal(directReaffirmed.Hash,reaffirmed.OpeningHash);
            Assert.Equal(bought.State.Revision+1UL,reaffirmed.Snapshot.Turn);
            Assert.Equal(PhysicalWorkerActivity.Producing,reaffirmed.Snapshot.Workers.Single(w=>w.Worker==parent.Id).Activity);
            Assert.Equal(wild,reaffirmed.Snapshot.Workers.Single(w=>w.Worker==waiting.Id).Tile);
            var uninterrupted=bought.Advance(new[]{move});
            Assert.Equal(uninterrupted.Finance.GrossScaled,directReaffirmed.Finance.GrossScaled);
            Assert.Equal(uninterrupted.State.Treasury.Get(owner).CashScaled,directReaffirmed.State.Treasury.Get(owner).CashScaled);
            Console.WriteLine("GA_ECON_GROWTH20_REAFFIRM production=true movement=true finance_parity=true replay=true");
            Console.WriteLine($"GA_ECON_GROWTH19_BATCH owner={owner.Value} new_orders=2 close={batch.Snapshot.Turn} paid={2*u} road_work={batchRoad.CompletedWorkMicro} farm_complete=true mixed_move_produce=true rollback=true replay=true");

            Assert.Equal(assigned.Hash,bought.Advance(occupationOrders:new[]{order}).Hash);
            Assert.Equal(assigned.Hash,new CanonicalWorldStateHasher().Compute(assigned.State));
            Assert.Equal(PhysicalWorkerActivity.Producing,assigned.State.Workers.Workers.Single(w=>w.Id==selected.Id).Activity);
            Assert.Equal(PhysicalWorkerActivity.Other,assigned.State.Workers.Workers.Single(w=>w.Id==waiting.Id).Activity);
            Assert.All(children,c=>Assert.Equal(PhysicalWorkerActivity.Other,next.State.Workers.Workers.Single(w=>w.Id==c.Id).Activity));
            Assert.Equal(assigned.Finance.GrossScaled,assigned.Finance.FreightScaled+
                assigned.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
            var persist=assigned.Advance();
            Assert.Equal(persist.Hash,assigned.Advance().Hash);
            Assert.Equal(PhysicalWorkerActivity.Producing,persist.State.Workers.Workers.Single(w=>w.Id==selected.Id).Activity);
            Assert.Equal(PhysicalWorkerActivity.Other,persist.State.Workers.Workers.Single(w=>w.Id==waiting.Id).Activity);
            Console.WriteLine($"GA_ECON_GROWTH11 owner={owner.Value} buy_close={bought.State.Revision} assigned_close={assigned.State.Revision} child_goods={childProduction.ProducedMicro} other_child_idle=true replay=true");
        }
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Same(genesis,source.Current);Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(genesis));
        var output=nextPhysical.Calendar.Production.Where(r=>r.Owner==owner).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
        Console.WriteLine($"GA_ECON_GROWTH01 seed={seed} explicit={explicitAdmission} owner={owner.Value} reserve_close={bought.State.Revision} next_close={next.State.Revision} initial_price={unit} paid={reservation.MoneyMicro} children={children.Length} next_price={4*unit} local_age_before={Age(opening.State)} local_age_after={Age(bought.State)} local_age_next={Age(next.State)} next_output={output} replay=true");
    }
}
