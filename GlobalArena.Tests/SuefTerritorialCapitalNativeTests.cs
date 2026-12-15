using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialCapitalNativeTests
{
    private readonly ITestOutputHelper _output;
    public SuefTerritorialCapitalNativeTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void CommissionedSharedCapitalAndDegradedOpeningMatchNativeSupply()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        // Explicit prosperous crop fixture to finance real construction
        // without injecting cash. Not a candidate recipe calibration.
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var node=founder.TacticalTileId!.Value;
        Assert.Equal(PhysicalWorkerOccupation.Agriculture,founder.Occupation!.Value);
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,node,founder.Occupation);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var loss=rules.CapitalLossPolicy!;
        var inventory=rules.InventoryDemand!;
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1_000_000UL),
            inventoryDemand:inventory,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:projection);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var commands=Array.Empty<SuefFounderStep>();
        session.Advance(commands);
        const ulong funded=500_000UL;
        Assert.True(session.Current.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(funded));
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var construction=session.Advance(commands,productiveFunding:new[]{new SuefProductiveFundingOrder(owner,target,funded)},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)});
        Assert.True(Assert.Single(construction.State.ProductiveInfrastructure.Projects).IsActivated);
        ulong Stock(WorldState state)=>SuefCapitalRead.Productive(state,state.ProductiveInfrastructure.Read(target));
        Assert.Equal(funded,Stock(session.Current));

        SuefTerritorialObjectiveOption Predict(WorldState opening)
        {
            var installed=SuefInstalledDemand.Project(opening,provider,inventory).Demand;
            Assert.NotEmpty(installed);
            var objectives=SuefTerritorialObjectivePreview.Compare(opening,primary,projection,
                rules.Settlement.Demand,owner,node,founder.Id,40,installed);
            Assert.Equal(founder.Commodity,objectives.Options[0].Item);
            return objectives.Options[0];
        }
        var fundedOpening=session.Current;
        var frozen=Predict(fundedOpening);
        var first=session.Advance(commands);
        Verify(first,frozen.First);
        ulong surviving=Stock(first.State);
        Assert.InRange(surviving,1UL,funded-1UL);
        Assert.Equal(funded,first.State.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        var refreshed=Predict(first.State);
        // A fully stationary accepted opening with commissioned but
        // degraded capital: exercise the general network API, not a
        // fabricated capital balance or an extra native world.
        var paths=session.CaptureTerritorialPaths(owner,1,0L,int.MaxValue);
        Assert.Single(paths.Nodes);
        Assert.Empty(paths.Read(session,owner));
        var installedDemand=SuefInstalledDemand.Project(first.State,provider,inventory).Demand;
        Assert.NotEmpty(installedDemand);
        var network=SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,founder.Id,40,800L);
        Assert.Equal(40,network.QuoteCount);
        Assert.Equal(800L,network.BuyerCheckBound);
        var isolated=SuefTerritorialObjectivePreview.Compare(first.State,primary,projection,
            rules.Settlement.Demand,owner,node,founder.Id,40,installedDemand);
        Assert.Equal(isolated.Options.Select(o=>o.Item).ToArray(),network.Options.Select(o=>o.Item).ToArray());
        foreach(var option in network.Options)
        {
            var local=isolated.Options.Single(o=>o.Item==option.Item);
            void VerifyProjection(SuefTerritorialNetworkClose actual,SuefLocalGrowthScenario expected)
            {
                Assert.Equal(expected.OperatingSurplusScaled,actual.OperatingResultScaled);
                Assert.Equal(expected.Diets.OrderBy(d=>d.Worker.Value).ToArray(),
                    actual.Diets.OrderBy(d=>d.Worker.Value).ToArray());
                foreach(var good in actual.Goods)
                {
                    var n=Assert.Single(good.Nodes);
                    var reference=expected.Goods.Single(g=>g.Item==good.Item);
                    Assert.Equal(reference.DemandMicro,n.Input.DemandMicro);
                    Assert.Equal(reference.ReceivedMicro,n.Input.SupplyMicro);
                    Assert.Equal(reference.ReceivedMicro,n.ReceivedMicro);
                    Assert.Equal(reference.PriceMicro,n.PriceMicro);
                    Assert.Equal(reference.Maintenance.BurdenScaled,n.Maintenance.BurdenScaled);
                }
            }
            VerifyProjection(option.First,local.First);
            VerifyProjection(option.Second,local.Second);
        }
        foreach(var row in installedDemand)
        {
            var market=network.Options[0].First.Goods.Single(g=>g.Item==row.Commodity).Nodes.Single();
            ulong residentDemand=first.State.Workers.Workers.Aggregate(0UL,(sum,w)=>checked(sum+
                (ulong)((UInt128)w.DemandMultiplierMicro*Enum.GetValues<FoundationPhysicalDemandProfile>().Select(p=>rules.Settlement.Demand.IntensityMicroPerWorker(p,row.Commodity)).Distinct().Single()/1_000_000UL)));
            Assert.Equal(checked(residentDemand+row.DemandMicro),market.Input.DemandMicro);
        }
        var margin=BigInteger.Max(BigInteger.Zero,network.Options.Max(o=>o.TwoCloseResultScaled-
            network.Options[0].TwoCloseResultScaled));
        var plan=SuefTerritorialSequentialPreview.PlanNetwork(session,paths,owner,new[]{founder.Id},40,800L,margin);
        Assert.Empty(plan.ProposedOrders);
        Assert.Equal(network.Options[0].TwoCloseResultScaled,Assert.Single(plan.Steps).AfterScaled);
        Assert.Same(first.State,session.Current);
        Assert.Equal(surviving,Stock(session.Current));
        var next=session.Advance(commands);
        Verify(next,refreshed.First);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,founder.Id,40,800L));
        var finance=next.Sustainability!.Finances.Single(f=>f.Owner==owner);
        Assert.Equal(network.Options[0].First.OperatingResultScaled,finance.OperatingResultScaled);
        _output.WriteLine($"TPD5E stock={surviving} next_stock={Stock(next.State)} installed_rows={installedDemand.Count} quotes={network.QuoteCount} checks={network.BuyerChecks} forecast_first={network.Options[0].First.OperatingResultScaled} native_first={finance.OperatingResultScaled}");
        var fixedCapitalSupply=frozen.Second.Goods.Single(g=>g.Item==founder.Commodity).ReceivedMicro;
        var actualSupply=refreshed.First.Goods.Single(g=>g.Item==founder.Commodity).ReceivedMicro;
        Assert.True(actualSupply<fixedCapitalSupply);
        Assert.Equal(funded,Stock(fundedOpening));
        // Commission a real ground crossing incident to the occupied
        // tile; its other endpoint has no population.
        var crossing=genesis.KnownLand(owner).Crossings
            .Where(c=>(c.A==node || c.B==node) && session.IsKnownConstructionSite(owner,c.Edge,node))
            .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First();
        var vacant=crossing.A==node?crossing.B:crossing.A;
        var road=session.Advance(commands,funding:new[]{new SuefEdgeFundingOrder(owner,crossing.Edge,funded)},
            construction:new[]{new FoundationConstructionWorkerAssignment(second.Id,1UL)});
        Assert.True(Assert.Single(road.State.Constructions.Projects).IsActivated);
        var roadOpening=session.Advance(commands);
        Assert.All(roadOpening.State.Workers.Workers,w=>Assert.Equal(node,w.TacticalTileId!.Value));
        var roadInstalled=SuefInstalledDemand.Project(roadOpening.State,provider,inventory).Demand;
        var vacantDemand=roadInstalled.Where(r=>r.Node==vacant).ToDictionary(r=>r.Commodity,r=>r.DemandMicro);
        Assert.NotEmpty(vacantDemand);
        Assert.Throws<InvalidOperationException>(()=>session.CaptureTerritorialPaths(owner,1,2L,int.MaxValue));
        var roadPaths=session.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        Assert.Equal(2,roadPaths.Nodes.Count);
        Assert.Contains(vacant,roadPaths.Nodes);
        var roadNetwork=SuefTerritorialNetworkPreview.Compare(session,roadPaths,owner,node,founder.Id,40,3200L);
        Assert.Equal(40,roadNetwork.QuoteCount);
        Assert.All(roadNetwork.Options,o=>{
            foreach(var close in new[]{o.First,o.Second})
            {
                Assert.Equal(2,close.Diets.Count);
                Assert.All(close.Goods,g=>{
                    var market=g.Nodes.Single(n=>n.Input.Node==vacant);
                    Assert.Equal(vacantDemand.GetValueOrDefault(g.Item),market.Input.DemandMicro);
                    Assert.Equal(0UL,market.Input.SupplyMicro);
                    if(market.Input.DemandMicro==0UL)
                    {
                        Assert.Equal(0UL,market.ReceivedMicro);
                        Assert.Null(market.PriceMicro);
                    }
                });
            }
        });
        // One explicitly chosen non-incumbent arm with a real predicted
        // delivery to the vacant installed-capital market. This is a
        // calibration of a conditional order, not the automatic selector.
        ulong RemoteGoods(SuefTerritorialNetworkClose close,CommodityId item)=>
            close.Goods.Single(g=>g.Item==item).Shipments
                .Where(s=>s.Source==node && s.Target==vacant)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
        var remoteOption=roadNetwork.Options.Skip(1)
            .Where(o=>o.Item.HasValue && vacantDemand.ContainsKey(o.Item.Value) &&
                RemoteGoods(o.First,o.Item.Value)>0UL)
            .OrderByDescending(o=>RemoteGoods(o.First,o.Item!.Value))
            .ThenBy(o=>o.Item!.Value.Value).FirstOrDefault();
        Assert.NotNull(remoteOption);
        var remoteItem=remoteOption!.Item!.Value;
        var predictedDelivery=RemoteGoods(remoteOption.First,remoteItem);
        Assert.True(predictedDelivery>0UL);
        Assert.Equal(0UL,RemoteGoods(roadNetwork.Options[0].First,remoteItem));
        // Reuse the accepted journal rather than generating another world.
        // Both arms start from the exact same authoritative publication.
        var switched=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        foreach(var accepted in session.Accepted)
            Assert.Equal(accepted.Hash,switched.AdvanceVerified(accepted.Witness).Hash);
        Assert.Equal(roadOpening.Hash,switched.LatestAccepted!.Hash);
        var applied=switched.Advance(commands,occupationOrders:new[]{
            new SuefLocalOccupationOrder(owner,founder.Id,node,SuefLocalGrowthSurplus.Role(remoteItem),remoteItem)});
        Assert.Equal(remoteItem,applied.State.Workers.Workers.Single(w=>w.Id==founder.Id).Commodity);
        foreach(var g in remoteOption.First.Goods)
        foreach(var n in g.Nodes)
        {
            ulong actualDemand=applied.Witness.Demand.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==g.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.DemandMicro));
            ulong switchedSupply=applied.Witness.Supply.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==g.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(n.Input.DemandMicro,actualDemand);
            Assert.Equal(n.Input.SupplyMicro,switchedSupply);
        }
        ulong NativeDelivery(SuefFirstEconomicPublication close)=>close.Witness.Lines
            .Where(l=>l.Seller==owner && l.Buyer==owner && l.SourceTile==node && l.BuyerTile==vacant &&
                l.Commodity==remoteItem).Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
        var actualDelivery=NativeDelivery(applied);
        Assert.True(actualDelivery>0UL);
        var deliveredBucket=applied.Maintenance!.Buckets.Single(b=>b.Owner==owner && b.Node==vacant && b.Item==remoteItem);
        Assert.Equal(actualDelivery,deliveredBucket.Market.ReceivedMicro);
        var predictedBucket=remoteOption.First.Goods.Single(g=>g.Item==remoteItem).Nodes.Single(n=>n.Input.Node==vacant);
        Assert.True(predictedBucket.ReceivedMicro>0UL);
        BigInteger Result(SuefFirstEconomicPublication close)=>close.Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled;
        var actualFreight=applied.Witness.Lines.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled);
        var predictedFreight=remoteOption.First.Goods.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.FreightScaled);
        var appliedSecond=switched.Advance(commands);
        Assert.Same(roadOpening.State,session.Current);
        var roadActual=session.Advance(commands);
        var roadForecast=roadNetwork.Options[0].First;
        foreach(var g in roadForecast.Goods)
        foreach(var n in g.Nodes)
        {
            var nativeDemand=roadActual.Witness.Demand.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==g.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.DemandMicro));
            Assert.Equal(n.Input.DemandMicro,nativeDemand);
            var nativeSupply=roadActual.Witness.Supply.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==g.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(n.Input.SupplyMicro,nativeSupply);
            if(n.Input.DemandMicro>0UL)
            {
                var bucket=roadActual.Maintenance!.Buckets.Single(b=>b.Owner==owner && b.Node==n.Input.Node && b.Item==g.Item);
                Assert.Equal(n.Maintenance,bucket.Market);
            }
        }
        Assert.Equal(roadForecast.OperatingResultScaled,roadActual.Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled);
        _output.WriteLine($"TPD5F vacant={vacant.FineStrategicCellId.Value} demand_rows={vacantDemand.Count} markets={roadPaths.Nodes.Count} native_finance_exact=true");
        Assert.Equal(0UL,NativeDelivery(roadActual));
        var unchangedSecond=session.Advance(commands);
        var estimatedGain=remoteOption.TwoCloseResultScaled-roadNetwork.Options[0].TwoCloseResultScaled;
        var realizedGain=Result(applied)+Result(appliedSecond)-Result(roadActual)-Result(unchangedSecond);
        // Preserve existing CI's one capital telemetry row, with additional
        // calibration fields. Frozen paths and stock are not exact forecasts.
        // Purchase after the physical close: no retrospective demand,
        // production or diet is attributed to the new resident.
        var unsupported=session.AssessGrowthOpportunity(owner,2_000_000UL,BigInteger.Zero,2,localSurplusGrowth:true);
        Assert.Equal(SuefAiGrowthEvidence.UnsupportedProfile,unsupported.Evidence);
        Assert.Null(unsupported.PurchaseDraft);
        var purchasePaths=session.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        var purchaseOpening=session.Current;
        var purchaseForecast=SuefTerritorialGrowthPreview.Compare(session,purchasePaths,owner,2,204,13120L);
        Assert.Equal(2,purchaseForecast.ParentCount);
        Assert.Equal(2,purchaseForecast.Cohorts.Sum(c=>c.ParentCount));
        Assert.All(purchaseForecast.Cohorts,c=>{
            Assert.Equal(node,c.Node);
            Assert.Equal(c.FirstResultScaled+c.SecondResultScaled-purchaseForecast.BaselineTwoCloseScaled,c.IncrementalScaled);
        });
        Assert.Equal(SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(
            purchaseForecast.Cohorts.Select(c=>(c.ParentCount,c.IncrementalScaled))),purchaseForecast.ExpectedIncrementalScaled);
        Assert.Equal(purchaseForecast.ExpectedIncrementalScaled-purchaseForecast.PurchaseCostScaled,
            purchaseForecast.ExpectedNetAfterPurchaseScaled);
        Assert.InRange(purchaseForecast.QuoteCount,142,204);
        Assert.InRange(purchaseForecast.BuyerChecks,1L,purchaseForecast.ReservedBuyerChecks);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialGrowthPreview.Compare(session,purchasePaths,owner,2,
            purchaseForecast.QuoteCount-1,purchaseForecast.ReservedBuyerChecks));
        Assert.Same(purchaseOpening,session.Current);
        var draft=session.PrepareGrowthDraft(owner).WithQuantity(1UL);
        Assert.Equal(draft.Quote.PendingMoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,
            purchaseForecast.PurchaseCostScaled);
        // Matched control: replay the identical accepted journal and retain
        // every incumbent occupation. No new world or artificial cash.
        var noPurchase=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        foreach(var publication in session.Accepted)
            Assert.Equal(publication.Hash,noPurchase.AdvanceVerified(publication.Witness).Hash);
        Assert.Equal(session.LatestAccepted!.Hash,noPurchase.LatestAccepted!.Hash);
        Assert.Equal(purchaseOpening.Treasury.Get(owner).CashScaled,noPurchase.Current.Treasury.Get(owner).CashScaled);
        var controlBirthClose=noPurchase.Advance(commands);
        var birth=session.Advance(commands,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        // Birth is after market and nutrition settlement. The common
        // purchase close has identical operating result and only the debit
        // separates the two cash balances.
        Assert.Equal(Result(controlBirthClose),Result(birth));
        Assert.Equal(purchaseForecast.PurchaseCostScaled,
            controlBirthClose.State.Treasury.Get(owner).CashScaled-birth.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(purchaseForecast.PurchaseCostScaled,
            birth.Sustainability!.Finances.Single(f=>f.Owner==owner).ReservedGrowthScaled);
        Assert.Empty(controlBirthClose.Witness.GrowthReservations);
        Assert.Equal(2,controlBirthClose.State.Workers.Workers.Count);
        var child=birth.State.Workers.Workers.Single(w=>w.Id!=founder.Id && w.Id!=second.Id);
        Assert.False(draft.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialGrowthPreview.Compare(session,purchasePaths,owner,2,204,13120L));
        Assert.Equal(PhysicalWorkerActivity.Other,child.Activity);
        Assert.Equal(node,child.TacticalTileId!.Value);
        Assert.DoesNotContain(birth.Witness.Timeline,t=>t.Worker==child.Id);
        Assert.Single(Assert.Single(birth.Witness.GrowthReservations).Parents);
        Assert.Equal(1UL,birth.State.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialNetworkPreview.Compare(session,roadPaths,owner,node,child.Id,62,3360L));
        var birthPaths=session.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        var childNetwork=SuefTerritorialNetworkPreview.Compare(session,birthPaths,owner,node,child.Id,62,3360L);
        Assert.Equal(62,childNetwork.QuoteCount);
        Assert.Equal(3360L,childNetwork.BuyerCheckBound);
        Assert.Null(childNetwork.Options[0].Item);
        Assert.All(childNetwork.Options,o=>{
            Assert.Equal(3,o.First.Diets.Count);
            Assert.Equal(3,o.Second.Diets.Count);
            Assert.Contains(o.First.Diets,d=>d.Worker==child.Id);
            Assert.Contains(o.Second.Diets,d=>d.Worker==child.Id);
        });
        // This fixture has one equivalent parent cohort. Apply the
        // occupation chosen BEFORE the purchase, not a hindsight optimum.
        var predictedCohort=Assert.Single(purchaseForecast.Cohorts);
        Assert.Equal(2,predictedCohort.ParentCount);
        Assert.Equal(node,predictedCohort.Node);
        Assert.NotNull(predictedCohort.Item);
        Assert.Equal(purchaseForecast.ExpectedIncrementalScaled,predictedCohort.IncrementalScaled);
        var actualInherited=birth.State.HumanEfficiency!.ReadProductionEfficiency(child,birth.State.Revision);
        var assignedItem=predictedCohort.Item!.Value;
        var assigned=childNetwork.Options.Single(o=>o.Item==assignedItem);
        Assert.Same(birth.State,session.Current);
        var childActual=session.Advance(commands,occupationOrders:new[]{
            new SuefLocalOccupationOrder(owner,child.Id,node,SuefLocalGrowthSurplus.Role(assignedItem),assignedItem)});
        Assert.Equal(assignedItem,childActual.State.Workers.Workers.Single(w=>w.Id==child.Id).Commodity);
        foreach(var g in assigned.First.Goods)
        foreach(var n in g.Nodes)
        {
            ulong childDemand=childActual.Witness.Demand.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==g.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.DemandMicro));
            ulong childSupply=childActual.Witness.Supply.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==g.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(n.Input.DemandMicro,childDemand);
            Assert.Equal(n.Input.SupplyMicro,childSupply);
        }
        Assert.Equal(1_000_000UL,childActual.Witness.Timeline.Where(t=>t.Worker==child.Id)
            .Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro)));
        // Complete two post-purchase closes in both branches. The
        // operating difference excludes the once-only purchase debit.
        var childSecond=session.Advance(commands);
        var controlFirst=noPurchase.Advance(commands);
        var controlSecond=noPurchase.Advance(commands);
        var actualBaseline=Result(controlFirst)+Result(controlSecond);
        var actualWithBirth=Result(childActual)+Result(childSecond);
        var realizedIncremental=actualWithBirth-actualBaseline;
        var realizedNet=realizedIncremental-purchaseForecast.PurchaseCostScaled;
        Assert.Equal(realizedNet,session.Current.Treasury.Get(owner).CashScaled-
            noPurchase.Current.Treasury.Get(owner).CashScaled);
        Assert.Equal(1UL,session.Current.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Equal(0UL,noPurchase.Current.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Equal(3,session.Current.Workers.Workers.Count);
        Assert.Equal(2,noPurchase.Current.Workers.Workers.Count);
        Assert.Equal(session.Current.Revision,noPurchase.Current.Revision);
        Assert.All(noPurchase.Current.Workers.Workers,w=>Assert.Equal(
            purchaseOpening.Workers.Workers.Single(p=>p.Id==w.Id).Commodity,w.Commodity));
        Assert.All(session.Current.Workers.Workers.Where(w=>w.Id!=child.Id),w=>Assert.Equal(
            purchaseOpening.Workers.Workers.Single(p=>p.Id==w.Id).Commodity,w.Commodity));
        Assert.Equal(assignedItem,session.Current.Workers.Workers.Single(w=>w.Id==child.Id).Commodity);
        var incrementalError=BigInteger.Abs(purchaseForecast.ExpectedIncrementalScaled-realizedIncremental);
        var netError=BigInteger.Abs(purchaseForecast.ExpectedNetAfterPurchaseScaled-realizedNet);
        Assert.Equal(incrementalError,netError);
        _output.WriteLine($"TPD3C funded={funded} surviving={surviving} next_stock={Stock(next.State)} frozen_supply={fixedCapitalSupply} actual_supply={actualSupply} frozen_surplus={frozen.Second.OperatingSurplusScaled} actual_surplus={refreshed.First.OperatingSurplusScaled} tpd5g_item={remoteItem.Value} predicted_delivery={predictedDelivery} actual_delivery={actualDelivery} predicted_price={predictedBucket.PriceMicro} actual_price={deliveredBucket.PriceMicro} predicted_burden={predictedBucket.Maintenance.BurdenScaled} actual_burden={deliveredBucket.Market.BurdenScaled} predicted_freight={predictedFreight} actual_freight={actualFreight} predicted_first={remoteOption.First.OperatingResultScaled} actual_first={Result(applied)} predicted_second={remoteOption.Second.OperatingResultScaled} actual_second={Result(appliedSecond)} estimated_gain={estimatedGain} realized_gain={realizedGain} tpd5h_child={child.Id.Value} child_item={assignedItem.Value} child_quotes={childNetwork.QuoteCount} child_checks={childNetwork.BuyerChecks} child_predicted_first={assigned.First.OperatingResultScaled} child_actual_first={Result(childActual)} tpd5i_cohorts={purchaseForecast.Cohorts.Count} growth_parent_count={purchaseForecast.ParentCount} growth_quotes={purchaseForecast.QuoteCount} growth_checks={purchaseForecast.BuyerChecks} growth_bound={purchaseForecast.ReservedBuyerChecks} expected_incremental={purchaseForecast.ExpectedIncrementalScaled} purchase_cost={purchaseForecast.PurchaseCostScaled} expected_net={purchaseForecast.ExpectedNetAfterPurchaseScaled} tpd5j_predicted_h={predictedCohort.InheritedH} actual_inherited_h={actualInherited} predicted_control={purchaseForecast.BaselineTwoCloseScaled} actual_control={actualBaseline} predicted_birth_first={predictedCohort.FirstResultScaled} predicted_birth_second={predictedCohort.SecondResultScaled} actual_birth_first={Result(childActual)} actual_birth_second={Result(childSecond)} actual_incremental={realizedIncremental} actual_net={realizedNet} absolute_error={incrementalError} native_supply_demand_exact=true");
        Assert.Equal(0UL,genesis.Current.Revision);

        void Verify(SuefFirstEconomicPublication close,SuefLocalGrowthScenario predicted)
        {
            Assert.All(close.Witness.Lines,l=>{
                Assert.Equal(owner,l.Seller);Assert.Equal(owner,l.Buyer);
                Assert.Equal(node,l.SourceTile);Assert.Equal(node,l.BuyerTile);
                Assert.Equal(BigInteger.Zero,l.PhysicalFreightScaled);
                Assert.Equal(BigInteger.Zero,l.ExternalTollsScaled);
            });
            foreach(var good in predicted.Goods)
            {
                var bucket=close.Maintenance!.Buckets.Single(b=>b.Owner==owner && b.Node==node && b.Item==good.Item);
                ulong supply=close.Witness.Supply.Where(s=>s.Owner==owner && s.Tile==node && s.Commodity==good.Item)
                    .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
                Assert.Equal(good.ReceivedMicro,supply);
                Assert.Equal(good.ReceivedMicro,bucket.Market.ReceivedMicro);
                Assert.Equal(good.DemandMicro,bucket.Market.DemandMicro);
                Assert.Equal(good.PriceMicro,bucket.PriceMicro);
                Assert.Equal(good.Maintenance.BurdenScaled,bucket.Market.BurdenScaled);
            }
            var finance=close.Sustainability!.Finances.Single(f=>f.Owner==owner);
            Assert.Equal(predicted.GrossScaled,finance.CreditScaled);
            Assert.Equal(predicted.OperatingSurplusScaled,finance.OperatingResultScaled);
            foreach(var diet in predicted.Diets)
            {
                var person=close.State.Workers.Workers.Single(w=>w.Id==diet.Worker);
                Assert.Equal(diet.EfficiencyMicro,close.State.HumanEfficiency!.ReadProductionEfficiency(person,close.State.Revision));
            }
        }
    }
}
