using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialTradeNativeTests
{
    private readonly ITestOutputHelper _output;
    public SuefTerritorialTradeNativeTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ConnectedFoodAccessCanSustainNonfoodSpecializationDespiteZeroLocalFood()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var node=founder.TacticalTileId!.Value;
        var surface=geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;

        // A second stationary producer at a real adjacent land market.
        // Pick a viable crop and an admitted physical crossing, not a
        // fabricated route or a modification of the trade solver.
        var candidates=topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id))
            .SelectMany(tile=>primary.Crops.Values.Select(item=>(Tile:tile,Item:item,
                Output:primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)))
            .Where(c=>c.Output>0UL)
            .OrderByDescending(c=>c.Output).ThenBy(c=>c.Tile.FineStrategicCellId.Value).ThenBy(c=>c.Item.Value)
            .GroupBy(c=>c.Tile).Select(g=>g.First()).ToArray();
        WorldState.SuefGenesisExploration? genesis=null;
        PhysicalWorkerRuntimeRecord? supplier=null;
        foreach(var candidate in candidates)
        {
            var region=geography.Boards.Where(p=>p.Value.Contains(candidate.Tile.FineStrategicCellId))
                .OrderBy(p=>p.Key.Value).First().Key;
            var other=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
                region,candidate.Item,candidate.Output,PhysicalWorkerActivity.Producing,
                founder.DemandMultiplierMicro,candidate.Tile,PhysicalWorkerOccupation.Agriculture);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
                new PhysicalWorkerRuntimeState(new[]{founder,other},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(c=>
                (c.A==node && c.B==candidate.Tile)||(c.B==node && c.A==candidate.Tile)))continue;
            genesis=proposed;supplier=other;break;
        }
        Assert.NotNull(genesis);
        Assert.NotNull(supplier);
        var opening=genesis!.Current;
        var source=supplier!.TacticalTileId!.Value;
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var objectives=SuefTerritorialObjectivePreview.Compare(opening,primary,projection,
            rules.Settlement.Demand,owner,node,founder.Id,20);
        var specialization=objectives.Options.Where(o=>o.Item is { } i && (i.Value<3U||i.Value>8U))
            .OrderByDescending(o=>o.First.GrossScaled).First();
        Assert.Equal(1,specialization.ZeroNextH);
        Assert.All(specialization.Second.Goods,g=>Assert.Equal(0UL,g.ReceivedMicro));
        var commands=Array.Empty<SuefFounderStep>();
        var selected=specialization.Item!.Value;
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialAccessPreview.Compare(session,owner,node,founder.Id,20,0U));
        var first=session.Advance(commands,occupationOrders:new[]{
            new SuefLocalOccupationOrder(owner,founder.Id,node,SuefLocalGrowthSurplus.Role(selected),selected)});
        var reading=SuefConnectedEconomy.Read(session,owner)!;
        var food=reading.Rows.Where(row=>row.Node==node && row.Item.Value is >=3U and <=8U).ToArray();
        Assert.All(food,row=>Assert.Equal(BigInteger.Zero,row.ProducedMicro));
        Assert.True(food.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.DomesticIntertileReceivedMicro)>0);
        Assert.Contains(first.Witness.Lines,l=>l.SourceTile==source && l.BuyerTile==node &&
            l.Commodity.Value is >=3U and <=8U && l.GoodsMicro>0UL);
        foreach(var good in specialization.First.Goods)
        {
            var row=reading.Rows.Single(r=>r.Node==node && r.Item==good.Item);
            Assert.Equal(new BigInteger(good.ReceivedMicro),row.ProducedMicro);
            Assert.Equal(new BigInteger(good.DemandMicro),row.DemandMicro);
        }
        var worker=first.State.Workers.Workers.Single(w=>w.Id==founder.Id);
        var actualH=first.State.HumanEfficiency!.ReadProductionEfficiency(worker,first.State.Revision);
        Assert.True(actualH.Sign>0);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialAccessPreview.Compare(session,owner,node,founder.Id,19,0U));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefTerritorialAccessPreview.Compare(session,owner,node,founder.Id,20,10_001U));
        var access=SuefTerritorialAccessPreview.Compare(session,owner,node,founder.Id,20,0U);
        Assert.Equal(first.State.Revision,access.SourceCycle);
        Assert.Equal(20,access.QuoteCount);
        var stay=access.Options[0];
        Assert.Equal(selected,stay.Item!.Value);
        Assert.Equal(actualH,stay.Continuity.Diets.Single().EfficiencyMicro);
        Assert.Equal(BigInteger.Zero,stay.Stress.Diets.Single().EfficiencyMicro);
        Assert.All(stay.Stress.NextProduction,p=>Assert.Equal(0UL,p.GoodsMicro));
        Assert.All(stay.Continuity.Food,g=>{
            var row=food.Single(r=>r.Item==g.Item);
            Assert.Equal(0UL,g.ProducedMicro);
            Assert.Equal(0UL,g.LocalReceivedMicro);
            Assert.Equal(row.ReceivedMicro,new BigInteger(g.ReceivedMicro));
        });
        var half=SuefTerritorialAccessPreview.Compare(session,owner,node,founder.Id,20,5_000U).Options[0].Stress;
        foreach(var good in half.Food)
            Assert.Equal(stay.Continuity.Food.Single(g=>g.Item==good.Item).ExternalReceivedMicro/2UL,good.ExternalReceivedMicro);
        Assert.InRange(half.Diets.Single().EfficiencyMicro,BigInteger.Zero,actualH);
        Assert.Contains(access.Options.SelectMany(o=>o.Continuity.Food),g=>g.UnobservedLocalRetention && g.ProducedMicro>0UL);
        var financial=SuefTerritorialFinancialPreview.Compare(session,owner,node,founder.Id,20,0U);
        Assert.Equal(access.SourceCycle,financial.SourceCycle);
        Assert.Equal(access.QuoteCount,financial.QuoteCount);
        Assert.Equal(access.Options.Select(o=>o.Item).ToArray(),financial.Options.Select(o=>o.Item).ToArray());
        var stayFinance=financial.Options[0];
        Assert.NotNull(stayFinance.Continuity.OperatingContributionScaled);
        Assert.NotNull(stayFinance.Stress.OperatingContributionScaled);
        foreach(var good in stayFinance.Continuity.Goods)
        {
            var interrupted=stayFinance.Stress.Goods.Single(g=>g.Item==good.Item);
            Assert.Equal(good.GrossScaled,interrupted.GrossScaled);
            Assert.Equal(good.FreightScaled,interrupted.FreightScaled);
            Assert.Equal(good.TollsScaled,interrupted.TollsScaled);
            Assert.True(interrupted.ReceivedMicro<=good.ReceivedMicro);
        }
        foreach(var o in financial.Observations)
        {
            var row=reading.Rows.Single(r=>r.Node==node && r.Item==o.Item);
            var priorFinance=SuefTerritorialFinancialPreview.Project(o,(ulong)row.DemandMicro,o.ProducedMicro,10_000U);
            Assert.Equal(row.OperatingContributionBeforeTollIncomeScaled,priorFinance.OperatingContributionScaled);
            Assert.Equal(row.PhysicalFreightScaled,priorFinance.FreightScaled);
            Assert.Equal(row.ExternalTollsPaidScaled,priorFinance.TollsScaled);
        }
        Assert.Contains(financial.Options.SelectMany(o=>o.Continuity.Goods),
            g=>g.UnobservedLocalRetention && g.ProducedMicro>0UL);
        var decisions=SuefTerritorialDecisionPreview.Compare(session,owner,node,founder.Id,20,0U);
        Assert.Equal(financial.SourceCycle,decisions.SourceCycle);
        Assert.Equal(financial.QuoteCount,decisions.QuoteCount);
        Assert.Equal(financial.Options.Select(o=>o.Item).ToArray(),decisions.Options.Select(o=>o.Item).ToArray());
        var unchanged=decisions.Options[0];
        Assert.Equal(SuefTerritorialDecisionStatus.NoImprovement,unchanged.Status);
        Assert.Equal((BigInteger?)BigInteger.Zero,unchanged.ContinuityGainScaled);
        Assert.Equal((BigInteger?)BigInteger.Zero,unchanged.StressGainScaled);
        Assert.Equal(actualH,unchanged.Continuity.NextDiets.Single().EfficiencyMicro);
        Assert.Equal(BigInteger.Zero,unchanged.Stress.NextDiets.Single().EfficiencyMicro);
        foreach(var option in decisions.Options)
        {
            var f=financial.Options.Single(o=>o.Item==option.Item);
            var a=access.Options.Single(o=>o.Item==option.Item);
            void Verify(SuefTerritorialDecisionCase result,SuefTerritorialFinancialCase firstCase,SuefTerritorialAccessCase accessCase)
            {
                var next=new SuefTerritorialFinancialCase(financial.Observations.Select(o=>
                    SuefTerritorialFinancialPreview.Project(o,
                        access.DemandReference.Single(d=>d.Item==o.Item).DemandMicro,
                        accessCase.NextProduction.Where(w=>w.Item==o.Item)
                            .Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro)),
                        accessCase.ExternalRetentionBasisPoints)).ToArray());
                Assert.Equal(firstCase.OperatingContributionScaled+next.OperatingContributionScaled,result.TwoCloseContributionScaled);
                Assert.Equal(accessCase.Diets.ToArray(),result.NextDiets.ToArray());
            }
            Verify(option.Continuity,f.Continuity,a.Continuity);
            Verify(option.Stress,f.Stress,a.Stress);
        }
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialDecisionPreview.Compare(session,owner,node,founder.Id,19,0U));
        Assert.Same(first.State,session.Current);
        Assert.Same(first,session.LatestAccepted);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialBilateralPreview.Compare(session,owner,node,founder.Id,20,1600L));
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialBilateralPreview.Compare(session,owner,node,founder.Id,21,1599L));
        var bilateral=SuefTerritorialBilateralPreview.Compare(session,owner,node,founder.Id,21,1600L);
        Assert.Equal(21,bilateral.QuoteCount);
        Assert.Equal(1600L,bilateral.LotBound);
        Assert.InRange(bilateral.Lots,1L,bilateral.LotBound);
        Assert.Equal(decisions.Options.Select(o=>o.Item).ToArray(),bilateral.Options.Select(o=>o.Item).ToArray());
        Assert.All(bilateral.Options,o=>{
            foreach(var close in new[]{o.First,o.Second})
            {
                Assert.Equal(2,close.Diets.Count);
                Assert.All(close.Goods,g=>Assert.Equal(
                    (BigInteger)g.Input.OriginSupplyMicro+g.Input.DestinationSupplyMicro,
                    (BigInteger)g.OriginReceivedMicro+g.DestinationReceivedMicro));
            }
        });
        Assert.Same(first.State,session.Current);
        var selection=SuefTerritorialSelectionPreview.Select(bilateral,BigInteger.Zero);
        Assert.Equal(selected,selection.Incumbent!.Value);
        Assert.Equal(bilateral.QuoteCount,selection.QuoteCount);
        Assert.Equal(bilateral.Lots,selection.Lots);
        Assert.Equal(bilateral.Options.Count,selection.Alternatives.Count);
        Assert.True(selection.Alternatives.Single(o=>o.Item==new CommodityId(3U)).GainScaled.Sign<0);
        Assert.True(selection.Alternatives.Single(o=>o.Item==new CommodityId(4U)).GainScaled.Sign>0);
        var maxGain=BigInteger.Max(BigInteger.Zero,selection.Alternatives.Max(o=>o.GainScaled));
        var retain=SuefTerritorialSelectionPreview.Select(bilateral,maxGain);
        Assert.Equal(SuefTerritorialSelectionStatus.Retain,retain.Status);
        Assert.Equal(selected,retain.Candidate!.Value);
        Assert.Same(first.State,session.Current);
        Assert.Throws<InvalidOperationException>(()=>session.CaptureTerritorialPaths(owner,1,2L,int.MaxValue));
        Assert.Throws<InvalidOperationException>(()=>session.CaptureTerritorialPaths(owner,2,1L,int.MaxValue));
        var paths=session.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        Assert.Equal(first.State.Revision,paths.SourceCycle);
        Assert.Equal(owner,paths.Owner);
        Assert.Equal(2,paths.OriginSearches);
        Assert.Equal(2L,paths.PairCount);
        Assert.Equal(new[]{node,source}.OrderBy(n=>n.FineStrategicCellId.Value).ToArray(),paths.Nodes.ToArray());
        Assert.Throws<InvalidOperationException>(()=>session.CaptureTerritorialPaths(owner,2,2L,paths.GraphLocations-1));
        var rates=paths.Read(session,owner);
        var generalizedPaths=session.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        Assert.Equal(paths.Nodes.ToArray(),generalizedPaths.Nodes.ToArray());
        Assert.Equal(paths.PairCount,generalizedPaths.PairCount);
        Assert.Equal((long)paths.GraphLocations,generalizedPaths.GraphLocations);
        Assert.Equal(paths.OriginSearches,generalizedPaths.OriginSearches);
        Assert.Equal(rates.Select(p=>(owner,p.Key.Source,p.Key.Target,p.Value)).ToArray(),
            generalizedPaths.Read(session).Select(p=>(p.Key.Seller,p.Key.Source,p.Key.Target,p.Value)).ToArray());
        Assert.Equal(2,rates.Count);
        Assert.True(rates[(node,source)]<=bilateral.DirectRateHalfMicro);
        Assert.True(rates[(source,node)]<=bilateral.DirectRateHalfMicro);
        var repeated=session.CaptureTerritorialPaths(owner,2,2L,paths.GraphLocations);
        Assert.Equal(rates.ToArray(),repeated.Read(session,owner).ToArray());
        var otherSession=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(first.Hash,otherSession.AdvanceVerified(first.Witness).Hash);
        Assert.Throws<InvalidOperationException>(()=>paths.Read(otherSession,owner));
        Assert.Same(first.State,session.Current);
        Assert.Same(first,session.LatestAccepted);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,founder.Id,20,3200L));
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,founder.Id,21,3199L));
        var network=SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,founder.Id,21,3200L);
        Assert.Equal(21,network.QuoteCount);
        Assert.Equal(3200L,network.BuyerCheckBound);
        Assert.InRange(network.BuyerChecks,1L,network.BuyerCheckBound);
        Assert.Equal(bilateral.Options.Select(o=>o.Item).ToArray(),network.Options.Select(o=>o.Item).ToArray());
        Assert.All(network.Options,o=>Assert.Equal(2,o.First.Diets.Count));
        if(rates.Values.All(rate=>rate==bilateral.DirectRateHalfMicro))
        {
            foreach(var option in network.Options)
            {
                var pair=bilateral.Options.Single(o=>o.Item==option.Item);
                Assert.Equal(pair.TwoCloseResultScaled,option.TwoCloseResultScaled);
                Assert.Equal(pair.First.Diets.OrderBy(d=>d.Worker.Value).ToArray(),
                    option.First.Diets.OrderBy(d=>d.Worker.Value).ToArray());
            }
        }
        Assert.Same(first.State,session.Current);
        var second=session.Advance(commands);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,founder.Id,21,3200L));
        Assert.Throws<InvalidOperationException>(()=>paths.Read(session,owner));
        Assert.Throws<InvalidOperationException>(()=>generalizedPaths.Read(session));
        var nextPaths=session.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        Assert.Equal(second.State.Revision,nextPaths.SourceCycle);
        Assert.Equal(2,nextPaths.Read(session,owner).Count);
        var crossSales=second.Witness.Lines.Where(l=>l.SourceTile!=l.BuyerTile).ToArray();
        Assert.NotEmpty(crossSales);
        foreach(var sale in crossSales)
        {
            Assert.Equal(BigInteger.Zero,sale.ExternalTollsScaled);
            Assert.Equal((BigInteger)sale.GoodsMicro*rates[(sale.SourceTile,sale.BuyerTile)]*5_000U,
                sale.PhysicalFreightScaled);
        }
        _output.WriteLine($"TPD5B cycle={paths.SourceCycle} origins={paths.OriginSearches} pairs={paths.PairCount} locations={paths.GraphLocations} native_sales={crossSales.Length} stale_rejected=true");
        var realized=second.Witness.Supply.Where(s=>s.Owner==owner && s.Tile==node && s.Commodity==selected)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
        Assert.True(realized>0UL);
        Assert.Equal(realized,stay.Continuity.NextProduction.Single().GoodsMicro);
        // With one unchanged producer, no stock and full-turn effort,
        // only actual settled H should change the next technical output.
        var uses=FoundationTerritorialProductionLoads.FromUses(projection.Policy,new[]{
            new FoundationTerritorialProductiveUse(worker.Id,owner,node,worker.Occupation!.Value,selected,1_000_000UL)});
        var quote=primary.QuoteTerritorial(first.State,owner,node,worker.Occupation!.Value,selected,projection,uses);
        Assert.Equal(FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(first.State,worker,
            quote.WholeTurnOutput,1_000_000UL),realized);
        var contribution=reading.Rows.Where(r=>r.Node==node)
            .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.OperatingContributionBeforeTollIncomeScaled!.Value);
        _output.WriteLine($"TPD3D item={selected.Value} isolated_h=0 connected_h={actualH} isolated_next_supply=0 actual_next_supply={realized} isolated_surplus={specialization.First.OperatingSurplusScaled} actual_node_contribution={contribution}");
        // Calibration is against actual unchanged-connectivity native
        // closes, NOT the hypothetical inbound interruption scenario.
        // Sample at most four distinct arms, chosen deterministically
        // before any counterfactual: incumbent, best known financial
        // continuity gain, first unpriced option, first crop alternative.
        var known=decisions.Options.Skip(1).Where(o=>o.ContinuityGainScaled.HasValue)
            .OrderByDescending(o=>o.ContinuityGainScaled!.Value).ThenBy(o=>o.Item!.Value.Value).FirstOrDefault();
        var unknown=decisions.Options.Skip(1).FirstOrDefault(o=>!o.ContinuityGainScaled.HasValue);
        var crop=decisions.Options.Skip(1).FirstOrDefault(o=>o.Item is { } i && i.Value is >=3U and <=8U);
        var arms=new[]{unchanged,known,unknown,crop}.Where(o=>o is not null)
            .Select(o=>o!).DistinctBy(o=>o.Item).ToArray();
        Assert.InRange(arms.Length,2,4);
        Assert.Same(unchanged,arms[0]);
        var liveOpening=session.Current;
        var liveAccepted=session.LatestAccepted;
        int liveCount=session.Accepted.Count;
        BigInteger? baselineLocal=null,baselineCivilization=null,baselineH=null;
        int complete=0,unpriced=0,financialSignMatches=0,nutritionSignMatches=0;
        int falseLocalDominance=0,externalityCases=0;
        BigInteger maxGainError=BigInteger.Zero,maxHErr=BigInteger.Zero;
        foreach(var arm in arms)
        {
            // Each arm reconstructs the same accepted opening by replay.
            // Never send counterfactual orders to the original session.
            var fork=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
            var accepted=fork.AdvanceVerified(first.Witness);
            Assert.Equal(first.Hash,accepted.Hash);
            var orders=arm.Item==selected?Array.Empty<SuefLocalOccupationOrder>():
                new[]{new SuefLocalOccupationOrder(owner,founder.Id,node,
                    SuefLocalGrowthSurplus.Role(arm.Item!.Value),arm.Item.Value)};
            var a=fork.Advance(commands,occupationOrders:orders);
            var ea=SuefConnectedEconomy.Read(fork,owner)!;
            var b=fork.Advance(commands);
            var eb=SuefConnectedEconomy.Read(fork,owner)!;
            BigInteger Contribution(SuefConnectedEconomyReading e)=>
                e.Rows.Where(r=>r.Node==node).Aggregate(BigInteger.Zero,
                    (sum,r)=>sum+r.OperatingContributionBeforeTollIncomeScaled!.Value);
            var actualLocal=Contribution(ea)+Contribution(eb);
            var actualCivilization=ea.ObservedOperatingResultScaled!.Value+eb.ObservedOperatingResultScaled!.Value;
            var resident=a.State.Workers.Workers.Single(w=>w.Id==founder.Id);
            var h=a.State.HumanEfficiency!.ReadProductionEfficiency(resident,a.State.Revision);
            var predictedH=arm.Continuity.NextDiets.Single().EfficiencyMicro;
            // Technical production at the first close is not approximate;
            // differences in subsequent output can follow from nutrition.
            var expected=financial.Options.Single(o=>o.Item==arm.Item).Continuity;
            foreach(var good in expected.Goods)
            {
                var native=ea.Rows.Single(r=>r.Node==node && r.Item==good.Item);
                Assert.Equal(new BigInteger(good.ProducedMicro),native.ProducedMicro);
                Assert.Equal(new BigInteger(good.DemandMicro),native.DemandMicro);
            }
            if(arm==unchanged)
            {
                Assert.Equal(second.Hash,a.Hash);
                baselineLocal=actualLocal;baselineCivilization=actualCivilization;baselineH=h;
            }
            var pair=bilateral.Options.Single(o=>o.Item==arm.Item);
            var pairBaseline=bilateral.Options[0];
            var pairGain=pair.TwoCloseResultScaled-pairBaseline.TwoCloseResultScaled;
            foreach(var good in pair.First.Goods)
            {
                Assert.Equal(new BigInteger(good.Input.OriginSupplyMicro),
                    ea.Rows.Single(r=>r.Node==node && r.Item==good.Input.Item).ProducedMicro);
                Assert.Equal(new BigInteger(good.Input.DestinationSupplyMicro),
                    ea.Rows.Single(r=>r.Node==source && r.Item==good.Input.Item).ProducedMicro);
            }
            _output.WriteLine($"TPD4A CASE item={arm.Item?.Value??0U} bilateral_gain={pairGain} actual_civilization_gain={actualCivilization-baselineCivilization!.Value} bilateral_h={pair.First.Diets.Single(d=>d.Worker==founder.Id).EfficiencyMicro} actual_h={h} direct_rate={bilateral.DirectRateHalfMicro} lots={bilateral.Lots} lot_bound={bilateral.LotBound}");
            var localGain=actualLocal-baselineLocal!.Value;
            var civilizationGain=actualCivilization-baselineCivilization!.Value;
            var hGain=h-baselineH!.Value;
            var predictedHGain=predictedH-unchanged.Continuity.NextDiets.Single().EfficiencyMicro;
            maxHErr=BigInteger.Max(maxHErr,BigInteger.Abs(predictedH-h));
            if(arm!=unchanged)
            {
                if(predictedHGain.Sign==hGain.Sign)nutritionSignMatches++;
                if(localGain!=civilizationGain)externalityCases++;
                if(arm.ContinuityGainScaled is { } predictedGain)
                {
                    complete++;
                    if(predictedGain.Sign==localGain.Sign)financialSignMatches++;
                    maxGainError=BigInteger.Max(maxGainError,BigInteger.Abs(predictedGain-localGain));
                    if(arm.Status==SuefTerritorialDecisionStatus.ConditionalDominance &&
                        (localGain.Sign<0 || hGain.Sign<0))falseLocalDominance++;
                }
                else unpriced++;
            }
            Assert.Equal(first.State.Revision+2UL,b.State.Revision);
            Assert.Equal(3,fork.Accepted.Count);
            _output.WriteLine($"TPD3H CASE item={arm.Item?.Value??0U} status={arm.Status} forecast_gain={arm.ContinuityGainScaled?.ToString()??"unknown"} actual_local_gain={localGain} actual_civilization_gain={civilizationGain} forecast_h={predictedH} actual_h={h} actual_h_gain={hGain} unobserved_retention={arm.Continuity.UnobservedLocalRetention}");
        }
        Assert.Equal(arms.Length-1,complete+unpriced);
        Assert.InRange(financialSignMatches,0,complete);
        Assert.InRange(nutritionSignMatches,0,arms.Length-1);
        Assert.InRange(falseLocalDominance,0,complete);
        Assert.InRange(externalityCases,0,arms.Length-1);
        Assert.Same(liveOpening,session.Current);
        Assert.Same(liveAccepted,session.LatestAccepted);
        Assert.Equal(liveCount,session.Accepted.Count);
        _output.WriteLine($"TPD3H RESULT arms={arms.Length} complete={complete} unpriced={unpriced} financial_sign_matches={financialSignMatches} nutrition_sign_matches={nutritionSignMatches} false_local_dominance={falseLocalDominance} externality_cases={externalityCases} max_gain_error_scaled={maxGainError} max_h_error_micro={maxHErr} unchanged=true");
        // Reuse geography, but start a separate diagnostic census with
        // one additional idle resident. No population purchase policy change.
        var idle=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(supplier.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            founder.DemandMultiplierMicro,node,PhysicalWorkerOccupation.Unassigned);
        var idleGenesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,supplier,idle},true,true),rules.Nutrition);
        var idleSession=new SuefConsecutiveEconomicSession(idleGenesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var idleOpening=idleSession.Advance(commands);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialBilateralPreview.Compare(idleSession,owner,node,idle.Id,41,1680L));
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialBilateralPreview.Compare(idleSession,owner,node,idle.Id,42,1679L));
        var idlePreview=SuefTerritorialBilateralPreview.Compare(idleSession,owner,node,idle.Id,42,1680L);
        Assert.Equal(42,idlePreview.QuoteCount);
        Assert.Equal(1680L,idlePreview.LotBound);
        Assert.InRange(idlePreview.Lots,1L,idlePreview.LotBound);
        Assert.Null(idlePreview.Options[0].Item);
        Assert.All(idlePreview.Options,o=>{
            Assert.Equal(3,o.First.Diets.Count);
            Assert.Equal(3,o.Second.Diets.Count);
            Assert.Equal(idlePreview.Options[0].First.Goods.Select(g=>g.Input.OriginDemandMicro).ToArray(),
                o.First.Goods.Select(g=>g.Input.OriginDemandMicro).ToArray());
        });
        var idleSelection=SuefTerritorialSelectionPreview.Select(idlePreview,BigInteger.Zero);
        Assert.Null(idleSelection.Incumbent);
        Assert.Equal(idlePreview.QuoteCount,idleSelection.QuoteCount);
        if(idleSelection.Status==SuefTerritorialSelectionStatus.ConditionalSwitch)
        {
            Assert.NotNull(idleSelection.Candidate);
            Assert.True(idleSelection.GainScaled.Sign>0);
            Assert.False(idleSelection.Alternatives.Single(o=>o.Item==idleSelection.Candidate).IntroducesZeroH);
        }
        else Assert.Null(idleSelection.Candidate);
        // Force a known viable hypothetical crop assignment independently
        // of selection to test the shared-load update even if policy retains.
        var provisional=new Dictionary<PhysicalWorkerId,CommodityId>{{idle.Id,founder.Commodity}};
        var updated=SuefTerritorialBilateralPreview.Compare(idleSession,owner,node,founder.Id,41,1600L,provisional);
        Assert.Equal(41,updated.QuoteCount);
        var afterCrop=idlePreview.Options.Single(o=>o.Item==founder.Commodity);
        Assert.Equal(afterCrop.TwoCloseResultScaled,updated.Options[0].TwoCloseResultScaled);
        Assert.Equal(afterCrop.First.Goods.Select(g=>g.Input.OriginSupplyMicro).ToArray(),
            updated.Options[0].First.Goods.Select(g=>g.Input.OriginSupplyMicro).ToArray());
        var priorUnchanged=SuefTerritorialBilateralPreview.Compare(idleSession,owner,node,founder.Id,21,1600L);
        Assert.NotEqual(priorUnchanged.Options[0].First.Goods.Single(g=>g.Input.Item==founder.Commodity).Input.OriginSupplyMicro,
            updated.Options[0].First.Goods.Single(g=>g.Input.Item==founder.Commodity).Input.OriginSupplyMicro);
        var plan=SuefTerritorialSequentialPreview.Plan(idleSession,owner,new[]{founder.Id,idle.Id},83,3280L,BigInteger.Zero);
        Assert.Equal(new[]{idle.Id,founder.Id},plan.Steps.Select(p=>p.Worker).ToArray());
        Assert.Equal(plan.Steps[0].AfterScaled,plan.Steps[1].BeforeScaled);
        Assert.InRange(plan.QuoteCount,63,83);
        Assert.Equal(3280L,plan.ReservedLots);
        Assert.InRange(plan.Lots,1L,plan.ReservedLots);
        Assert.Equal(plan.Steps.Where(p=>p.Selection.Status==SuefTerritorialSelectionStatus.ConditionalSwitch)
            .Select(p=>p.Worker).ToArray(),plan.ProposedOrders.Select(o=>o.Worker).ToArray());
        Assert.All(plan.Steps,p=>Assert.True(p.AfterScaled>=p.BeforeScaled));
        var replayPlan=SuefTerritorialSequentialPreview.Plan(idleSession,owner,new[]{idle.Id,founder.Id},83,3280L,BigInteger.Zero);
        Assert.Equal(plan.ProposedOrders.ToArray(),replayPlan.ProposedOrders.ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialSequentialPreview.Plan(idleSession,owner,
            new[]{idle.Id,founder.Id},plan.QuoteCount-1,3280L,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialSequentialPreview.Plan(idleSession,owner,
            new[]{idle.Id,founder.Id},83,3279L,BigInteger.Zero));
        Assert.Same(idleOpening.State,idleSession.Current);
        Assert.Same(idleOpening,idleSession.LatestAccepted);
        Assert.Single(idleSession.Accepted);
        var finalAssignments=plan.ProposedOrders.ToDictionary(o=>o.Worker,o=>o.Commodity);
        var finalProjection=SuefTerritorialBilateralPreview.Compare(idleSession,owner,node,founder.Id,41,1600L,finalAssignments).Options[0];
        Assert.Equal(plan.Steps[^1].AfterScaled,finalProjection.TwoCloseResultScaled);
        var planFork=new SuefConsecutiveEconomicSession(idleGenesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(idleOpening.Hash,planFork.AdvanceVerified(idleOpening.Witness).Hash);
        var appliedPlan=planFork.Advance(commands,occupationOrders:plan.ProposedOrders);
        foreach(var good in finalProjection.First.Goods)
        {
            ulong Supply(PhysicalTacticalTileId at)=>appliedPlan.Witness.Supply.Where(v=>v.Owner==owner &&
                v.Tile==at && v.Commodity==good.Input.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(good.Input.OriginSupplyMicro,Supply(node));
            Assert.Equal(good.Input.DestinationSupplyMicro,Supply(source));
        }
        Assert.Same(idleOpening.State,idleSession.Current);
        _output.WriteLine($"TPD4D steps={plan.Steps.Count} orders={plan.ProposedOrders.Count} quotes={plan.QuoteCount} lots={plan.Lots} reserved_lots={plan.ReservedLots} forecast_gain={plan.Steps[^1].AfterScaled-plan.Steps[0].BeforeScaled} native_supply_exact=true");
        var newCrop=idlePreview.Options.Single(o=>o.Item==founder.Commodity);
        Assert.Same(idleOpening.State,idleSession.Current);
        var actualIdle=idleSession.Advance(commands,occupationOrders:new[]{
            new SuefLocalOccupationOrder(owner,idle.Id,node,PhysicalWorkerOccupation.Agriculture,founder.Commodity)});
        foreach(var good in newCrop.First.Goods)
        {
            ulong Supply(PhysicalTacticalTileId at)=>actualIdle.Witness.Supply.Where(v=>v.Owner==owner &&
                v.Tile==at && v.Commodity==good.Input.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(good.Input.OriginSupplyMicro,Supply(node));
            Assert.Equal(good.Input.DestinationSupplyMicro,Supply(source));
        }
        Assert.Equal(0UL,idleGenesis.Current.Revision);
        _output.WriteLine($"TPD4B idle_arms={idlePreview.Options.Count} quotes={idlePreview.QuoteCount} lots={idlePreview.Lots} bound={idlePreview.LotBound} first_supply_exact=true");
        // Third stationary market on the same geography; idle residents
        // consume even without local production. No new world generation.
        var thirdTile=topology.Cells[checked((int)source.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Concat(topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds)
            .Distinct().Where(id=>id!=node.FineStrategicCellId && id!=source.FineStrategicCellId &&
                surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .OrderBy(id=>id.Value).Select(id=>new PhysicalTacticalTileId(topology.Parameters,id)).First();
        var thirdRegion=geography.Boards.Where(p=>p.Value.Contains(thirdTile.FineStrategicCellId))
            .OrderBy(p=>p.Key.Value).First().Key;
        var third=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(supplier.Id.Value+1UL),owner,
            thirdRegion,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            founder.DemandMultiplierMicro,thirdTile,PhysicalWorkerOccupation.Unassigned);
        var threeGenesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,supplier,third},true,true),rules.Nutrition);
        var threeSession=new SuefConsecutiveEconomicSession(threeGenesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var threeOpening=threeSession.Advance(commands);
        var threePaths=threeSession.CaptureTerritorialPaths(owner,3,6L,int.MaxValue);
        Assert.Equal(3,threePaths.Nodes.Count);
        var three= SuefTerritorialNetworkPreview.Compare(threeSession,threePaths,owner,node,founder.Id,21,7200L);
        Assert.Equal(21,three.QuoteCount);
        Assert.Equal(7200L,three.BuyerCheckBound);
        Assert.All(three.Options,o=>{
            foreach(var close in new[]{o.First,o.Second})
            {
                Assert.Equal(3,close.Diets.Count);
                Assert.Equal(20,close.Goods.Count);
                Assert.All(close.Goods,g=>{
                    Assert.Equal(3,g.Nodes.Count);
                    Assert.Equal(g.Nodes.Aggregate(BigInteger.Zero,(sum,n)=>sum+n.Input.SupplyMicro),
                        g.Nodes.Aggregate(BigInteger.Zero,(sum,n)=>sum+n.ReceivedMicro));
                    Assert.Equal(0UL,g.Nodes.Single(n=>n.Input.Node==thirdTile).Input.SupplyMicro);
                });
            }
        });
        Assert.Same(threeOpening.State,threeSession.Current);
        var threePlan=SuefTerritorialSequentialPreview.PlanNetwork(threeSession,threePaths,owner,
            new[]{founder.Id,third.Id},44,14760L,BigInteger.Zero);
        Assert.Equal(new[]{third.Id,founder.Id},threePlan.Steps.Select(p=>p.Worker).ToArray());
        Assert.Equal(threePlan.Steps[0].AfterScaled,threePlan.Steps[1].BeforeScaled);
        Assert.InRange(threePlan.QuoteCount,43,44);
        Assert.Equal(14760L,threePlan.ReservedBuyerChecks);
        Assert.InRange(threePlan.BuyerChecks,1L,threePlan.ReservedBuyerChecks);
        Assert.InRange(threePlan.Lots,1L,threePlan.BuyerChecks);
        Assert.All(threePlan.Steps,p=>Assert.True(p.AfterScaled>=p.BeforeScaled));
        Assert.Equal(threePlan.Steps.Where(p=>p.Selection.Status==SuefTerritorialSelectionStatus.ConditionalSwitch)
            .Select(p=>p.Worker).ToArray(),threePlan.ProposedOrders.Select(o=>o.Worker).ToArray());
        var repeatedPlan=SuefTerritorialSequentialPreview.PlanNetwork(threeSession,threePaths,owner,
            new[]{third.Id,founder.Id},44,14760L,BigInteger.Zero);
        Assert.Equal(threePlan.ProposedOrders.ToArray(),repeatedPlan.ProposedOrders.ToArray());
        Assert.Equal(threePlan.QuoteCount,repeatedPlan.QuoteCount);
        Assert.Equal(threePlan.BuyerChecks,repeatedPlan.BuyerChecks);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialSequentialPreview.PlanNetwork(threeSession,threePaths,
            owner,new[]{third.Id,founder.Id},threePlan.QuoteCount-1,14760L,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialSequentialPreview.PlanNetwork(threeSession,threePaths,
            owner,new[]{third.Id,founder.Id},44,14759L,BigInteger.Zero));
        var plannedAssignments=threePlan.ProposedOrders.ToDictionary(o=>o.Worker,o=>o.Commodity);
        var finalNetwork=SuefTerritorialNetworkPreview.Compare(threeSession,threePaths,owner,node,founder.Id,
            22,7200L,plannedAssignments).Options[0];
        Assert.Equal(threePlan.Steps[^1].AfterScaled,finalNetwork.TwoCloseResultScaled);
        Assert.Same(threeOpening.State,threeSession.Current);
        Assert.Same(threeOpening,threeSession.LatestAccepted);
        Assert.Single(threeSession.Accepted);
        var networkFork=new SuefConsecutiveEconomicSession(threeGenesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(threeOpening.Hash,networkFork.AdvanceVerified(threeOpening.Witness).Hash);
        var appliedNetwork=networkFork.Advance(commands,occupationOrders:threePlan.ProposedOrders);
        foreach(var good in finalNetwork.First.Goods)
        foreach(var n in good.Nodes)
        {
            var nativeSupply=appliedNetwork.Witness.Supply.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==good.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(n.Input.SupplyMicro,nativeSupply);
            var nativeDemand=appliedNetwork.Witness.Demand.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==good.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.DemandMicro));
            Assert.Equal(n.Input.DemandMicro,nativeDemand);
        }
        var appliedFirstFinance=SuefConnectedEconomy.Read(networkFork,owner)!.ObservedOperatingResultScaled!.Value;
        networkFork.Advance(commands);
        var appliedSecondFinance=SuefConnectedEconomy.Read(networkFork,owner)!.ObservedOperatingResultScaled!.Value;
        Assert.Same(threeOpening.State,threeSession.Current);
        var threeActual=threeSession.Advance(commands);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialSequentialPreview.PlanNetwork(threeSession,threePaths,
            owner,new[]{third.Id,founder.Id},44,14760L,BigInteger.Zero));
        foreach(var good in three.Options[0].First.Goods)
        foreach(var n in good.Nodes)
        {
            var actualSupply=threeActual.Witness.Supply.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==good.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.CapacityMicroPerTurn));
            Assert.Equal(n.Input.SupplyMicro,actualSupply);
            var actualDemand=threeActual.Witness.Demand.Where(v=>v.Owner==owner && v.Tile==n.Input.Node &&
                v.Commodity==good.Item).Aggregate(0UL,(sum,v)=>checked(sum+v.DemandMicro));
            Assert.Equal(n.Input.DemandMicro,actualDemand);
        }
        var threeFinance=SuefConnectedEconomy.Read(threeSession,owner)!;
        var unchangedFirstFinance=threeFinance.ObservedOperatingResultScaled!.Value;
        threeSession.Advance(commands);
        var unchangedSecondFinance=SuefConnectedEconomy.Read(threeSession,owner)!.ObservedOperatingResultScaled!.Value;
        var estimatedGain=threePlan.Steps[^1].AfterScaled-threePlan.Steps[0].BeforeScaled;
        var realizedGain=appliedFirstFinance+appliedSecondFinance-unchangedFirstFinance-unchangedSecondFinance;
        _output.WriteLine($"TPD5D markets=3 steps={threePlan.Steps.Count} orders={threePlan.ProposedOrders.Count} quotes={threePlan.QuoteCount} checks={threePlan.BuyerChecks} bound={threePlan.ReservedBuyerChecks} estimated_gain={estimatedGain} actual_gain={realizedGain} native_supply_demand_exact=true");
        Assert.Equal(0UL,threeGenesis.Current.Revision);
        var firstForecast=three.Options[0].First;
        var hError=firstForecast.Diets.Max(d=>BigInteger.Abs(d.EfficiencyMicro-
            threeActual.State.HumanEfficiency!.ReadProductionEfficiency(
                threeActual.State.Workers.Workers.Single(w=>w.Id==d.Worker),threeActual.State.Revision)));
        // Separate diagnostic session on the existing two-market census:
        // two eligible parents at the founder tile, one at the supplier.
        // The ordinary diagnostic economy could not afford even one
        // money micro after maintenance. Use a prosperous crop reference
        // only in this separate branch; earn cash through actual sales.
        var growthPrimary=new SuefPrimaryProduction(geography,
            primary.References with {CropYieldMicro=12_500_000UL},
            primary.Crops,primary.Wood,primary.Stone,primary.Minerals);
        var growthProvider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:growthPrimary,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:rules.InventoryDemand,
            settleExperimentalMaintenance:true,territorialProduction:projection);
        var growthSession=new SuefConsecutiveEconomicSession(idleGenesis,rules.Time,growthProvider,rules.Settlement,rules.Cycle);
        var growthOpening=growthSession.Advance(commands);
        var growthCash=growthOpening.State.Treasury.Get(owner).CashScaled;
        Assert.True(growthCash>=GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            $"Distributed growth fixture must earn purchase cash; actual scaled cash={growthCash}");
        Assert.Equal(3,growthSession.PreviewGrowthBudget(owner).EligibleWorkerCount);
        var growthPaths=growthSession.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        var growthForecast=SuefTerritorialGrowthPreview.Compare(growthSession,growthPaths,owner,3,200,20000L);
        var projectedParentH=SuefTerritorialNetworkPreview.Compare(growthSession,growthPaths,owner,node,founder.Id,21,3200L)
            .Options[0].First.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
        Assert.Equal(3,growthForecast.ParentCount);
        Assert.Equal(2,growthForecast.Cohorts.Where(c=>c.Node==node).Sum(c=>c.ParentCount));
        Assert.Equal(1,growthForecast.Cohorts.Where(c=>c.Node==source).Sum(c=>c.ParentCount));
        Assert.Equal(2,growthForecast.Cohorts.Select(c=>c.Node).Distinct().Count());
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),growthForecast.PurchaseCostScaled);
        BigInteger totalWeighted=growthForecast.Cohorts.Aggregate(BigInteger.Zero,
            (sum,c)=>sum+c.ParentCount*c.IncrementalScaled);
        var weightedMean=BigInteger.DivRem(totalWeighted,3,out var weightedRemainder);
        if(weightedRemainder.Sign<0) weightedMean-=BigInteger.One;
        Assert.Equal(weightedMean,growthForecast.ExpectedIncrementalScaled);
        Assert.Equal(weightedMean-growthForecast.PurchaseCostScaled,growthForecast.ExpectedNetAfterPurchaseScaled);
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialGrowthPreview.Compare(growthSession,growthPaths,
            owner,1,200,20000L));
        Assert.Same(growthOpening.State,growthSession.Current);
        Assert.Single(growthSession.Accepted);
        var growthControl=new SuefConsecutiveEconomicSession(idleGenesis,rules.Time,growthProvider,rules.Settlement,rules.Cycle);
        Assert.Equal(growthOpening.Hash,growthControl.AdvanceVerified(growthOpening.Witness).Hash);
        var controlPurchaseClose=growthControl.Advance(commands);
        var purchasedClose=growthSession.Advance(commands,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        BigInteger GrowthResult(SuefFirstEconomicPublication close)=>close.Sustainability!.Finances
            .Single(f=>f.Owner==owner).OperatingResultScaled;
        Assert.Equal(GrowthResult(controlPurchaseClose),GrowthResult(purchasedClose));
        Assert.Equal(growthForecast.PurchaseCostScaled,controlPurchaseClose.State.Treasury.Get(owner).CashScaled-
            purchasedClose.State.Treasury.Get(owner).CashScaled);
        var actualChild=purchasedClose.State.Workers.Workers.Single(w=>w.Id.Value>idle.Id.Value);
        var actualBirthNode=actualChild.TacticalTileId!.Value;
        var actualBirthH=purchasedClose.State.HumanEfficiency!.ReadProductionEfficiency(actualChild,purchasedClose.State.Revision);
        // Identify the precomputed cohort by the actual drawn parent
        // and that parent's PRE-purchase projected H, not observed H.
        var actualParent=Assert.Single(Assert.Single(purchasedClose.Witness.GrowthReservations).Parents);
        Assert.Equal(actualParent.Node,actualBirthNode);
        // The actual common-close parent diet is inherited exactly.
        Assert.Equal(purchasedClose.State.HumanEfficiency.ReadProductionEfficiency(
            purchasedClose.State.Workers.Workers.Single(w=>w.Id==actualParent.Worker),purchasedClose.State.Revision),actualBirthH);
        var chosenCohort=growthForecast.Cohorts.Single(c=>c.Node==actualBirthNode &&
            c.InheritedH==projectedParentH[actualParent.Worker]);
        var childOrders=chosenCohort.Item is { } childItem?new[]{
            new SuefLocalOccupationOrder(owner,actualChild.Id,actualBirthNode,SuefLocalGrowthSurplus.Role(childItem),childItem)}
            :Array.Empty<SuefLocalOccupationOrder>();
        var growthFirst=growthSession.Advance(commands,occupationOrders:childOrders);
        var growthSecond=growthSession.Advance(commands);
        var noGrowthFirst=growthControl.Advance(commands);
        var noGrowthSecond=growthControl.Advance(commands);
        var actualGrowthIncrement=GrowthResult(growthFirst)+GrowthResult(growthSecond)-
            GrowthResult(noGrowthFirst)-GrowthResult(noGrowthSecond);
        Assert.Equal(actualGrowthIncrement-growthForecast.PurchaseCostScaled,
            growthSession.Current.Treasury.Get(owner).CashScaled-growthControl.Current.Treasury.Get(owner).CashScaled);
        Assert.Equal(4,growthSession.Current.Workers.Workers.Count);
        Assert.Equal(3,growthControl.Current.Workers.Workers.Count);
        Assert.Equal(growthSession.Current.Revision,growthControl.Current.Revision);
        // Two distinct owners on the same prepared geography. No
        // shared occupation, construction title or paid grant is needed.
        var multiConfig=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,2);
        var foreign=multiConfig.Roster.Civilizations.Single(o=>o!=owner);
        var foreignWorker=new PhysicalWorkerRuntimeRecord(supplier.Id,foreign,supplier.CellId,
            supplier.Commodity,supplier.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            supplier.DemandMultiplierMicro,source,PhysicalWorkerOccupation.Agriculture);
        var multiGenesis=WorldState.SuefGenesisExploration.Create(geography,multiConfig.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,foreignWorker},true,true),rules.Nutrition);
        // Settlement and cycle must retain the SAME immutable cargo policy
        // instance, not just equivalent conversion coefficients.
        var multiLogistics=rules.Logistics with {Operating=rules.Logistics.Operating with {
            LandBaseMicro=1_000UL,ReliefMicro=0UL,ClimateMicro=0UL,DrainageMicro=0UL}};
        var multiProvider=new SuefBoundNaturalLogistics(geography,multiLogistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var multiSession=new SuefConsecutiveEconomicSession(multiGenesis,multiConfig.Rules.Time,multiProvider,
            multiConfig.Rules.Settlement,multiConfig.Rules.Cycle);
        Assert.Throws<InvalidOperationException>(()=>multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue));
        // Make the two economies complementary: the founder produces a
        // viable nonfood commodity and the foreign worker produces food.
        // Both retain their own tile. Lower natural freight ONLY in this
        // diagnostic branch so that foreign food can actually be delivered.
        var multiOpening=multiSession.Advance(commands,occupationOrders:new[]{
            new SuefLocalOccupationOrder(owner,founder.Id,node,SuefLocalGrowthSurplus.Role(selected),selected)});
        Assert.Throws<InvalidOperationException>(()=>multiSession.CaptureMultiOwnerTerritorialPaths(1,2L,int.MaxValue));
        Assert.Throws<InvalidOperationException>(()=>multiSession.CaptureMultiOwnerTerritorialPaths(2,1L,int.MaxValue));
        var multiPaths=multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        Assert.Equal(2,multiPaths.Nodes.Count);
        Assert.Equal(2L,multiPaths.PairCount);
        Assert.Equal(new[]{(owner,node),(foreign,source)},multiPaths.Origins.ToArray());
        Assert.Throws<InvalidOperationException>(()=>multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,
            multiPaths.GraphLocations-1L));
        var multiRates=multiPaths.Read(multiSession);
        Assert.All(multiRates.Keys,k=>Assert.True(
            (k.Seller==owner && k.Source==node && k.Target==source) ||
            (k.Seller==foreign && k.Source==source && k.Target==node)));
        var multiRepeat=multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,multiPaths.GraphLocations);
        Assert.Equal(multiRates.ToArray(),multiRepeat.Read(multiSession).ToArray());
        Assert.Same(multiOpening.State,multiSession.Current);
        var multiBaseline=SuefMultiOwnerTerritorialBaseline.Compare(multiSession,multiPaths,2,4L);
        var multiHorizon=SuefMultiOwnerTerritorialBaseline.CompareTwoCloses(multiSession,multiPaths,4,8L);
        Assert.Equal(4,multiHorizon.QuoteCount);
        Assert.Equal(8L,multiHorizon.BuyerCheckBound);
        Assert.InRange(multiHorizon.BuyerChecks,0L,8L);
        Assert.Equal(multiBaseline.Inputs.SupplyLots.ToArray(),multiHorizon.First.Inputs.SupplyLots.ToArray());
        Assert.Equal(multiBaseline.Nutrition.Records.ToArray(),multiHorizon.First.Nutrition.Records.ToArray());
        Assert.Equal(multiBaseline.SourceCycle+1UL,multiHorizon.Second.SourceCycle);
        Assert.Equal(multiBaseline.SourceCycle+2UL,multiHorizon.Second.Nutrition.SourceCycle);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareTwoCloses(multiSession,multiPaths,3,8L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareTwoCloses(multiSession,multiPaths,4,7L));
        Assert.Equal(2,multiBaseline.QuoteCount);
        Assert.Equal(4L,multiBaseline.BuyerCheckBound);
        Assert.InRange(multiBaseline.BuyerChecks,0L,4L);
        Assert.Equal(20,multiBaseline.Goods.Count);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.Compare(multiSession,multiPaths,1,4L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.Compare(multiSession,multiPaths,2,3L));
        Assert.Same(multiOpening.State,multiSession.Current);
        Assert.Same(multiOpening,multiSession.LatestAccepted);
        var forecastNutrition=multiBaseline.Nutrition;
        Assert.Equal(multiOpening.State.Revision+1UL,forecastNutrition.SourceCycle);
        Assert.Equal(12,forecastNutrition.Intake.Count);
        Assert.Equal(2,forecastNutrition.Records.Count);
        Assert.Same(multiOpening.State.HumanEfficiency,multiSession.Current.HumanEfficiency);
        var budgetProbe=new SuefTerritorialAutomationRequest(owner,1,2,2L,int.MaxValue,103,168L,
            BigInteger.Zero,PlanningInputsChanged:true);
        var endpointDeferral=multiSession.AdvanceWithTerritorialAutomation(budgetProbe with {MaxOrigins=1},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,endpointDeferral.Status);
        Assert.Equal(SuefTerritorialBudgetLimit.PathEndpoints,endpointDeferral.BudgetLimit);
        Assert.Null(endpointDeferral.Plan);
        Assert.Equal(1,endpointDeferral.RemainingCandidates);
        Assert.Empty(endpointDeferral.SubmittedAutomaticOrders);
        var multiActual=endpointDeferral.Publication;
        Assert.Equal(multiOpening.State.Revision+1UL,multiActual.State.Revision);
        Assert.Empty(multiActual.Witness.OccupationOrders);
        var nutritionPolicy=multiOpening.State.HumanEfficiency!;
        var nativeNutrition=multiActual.ReadNutrition(nutritionPolicy.SubsistenceMicroPerWholeGood,
            nutritionPolicy.BetaNumerator,nutritionPolicy.BetaDenominator);
        Assert.Equal(nativeNutrition.SourceCycle,forecastNutrition.SourceCycle);
        Assert.Equal(nativeNutrition.Intake.ToArray(),forecastNutrition.Intake.ToArray());
        Assert.Equal(nativeNutrition.Records.OrderBy(h=>h.Worker.Value).ToArray(),
            forecastNutrition.Records.OrderBy(h=>h.Worker.Value).ToArray());
        Assert.Equal(multiActual.Witness.Demand.ToArray(),multiBaseline.Inputs.DemandByCivilization.ToArray());
        Assert.Equal(multiActual.Witness.Supply.ToArray(),multiBaseline.Inputs.SupplyLots.ToArray());
        foreach(var good in multiBaseline.Goods)
        {
            var actualLines=multiActual.Witness.Lines.Where(l=>l.Commodity==good.Item).ToArray();
            Assert.Equal(actualLines.Length,good.Shipments.Count);
            foreach(var predicted in good.Shipments)
            {
                var line=Assert.Single(actualLines,l=>l.Seller==predicted.Seller &&
                    l.Buyer==predicted.Buyer && l.SourceTile==predicted.Source && l.BuyerTile==predicted.Target);
                Assert.Equal(predicted.GoodsMicro,line.GoodsMicro);
                Assert.Equal(predicted.GrossScaled,line.GrossScaled);
                Assert.Equal(predicted.FreightScaled,line.PhysicalFreightScaled);
                Assert.Equal(predicted.TaxScaled,line.SellerTaxScaled);
                Assert.Equal(predicted.SellerNetScaled,line.SellerNetScaled);
                Assert.Equal(BigInteger.Zero,line.ExternalTollsScaled);
            }
            foreach(var receipt in good.Receipts)
            {
                var bucket=Assert.Single(multiActual.Maintenance!.Buckets,b=>b.Owner==receipt.Input.Owner &&
                    b.Node==receipt.Input.Node && b.Item==good.Item);
                Assert.Equal(receipt.PriceMicro,bucket.PriceMicro);
                Assert.Equal(receipt.Maintenance,bucket.Market);
            }
        }
        foreach(var finance in multiActual.Sustainability!.Finances)
            Assert.Equal(multiBaseline.OperatingResultsScaled[finance.Owner],finance.OperatingResultScaled);
        // A non-vacuous cross-border calibration: the founder has no
        // local food supply but receives real foreign food. Check both
        // nutrition and the full detached/native accounting above.
        var foreignFood=multiActual.Witness.Lines.Where(l=>l.Seller==foreign && l.Buyer==owner &&
            l.SourceTile==source && l.BuyerTile==node && l.Commodity.Value is >=3U and <=8U).ToArray();
        Assert.NotEmpty(foreignFood);
        Assert.DoesNotContain(multiActual.Witness.Supply,l=>l.Owner==owner && l.Commodity.Value is >=3U and <=8U);
        var foreignFoodMicro=foreignFood.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
        Assert.True(foreignFoodMicro>0UL);
        var provincialTrade=SuefProvincialEconomicFlows.Capture(multiSession);
        Assert.Equal(multiActual.State.Revision,provincialTrade.SourceCycle);
        Assert.All(provincialTrade.Markets,m=>Assert.Equal(
            m.Key.Owner==owner?founder.CellId:foreignWorker.CellId,m.Key.Province));
        var provincialImportedFood=provincialTrade.Trade.Where(t=>t.Seller.Owner==foreign &&
            t.Seller.Province==foreignWorker.CellId && t.Buyer.Owner==owner &&
            t.Buyer.Province==founder.CellId && t.Seller.Item.Value is >=3U and <=8U)
            .Aggregate(BigInteger.Zero,(sum,t)=>sum+t.GoodsMicro);
        Assert.Equal(new BigInteger(foreignFoodMicro),provincialImportedFood);
        Assert.Equal(multiActual.Witness.Supply.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.CapacityMicroPerTurn),
            provincialTrade.Markets.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.SupplyMicro));
        Assert.Equal(multiActual.Witness.Demand.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.DemandMicro),
            provincialTrade.Markets.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.DemandMicro));
        Assert.Equal(multiActual.Witness.Lines.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GrossScaled),
            provincialTrade.Trade.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.GrossScaled));
        Assert.All(provincialTrade.Owners,o=>Assert.Equal(BigInteger.Zero,o.UnallocatedTollIncomeScaled));
        var multiResident=multiActual.State.Workers.Workers.Single(w=>w.Id==founder.Id);
        var multiH=multiActual.State.HumanEfficiency!.ReadProductionEfficiency(multiResident,multiActual.State.Revision);
        Assert.True(multiH.Sign>0);
        Assert.Equal(foreignFoodMicro,forecastNutrition.Intake.Where(i=>i.Worker==founder.Id)
            .Aggregate(0UL,(sum,i)=>checked(sum+i.ConsumedMicro)));
        foreach(var resident in multiActual.State.Workers.Workers)
        {
            var predicted=forecastNutrition.Records.Single(h=>h.Worker==resident.Id);
            Assert.Equal(resident.Owner,predicted.Owner);
            Assert.Equal(predicted.EfficiencyMicro,multiActual.State.HumanEfficiency!.ReadProductionEfficiency(
                resident,multiActual.State.Revision));
        }
        var allInternational=multiActual.Witness.Lines.Where(l=>l.Seller!=l.Buyer).ToArray();
        Assert.NotEmpty(allInternational);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.Compare(multiSession,multiPaths,2,4L));
        foreach(var sale in multiActual.Witness.Lines.Where(l=>l.SourceTile!=l.BuyerTile))
        {
            Assert.Equal(BigInteger.Zero,sale.ExternalTollsScaled);
            Assert.True(multiRates.TryGetValue((sale.Seller,sale.SourceTile,sale.BuyerTile),out ulong rate));
            Assert.Equal((BigInteger)sale.GoodsMicro*rate*5_000U,sale.PhysicalFreightScaled);
        }
        Assert.Throws<InvalidOperationException>(()=>multiPaths.Read(multiSession));
        Assert.Throws<InvalidOperationException>(()=>multiPaths.ReadTolls(multiSession));
        // The two-close forecast used the original route history. Refresh
        // only for calibration, never for the already computed forecast.
        var refreshedMultiPaths=multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var refreshedMultiBaseline=SuefMultiOwnerTerritorialBaseline.Compare(multiSession,refreshedMultiPaths,2,4L);
        Assert.Equal(refreshedMultiBaseline.Inputs.SupplyLots.ToArray(),multiHorizon.Second.Inputs.SupplyLots.ToArray());
        Assert.Equal(refreshedMultiBaseline.Inputs.DemandByCivilization.ToArray(),multiHorizon.Second.Inputs.DemandByCivilization.ToArray());
        var occupationDeferral=multiSession.AdvanceWithTerritorialAutomation(budgetProbe with {MaxQuotes=1,PlanningInputsChanged=false},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,occupationDeferral.Status);
        Assert.Equal(SuefTerritorialBudgetLimit.OccupationWork,occupationDeferral.BudgetLimit);
        Assert.Null(occupationDeferral.Plan);
        Assert.Equal(1,occupationDeferral.RemainingCandidates);
        Assert.True(occupationDeferral.Triggers.HasFlag(SuefTerritorialAutomationTrigger.PendingSweep));
        Assert.Empty(occupationDeferral.SubmittedAutomaticOrders);
        var secondMultiActual=occupationDeferral.Publication;
        Assert.Equal(multiActual.State.Revision+1UL,secondMultiActual.State.Revision);
        Assert.Empty(secondMultiActual.Witness.OccupationOrders);
        Assert.Equal(secondMultiActual.Witness.Supply.ToArray(),multiHorizon.Second.Inputs.SupplyLots.ToArray());
        Assert.Equal(secondMultiActual.Witness.Demand.ToArray(),multiHorizon.Second.Inputs.DemandByCivilization.ToArray());
        var secondMultiError=BigInteger.Zero;
        foreach(var ownerFinance in secondMultiActual.Sustainability!.Finances)
        {
            Assert.Equal(ownerFinance.OperatingResultScaled,refreshedMultiBaseline.OperatingResultsScaled[ownerFinance.Owner]);
            var firstActualResult=multiActual.Sustainability!.Finances.Single(f=>f.Owner==ownerFinance.Owner).OperatingResultScaled;
            var difference=multiHorizon.Result(ownerFinance.Owner)-firstActualResult-ownerFinance.OperatingResultScaled;
            secondMultiError+=BigInteger.Abs(difference);
        }
        var secondMultiRates=refreshedMultiPaths; // stale after the native comparison
        Assert.Throws<InvalidOperationException>(()=>secondMultiRates.Read(multiSession));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareTwoCloses(multiSession,multiPaths,4,8L));
        // Reuse the positive international trade economy. Commission a
        // single real crossing with earned cash and grant the other seller
        // paid access. No shared title or extra resident is created.
        var paidCrossing=Assert.Single(multiGenesis.KnownLand(owner).Crossings,c=>
            (c.A==node && c.B==source)||(c.A==source && c.B==node));
        var tollOwner=new[]{owner,foreign}.OrderByDescending(o=>multiSession.Current.Treasury.Get(o).CashScaled).First();
        var tollSeller=tollOwner==owner?foreign:owner;
        var roadBuilder=multiSession.Current.Workers.Workers.Single(w=>w.Owner==tollOwner);
        const ulong tollFunding=500_000UL;
        Assert.True(multiSession.Current.Treasury.Get(tollOwner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(tollFunding));
        var emptyProvincialCapital=SuefProvincialCapital.Capture(multiSession);
        Assert.Empty(emptyProvincialCapital.Shares);
        Assert.Empty(emptyProvincialCapital.Provinces);
        var investmentOpening=multiSession.Current;
        var investmentProposal=new SuefProvincialInvestmentProposal(roadBuilder.CellId,
            Ground:new SuefEdgeFundingOrder(tollOwner,paidCrossing.Edge,tollFunding));
        var investmentPermission=new SuefProvincialInvestmentPermission(roadBuilder.CellId,false,true,tollFunding);
        var investmentPolicy=new SuefProvincialInvestmentPolicy(tollOwner,new[]{investmentPermission},tollFunding,0UL);
        var investmentProposals=new[]{investmentProposal};
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy with {Provinces=Array.Empty<SuefProvincialInvestmentPermission>()},investmentProposals));
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy with {Provinces=new[]{investmentPermission with {AllowLogistics=false}}},investmentProposals));
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy with {Provinces=new[]{investmentPermission with {MaxMoneyMicro=tollFunding-1UL}}},investmentProposals));
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy with {MaxMoneyMicro=tollFunding-1UL},investmentProposals));
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy with {MinimumCashReserveMoneyMicro=ulong.MaxValue},investmentProposals));
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,investmentPolicy,
            new[]{investmentProposal with {Ground=investmentProposal.Ground! with {Investor=tollSeller}}}));
        Assert.Throws<ArgumentException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy with {Provinces=new[]{investmentPermission,investmentPermission}},investmentProposals));
        Assert.Same(investmentOpening,multiSession.Current);
        // Calibrate the native return of a separate local productive
        // opportunity from exactly the same funded opening. Neither
        // diagnostic branch publishes anything into the live road case.
        var productiveTarget=new FoundationProductiveTarget(roadBuilder.TacticalTileId!.Value,
            FoundationProductiveActivity.Agriculture);
        Assert.True(primary.SupportsTarget(productiveTarget));
        var productiveProposal=new SuefProvincialInvestmentProposal(roadBuilder.CellId,
            Productive:new SuefProductiveFundingOrder(tollOwner,productiveTarget,tollFunding));
        var productivePolicy=investmentPolicy with {Provinces=new[]{
            investmentPermission with {AllowProductive=true,AllowLogistics=false}}};
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialInvestmentDraft.Prepare(multiSession,
            investmentPolicy,new[]{productiveProposal}));
        var productiveDraft=SuefProvincialInvestmentDraft.Prepare(multiSession,productivePolicy,new[]{productiveProposal});
        Assert.Equal(new BigInteger(tollFunding),Assert.Single(productiveDraft.Spend).ProductiveMoneyMicro);
        Assert.Throws<ArgumentException>(()=>multiSession.CompareProvincialProductiveInvestment(
            productiveDraft,roadBuilder.Id,2,3));
        Assert.Throws<ArgumentException>(()=>multiSession.CompareProvincialProductiveInvestment(
            productiveDraft,multiSession.Current.Workers.Workers.Single(w=>w.Owner==tollSeller).Id,2,4));
        Assert.Same(investmentOpening,multiSession.Current);
        // Extend the existing native references rather than replaying
        // their original two-close prefix in an additional comparison.
        var productiveNativeFour=multiSession.CompareProvincialProductiveInvestment(productiveDraft,roadBuilder.Id,4,8);
        Assert.Equal(8,productiveNativeFour.NativeCloses);
        var productiveReturn=productiveNativeFour with {
            Stay=Array.AsReadOnly(productiveNativeFour.Stay.Take(2).ToArray()),
            Invested=Array.AsReadOnly(productiveNativeFour.Invested.Take(2).ToArray())};
        Assert.Equal(4,productiveReturn.NativeCloses);
        Assert.Equal(investmentOpening.Revision,productiveReturn.SourceCycle);
        Assert.Equal(productiveDraft.FundingScaled,productiveReturn.InvestmentScaled);
        Assert.All(productiveReturn.Stay,t=>{
            Assert.False(t.Activated);
            Assert.Equal(0UL,t.TargetSurvivingMoneyMicro);
            Assert.Equal(1_000_000UL,t.BuilderProductiveTimeMicro);
        });
        Assert.True(productiveReturn.Invested[0].Activated);
        Assert.Equal(productiveReturn.RequiredWorkMicro,productiveReturn.Invested[0].CompletedWorkMicro);
        Assert.True(productiveReturn.Invested[0].BuilderProductiveTimeMicro<productiveReturn.Stay[0].BuilderProductiveTimeMicro);
        Assert.Equal(1_000_000UL,productiveReturn.Invested[1].BuilderProductiveTimeMicro);
        Assert.Equal(tollFunding,productiveReturn.Invested[0].TargetSurvivingMoneyMicro);
        Assert.Equal(productiveReturn.IncrementalOperatingResultScaled-productiveReturn.InvestmentScaled,
            productiveReturn.IncrementalCashScaled);
        Assert.True(productiveDraft.IsCurrent);
        var productivePaths=multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareProductiveInvestment(
            multiSession,productivePaths,productiveDraft,roadBuilder.Id,7,16L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareProductiveInvestment(
            multiSession,productivePaths,productiveDraft,roadBuilder.Id,8,15L));
        var productiveForecast=SuefMultiOwnerTerritorialBaseline.CompareProductiveInvestment(
            multiSession,productivePaths,productiveDraft,roadBuilder.Id,8,16L);
        Assert.Equal(8,productiveForecast.QuoteCount);
        Assert.InRange(productiveForecast.BuyerChecks,0L,16L);
        Assert.Equal(productiveReturn.RequiredWorkMicro,productiveForecast.RequiredWorkMicro);
        var forecastStay=new[]{productiveForecast.Baseline.First,productiveForecast.Baseline.Second};
        var forecastInvested=new[]{productiveForecast.Invested.First,productiveForecast.Invested.Second};
        for(int i=0;i<2;i++)
        {
            Assert.Equal(productiveReturn.Stay[i].Supply.ToArray(),forecastStay[i].Inputs.SupplyLots.ToArray());
            Assert.Equal(productiveReturn.Stay[i].Demand.ToArray(),forecastStay[i].Inputs.DemandByCivilization.ToArray());
            Assert.Equal(productiveReturn.Invested[i].Supply.ToArray(),forecastInvested[i].Inputs.SupplyLots.ToArray());
            Assert.Equal(productiveReturn.Invested[i].Demand.ToArray(),forecastInvested[i].Inputs.DemandByCivilization.ToArray());
        }
        Assert.Equal(productiveReturn.Stay[0].OperatingResultScaled,forecastStay[0].OperatingResultsScaled[tollOwner]);
        Assert.Equal(productiveReturn.Invested[0].OperatingResultScaled,forecastInvested[0].OperatingResultsScaled[tollOwner]);
        var productiveForecastError=BigInteger.Abs(productiveForecast.IncrementalCashScaled-productiveReturn.IncrementalCashScaled);
        Assert.Equal(productiveReturn.IncrementalCashScaled.Sign,productiveForecast.IncrementalCashScaled.Sign);
        Assert.True(productiveForecastError<BigInteger.Abs(productiveReturn.IncrementalCashScaled)/10);
        var smallerProposal=productiveProposal with {Productive=productiveProposal.Productive! with {MoneyMicro=tollFunding/2UL}};
        var smallerDraft=SuefProvincialInvestmentDraft.Prepare(multiSession,productivePolicy,new[]{smallerProposal});
        var investmentCandidates=new[]{
            new SuefProvincialProductiveCandidate(productiveDraft,roadBuilder.Id),
            new SuefProvincialProductiveCandidate(smallerDraft,roadBuilder.Id)};
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(
            multiSession,productivePaths,investmentCandidates,1,12,24L,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(
            multiSession,productivePaths,investmentCandidates,2,11,24L,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(
            multiSession,productivePaths,investmentCandidates,2,12,23L,BigInteger.Zero));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(
            multiSession,productivePaths,new[]{investmentCandidates[0],investmentCandidates[0]},2,12,24L,BigInteger.Zero));
        var investmentRanking=SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(
            multiSession,productivePaths,investmentCandidates,2,12,24L,BigInteger.Zero);
        Assert.Equal(investmentOpening.Revision,investmentRanking.SourceCycle);
        Assert.Equal(tollOwner,investmentRanking.Owner);
        Assert.Equal(12,investmentRanking.QuoteBound);
        Assert.Equal(24L,investmentRanking.BuyerCheckBound);
        Assert.Equal(12,investmentRanking.QuoteCount);
        Assert.InRange(investmentRanking.BuyerChecks,0L,24L);
        Assert.Equal(2,investmentRanking.Alternatives.Count);
        Assert.True(investmentRanking.Alternatives[0].IncrementalCashScaled>=investmentRanking.Alternatives[1].IncrementalCashScaled);
        var originalRank=investmentRanking.Alternatives.Single(a=>a.Candidate==investmentCandidates[0]);
        Assert.Equal(productiveForecast.RequiredWorkMicro,originalRank.RequiredWorkMicro);
        Assert.Equal(productiveForecast.IncrementalCashScaled,originalRank.IncrementalCashScaled);
        Assert.Equal(productiveForecast.IncrementalOperatingResultScaled,originalRank.IncrementalOperatingResultScaled);
        Assert.Equal(productiveForecast.IntroducesOwnZeroH,originalRank.IntroducesOwnZeroH);
        var smallerForecast=SuefMultiOwnerTerritorialBaseline.CompareProductiveInvestment(
            multiSession,productivePaths,smallerDraft,roadBuilder.Id,8,16L);
        var smallerRank=investmentRanking.Alternatives.Single(a=>a.Candidate==investmentCandidates[1]);
        Assert.Equal(smallerForecast.IncrementalCashScaled,smallerRank.IncrementalCashScaled);
        Assert.Equal(smallerForecast.IntroducesOwnZeroH,smallerRank.IntroducesOwnZeroH);
        Assert.Equal(investmentRanking.Alternatives.FirstOrDefault(a=>!a.IntroducesOwnZeroH &&
            a.IncrementalCashScaled.Sign>0)?.Candidate,investmentRanking.Selected);
        var strictMargin=BigInteger.Max(BigInteger.Zero,investmentRanking.Alternatives[0].IncrementalCashScaled);
        var reversedRanking=SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(
            multiSession,productivePaths,investmentCandidates.Reverse().ToArray(),2,12,24L,strictMargin);
        Assert.Equal(investmentRanking.Alternatives.ToArray(),reversedRanking.Alternatives.ToArray());
        Assert.Null(reversedRanking.Selected);
        Assert.Equal(productiveForecast.QuoteCount+smallerForecast.QuoteCount-4,investmentRanking.QuoteCount);
        Assert.True(smallerDraft.IsCurrent);
        var discoverySizes=new[]{tollFunding,tollFunding/2UL};
        var discovery=SuefProvincialProductiveDiscovery.Discover(multiSession,productivePolicy,discoverySizes,1,2);
        Assert.Equal(investmentOpening.Revision,discovery.SourceCycle);
        Assert.Equal(tollOwner,discovery.Owner);
        Assert.Equal(1,discovery.EligibleSites);
        Assert.Equal(2,discovery.ReservationPreviews);
        Assert.Equal(new[]{tollFunding/2UL,tollFunding},discovery.Candidates.Select(c=>c.Draft.Productive.Single().MoneyMicro).ToArray());
        var incumbentTarget=FoundationTerritorialProductionPolicy.Target(roadBuilder.TacticalTileId!.Value,
            roadBuilder.Occupation!.Value,roadBuilder.Commodity);
        Assert.All(discovery.Candidates,c=>{
            Assert.Equal(roadBuilder.Id,c.Builder);
            Assert.Equal(tollOwner,c.Draft.Owner);
            Assert.Equal(roadBuilder.CellId,c.Draft.Spend.Single().Province);
            Assert.Equal(incumbentTarget,c.Draft.Productive.Single().Target);
            Assert.True(c.Draft.IsCurrent);
        });
        var disabledDiscovery=SuefProvincialProductiveDiscovery.Discover(multiSession,investmentPolicy,discoverySizes,1,2);
        Assert.Equal(0,disabledDiscovery.EligibleSites);
        Assert.Empty(disabledDiscovery.Candidates);
        Assert.Equal(0,disabledDiscovery.ReservationPreviews);
        var smallerDiscovery=SuefProvincialProductiveDiscovery.Discover(multiSession,
            productivePolicy with {MaxMoneyMicro=tollFunding/2UL},discoverySizes,1,2);
        Assert.Equal(tollFunding/2UL,Assert.Single(smallerDiscovery.Candidates).Draft.Productive.Single().MoneyMicro);
        Assert.Empty(SuefProvincialProductiveDiscovery.Discover(multiSession,
            productivePolicy with {MinimumCashReserveMoneyMicro=ulong.MaxValue},discoverySizes,1,2).Candidates);
        Assert.Throws<ArgumentException>(()=>SuefProvincialProductiveDiscovery.Discover(multiSession,
            productivePolicy,new[]{tollFunding,tollFunding},1,2));
        Assert.Throws<ArgumentException>(()=>SuefProvincialProductiveDiscovery.Discover(multiSession,
            productivePolicy,discoverySizes,1,1));
        var discoveredRanking=SuefMultiOwnerTerritorialBaseline.RankProductiveInvestments(multiSession,
            productivePaths,discovery.Candidates,2,12,24L,BigInteger.Zero);
        Assert.Equal(12,discoveredRanking.QuoteCount);
        Assert.Equal(2,discoveredRanking.Alternatives.Count);
        Assert.All(discoveredRanking.Alternatives,a=>Assert.Contains(a.Candidate,discovery.Candidates));
        if(incumbentTarget==productiveTarget)
            foreach(var alternative in discoveredRanking.Alternatives)
            {
                var manual=investmentRanking.Alternatives.Single(a=>a.Candidate.Draft.Productive.Single()==
                    alternative.Candidate.Draft.Productive.Single());
                Assert.Equal(manual.IncrementalCashScaled,alternative.IncrementalCashScaled);
                Assert.Equal(manual.IntroducesOwnZeroH,alternative.IntroducesOwnZeroH);
            }
        Assert.True(productiveDraft.IsCurrent);
        Assert.Same(investmentOpening,multiSession.Current);
        var investmentDraft=SuefProvincialInvestmentDraft.Prepare(multiSession,investmentPolicy,investmentProposals);
        Assert.True(investmentDraft.IsCurrent);
        Assert.Equal(tollOwner,investmentDraft.Owner);
        Assert.Equal(investmentOpening.Revision,investmentDraft.SourceCycle);
        Assert.Equal(new BigInteger(tollFunding),Assert.Single(investmentDraft.Spend).LogisticsMoneyMicro);
        Assert.Equal(BigInteger.Zero,Assert.Single(investmentDraft.Spend).ProductiveMoneyMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(tollFunding),investmentDraft.FundingScaled);
        Assert.Equal(investmentOpening.Treasury.Get(tollOwner).CashScaled-investmentDraft.FundingScaled,
            investmentDraft.CashAfterFundingScaled);
        Assert.Empty(investmentDraft.Productive);
        Assert.Same(investmentOpening,multiSession.Current);
        Assert.Throws<ArgumentException>(()=>multiSession.CompareProvincialLogisticsInvestment(
            investmentDraft,roadBuilder.Id,2,3));
        Assert.Throws<ArgumentException>(()=>multiSession.CompareProvincialLogisticsInvestment(
            investmentDraft,multiSession.Current.Workers.Workers.Single(w=>w.Owner==tollSeller).Id,2,4));
        var roadNativeFour=multiSession.CompareProvincialLogisticsInvestment(investmentDraft,roadBuilder.Id,4,8);
        Assert.Equal(8,roadNativeFour.NativeCloses);
        Assert.Equal(productiveNativeFour.Stay.Select(t=>t.Hash).ToArray(),roadNativeFour.Stay.Select(t=>t.Hash).ToArray());
        var logisticsReturn=roadNativeFour with {
            Stay=Array.AsReadOnly(roadNativeFour.Stay.Take(2).ToArray()),
            Invested=Array.AsReadOnly(roadNativeFour.Invested.Take(2).ToArray())};
        Assert.Equal(4,logisticsReturn.NativeCloses);
        Assert.Equal(investmentOpening.Revision,logisticsReturn.SourceCycle);
        Assert.Equal(investmentDraft.FundingScaled,logisticsReturn.InvestmentScaled);
        Assert.Equal(productiveReturn.Stay.Select(t=>t.Hash).ToArray(),logisticsReturn.Stay.Select(t=>t.Hash).ToArray());
        Assert.All(logisticsReturn.Stay,t=>{
            Assert.False(t.Activated);
            Assert.Equal(0UL,t.EdgeSurvivingMoneyMicro);
            Assert.Equal(1_000_000UL,t.BuilderProductiveTimeMicro);
        });
        Assert.True(logisticsReturn.Invested[0].Activated);
        Assert.Equal(logisticsReturn.RequiredWorkMicro,logisticsReturn.Invested[0].CompletedWorkMicro);
        Assert.Equal(1_000_000UL-logisticsReturn.RequiredWorkMicro,logisticsReturn.Invested[0].BuilderProductiveTimeMicro);
        Assert.Equal(1_000_000UL,logisticsReturn.Invested[1].BuilderProductiveTimeMicro);
        Assert.Equal(tollFunding,logisticsReturn.Invested[0].EdgeSurvivingMoneyMicro);
        Assert.Equal(productiveReturn.Invested[0].Supply.ToArray(),logisticsReturn.Invested[0].Supply.ToArray());
        Assert.Equal(productiveReturn.Invested[0].Demand.ToArray(),logisticsReturn.Invested[0].Demand.ToArray());
        Assert.Equal(logisticsReturn.IncrementalOperatingResultScaled-logisticsReturn.InvestmentScaled,
            logisticsReturn.IncrementalCashScaled);
        Assert.True(investmentDraft.IsCurrent);
        Assert.Same(investmentOpening,multiSession.Current);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareLogisticsInvestment(
            multiSession,productivePaths,investmentDraft,roadBuilder.Id,7,16L,2,2L,int.MaxValue));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareLogisticsInvestment(
            multiSession,productivePaths,investmentDraft,roadBuilder.Id,8,16L,1,2L,int.MaxValue));
        var logisticsForecast=SuefMultiOwnerTerritorialBaseline.CompareLogisticsInvestment(
            multiSession,productivePaths,investmentDraft,roadBuilder.Id,8,16L,2,2L,int.MaxValue);
        Assert.Equal(8,logisticsForecast.QuoteCount);
        Assert.InRange(logisticsForecast.BuyerChecks,0L,16L);
        Assert.Equal(logisticsReturn.RequiredWorkMicro,logisticsForecast.RequiredWorkMicro);
        Assert.Equal(investmentDraft.Ground.Single(),logisticsForecast.ConditionalPaths.ConditionalGround);
        Assert.Throws<InvalidOperationException>(()=>logisticsForecast.ConditionalPaths.Read(multiSession));
        var roadRates=logisticsForecast.ConditionalPaths.Read(multiSession,investmentDraft.Ground.Single());
        var oldRates=productivePaths.Read(multiSession);
        Assert.Contains(roadRates,p=>p.Key.Seller==tollOwner && oldRates.TryGetValue(p.Key,out var oldRate) && p.Value<oldRate);
        var roadStay=new[]{logisticsForecast.Baseline.First,logisticsForecast.Baseline.Second};
        var roadInvested=new[]{logisticsForecast.Invested.First,logisticsForecast.Invested.Second};
        for(int i=0;i<2;i++)
        {
            Assert.Equal(logisticsReturn.Stay[i].Supply.ToArray(),roadStay[i].Inputs.SupplyLots.ToArray());
            Assert.Equal(logisticsReturn.Stay[i].Demand.ToArray(),roadStay[i].Inputs.DemandByCivilization.ToArray());
            Assert.Equal(logisticsReturn.Invested[i].Supply.ToArray(),roadInvested[i].Inputs.SupplyLots.ToArray());
            Assert.Equal(logisticsReturn.Invested[i].Demand.ToArray(),roadInvested[i].Inputs.DemandByCivilization.ToArray());
        }
        Assert.Equal(logisticsReturn.Stay[0].OperatingResultScaled,roadStay[0].OperatingResultsScaled[tollOwner]);
        Assert.Equal(logisticsReturn.Invested[0].OperatingResultScaled,roadInvested[0].OperatingResultsScaled[tollOwner]);
        var logisticsForecastError=BigInteger.Abs(logisticsForecast.IncrementalCashScaled-logisticsReturn.IncrementalCashScaled);
        Assert.Equal(logisticsReturn.IncrementalCashScaled.Sign,logisticsForecast.IncrementalCashScaled.Sign);
        Assert.True(logisticsForecastError<BigInteger.Abs(logisticsReturn.IncrementalCashScaled)/10);
        var roadDiscoverySizes=new[]{tollFunding,tollFunding/2UL};
        var roadDiscovery=SuefProvincialLogisticsDiscovery.Discover(multiSession,productivePaths,
            investmentPolicy,roadDiscoverySizes,1,2);
        Assert.Equal(investmentOpening.Revision,roadDiscovery.SourceCycle);
        Assert.Equal(tollOwner,roadDiscovery.Owner);
        Assert.Equal(1,roadDiscovery.EligibleSites);
        Assert.Equal(2,roadDiscovery.ReservationPreviews);
        Assert.Equal(new[]{tollFunding/2UL,tollFunding},
            roadDiscovery.Candidates.Select(c=>c.Draft.Ground.Single().MoneyMicro).ToArray());
        Assert.All(roadDiscovery.Candidates,c=>{
            Assert.Equal(roadBuilder.Id,c.Builder);
            Assert.Equal(tollOwner,c.Draft.Owner);
            Assert.Equal(roadBuilder.CellId,c.Draft.Spend.Single().Province);
            Assert.Equal(paidCrossing.Edge,c.Draft.Ground.Single().Edge);
            Assert.Null(c.Draft.Ground.Single().RiverBank);
            Assert.Empty(c.Draft.Productive);
            Assert.True(c.Draft.IsCurrent);
        });
        var discoveredRoad=roadDiscovery.Candidates.Single(c=>c.Draft.Ground.Single().MoneyMicro==tollFunding);
        Assert.Equal(investmentDraft.Ground.Single(),discoveredRoad.Draft.Ground.Single());
        Assert.Equal(investmentDraft.CashAfterFundingScaled,discoveredRoad.Draft.CashAfterFundingScaled);
        var roadCandidates=roadDiscovery.Candidates;
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,1,12,24L,2,2,4L,int.MaxValue,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,2,11,24L,2,2,4L,int.MaxValue,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,2,12,23L,2,2,4L,int.MaxValue,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,2,12,24L,2,1,4L,int.MaxValue,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,2,12,24L,2,2,3L,int.MaxValue,BigInteger.Zero));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,new[]{discoveredRoad,discoveredRoad},2,12,24L,2,2,4L,int.MaxValue,BigInteger.Zero));
        var smallerRoad=roadCandidates.Single(c=>c.Draft.Ground.Single().MoneyMicro==tollFunding/2UL);
        var smallerRoadForecast=SuefMultiOwnerTerritorialBaseline.CompareLogisticsInvestment(
            multiSession,productivePaths,smallerRoad.Draft,smallerRoad.Builder,8,16L,2,2L,int.MaxValue);
        long roadGraphBudget=checked(logisticsForecast.ConditionalPaths.GraphLocations+
            smallerRoadForecast.ConditionalPaths.GraphLocations);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,2,12,24L,2,2,4L,roadGraphBudget-1L,BigInteger.Zero));
        var roadRanking=SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates,2,12,24L,2,2,4L,roadGraphBudget,BigInteger.Zero);
        Assert.Equal(investmentOpening.Revision,roadRanking.SourceCycle);
        Assert.Equal(tollOwner,roadRanking.Owner);
        Assert.Equal(12,roadRanking.QuoteCount);
        Assert.Equal(12,roadRanking.QuoteBound);
        Assert.Equal(24L,roadRanking.BuyerCheckBound);
        Assert.InRange(roadRanking.BuyerChecks,0L,24L);
        Assert.Equal(2,roadRanking.ConditionalCaptures);
        Assert.Equal(4L,roadRanking.ConditionalPairs);
        Assert.Equal(roadGraphBudget,roadRanking.ConditionalGraphLocations);
        Assert.Equal(2,roadRanking.Alternatives.Count);
        Assert.True(roadRanking.Alternatives[0].IncrementalCashScaled>=roadRanking.Alternatives[1].IncrementalCashScaled);
        foreach(var row in roadRanking.Alternatives)
        {
            var independent=row.Candidate==discoveredRoad?logisticsForecast:smallerRoadForecast;
            Assert.Equal(independent.RequiredWorkMicro,row.RequiredWorkMicro);
            Assert.Equal(independent.IncrementalOperatingResultScaled,row.IncrementalOperatingResultScaled);
            Assert.Equal(independent.IncrementalCashScaled,row.IncrementalCashScaled);
            Assert.Equal(independent.IntroducesOwnZeroH,row.IntroducesOwnZeroH);
        }
        Assert.Equal(roadRanking.Alternatives.FirstOrDefault(a=>!a.IntroducesOwnZeroH &&
            a.IncrementalCashScaled.Sign>0)?.Candidate,roadRanking.Selected);
        var roadStrictMargin=BigInteger.Max(BigInteger.Zero,roadRanking.Alternatives[0].IncrementalCashScaled);
        var reversedRoadRanking=SuefMultiOwnerTerritorialBaseline.RankLogisticsInvestments(
            multiSession,productivePaths,roadCandidates.Reverse().ToArray(),2,12,24L,2,2,4L,roadGraphBudget,roadStrictMargin);
        Assert.Equal(roadRanking.Alternatives.ToArray(),reversedRoadRanking.Alternatives.ToArray());
        Assert.Null(reversedRoadRanking.Selected);
        Assert.All(roadCandidates,c=>Assert.True(c.Draft.IsCurrent));
        var jointCandidates=investmentCandidates.Select(c=>new SuefProvincialInvestmentCandidate(c.Draft,c.Builder))
            .Concat(roadCandidates.Select(c=>new SuefProvincialInvestmentCandidate(c.Draft,c.Builder))).ToArray();
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates,3,20,40L,2,2,4L,roadGraphBudget,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates,4,19,40L,2,2,4L,roadGraphBudget,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates,4,20,39L,2,2,4L,roadGraphBudget,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates,4,20,40L,2,1,4L,roadGraphBudget,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates,4,20,40L,2,2,3L,roadGraphBudget,BigInteger.Zero));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,new[]{jointCandidates[0],jointCandidates[0]},4,20,40L,2,2,4L,roadGraphBudget,BigInteger.Zero));
        var jointRanking=SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates,4,20,40L,2,2,4L,roadGraphBudget,BigInteger.Zero);
        Assert.Equal(investmentOpening.Revision,jointRanking.SourceCycle);
        Assert.Equal(tollOwner,jointRanking.Owner);
        Assert.Equal(4,jointRanking.Alternatives.Count);
        Assert.Equal(20,jointRanking.QuoteCount);
        Assert.Equal(20,jointRanking.QuoteBound);
        Assert.Equal(40L,jointRanking.BuyerCheckBound);
        Assert.InRange(jointRanking.BuyerChecks,0L,40L);
        Assert.Equal(investmentRanking.QuoteCount+roadRanking.QuoteCount-4,jointRanking.QuoteCount);
        Assert.Equal(roadRanking.ConditionalCaptures,jointRanking.ConditionalCaptures);
        Assert.Equal(roadRanking.ConditionalPairs,jointRanking.ConditionalPairs);
        Assert.Equal(roadRanking.ConditionalGraphLocations,jointRanking.ConditionalGraphLocations);
        var expectedJoint=investmentRanking.Alternatives.Select(a=>new SuefProvincialInvestmentRankRow(
            new(a.Candidate.Draft,a.Candidate.Builder),a.RequiredWorkMicro,a.IncrementalOperatingResultScaled,
            a.IncrementalCashScaled,a.IntroducesOwnZeroH))
            .Concat(roadRanking.Alternatives.Select(a=>new SuefProvincialInvestmentRankRow(
                new(a.Candidate.Draft,a.Candidate.Builder),a.RequiredWorkMicro,a.IncrementalOperatingResultScaled,
                a.IncrementalCashScaled,a.IntroducesOwnZeroH)))
            .OrderByDescending(a=>a.IncrementalCashScaled).ToArray();
        Assert.Equal(expectedJoint,jointRanking.Alternatives.ToArray());
        Assert.Null(jointRanking.Selected);
        var jointStrictMargin=BigInteger.Max(BigInteger.Zero,jointRanking.Alternatives[0].IncrementalCashScaled);
        var reversedJoint=SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,jointCandidates.Reverse().ToArray(),4,20,40L,2,2,4L,roadGraphBudget,jointStrictMargin);
        Assert.Equal(jointRanking.Alternatives.ToArray(),reversedJoint.Alternatives.ToArray());
        Assert.Null(reversedJoint.Selected);
        Assert.All(jointCandidates,c=>Assert.True(c.Draft.IsCurrent));
        Assert.Same(investmentOpening,multiSession.Current);
        var disabledRoadDiscovery=SuefProvincialLogisticsDiscovery.Discover(multiSession,productivePaths,
            productivePolicy,roadDiscoverySizes,1,2);
        Assert.Equal(0,disabledRoadDiscovery.EligibleSites);
        Assert.Empty(disabledRoadDiscovery.Candidates);
        Assert.Equal(0,disabledRoadDiscovery.ReservationPreviews);
        Assert.Equal(tollFunding/2UL,Assert.Single(SuefProvincialLogisticsDiscovery.Discover(multiSession,productivePaths,
            investmentPolicy with {MaxMoneyMicro=tollFunding/2UL},roadDiscoverySizes,1,2).Candidates).Draft.Ground.Single().MoneyMicro);
        Assert.Empty(SuefProvincialLogisticsDiscovery.Discover(multiSession,productivePaths,
            investmentPolicy with {MinimumCashReserveMoneyMicro=ulong.MaxValue},roadDiscoverySizes,1,2).Candidates);
        Assert.Throws<ArgumentException>(()=>SuefProvincialLogisticsDiscovery.Discover(multiSession,productivePaths,
            investmentPolicy,new[]{tollFunding,tollFunding},1,2));
        Assert.Throws<InvalidOperationException>(()=>SuefProvincialLogisticsDiscovery.Discover(multiSession,
            logisticsForecast.ConditionalPaths,investmentPolicy,roadDiscoverySizes,1,2));
        Assert.Same(investmentOpening,multiSession.Current);
        Assert.True(investmentDraft.IsCurrent);
        Assert.Same(investmentOpening,multiSession.Current);
        // Fresh policy admission is independent of the economic score.
        // Exercise both native work domains without inventing a profitable forecast.
        var roadCandidate=jointCandidates.Single(c=>c.Draft==discoveredRoad.Draft);
        var roadSubmission=SuefProvincialInvestmentExecution.Reauthorize(multiSession,roadCandidate,investmentPolicy);
        Assert.NotNull(roadSubmission);
        Assert.Equal(discoveredRoad.Draft.Ground.ToArray(),roadSubmission.Draft.Ground.ToArray());
        Assert.Equal(new FoundationConstructionWorkerAssignment(roadBuilder.Id,1UL),Assert.Single(roadSubmission.GroundWork));
        Assert.Empty(roadSubmission.ProductiveWork);
        var productiveCandidate=jointCandidates.Single(c=>c.Draft==productiveDraft);
        var productiveSubmission=SuefProvincialInvestmentExecution.Reauthorize(multiSession,productiveCandidate,productivePolicy);
        Assert.NotNull(productiveSubmission);
        Assert.Equal(productiveDraft.Productive.ToArray(),productiveSubmission.Draft.Productive.ToArray());
        Assert.Equal(new FoundationProductiveWorkerAssignment(roadBuilder.Id,1UL),Assert.Single(productiveSubmission.ProductiveWork));
        Assert.Empty(productiveSubmission.GroundWork);
        Assert.Null(SuefProvincialInvestmentExecution.Reauthorize(multiSession,roadCandidate,productivePolicy));
        Assert.Null(SuefProvincialInvestmentExecution.Reauthorize(multiSession,roadCandidate,
            investmentPolicy with {MaxMoneyMicro=tollFunding-1UL}));
        Assert.Null(SuefProvincialInvestmentExecution.Reauthorize(multiSession,roadCandidate,
            investmentPolicy with {MinimumCashReserveMoneyMicro=ulong.MaxValue}));
        Assert.True(jointRanking.IsCurrent);
        var cashControl=multiSession.ForkForDiagnostics();
        Assert.Throws<ArgumentException>(()=>cashControl.AdvanceWithProvincialInvestmentRanking(
            jointRanking,productivePolicy,commands));
        var controlDraft=SuefProvincialInvestmentDraft.Prepare(cashControl,productivePolicy,new[]{productiveProposal});
        var controlPaths=cashControl.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var controlRanking=SuefMultiOwnerTerritorialBaseline.RankInvestments(cashControl,controlPaths,
            new[]{new SuefProvincialInvestmentCandidate(controlDraft,roadBuilder.Id)},1,8,16L,2,0,0L,0L,BigInteger.Zero);
        Assert.Null(controlRanking.Selected);
        var cashReceipt=cashControl.AdvanceWithProvincialInvestmentRanking(controlRanking,productivePolicy,commands);
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.NoRecommendation,cashReceipt.Status);
        Assert.Null(cashReceipt.Submitted);
        Assert.Empty(cashReceipt.Publication.Witness.Funding);
        Assert.Empty(cashReceipt.Publication.Witness.ProductiveFunding);
        Assert.Equal(productiveReturn.Stay[0].Hash,cashReceipt.Publication.Hash);
        Assert.False(controlRanking.IsCurrent);
        Assert.True(jointRanking.IsCurrent);
        Assert.Same(investmentOpening,multiSession.Current);
        // Positive-return execution stress case, not a gameplay balance
        // proposal. Reuse the prepared crop tile and ordinary economy;
        // explicit high yield and inexpensive labor in this branch only.
        var profitablePrimary=new SuefPrimaryProduction(geography,
            primary.References with {CropYieldMicro=125_000_000UL},
            primary.Crops,primary.Wood,primary.Stone,primary.Minerals);
        var profitableLogistics=rules.Logistics with {ConstructionMoneyMicroPerWholeWork=100_000_000UL};
        var profitableProvider=new SuefBoundNaturalLogistics(geography,profitableLogistics,
            primaryProduction:profitablePrimary,inventoryDemand:rules.InventoryDemand,
            settleExperimentalMaintenance:true,territorialProduction:projection);
        var profitableGenesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{supplier!},true,true),rules.Nutrition);
        var profitableSession=new SuefConsecutiveEconomicSession(profitableGenesis,rules.Time,profitableProvider,
            rules.Settlement,rules.Cycle);
        var profitableOpening=profitableSession.Advance(commands);
        var profitableWorker=Assert.Single(profitableOpening.State.Workers.Workers);
        Assert.Equal(PhysicalWorkerActivity.Producing,profitableWorker.Activity);
        var profitableTarget=FoundationTerritorialProductionPolicy.Target(profitableWorker.TacticalTileId!.Value,
            profitableWorker.Occupation!.Value,profitableWorker.Commodity);
        var profitablePolicy=new SuefProvincialInvestmentPolicy(owner,new[]{
            new SuefProvincialInvestmentPermission(profitableWorker.CellId,true,false,tollFunding)},tollFunding,0UL);
        var profitableProposal=new SuefProvincialInvestmentProposal(profitableWorker.CellId,
            Productive:new SuefProductiveFundingOrder(owner,profitableTarget,tollFunding));
        var profitableDraft=SuefProvincialInvestmentDraft.Prepare(profitableSession,profitablePolicy,new[]{profitableProposal});
        var profitablePaths=profitableSession.CaptureMultiOwnerTerritorialPaths(1,0L,int.MaxValue);
        var profitableForecast=SuefMultiOwnerTerritorialBaseline.CompareProductiveInvestment(
            profitableSession,profitablePaths,profitableDraft,profitableWorker.Id,4,4L);
        var profitableCandidate=new SuefProvincialInvestmentCandidate(profitableDraft,profitableWorker.Id);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMultiOwnerTerritorialBaseline.CompareInvestmentHorizon(
            profitableSession,profitablePaths,profitableCandidate,9,100,100L,1,0L,0L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareInvestmentHorizon(
            profitableSession,profitablePaths,profitableCandidate,4,7,8L,1,0L,0L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareInvestmentHorizon(
            profitableSession,profitablePaths,profitableCandidate,4,8,7L,1,0L,0L));
        var profitableHorizon=SuefMultiOwnerTerritorialBaseline.CompareInvestmentHorizon(
            profitableSession,profitablePaths,profitableCandidate,4,8,8L,1,0L,0L);
        Assert.Equal(4,profitableHorizon.Turns.Count);
        Assert.Equal(8,profitableHorizon.QuoteCount);
        Assert.Equal(8L,profitableHorizon.BuyerCheckBound);
        Assert.InRange(profitableHorizon.BuyerChecks,0L,8L);
        Assert.Null(profitableHorizon.ConditionalPaths);
        Assert.Equal(profitableForecast.IncrementalCashScaled,profitableHorizon.Turns[1].CumulativeNetCashScaled);
        Assert.True(profitableHorizon.PaybackTurn.HasValue);
        Assert.Same(profitableOpening.State,profitableSession.Current);
        // Also exercise the road continuation on the normal two-owner
        // fixture, retaining its conditional routes and maintenance.
        var extendedRoadHorizon=SuefMultiOwnerTerritorialBaseline.CompareInvestmentHorizon(
            multiSession,productivePaths,roadCandidate,4,16,32L,2,2L,int.MaxValue);
        Assert.Equal(4,extendedRoadHorizon.Turns.Count);
        Assert.Equal(16,extendedRoadHorizon.QuoteCount);
        Assert.Equal(32L,extendedRoadHorizon.BuyerCheckBound);
        Assert.NotNull(extendedRoadHorizon.ConditionalPaths);
        Assert.Equal(logisticsForecast.IncrementalCashScaled,extendedRoadHorizon.Turns[1].CumulativeNetCashScaled);
        Assert.Equal(logisticsForecast.Invested.Second.Inputs.DemandByCivilization.ToArray(),
            extendedRoadHorizon.Turns[3].Invested.Inputs.DemandByCivilization.ToArray());
        // Calibrate the longer horizon under the original two-owner
        // diagnostic profile (no abundant crop or cheaper labor override).
        var extendedProductiveHorizon=SuefMultiOwnerTerritorialBaseline.CompareInvestmentHorizon(
            multiSession,productivePaths,productiveCandidate,4,16,32L,2,0L,0L);
        Assert.Equal(productiveForecast.IncrementalCashScaled,extendedProductiveHorizon.Turns[1].CumulativeNetCashScaled);
        Assert.Equal(16,extendedProductiveHorizon.QuoteCount);
        Assert.Null(extendedProductiveHorizon.ConditionalPaths);
        BigInteger maxSupplyErrorPpm=BigInteger.Zero;
        void CheckHorizonInputs(SuefMultiOwnerTerritorialReading projected,
            IReadOnlyList<FoundationPhysicalSupplyLot> nativeSupply,
            IReadOnlyList<FoundationPhysicalCommodityDemandLine> nativeDemand,int nativeOwnZero)
        {
            Assert.Equal(nativeDemand.ToArray(),projected.Inputs.DemandByCivilization.ToArray());
            var actual=nativeSupply.ToArray();
            var estimated=projected.Inputs.SupplyLots.ToArray();
            Assert.Equal(actual.Length,estimated.Length);
            for(int j=0;j<actual.Length;j++)
            {
                // Keep every lot identity and its worker count exact.
                Assert.Equal(actual[j],estimated[j] with {CapacityMicroPerTurn=actual[j].CapacityMicroPerTurn});
                var difference=BigInteger.Abs((BigInteger)actual[j].CapacityMicroPerTurn-estimated[j].CapacityMicroPerTurn);
                var denominator=BigInteger.Max(BigInteger.One,actual[j].CapacityMicroPerTurn);
                var ppm=(difference*1_000_000+denominator-1)/denominator;
                maxSupplyErrorPpm=BigInteger.Max(maxSupplyErrorPpm,ppm);
                // Frozen history can diverge from native congestion. A
                // one-percent fixture tolerance is not a universal bound.
                Assert.True(difference*100<=denominator,
                    $"Four-close supply error: native={actual[j].CapacityMicroPerTurn}, projected={estimated[j].CapacityMicroPerTurn}");
            }
            Assert.Equal(nativeOwnZero,projected.Nutrition.Records.Count(h=>h.Owner==tollOwner && h.EfficiencyMicro.IsZero));
        }
        for(int i=0;i<4;i++)
        {
            var projectedProductive=extendedProductiveHorizon.Turns[i];
            var projectedRoad=extendedRoadHorizon.Turns[i];
            var stayProductive=productiveNativeFour.Stay[i];
            var builtProductive=productiveNativeFour.Invested[i];
            var stayRoad=roadNativeFour.Stay[i];
            var builtRoad=roadNativeFour.Invested[i];
            CheckHorizonInputs(projectedProductive.Stay,stayProductive.Supply,stayProductive.Demand,stayProductive.OwnZeroNutritionWorkers);
            CheckHorizonInputs(projectedProductive.Invested,builtProductive.Supply,builtProductive.Demand,builtProductive.OwnZeroNutritionWorkers);
            CheckHorizonInputs(projectedRoad.Stay,stayRoad.Supply,stayRoad.Demand,stayRoad.OwnZeroNutritionWorkers);
            CheckHorizonInputs(projectedRoad.Invested,builtRoad.Supply,builtRoad.Demand,builtRoad.OwnZeroNutritionWorkers);
            Assert.True(builtProductive.Activated && builtRoad.Activated);
            Assert.Equal(tollFunding,builtProductive.TargetSurvivingMoneyMicro);
            Assert.Equal(tollFunding,builtRoad.EdgeSurvivingMoneyMicro);
        }
        var longProductiveError=BigInteger.Abs(extendedProductiveHorizon.IncrementalCashScaled-productiveNativeFour.IncrementalCashScaled);
        var longRoadError=BigInteger.Abs(extendedRoadHorizon.IncrementalCashScaled-roadNativeFour.IncrementalCashScaled);
        Assert.Equal(productiveNativeFour.IncrementalCashScaled.Sign,extendedProductiveHorizon.IncrementalCashScaled.Sign);
        Assert.Equal(roadNativeFour.IncrementalCashScaled.Sign,extendedRoadHorizon.IncrementalCashScaled.Sign);
        Assert.True(longProductiveError*10<=BigInteger.Abs(productiveNativeFour.IncrementalCashScaled),
            $"Four-close productive cash: native={productiveNativeFour.IncrementalCashScaled}, projected={extendedProductiveHorizon.IncrementalCashScaled}");
        Assert.True(longRoadError*10<=BigInteger.Abs(roadNativeFour.IncrementalCashScaled),
            $"Four-close road cash: native={roadNativeFour.IncrementalCashScaled}, projected={extendedRoadHorizon.IncrementalCashScaled}");
        Assert.Equal(productiveNativeFour.PaybackClose,extendedProductiveHorizon.PaybackTurn);
        Assert.Equal(roadNativeFour.PaybackClose,extendedRoadHorizon.PaybackTurn);
        Assert.Same(investmentOpening,multiSession.Current);
        Assert.Equal(2,jointRanking.HorizonTurns);
        var horizonCandidates=new[]{productiveCandidate,roadCandidate};
        long horizonGraphBudget=extendedRoadHorizon.ConditionalPaths!.GraphLocations;
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,horizonCandidates,2,48,96L,2,1,2L,horizonGraphBudget,BigInteger.Zero,horizonTurns:9));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,horizonCandidates,2,23,48L,2,1,2L,horizonGraphBudget,BigInteger.Zero,horizonTurns:4));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankInvestments(
            multiSession,productivePaths,horizonCandidates,2,24,47L,2,1,2L,horizonGraphBudget,BigInteger.Zero,horizonTurns:4));
        var longRanking=SuefMultiOwnerTerritorialBaseline.RankInvestments(multiSession,productivePaths,
            horizonCandidates,2,24,48L,2,1,2L,horizonGraphBudget,BigInteger.Zero,horizonTurns:4);
        Assert.Equal(4,longRanking.HorizonTurns);
        Assert.Equal(24,longRanking.QuoteCount);
        Assert.Equal(24,longRanking.QuoteBound);
        Assert.Equal(48L,longRanking.BuyerCheckBound);
        Assert.Equal(1,longRanking.ConditionalCaptures);
        Assert.Equal(2L,longRanking.ConditionalPairs);
        Assert.Equal(horizonGraphBudget,longRanking.ConditionalGraphLocations);
        Assert.Equal(2,longRanking.Alternatives.Count);
        foreach(var row in longRanking.Alternatives)
        {
            var expected=row.Candidate==productiveCandidate?extendedProductiveHorizon:extendedRoadHorizon;
            Assert.Equal(expected.RequiredWorkMicro,row.RequiredWorkMicro);
            Assert.Equal(expected.IncrementalCashScaled,row.IncrementalCashScaled);
            Assert.Equal(expected.IncrementalCashScaled+row.Candidate.Draft.FundingScaled,row.IncrementalOperatingResultScaled);
            Assert.Equal(expected.IntroducesOwnZeroH,row.IntroducesOwnZeroH);
        }
        Assert.Null(longRanking.Selected);
        var longReversed=SuefMultiOwnerTerritorialBaseline.RankInvestments(multiSession,productivePaths,
            horizonCandidates.Reverse().ToArray(),2,24,48L,2,1,2L,horizonGraphBudget,BigInteger.Zero,horizonTurns:4);
        Assert.Equal(longRanking.Alternatives.ToArray(),longReversed.Alternatives.ToArray());
        Assert.Same(investmentOpening,multiSession.Current);
        var profitableRanking=SuefMultiOwnerTerritorialBaseline.RankInvestments(profitableSession,profitablePaths,
            new[]{profitableCandidate},1,4,4L,1,0,0L,0L,BigInteger.Zero);
        Assert.True(profitableForecast.IncrementalCashScaled.Sign>0,
            $"Expected positive stress-fixture return, projected={profitableForecast.IncrementalCashScaled}");
        Assert.False(profitableForecast.IntroducesOwnZeroH);
        Assert.Equal(profitableCandidate,profitableRanking.Selected);
        var profitableLongRanking=SuefMultiOwnerTerritorialBaseline.RankInvestments(profitableSession,profitablePaths,
            new[]{profitableCandidate},1,8,8L,1,0,0L,0L,BigInteger.Zero,horizonTurns:4);
        Assert.Equal(4,profitableLongRanking.HorizonTurns);
        Assert.Equal(profitableCandidate,profitableLongRanking.Selected);
        Assert.Equal(profitableHorizon.IncrementalCashScaled,Assert.Single(profitableLongRanking.Alternatives).IncrementalCashScaled);
        var longerMargin=profitableForecast.IncrementalCashScaled;
        Assert.True(profitableHorizon.IncrementalCashScaled>longerMargin);
        var shortAtMargin=SuefMultiOwnerTerritorialBaseline.RankInvestments(profitableSession,profitablePaths,
            new[]{profitableCandidate},1,4,4L,1,0,0L,0L,longerMargin);
        Assert.Null(shortAtMargin.Selected);
        var longAtMargin=SuefMultiOwnerTerritorialBaseline.RankInvestments(profitableSession,profitablePaths,
            new[]{profitableCandidate},1,8,8L,1,0,0L,0L,longerMargin,horizonTurns:4);
        Assert.Equal(profitableCandidate,longAtMargin.Selected);
        var deniedSession=profitableSession.ForkForDiagnostics();
        var deniedDraft=SuefProvincialInvestmentDraft.Prepare(deniedSession,profitablePolicy,new[]{profitableProposal});
        var deniedPaths=deniedSession.CaptureMultiOwnerTerritorialPaths(1,0L,int.MaxValue);
        var deniedRanking=SuefMultiOwnerTerritorialBaseline.RankInvestments(deniedSession,deniedPaths,
            new[]{new SuefProvincialInvestmentCandidate(deniedDraft,profitableWorker.Id)},1,8,8L,1,0,0L,0L,longerMargin,horizonTurns:4);
        Assert.NotNull(deniedRanking.Selected);
        var coordinatedOccupation=new SuefTerritorialCollectiveAutomationRequest(new[]{
            new SuefTerritorialCollectiveAutomationOwner(owner,1,BigInteger.Zero)},
            1,0L,int.MaxValue,1,1L);
        // With a valid recommendation the coordinator must not even
        // attempt occupation planning under this deliberately tiny budget.
        Assert.Throws<ArgumentException>(()=>profitableSession.AdvanceWithProvincialEconomicAutomation(
            coordinatedOccupation,commands,longAtMargin));
        Assert.Throws<ArgumentException>(()=>profitableSession.AdvanceWithProvincialEconomicAutomation(
            coordinatedOccupation,commands,deniedRanking,profitablePolicy));
        Assert.Same(profitableOpening.State,profitableSession.Current);
        var deniedCoordinated=deniedSession.AdvanceWithProvincialEconomicAutomation(
            coordinatedOccupation,commands,deniedRanking,
            profitablePolicy with {Provinces=Array.Empty<SuefProvincialInvestmentPermission>()});
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.PermissionDenied,deniedCoordinated.InvestmentStatus);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,deniedCoordinated.Occupation.Status);
        Assert.Equal(SuefTerritorialBudgetLimit.OccupationWork,deniedCoordinated.Occupation.BudgetLimit);
        Assert.Empty(deniedCoordinated.Occupation.SubmittedAutomaticOrders);
        var deniedReceipt=new SuefProvincialInvestmentExecutionReceipt(deniedCoordinated.Publication,
            deniedCoordinated.InvestmentStatus!.Value,deniedCoordinated.Submitted);
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.PermissionDenied,deniedReceipt.Status);
        Assert.Null(deniedReceipt.Submitted);
        Assert.Empty(deniedReceipt.Publication.Witness.ProductiveFunding);
        Assert.Empty(deniedReceipt.Publication.Witness.ProductiveConstruction);
        Assert.Empty(deniedReceipt.Publication.State.ProductiveInfrastructure.Projects);
        Assert.Same(profitableOpening.State,profitableSession.Current);
        var planningRequest=new SuefProvincialInvestmentPlanningRequest(profitablePolicy,
            new[]{profitableCandidate},true,1,8,8L,1,0L,int.MaxValue,0,0L,0L,longerMargin,4);
        Assert.Throws<InvalidOperationException>(()=>profitableSession.AdvanceWithProvincialInvestmentPlanning(
            coordinatedOccupation,commands,planningRequest with {MaxQuotes=7}));
        Assert.Same(profitableOpening.State,profitableSession.Current);
        Assert.True(profitableSession.DetectProvincialInvestmentReview(owner)
            .HasFlag(SuefTerritorialAutomationTrigger.FirstAcceptedClose));
        Assert.True(profitableSession.DetectProvincialInvestmentReview(owner,true)
            .HasFlag(SuefTerritorialAutomationTrigger.PlanningInputsChanged));
        var discoveryLimits=planningRequest with {Candidates=Array.Empty<SuefProvincialInvestmentCandidate>()};
        Assert.Throws<ArgumentException>(()=>profitableSession.AdvanceWithProvincialInvestmentDiscovery(
            coordinatedOccupation,commands,discoveryLimits,new[]{tollFunding},1,1,new[]{tollFunding},1,1));
        Assert.Same(profitableOpening.State,profitableSession.Current);
        var discoveryOwner=new SuefProvincialInvestmentDiscoveryOwner(discoveryLimits,
            new[]{tollFunding},1,1,Array.Empty<ulong>(),0,0);
        Assert.Throws<ArgumentException>(()=>profitableSession.AdvanceWithCollectiveInvestmentDiscovery(
            coordinatedOccupation,commands,new[]{discoveryOwner,discoveryOwner}));
        Assert.Same(profitableOpening.State,profitableSession.Current);
        var profitableCoordinated=profitableSession.AdvanceWithCollectiveInvestmentDiscovery(
            coordinatedOccupation,commands,new[]{discoveryOwner});
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.Submitted,profitableCoordinated.InvestmentStatus);
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,profitableCoordinated.Occupation.Status);
        Assert.Null(profitableCoordinated.Occupation.Plan);
        Assert.Empty(profitableCoordinated.Occupation.SubmittedAutomaticOrders);
        Assert.Empty(profitableCoordinated.Publication.Witness.OccupationOrders);
        var profitableReceipt=new SuefProvincialInvestmentExecutionReceipt(profitableCoordinated.Publication,
            profitableCoordinated.InvestmentStatus!.Value,profitableCoordinated.Submitted);
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.Submitted,profitableReceipt.Status);
        Assert.NotNull(profitableReceipt.Submitted);
        Assert.Equal(profitableCandidate.Builder,profitableReceipt.Submitted!.Builder);
        Assert.Equal(profitableCandidate.Draft.Productive.ToArray(),profitableReceipt.Submitted.Draft.Productive.ToArray());
        Assert.Equal(profitableDraft.Productive.ToArray(),profitableReceipt.Publication.Witness.ProductiveFunding.ToArray());
        Assert.Equal(new FoundationProductiveWorkerAssignment(profitableWorker.Id,1UL),
            Assert.Single(profitableReceipt.Publication.Witness.ProductiveConstruction));
        var profitableProject=Assert.Single(profitableReceipt.Publication.State.ProductiveInfrastructure.Projects);
        Assert.True(profitableProject.IsActivated);
        Assert.Equal(5_000UL,profitableProject.CompletedWorkMicro);
        Assert.False(profitableRanking.IsCurrent);
        Assert.False(deniedRanking.IsCurrent);
        var profitableSecond=profitableSession.Advance(commands);
        var deniedSecond=deniedSession.Advance(commands);
        var profitableActuals=new[]{profitableReceipt.Publication,profitableSecond};
        var deniedActuals=new[]{deniedReceipt.Publication,deniedSecond};
        var profitableProjected=new[]{profitableForecast.Invested.First,profitableForecast.Invested.Second};
        var deniedProjected=new[]{profitableForecast.Baseline.First,profitableForecast.Baseline.Second};
        for(int i=0;i<2;i++)
        {
            Assert.Equal(profitableActuals[i].Witness.Supply.ToArray(),profitableProjected[i].Inputs.SupplyLots.ToArray());
            Assert.Equal(profitableActuals[i].Witness.Demand.ToArray(),profitableProjected[i].Inputs.DemandByCivilization.ToArray());
            Assert.Equal(deniedActuals[i].Witness.Supply.ToArray(),deniedProjected[i].Inputs.SupplyLots.ToArray());
            Assert.Equal(deniedActuals[i].Witness.Demand.ToArray(),deniedProjected[i].Inputs.DemandByCivilization.ToArray());
        }
        var profitableActualCash=profitableSecond.State.Treasury.Get(owner).CashScaled-
            deniedSecond.State.Treasury.Get(owner).CashScaled;
        var profitableActualOperating=profitableActuals.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled)
            -deniedActuals.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled);
        Assert.True(profitableActualCash.Sign>0,$"Expected positive native stress-fixture return, actual={profitableActualCash}");
        Assert.Equal(profitableActualOperating-profitableDraft.FundingScaled,profitableActualCash);
        var profitableError=BigInteger.Abs(profitableActualCash-profitableForecast.IncrementalCashScaled);
        Assert.True(profitableError<profitableActualCash/10);
        var profitableFour=new[]{profitableReceipt.Publication,profitableSecond,
            profitableSession.Advance(commands),profitableSession.Advance(commands)};
        var deniedFour=new[]{deniedReceipt.Publication,deniedSecond,
            deniedSession.Advance(commands),deniedSession.Advance(commands)};
        BigInteger longActualCash=-profitableDraft.FundingScaled;
        int? actualPayback=null;
        for(int i=0;i<4;i++)
        {
            var horizonTurn=profitableHorizon.Turns[i];
            Assert.Equal(i+1,horizonTurn.Turn);
            Assert.Equal(profitableFour[i].Witness.Supply.ToArray(),horizonTurn.Invested.Inputs.SupplyLots.ToArray());
            Assert.Equal(profitableFour[i].Witness.Demand.ToArray(),horizonTurn.Invested.Inputs.DemandByCivilization.ToArray());
            Assert.Equal(deniedFour[i].Witness.Supply.ToArray(),horizonTurn.Stay.Inputs.SupplyLots.ToArray());
            Assert.Equal(deniedFour[i].Witness.Demand.ToArray(),horizonTurn.Stay.Inputs.DemandByCivilization.ToArray());
            Assert.Equal(profitableFour[i].Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled,
                horizonTurn.Invested.OperatingResultsScaled[owner]);
            Assert.Equal(deniedFour[i].Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled,
                horizonTurn.Stay.OperatingResultsScaled[owner]);
            longActualCash+=horizonTurn.IncrementalOperatingResultScaled;
            Assert.Equal(profitableFour[i].State.Treasury.Get(owner).CashScaled-
                deniedFour[i].State.Treasury.Get(owner).CashScaled,longActualCash);
            Assert.Equal(longActualCash,horizonTurn.CumulativeNetCashScaled);
            if(longActualCash.Sign>=0 && actualPayback is null)actualPayback=i+1;
        }
        Assert.Equal(longActualCash,profitableHorizon.IncrementalCashScaled);
        Assert.Equal(actualPayback,profitableHorizon.PaybackTurn);
        Assert.Same(investmentOpening,multiSession.Current);
        var manualCoordinationRequest=new SuefTerritorialCollectiveAutomationRequest(new[]{
            new SuefTerritorialCollectiveAutomationOwner(owner,1,BigInteger.Zero),
            new SuefTerritorialCollectiveAutomationOwner(foreign,1,BigInteger.Zero)},
            2,2L,int.MaxValue,1,1L);
        var manualCoordinated=multiSession.AdvanceWithProvincialEconomicAutomation(
            manualCoordinationRequest,commands,jointRanking,investmentPolicy,
            funding:roadSubmission.Draft.Ground,construction:roadSubmission.GroundWork,
            serviceOrders:new[]{new SuefPaidServiceOrder(tollOwner,tollSeller,SuefPaidServiceKind.Ground,1UL)});
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.ExplicitOrders,manualCoordinated.InvestmentStatus);
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manualCoordinated.Occupation.Status);
        Assert.Empty(manualCoordinated.Occupation.SubmittedAutomaticOrders);
        var manualReceipt=new SuefProvincialInvestmentExecutionReceipt(manualCoordinated.Publication,
            manualCoordinated.InvestmentStatus!.Value,manualCoordinated.Submitted);
        Assert.Equal(SuefProvincialInvestmentExecutionStatus.ExplicitOrders,manualReceipt.Status);
        Assert.Null(manualReceipt.Submitted);
        var paidOpening=manualReceipt.Publication;
        Assert.False(jointRanking.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>multiSession.AdvanceWithProvincialInvestmentRanking(
            jointRanking,investmentPolicy,commands));
        Assert.False(investmentDraft.IsCurrent);
        Assert.All(roadDiscovery.Candidates,c=>Assert.False(c.Draft.IsCurrent));
        Assert.Throws<InvalidOperationException>(()=>multiSession.AdvanceWithProvincialInvestmentDraft(investmentDraft));
        Assert.Equal(investmentDraft.Ground.ToArray(),paidOpening.Witness.Funding.ToArray());
        Assert.True(Assert.Single(paidOpening.State.Constructions.Projects).IsActivated);
        var provincialCapital=SuefProvincialCapital.Capture(multiSession);
        Assert.Equal(paidOpening.State.Revision,provincialCapital.SourceCycle);
        Assert.Equal(2,provincialCapital.Shares.Count);
        Assert.All(provincialCapital.Shares,s=>{
            Assert.Equal(tollOwner,s.Asset.Owner);
            Assert.Equal(paidCrossing.Edge,s.Asset.Edge);
            Assert.Equal(SuefProvincialCapitalKind.GroundLogistics,s.Kind);
            Assert.Equal(new BigInteger(tollFunding),s.Amounts.CommissionedTwiceMicro);
            Assert.Equal(new BigInteger(tollFunding),s.Amounts.SurvivingTwiceMicro);
            Assert.Equal(BigInteger.Zero,s.Amounts.PendingTwiceMicro);
            Assert.Equal(BigInteger.Zero,s.Amounts.LostTwiceMicro);
        });
        Assert.Equal(new[]{node,source}.OrderBy(n=>n.FineStrategicCellId.Value).ToArray(),
            provincialCapital.Shares.Select(s=>s.Node).OrderBy(n=>n.FineStrategicCellId.Value).ToArray());
        var totalProvincialCapital=SuefProvincialCapitalAmounts.Sum(provincialCapital.Provinces.Select(p=>p.Amounts));
        Assert.Equal(new BigInteger(2*tollFunding),totalProvincialCapital.CommissionedTwiceMicro);
        Assert.Equal(totalProvincialCapital.CommissionedTwiceMicro,totalProvincialCapital.SurvivingTwiceMicro);
        Assert.Equal(roadBuilder.CellId,provincialCapital.Shares.Single(s=>s.Node==roadBuilder.TacticalTileId!.Value).Province);
        Assert.Same(paidOpening.State,multiSession.Current);
        var paidPaths=multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var paidRates=paidPaths.Read(multiSession);
        var paidTariffs=paidPaths.ReadTolls(multiSession);
        Assert.NotEmpty(paidTariffs);
        Assert.All(paidTariffs,p=>{
            Assert.Equal(tollSeller,p.Key.Seller);
            var beneficiary=Assert.Single(p.Value);
            Assert.Equal(tollOwner,beneficiary.Owner);
            Assert.True(beneficiary.RateHalfMicro>0UL);
            Assert.True(paidRates.ContainsKey(p.Key));
        });
        var paidBaseline=SuefMultiOwnerTerritorialBaseline.Compare(multiSession,paidPaths,2,4L);
        var collectiveBudgetProbe=new SuefTerritorialCollectiveAutomationRequest(new[]{
            new SuefTerritorialCollectiveAutomationOwner(owner,1,BigInteger.Zero),
            new SuefTerritorialCollectiveAutomationOwner(foreign,1,BigInteger.Zero,PlanningInputsChanged:true)},
            2,2L,1L,202,328L);
        var graphDeferral=multiSession.AdvanceWithCollectiveTerritorialAutomation(collectiveBudgetProbe,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,graphDeferral.Status);
        Assert.Equal(SuefTerritorialBudgetLimit.GraphLocations,graphDeferral.BudgetLimit);
        Assert.Null(graphDeferral.Plan);
        Assert.Equal(2,graphDeferral.Owners.Count);
        Assert.All(graphDeferral.Owners,o=>{
            Assert.Equal(1,o.RemainingCandidates);
            Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,o.Status);
        });
        Assert.True(graphDeferral.Owners.Single(o=>o.Owner==owner).Triggers.HasFlag(SuefTerritorialAutomationTrigger.PendingSweep));
        Assert.Empty(graphDeferral.SubmittedAutomaticOrders);
        var paidActual=graphDeferral.Publication;
        Assert.Equal(paidOpening.State.Revision+1UL,paidActual.State.Revision);
        Assert.Empty(paidActual.Witness.OccupationOrders);
        Assert.Equal(paidActual.Witness.Demand.ToArray(),paidBaseline.Inputs.DemandByCivilization.ToArray());
        Assert.Equal(paidActual.Witness.Supply.ToArray(),paidBaseline.Inputs.SupplyLots.ToArray());
        var paidTotal=paidActual.Witness.Lines.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.ExternalTollsScaled);
        Assert.True(paidTotal.Sign>0);
        var provincialPaid=SuefProvincialEconomicFlows.Capture(multiSession);
        var provincialCapitalAfter=SuefProvincialCapital.Capture(multiSession);
        Assert.Equal(paidActual.State.Revision,provincialCapitalAfter.SourceCycle);
        Assert.Equal(totalProvincialCapital,SuefProvincialCapitalAmounts.Sum(provincialCapitalAfter.Provinces.Select(p=>p.Amounts)));
        Assert.Equal(paidTotal,provincialPaid.Markets.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.ExternalTollsPaidScaled));
        Assert.Equal(paidTotal,provincialPaid.Owners.Single(o=>o.Owner==tollOwner).UnallocatedTollIncomeScaled);
        foreach(var finance in paidActual.Sustainability!.Finances)
        {
            var flows=provincialPaid.Markets.Where(m=>m.Key.Owner==finance.Owner).ToArray();
            Assert.Equal(finance.BurdenScaled,flows.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.MaintenanceBurdenScaled));
            Assert.Equal(finance.OperatingResultScaled,provincialPaid.Owners.Single(o=>o.Owner==finance.Owner).OperatingResultScaled);
        }
        var paidManagement=SuefProvincialManagement.Capture(multiSession,tollOwner);
        Assert.True(paidManagement.IsCurrent);
        Assert.Equal(paidActual.State.Revision,paidManagement.SourceCycle);
        Assert.Equal(1,paidManagement.Provinces.Sum(p=>p.Residents));
        Assert.Equal(totalProvincialCapital,SuefProvincialCapitalAmounts.Sum(paidManagement.Provinces
            .Select(p=>p.CapitalTotal).Concat(paidManagement.UnresolvedCapital.Select(c=>c.Amounts))));
        Assert.Equal(paidTotal,paidManagement.Finance.UnallocatedTollIncomeScaled);
        Assert.Equal(provincialPaid.Owners.Single(o=>o.Owner==tollOwner),paidManagement.Finance);
        Assert.All(paidManagement.Provinces.SelectMany(p=>p.Markets),m=>Assert.Equal(tollOwner,m.Key.Owner));
        Assert.All(paidManagement.Provinces.SelectMany(p=>p.Outgoing),t=>Assert.Equal(tollOwner,t.Seller.Owner));
        Assert.All(paidManagement.Provinces.SelectMany(p=>p.Incoming),t=>Assert.Equal(tollOwner,t.Buyer.Owner));
        var otherManagement=SuefProvincialManagement.Capture(multiSession,tollSeller);
        Assert.Equal(1,otherManagement.Provinces.Sum(p=>p.Residents));
        Assert.All(otherManagement.Provinces,p=>Assert.Empty(p.Capital));
        Assert.Empty(otherManagement.UnresolvedCapital);
        Assert.Equal(BigInteger.Zero,otherManagement.Finance.UnallocatedTollIncomeScaled);
        Assert.Same(paidActual.State,multiSession.Current);
        foreach(var good in paidBaseline.Goods)
        {
            var paidLines=paidActual.Witness.Lines.Where(l=>l.Commodity==good.Item).ToArray();
            Assert.Equal(paidLines.Length,good.Shipments.Count);
            foreach(var predicted in good.Shipments)
            {
                var line=Assert.Single(paidLines,l=>l.Seller==predicted.Seller && l.Buyer==predicted.Buyer &&
                    l.SourceTile==predicted.Source && l.BuyerTile==predicted.Target);
                Assert.Equal(predicted.GoodsMicro,line.GoodsMicro);
                Assert.Equal(predicted.FreightScaled,line.PhysicalFreightScaled);
                Assert.Equal(predicted.ExternalTollsScaled,line.ExternalTollsScaled);
                Assert.Equal(predicted.SellerNetScaled,line.SellerNetScaled);
            }
        }
        foreach(var account in paidActual.Witness.Accounts)
        {
            var rows=paidBaseline.Goods.SelectMany(g=>g.Finances).Where(f=>f.Owner==account.Civilization).ToArray();
            Assert.Equal(account.ExternalTollsPaidScaled,rows.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.ExternalTollsPaidScaled));
            Assert.Equal(account.TollIncomeScaled,rows.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.TollIncomeScaled));
        }
        foreach(var finance in paidActual.Sustainability!.Finances)
            Assert.Equal(finance.OperatingResultScaled,paidBaseline.OperatingResultsScaled[finance.Owner]);
        Assert.Equal(paidTotal,paidActual.Witness.Accounts.Single(a=>a.Civilization==tollOwner).TollIncomeScaled);
        Assert.Throws<InvalidOperationException>(()=>paidPaths.ReadTolls(multiSession));
        // Compare a real own occupation switch in the tariff-bearing
        // economy, keeping the foreign producer and all titles unchanged.
        var occupationPaths=multiSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var occupationOrder=new SuefLocalOccupationOrder(owner,founder.Id,node,
            SuefLocalGrowthSurplus.Role(founder.Commodity),founder.Commodity);
        var occupationComparison=SuefMultiOwnerTerritorialBaseline.CompareOccupation(
            multiSession,occupationPaths,occupationOrder,9,16L);
        Assert.Equal(9,occupationComparison.QuoteCount);
        Assert.Equal(16L,occupationComparison.BuyerCheckBound);
        Assert.InRange(occupationComparison.BuyerChecks,0L,16L);
        Assert.Equal(occupationComparison.Alternative.Result(owner)-occupationComparison.Baseline.Result(owner),
            occupationComparison.GainScaled);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareOccupation(
            multiSession,occupationPaths,occupationOrder,8,16L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareOccupation(
            multiSession,occupationPaths,occupationOrder,9,15L));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.CompareOccupation(
            multiSession,occupationPaths,occupationOrder with {Owner=foreign},9,16L));
        Assert.Same(paidActual.State,multiSession.Current);
        Assert.Same(paidActual,multiSession.LatestAccepted);
        // Rank all twenty configured commodities on the same accepted
        // tariff-bearing opening. Reuse the incumbent rather than solving
        // a new baseline for each of the nineteen alternative items.
        var occupationRank=SuefMultiOwnerTerritorialBaseline.RankOccupations(
            multiSession,occupationPaths,owner,node,founder.Id,99,160L,BigInteger.Zero);
        Assert.Equal(20,occupationRank.Alternatives.Count);
        Assert.Equal(Enumerable.Range(1,20).Select(i=>(uint)i).ToArray(),
            occupationRank.Alternatives.Select(o=>o.Item.Value).ToArray());
        Assert.Equal(99,occupationRank.QuoteBound);
        Assert.Equal(160L,occupationRank.BuyerCheckBound);
        Assert.Equal(4+19+4*occupationRank.Alternatives.Count(o=>o.Viable && o.Item!=occupationRank.Incumbent),
            occupationRank.QuoteCount);
        Assert.InRange(occupationRank.BuyerChecks,0L,160L);
        var incumbentRank=occupationRank.Alternatives.Single(o=>o.Item==occupationRank.Incumbent);
        Assert.Equal((BigInteger?)BigInteger.Zero,incumbentRank.GainScaled);
        var cropRank=occupationRank.Alternatives.Single(o=>o.Item==occupationOrder.Commodity);
        Assert.True(cropRank.Viable);
        Assert.Equal((BigInteger?)occupationComparison.GainScaled,cropRank.GainScaled);
        Assert.Equal(occupationComparison.IntroducesOwnZeroH,cropRank.IntroducesOwnZeroH);
        Assert.All(occupationRank.Alternatives.Where(o=>!o.Viable),o=>Assert.Null(o.GainScaled));
        var topRank=occupationRank.Alternatives.Where(o=>o.Item!=occupationRank.Incumbent &&
            o.Viable && !o.IntroducesOwnZeroH && o.GainScaled>BigInteger.Zero)
            .OrderByDescending(o=>o.GainScaled).ThenBy(o=>o.Item.Value).First();
        Assert.NotNull(occupationRank.Candidate);
        Assert.Equal(topRank.Item,occupationRank.Candidate!.Commodity);
        Assert.Equal(topRank.GainScaled!.Value,occupationRank.GainScaled);
        Assert.Equal(owner,occupationRank.Candidate.Owner);
        Assert.Equal(founder.Id,occupationRank.Candidate.Worker);
        var retainedRank=SuefMultiOwnerTerritorialBaseline.RankOccupations(
            multiSession,occupationPaths,owner,node,founder.Id,99,160L,occupationRank.GainScaled,reuseTechnicalQuotes:false,reuseMarkets:false);
        Assert.Null(retainedRank.Candidate);
        Assert.Equal(BigInteger.Zero,retainedRank.GainScaled);
        Assert.Equal(occupationRank.Alternatives.ToArray(),retainedRank.Alternatives.ToArray());
        Assert.Equal(occupationRank.BaselineScaled,retainedRank.BaselineScaled);
        Assert.Equal(occupationRank.QuoteCount,retainedRank.TechnicalEvaluations);
        Assert.InRange(occupationRank.TechnicalEvaluations,1,retainedRank.TechnicalEvaluations-1);
        Assert.Equal(retainedRank.BuyerChecks,retainedRank.ActualBuyerChecks);
        Assert.Equal(retainedRank.BuyerChecks,occupationRank.BuyerChecks);
        Assert.InRange(occupationRank.MarketEvaluations,1,retainedRank.MarketEvaluations-1);
        Assert.InRange(occupationRank.ActualBuyerChecks,0L,retainedRank.ActualBuyerChecks);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankOccupations(
            multiSession,occupationPaths,owner,node,founder.Id,98,160L,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankOccupations(
            multiSession,occupationPaths,owner,node,founder.Id,99,159L,BigInteger.Zero));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.RankOccupations(
            multiSession,occupationPaths,foreign,node,founder.Id,99,160L,BigInteger.Zero));
        Assert.Same(paidActual.State,multiSession.Current);
        Assert.Same(paidActual,multiSession.LatestAccepted);
        var deferredOccupationDraft=SuefTerritorialOccupationDraft.Prepare(multiSession,occupationPaths,
            owner,new[]{founder.Id},103,168L,BigInteger.Zero);
        Assert.True(deferredOccupationDraft.IsCurrent);
        Assert.Single(deferredOccupationDraft.Plan.ProposedOrders);
        var deferredOccupationTurn=multiSession.AdvanceWithTerritorialOccupationDraft(
            deferredOccupationDraft,commands,occupationOrders:new[]{occupationOrder});
        Assert.True(deferredOccupationTurn.DeferredForExplicitOrders);
        Assert.Empty(deferredOccupationTurn.SubmittedAutomaticOrders);
        Assert.False(deferredOccupationDraft.IsCurrent);
        var switchedActual=deferredOccupationTurn.Publication;
        Assert.Equal(new[]{occupationOrder},switchedActual.Witness.OccupationOrders.ToArray());
        var switchForecast=occupationComparison.Alternative.First;
        Assert.Equal(switchedActual.Witness.Demand.ToArray(),switchForecast.Inputs.DemandByCivilization.ToArray());
        Assert.Equal(switchedActual.Witness.Supply.ToArray(),switchForecast.Inputs.SupplyLots.ToArray());
        foreach(var switchFinance in switchedActual.Sustainability!.Finances)
            Assert.Equal(switchFinance.OperatingResultScaled,switchForecast.OperatingResultsScaled[switchFinance.Owner]);
        var switchNutrition=switchedActual.ReadNutrition(nutritionPolicy.SubsistenceMicroPerWholeGood,
            nutritionPolicy.BetaNumerator,nutritionPolicy.BetaDenominator);
        Assert.Equal(switchNutrition.Intake.ToArray(),switchForecast.Nutrition.Intake.ToArray());
        Assert.Equal(switchNutrition.Records.OrderBy(h=>h.Worker.Value).ToArray(),
            switchForecast.Nutrition.Records.OrderBy(h=>h.Worker.Value).ToArray());
        Assert.Equal(founder.Commodity,switchedActual.State.Workers.Workers.Single(w=>w.Id==founder.Id).Commodity);
        Assert.Equal(foreignWorker.Commodity,switchedActual.State.Workers.Workers.Single(w=>w.Id==foreignWorker.Id).Commodity);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareOccupation(
            multiSession,occupationPaths,occupationOrder,9,16L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.RankOccupations(
            multiSession,occupationPaths,owner,node,founder.Id,99,160L,BigInteger.Zero));
        // Same geography and two civilizations, with an additional own
        // idle resident. The foreign worker is never a candidate.
        var sequentialGenesis=WorldState.SuefGenesisExploration.Create(geography,multiConfig.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,foreignWorker,idle},true,true),rules.Nutrition);
        var sequentialSession=new SuefConsecutiveEconomicSession(sequentialGenesis,multiConfig.Rules.Time,
            multiProvider,multiConfig.Rules.Settlement,multiConfig.Rules.Cycle);
        var automationRequest=new SuefTerritorialAutomationRequest(owner,2,2,2L,int.MaxValue,289,500L,BigInteger.Zero);
        // Explicit orders take priority before any route capture or planner
        // budget evaluation, including the initial turn.
        var initialAutomation=sequentialSession.AdvanceWithTerritorialAutomation(
            automationRequest with {MaxQuotes=1,MaxBuyerChecks=1L},commands,occupationOrders:new[]{
                new SuefLocalOccupationOrder(owner,founder.Id,node,SuefLocalGrowthSurplus.Role(selected),selected)});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,initialAutomation.Status);
        Assert.Null(initialAutomation.Plan);
        Assert.Empty(initialAutomation.SubmittedAutomaticOrders);
        var sequentialOpening=initialAutomation.Publication;
        var sequentialPaths=sequentialSession.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var sequentialCandidates=new[]{founder.Id,idle.Id};
        var provincial=SuefProvincialWorkforce.Capture(sequentialSession,owner);
        var foreignProvincial=SuefProvincialWorkforce.Capture(sequentialSession,foreign);
        Assert.True(provincial.IsCurrent);
        Assert.Equal(sequentialOpening.State.Revision,provincial.SourceCycle);
        var province=Assert.Single(provincial.Provinces);
        Assert.Equal(founder.CellId,province.Province);
        Assert.Equal(owner,province.Owner);
        Assert.Equal(sequentialCandidates.OrderBy(id=>id.Value).ToArray(),province.Residents.ToArray());
        Assert.Equal(new[]{idle.Id,founder.Id},province.EligibleCandidates.ToArray());
        Assert.Equal(1,province.Producing);
        Assert.Equal(1,province.Idle);
        Assert.Equal(0,province.Traveling);
        Assert.Equal(0,province.Military);
        Assert.Equal(selected,Assert.Single(province.Production).Item);
        Assert.Equal(1,Assert.Single(province.Production).Workers);
        var foreignProvince=Assert.Single(foreignProvincial.Provinces);
        Assert.Equal(foreignWorker.CellId,foreignProvince.Province);
        Assert.Equal(foreign,foreignProvince.Owner);
        Assert.Equal(new[]{foreignWorker.Id},foreignProvince.Residents.ToArray());
        Assert.Equal(sequentialOpening.State.Workers.Workers.Count,
            provincial.Provinces.Sum(p=>p.Residents.Count)+foreignProvincial.Provinces.Sum(p=>p.Residents.Count));
        Assert.Throws<InvalidOperationException>(()=>provincial.PrepareProvince(multiSession,sequentialPaths,
            province.Province,2,289,500L,BigInteger.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(()=>provincial.PrepareProvince(sequentialSession,sequentialPaths,
            province.Province,0,289,500L,BigInteger.Zero));
        var management=SuefProvincialManagement.Capture(sequentialSession,owner);
        var managementProvince=Assert.Single(management.Provinces);
        Assert.Equal(province.Province,managementProvince.Province);
        Assert.Equal(province.Residents.ToArray(),managementProvince.Workforce!.Residents.ToArray());
        Assert.Equal(2,managementProvince.Residents);
        Assert.Empty(managementProvince.Capital);
        Assert.Equal(sequentialOpening.Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled,
            management.Finance.OperatingResultScaled);
        Assert.Throws<InvalidOperationException>(()=>management.PrepareProvince(multiSession,sequentialPaths,
            province.Province,2,289,500L,BigInteger.Zero));
        var sequentialDraft=management.PrepareProvince(sequentialSession,sequentialPaths,
            province.Province,2,289,500L,BigInteger.Zero);
        var sequentialPlan=sequentialDraft.Plan;
        Assert.True(sequentialDraft.IsCurrent);
        Assert.Equal(owner,sequentialDraft.Owner);
        Assert.Throws<ArgumentException>(()=>multiSession.AdvanceWithTerritorialOccupationDraft(sequentialDraft,commands));
        Assert.Same(switchedActual.State,multiSession.Current);
        Assert.Equal(new[]{idle.Id,founder.Id},sequentialPlan.Steps.Select(p=>p.Ranking.Worker).ToArray());
        Assert.Equal(sequentialPlan.Steps[0].AfterScaled,sequentialPlan.Steps[1].BeforeScaled);
        Assert.Equal(sequentialPlan.Steps[^1].AfterScaled,sequentialPlan.Final.Result(owner));
        Assert.All(sequentialPlan.Steps,p=>Assert.True(p.AfterScaled>=p.BeforeScaled));
        Assert.Equal(289,sequentialPlan.QuoteBound);
        Assert.Equal(500L,sequentialPlan.BuyerCheckBound);
        Assert.InRange(sequentialPlan.QuoteCount,1,289);
        Assert.InRange(sequentialPlan.BuyerChecks,0L,500L);
        Assert.All(sequentialPlan.ProposedOrders,o=>Assert.Equal(owner,o.Owner));
        var sequentialRepeat=SuefMultiOwnerTerritorialBaseline.PlanOccupations(sequentialSession,sequentialPaths,
            owner,sequentialCandidates.Reverse().ToArray(),289,500L,BigInteger.Zero,reuseTechnicalQuotes:false,reuseMarkets:false);
        Assert.Equal(sequentialPlan.ProposedOrders.ToArray(),sequentialRepeat.ProposedOrders.ToArray());
        Assert.Equal(sequentialPlan.QuoteCount,sequentialRepeat.QuoteCount);
        Assert.Equal(sequentialPlan.BuyerChecks,sequentialRepeat.BuyerChecks);
        Assert.Equal(sequentialRepeat.QuoteCount,sequentialRepeat.TechnicalEvaluations);
        Assert.InRange(sequentialPlan.TechnicalEvaluations,1,sequentialRepeat.TechnicalEvaluations-1);
        Assert.Equal(sequentialRepeat.BuyerChecks,sequentialRepeat.ActualBuyerChecks);
        Assert.InRange(sequentialPlan.MarketEvaluations,1,sequentialRepeat.MarketEvaluations-1);
        Assert.InRange(sequentialPlan.ActualBuyerChecks,1L,sequentialRepeat.ActualBuyerChecks-1);
        for(int index=0;index<sequentialPlan.Steps.Count;index++)
        {
            var cached=sequentialPlan.Steps[index];
            var uncached=sequentialRepeat.Steps[index];
            Assert.Equal(uncached.BeforeScaled,cached.BeforeScaled);
            Assert.Equal(uncached.AfterScaled,cached.AfterScaled);
            Assert.Equal(uncached.Ranking.Alternatives.ToArray(),cached.Ranking.Alternatives.ToArray());
        }
        foreach(var (cached,uncached) in new[]{(sequentialPlan.Final.First,sequentialRepeat.Final.First),
            (sequentialPlan.Final.Second,sequentialRepeat.Final.Second)})
        {
            Assert.Equal(uncached.Inputs.SupplyLots.ToArray(),cached.Inputs.SupplyLots.ToArray());
            Assert.Equal(uncached.Inputs.DemandByCivilization.ToArray(),cached.Inputs.DemandByCivilization.ToArray());
            Assert.Equal(uncached.OperatingResultsScaled.ToArray(),cached.OperatingResultsScaled.ToArray());
            Assert.Equal(uncached.Nutrition.Intake.ToArray(),cached.Nutrition.Intake.ToArray());
            Assert.Equal(uncached.Nutrition.Records.ToArray(),cached.Nutrition.Records.ToArray());
            Assert.Equal(uncached.Goods.SelectMany(g=>g.Shipments).ToArray(),
                cached.Goods.SelectMany(g=>g.Shipments).ToArray());
            Assert.Equal(uncached.Goods.SelectMany(g=>g.Receipts).ToArray(),
                cached.Goods.SelectMany(g=>g.Receipts).ToArray());
            Assert.Equal(uncached.Goods.SelectMany(g=>g.Finances).ToArray(),
                cached.Goods.SelectMany(g=>g.Finances).ToArray());
        }
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.PlanOccupations(
            sequentialSession,sequentialPaths,owner,sequentialCandidates,288,500L,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.PlanOccupations(
            sequentialSession,sequentialPaths,owner,sequentialCandidates,289,499L,BigInteger.Zero));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.PlanOccupations(
            sequentialSession,sequentialPaths,owner,new[]{foreignWorker.Id},289,500L,BigInteger.Zero));
        Assert.Same(sequentialOpening.State,sequentialSession.Current);
        Assert.Same(sequentialOpening,sequentialSession.LatestAccepted);
        Assert.Equal(2,sequentialPlan.ProposedOrders.Count);
        // Strict detached planning still rejects insufficient work
        // without publishing, whereas the host turn entry defers it.
        Assert.Throws<InvalidOperationException>(()=>SuefTerritorialOccupationDraft.Prepare(
            sequentialSession,sequentialPaths,owner,sequentialCandidates,288,500L,BigInteger.Zero));
        Assert.Same(sequentialOpening.State,sequentialSession.Current);
        // Evaluate both civilizations against ONE provisional economy.
        // The first block is the independently calibrated own plan; the
        // second must see its effects even if the foreign worker stays.
        Assert.True(owner.Value<foreign.Value);
        var collectiveGroups=new[]{
            new SuefTerritorialCollectiveCandidates(foreign,new[]{foreignWorker.Id},BigInteger.Zero),
            new SuefTerritorialCollectiveCandidates(owner,sequentialCandidates,BigInteger.Zero)};
        var collectivePlan=SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            sequentialSession,sequentialPaths,collectiveGroups,428,740L);
        Assert.Equal(new[]{idle.Id,founder.Id,foreignWorker.Id},
            collectivePlan.Steps.Select(p=>p.Ranking.Worker).ToArray());
        Assert.Equal(428,collectivePlan.QuoteBound);
        Assert.Equal(740L,collectivePlan.BuyerCheckBound);
        Assert.InRange(collectivePlan.QuoteCount,1,428);
        Assert.InRange(collectivePlan.BuyerChecks,0L,740L);
        Assert.Equal(sequentialPlan.ProposedOrders.ToArray(),
            collectivePlan.ProposedOrders.Where(o=>o.Owner==owner).ToArray());
        Assert.Equal(sequentialPlan.Final.Result(foreign),collectivePlan.Steps[^1].BeforeScaled);
        Assert.Equal(collectivePlan.Final.Result(foreign),collectivePlan.Steps[^1].AfterScaled);
        Assert.All(collectivePlan.Steps,p=>Assert.True(p.AfterScaled>=p.BeforeScaled));
        Assert.Equal(collectivePlan.ProposedOrders.Count,collectivePlan.ProposedOrders.Select(o=>o.Worker).Distinct().Count());
        var collectiveRepeat=SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            sequentialSession,sequentialPaths,collectiveGroups.Reverse().ToArray(),428,740L,
            reuseTechnicalQuotes:false,reuseMarkets:false);
        Assert.Equal(collectivePlan.ProposedOrders.ToArray(),collectiveRepeat.ProposedOrders.ToArray());
        Assert.Equal(collectivePlan.Final.First.Inputs.SupplyLots.ToArray(),collectiveRepeat.Final.First.Inputs.SupplyLots.ToArray());
        Assert.Equal(collectivePlan.Final.Second.OperatingResultsScaled.ToArray(),
            collectiveRepeat.Final.Second.OperatingResultsScaled.ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            sequentialSession,sequentialPaths,collectiveGroups,427,740L));
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            sequentialSession,sequentialPaths,collectiveGroups,428,739L));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            sequentialSession,sequentialPaths,new[]{collectiveGroups[0],collectiveGroups[0]},428,740L));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            sequentialSession,sequentialPaths,new[]{collectiveGroups[0] with {Workers=new[]{founder.Id}}},428,740L));
        Assert.Same(sequentialOpening.State,sequentialSession.Current);
        var collectiveFork=new SuefConsecutiveEconomicSession(sequentialGenesis,multiConfig.Rules.Time,
            multiProvider,multiConfig.Rules.Settlement,multiConfig.Rules.Cycle);
        var collectiveRequest=new SuefTerritorialCollectiveAutomationRequest(new[]{
            new SuefTerritorialCollectiveAutomationOwner(foreign,1,BigInteger.Zero),
            new SuefTerritorialCollectiveAutomationOwner(owner,2,BigInteger.Zero)},
            2,2L,int.MaxValue,428,740L);
        Assert.Throws<ArgumentException>(()=>collectiveFork.AdvanceWithCollectiveTerritorialAutomation(
            collectiveRequest with {Owners=new[]{collectiveRequest.Owners[0],collectiveRequest.Owners[0]}},commands));
        Assert.Equal(0UL,collectiveFork.Current.Revision);
        var collectiveInitial=collectiveFork.AdvanceWithCollectiveTerritorialAutomation(
            collectiveRequest with {MaxQuotes=1,MaxBuyerChecks=1L},commands,occupationOrders:new[]{
                new SuefLocalOccupationOrder(owner,founder.Id,node,SuefLocalGrowthSurplus.Role(selected),selected)});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,collectiveInitial.Status);
        Assert.Null(collectiveInitial.Plan);
        Assert.Empty(collectiveInitial.SubmittedAutomaticOrders);
        Assert.All(collectiveInitial.Owners,o=>Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,o.Status));
        Assert.Equal(sequentialOpening.Hash,collectiveInitial.Publication.Hash);
        // Two enabled investment owners with no spending permission: review
        // scheduling must not change the existing occupation-only references.
        var investmentReviewOwners=new[]{foreign,owner}.Select(id=>
            new SuefProvincialInvestmentDiscoveryOwner(
                discoveryLimits with {Policy=new SuefProvincialInvestmentPolicy(id,
                    Array.Empty<SuefProvincialInvestmentPermission>(),0UL,0UL)},
                new[]{tollFunding},1,1,Array.Empty<ulong>(),0,0)).ToArray();
        var reviewOrder=new[]{foreign,owner}.OrderBy(id=>id.Value).ToArray();
        var occupationOnly=collectiveFork.AdvanceWithCollectiveInvestmentDiscovery(collectiveRequest,commands,
            investmentReviewOwners);
        Assert.Equal<CivilizationId?>(reviewOrder[0],collectiveFork.LastInvestmentReviewOwner);
        Assert.Equal(new[]{reviewOrder[1]},collectiveFork.PendingInvestmentReviewOwners.ToArray());
        Assert.Null(occupationOnly.InvestmentStatus);
        Assert.Null(occupationOnly.Submitted);
        var collectiveTurn=occupationOnly.Occupation;
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,collectiveTurn.Status);
        Assert.NotNull(collectiveTurn.Plan);
        Assert.Equal(collectivePlan.QuoteCount,collectiveTurn.Plan!.QuoteCount);
        Assert.Equal(collectivePlan.BuyerChecks,collectiveTurn.Plan.BuyerChecks);
        Assert.Equal(collectivePlan.ProposedOrders.ToArray(),collectiveTurn.SubmittedAutomaticOrders.ToArray());
        Assert.Equal(2,collectiveTurn.Owners.Count);
        Assert.All(collectiveTurn.Owners,o=>{
            Assert.Equal(SuefTerritorialAutomationStatus.Planned,o.Status);
            Assert.Equal(0,o.RemainingCandidates);
            Assert.True(o.Triggers.HasFlag(SuefTerritorialAutomationTrigger.FirstAcceptedClose));
        });
        var collectiveActual=collectiveTurn.Publication;
        Assert.Equal(collectivePlan.ProposedOrders.OrderBy(o=>o.Worker.Value).ToArray(),
            collectiveActual.Witness.OccupationOrders.OrderBy(o=>o.Worker.Value).ToArray());
        Assert.Equal(collectiveActual.Witness.Supply.ToArray(),collectivePlan.Final.First.Inputs.SupplyLots.ToArray());
        Assert.Equal(collectiveActual.Witness.Demand.ToArray(),collectivePlan.Final.First.Inputs.DemandByCivilization.ToArray());
        foreach(var collectiveFinance in collectiveActual.Sustainability!.Finances)
            Assert.Equal(collectiveFinance.OperatingResultScaled,
                collectivePlan.Final.First.OperatingResultsScaled[collectiveFinance.Owner]);
        var collectiveNutrition=collectiveActual.ReadNutrition(nutritionPolicy.SubsistenceMicroPerWholeGood,
            nutritionPolicy.BetaNumerator,nutritionPolicy.BetaDenominator);
        Assert.Equal(collectiveNutrition.Records.OrderBy(h=>h.Worker.Value).ToArray(),
            collectivePlan.Final.First.Nutrition.Records.OrderBy(h=>h.Worker.Value).ToArray());
        // Both owners are requested again. The last successfully planned
        // first owner was the founder's civilization, so the foreign
        // block must now lead, even with the same incoming roster.
        var rotatedPaths=collectiveFork.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var rotatedReference=SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(
            collectiveFork,rotatedPaths,collectiveGroups,428,740L,previousFirst:owner);
        Assert.Equal(new[]{foreignWorker.Id,founder.Id,idle.Id},
            rotatedReference.Steps.Select(p=>p.Ranking.Worker).ToArray());
        var rotatedRequest=collectiveRequest with {Owners=collectiveRequest.Owners
            .Select(o=>o with {PlanningInputsChanged=true}).ToArray()};
        var rotatedEconomicTurn=collectiveFork.AdvanceWithCollectiveInvestmentDiscovery(rotatedRequest,commands,
            investmentReviewOwners.Reverse().ToArray());
        Assert.Null(rotatedEconomicTurn.InvestmentStatus);
        Assert.Equal<CivilizationId?>(reviewOrder[1],collectiveFork.LastInvestmentReviewOwner);
        Assert.DoesNotContain(reviewOrder[1],collectiveFork.PendingInvestmentReviewOwners);
        var rotatedTurn=rotatedEconomicTurn.Occupation;
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,rotatedTurn.Status);
        Assert.NotNull(rotatedTurn.Plan);
        Assert.Equal(rotatedReference.Steps.Select(p=>p.Ranking.Worker).ToArray(),
            rotatedTurn.Plan!.Steps.Select(p=>p.Ranking.Worker).ToArray());
        Assert.Equal(rotatedReference.ProposedOrders.ToArray(),rotatedTurn.SubmittedAutomaticOrders.ToArray());
        Assert.Equal(rotatedReference.Final.First.Inputs.SupplyLots.ToArray(),rotatedTurn.Publication.Witness.Supply.ToArray());
        Assert.Equal(rotatedReference.Final.First.Inputs.DemandByCivilization.ToArray(),rotatedTurn.Publication.Witness.Demand.ToArray());
        foreach(var finance in rotatedTurn.Publication.Sustainability!.Finances)
            Assert.Equal(rotatedReference.Final.First.OperatingResultsScaled[finance.Owner],finance.OperatingResultScaled);
        Assert.Equal(collectiveActual.State.Revision+1UL,rotatedTurn.Publication.State.Revision);
        // Explicit opt-in province selection is authoritative for automation,
        // even though all civilizations remain in the economic forecast.
        var scopedRequest=collectiveRequest with {Owners=new[]{
            new SuefTerritorialCollectiveAutomationOwner(owner,2,BigInteger.Zero,EnabledProvinces:new[]{founder.CellId}),
            new SuefTerritorialCollectiveAutomationOwner(foreign,1,BigInteger.Zero,EnabledProvinces:Array.Empty<StrategicCellId>())}};
        Assert.Throws<ArgumentException>(()=>collectiveFork.AdvanceWithCollectiveTerritorialAutomation(
            scopedRequest with {Owners=new[]{scopedRequest.Owners[0] with {
                EnabledProvinces=new[]{founder.CellId,founder.CellId}}}},commands));
        Assert.Same(rotatedTurn.Publication.State,collectiveFork.Current);
        var scopedPaths=collectiveFork.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var scopedReference=SuefMultiOwnerTerritorialBaseline.PlanOccupations(
            collectiveFork,scopedPaths,owner,sequentialCandidates,428,740L,BigInteger.Zero);
        var scopedEconomicTurn=collectiveFork.AdvanceWithCollectiveInvestmentDiscovery(scopedRequest,commands,
            Array.Empty<SuefProvincialInvestmentDiscoveryOwner>());
        Assert.Empty(collectiveFork.PendingInvestmentReviewOwners);
        Assert.Equal<CivilizationId?>(reviewOrder[1],collectiveFork.LastInvestmentReviewOwner);
        var scopedTurn=scopedEconomicTurn.Occupation;
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,scopedTurn.Status);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,scopedTurn.Owners.Single(o=>o.Owner==foreign).Status);
        Assert.Equal(0,scopedTurn.Owners.Single(o=>o.Owner==foreign).RemainingCandidates);
        Assert.True(scopedTurn.Owners.Single(o=>o.Owner==owner).Triggers.HasFlag(
            SuefTerritorialAutomationTrigger.PlanningInputsChanged));
        Assert.Equal(scopedReference.Steps.Select(p=>p.Ranking.Worker).ToArray(),
            scopedTurn.Plan!.Steps.Select(p=>p.Ranking.Worker).ToArray());
        Assert.Equal(scopedReference.ProposedOrders.ToArray(),scopedTurn.SubmittedAutomaticOrders.ToArray());
        Assert.All(scopedTurn.SubmittedAutomaticOrders,o=>Assert.Equal(owner,o.Owner));
        Assert.Equal(scopedReference.Final.First.Inputs.SupplyLots.ToArray(),scopedTurn.Publication.Witness.Supply.ToArray());
        Assert.Equal(scopedReference.Final.First.Inputs.DemandByCivilization.ToArray(),scopedTurn.Publication.Witness.Demand.ToArray());
        foreach(var finance in scopedTurn.Publication.Sustainability!.Finances)
            Assert.Equal(scopedReference.Final.First.OperatingResultsScaled[finance.Owner],finance.OperatingResultScaled);
        Assert.Equal(rotatedTurn.Publication.State.Revision+1UL,scopedTurn.Publication.State.Revision);
        Assert.Same(sequentialOpening.State,sequentialSession.Current);
        var sequentialTurn=sequentialSession.AdvanceWithTerritorialAutomation(automationRequest,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,sequentialTurn.Status);
        Assert.Equal(0,sequentialTurn.RemainingCandidates);
        Assert.True(sequentialTurn.Triggers.HasFlag(SuefTerritorialAutomationTrigger.FirstAcceptedClose));
        Assert.True(sequentialTurn.Triggers.HasFlag(SuefTerritorialAutomationTrigger.IdleResident));
        Assert.NotNull(sequentialTurn.Plan);
        Assert.Equal(sequentialPlan.QuoteCount,sequentialTurn.Plan!.QuoteCount);
        Assert.Equal(sequentialPlan.ProposedOrders.ToArray(),sequentialTurn.SubmittedAutomaticOrders.ToArray());
        var sequentialActual=sequentialTurn.Publication;
        Assert.Equal(sequentialPlan.ProposedOrders.OrderBy(o=>o.Worker.Value).ToArray(),
            sequentialActual.Witness.OccupationOrders.OrderBy(o=>o.Worker.Value).ToArray());
        Assert.False(sequentialDraft.IsCurrent);
        Assert.False(provincial.IsCurrent);
        Assert.False(management.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>management.PrepareProvince(sequentialSession,sequentialPaths,
            province.Province,2,289,500L,BigInteger.Zero));
        var refreshedManagement=SuefProvincialManagement.Capture(sequentialSession,owner);
        Assert.True(refreshedManagement.IsCurrent);
        Assert.Equal(2,Assert.Single(refreshedManagement.Provinces).Workforce!.Producing);
        Assert.Equal(0,Assert.Single(refreshedManagement.Provinces).Workforce!.Idle);
        Assert.Throws<InvalidOperationException>(()=>provincial.PrepareProvince(sequentialSession,sequentialPaths,
            province.Province,2,289,500L,BigInteger.Zero));
        var provincialAfter=SuefProvincialWorkforce.Capture(sequentialSession,owner);
        var afterProvince=Assert.Single(provincialAfter.Provinces);
        Assert.Equal(2,afterProvince.Producing);
        Assert.Equal(0,afterProvince.Idle);
        Assert.Equal(2,afterProvince.Production.Sum(p=>p.Workers));
        Assert.Throws<InvalidOperationException>(()=>sequentialSession.AdvanceWithTerritorialOccupationDraft(sequentialDraft,commands));
        Assert.Same(sequentialActual.State,sequentialSession.Current);
        Assert.Equal(sequentialActual.Witness.Supply.ToArray(),sequentialPlan.Final.First.Inputs.SupplyLots.ToArray());
        Assert.Equal(sequentialActual.Witness.Demand.ToArray(),sequentialPlan.Final.First.Inputs.DemandByCivilization.ToArray());
        foreach(var sequentialFinance in sequentialActual.Sustainability!.Finances)
            Assert.Equal(sequentialFinance.OperatingResultScaled,
                sequentialPlan.Final.First.OperatingResultsScaled[sequentialFinance.Owner]);
        Assert.Equal(foreignWorker.Commodity,sequentialActual.State.Workers.Workers.Single(w=>w.Id==foreignWorker.Id).Commodity);
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.PlanOccupations(
            sequentialSession,sequentialPaths,owner,sequentialCandidates,289,500L,BigInteger.Zero));
        _output.WriteLine($"TPD6C quotes={multiBaseline.QuoteCount} checks={multiBaseline.BuyerChecks} bound={multiBaseline.BuyerCheckBound} owners={multiBaseline.OperatingResultsScaled.Count} sales={multiActual.Witness.Lines.Count} exact_native_inputs_receipts_finance=true");
        _output.WriteLine($"TPD6B owners=2 origins={multiPaths.Origins.Count} pairs={multiPaths.PairCount} searches={multiPaths.OriginSearches} admitted_rates={multiRates.Count} native_remote_sales={multiActual.Witness.Lines.Count(l=>l.SourceTile!=l.BuyerTile)}");
        _output.WriteLine($"TPD5C markets={threePaths.Nodes.Count} arms={three.Options.Count} quotes={three.QuoteCount} checks={three.BuyerChecks} bound={three.BuyerCheckBound} forecast_first_result={firstForecast.OperatingResultScaled} actual_first_result={threeFinance.ObservedOperatingResultScaled!.Value} max_h_error={hError} native_supply_demand_exact=true tpd5k_parents={growthForecast.ParentCount} cohorts={growthForecast.Cohorts.Count} nodes=2 founder_parents=2 supplier_parents=1 quotes={growthForecast.QuoteCount} checks={growthForecast.BuyerChecks} expected_incremental={growthForecast.ExpectedIncrementalScaled} realized_node={actualBirthNode.FineStrategicCellId.Value} predicted_h={chosenCohort.InheritedH} actual_h={actualBirthH} conditional_incremental={chosenCohort.IncrementalScaled} realized_incremental={actualGrowthIncrement} conditional_error={BigInteger.Abs(chosenCohort.IncrementalScaled-actualGrowthIncrement)} tpd6d_international_sales={allInternational.Length} foreign_food_micro={foreignFoodMicro} foreign_fed_h={multiH} multi_owner_quotes={multiBaseline.QuoteCount} multi_owner_checks={multiBaseline.BuyerChecks} multi_owner_exact=true tpd6e_diets={forecastNutrition.Records.Count} nutrition_rows={forecastNutrition.Intake.Count} forecast_imported_h={forecastNutrition.Records.Single(h=>h.Worker==founder.Id).EfficiencyMicro} native_nutrition_exact=true tpd6g_paid_routes={paidTariffs.Count} paid_total_scaled={paidTotal} paid_finance_exact=true tpd6h_quotes={multiHorizon.QuoteCount} horizon_checks={multiHorizon.BuyerChecks} horizon_bound={multiHorizon.BuyerCheckBound} second_supply_exact=true horizon_finance_abs_error={secondMultiError} tpd6i_quotes={occupationComparison.QuoteCount} occupation_checks={occupationComparison.BuyerChecks} occupation_gain={occupationComparison.GainScaled} own_zero_h={occupationComparison.IntroducesOwnZeroH} occupation_first_exact=true tpd6j_catalog={occupationRank.Alternatives.Count} viable={occupationRank.Alternatives.Count(o=>o.Viable)} rank_quotes={occupationRank.QuoteCount} rank_quote_bound={occupationRank.QuoteBound} rank_checks={occupationRank.BuyerChecks} rank_check_bound={occupationRank.BuyerCheckBound} rank_selected={occupationRank.Candidate!.Commodity.Value} rank_gain={occupationRank.GainScaled} tpd6k_steps={sequentialPlan.Steps.Count} sequential_orders={sequentialPlan.ProposedOrders.Count} sequential_quotes={sequentialPlan.QuoteCount} sequential_checks={sequentialPlan.BuyerChecks} sequential_gain={sequentialPlan.Final.Result(owner)-sequentialPlan.Steps[0].BeforeScaled} sequential_first_exact=true tpd6l_rank_technical={occupationRank.TechnicalEvaluations} rank_uncached={retainedRank.TechnicalEvaluations} plan_technical={sequentialPlan.TechnicalEvaluations} plan_uncached={sequentialRepeat.TechnicalEvaluations} cache_parity=true tpd6m_rank_markets={occupationRank.MarketEvaluations} rank_markets_uncached={retainedRank.MarketEvaluations} rank_actual_checks={occupationRank.ActualBuyerChecks} plan_markets={sequentialPlan.MarketEvaluations} plan_markets_uncached={sequentialRepeat.MarketEvaluations} plan_actual_checks={sequentialPlan.ActualBuyerChecks} market_cache_parity=true tpd6n_submitted={sequentialTurn.SubmittedAutomaticOrders.Count} explicit_deferred={deferredOccupationTurn.DeferredForExplicitOrders} draft_stale_rejected=true tpd6o_status={sequentialTurn.Status} automation_orders={sequentialTurn.SubmittedAutomaticOrders.Count} automation_explicit={initialAutomation.Status} automation_triggers={(int)sequentialTurn.Triggers} tpd6p_budget_deferrals=3 endpoint_limit={endpointDeferral.BudgetLimit} occupation_limit={occupationDeferral.BudgetLimit} graph_limit={graphDeferral.BudgetLimit} ordinary_parity=true tpd6q_retry_pending={occupationDeferral.RemainingCandidates} retry_trigger={(int)occupationDeferral.Triggers} completed_remaining={sequentialTurn.RemainingCandidates} tpd6r_owners=2 collective_steps={collectivePlan.Steps.Count} collective_orders={collectivePlan.ProposedOrders.Count} foreign_orders={collectivePlan.ProposedOrders.Count(o=>o.Owner==foreign)} collective_quotes={collectivePlan.QuoteCount} collective_checks={collectivePlan.BuyerChecks} collective_native_exact=true tpd6s_status={collectiveTurn.Status} collective_submitted={collectiveTurn.SubmittedAutomaticOrders.Count} collective_deferred_owners={graphDeferral.Owners.Count} collective_explicit={collectiveInitial.Status} tpd6t_first={collectiveTurn.Plan!.Steps[0].Ranking.Owner.Value} rotated_first={rotatedTurn.Plan!.Steps[0].Ranking.Owner.Value} rotated_orders={rotatedTurn.SubmittedAutomaticOrders.Count} rotated_native_exact=true pm1a_provinces={provincial.Provinces.Count+foreignProvincial.Provinces.Count} provincial_workers={province.Residents.Count} provincial_idle_before={province.Idle} provincial_idle_after={afterProvince.Idle} provincial_orders={sequentialDraft.Plan.ProposedOrders.Count} provincial_scope_exact=true pm1b_market_rows={provincialTrade.Markets.Count} provincial_trade_links={provincialTrade.Trade.Count} provincial_foreign_food={provincialImportedFood} provincial_tolls_unallocated={provincialPaid.Owners.Aggregate(BigInteger.Zero,(sum,o)=>sum+o.UnallocatedTollIncomeScaled)} provincial_finance_exact=true pm1c_capital_shares={provincialCapital.Shares.Count} capital_commissioned_twice_micro={totalProvincialCapital.CommissionedTwiceMicro} capital_surviving_twice_micro={totalProvincialCapital.SurvivingTwiceMicro} capital_unresolved_shares={provincialCapital.Shares.Count(s=>!s.Province.HasValue)} capital_exact=true pm1d_management_rows={paidManagement.Provinces.Count+otherManagement.Provinces.Count} management_residents={managementProvince.Residents} management_orders={sequentialDraft.Plan.ProposedOrders.Count} management_exact=true pm1e_scope_steps={scopedTurn.Plan!.Steps.Count} scope_disabled={scopedTurn.Owners.Single(o=>o.Owner==foreign).Status} scope_orders={scopedTurn.SubmittedAutomaticOrders.Count} scope_native_exact=true pm1f_investment_money={investmentDraft.Spend.Single().TotalMoneyMicro} investment_stale={!investmentDraft.IsCurrent} investment_native_exact=true pm1g_native_closes={productiveReturn.NativeCloses} productive_required_work={productiveReturn.RequiredWorkMicro} productive_activated={productiveReturn.Activated} productive_delta_operating={productiveReturn.IncrementalOperatingResultScaled} productive_delta_cash={productiveReturn.IncrementalCashScaled} productive_payback={productiveReturn.PaybackClose?.ToString()??"none"} productive_source_unchanged=true pm1h_quotes={productiveForecast.QuoteCount} forecast_checks={productiveForecast.BuyerChecks} forecast_delta_cash={productiveForecast.IncrementalCashScaled} forecast_abs_error={productiveForecastError} forecast_inputs_exact=true pm1i_candidates={investmentRanking.Alternatives.Count} investment_rank_quotes={investmentRanking.QuoteCount} investment_independent_quotes={productiveForecast.QuoteCount+smallerForecast.QuoteCount} investment_rank_checks={investmentRanking.BuyerChecks} investment_best_cash={investmentRanking.Alternatives[0].IncrementalCashScaled} investment_selected={investmentRanking.Selected is not null} investment_rank_exact=true pm1j_sites={discovery.EligibleSites} discovery_previews={discovery.ReservationPreviews} discovery_candidates={discovery.Candidates.Count} discovery_rank_quotes={discoveredRanking.QuoteCount} discovery_selected={discoveredRanking.Selected is not null} discovery_source_unchanged=true pm1k_native_closes={logisticsReturn.NativeCloses} logistics_required_work={logisticsReturn.RequiredWorkMicro} logistics_activated={logisticsReturn.Activated} logistics_delta_operating={logisticsReturn.IncrementalOperatingResultScaled} logistics_delta_cash={logisticsReturn.IncrementalCashScaled} logistics_freight_before={logisticsReturn.Stay[1].OwnPhysicalFreightScaled} logistics_freight_invested={logisticsReturn.Invested[1].OwnPhysicalFreightScaled} logistics_payback={logisticsReturn.PaybackClose?.ToString()??"none"} logistics_source_unchanged=true pm1l_quotes={logisticsForecast.QuoteCount} logistics_forecast_checks={logisticsForecast.BuyerChecks} logistics_graph_locations={logisticsForecast.ConditionalPaths.GraphLocations} logistics_forecast_delta_cash={logisticsForecast.IncrementalCashScaled} logistics_forecast_abs_error={logisticsForecastError} logistics_forecast_inputs_exact=true pm1m_road_sites={roadDiscovery.EligibleSites} road_candidates={roadDiscovery.Candidates.Count} road_reservation_previews={roadDiscovery.ReservationPreviews} road_discovery_native_exact=true pm1n_road_rank_quotes={roadRanking.QuoteCount} road_rank_independent_quotes={logisticsForecast.QuoteCount+smallerRoadForecast.QuoteCount} road_rank_checks={roadRanking.BuyerChecks} road_rank_captures={roadRanking.ConditionalCaptures} road_rank_pairs={roadRanking.ConditionalPairs} road_rank_graph_locations={roadRanking.ConditionalGraphLocations} road_rank_best_cash={roadRanking.Alternatives[0].IncrementalCashScaled} road_rank_selected={roadRanking.Selected is not null} road_rank_exact=true pm1o_joint_candidates={jointRanking.Alternatives.Count} joint_quotes={jointRanking.QuoteCount} joint_separate_quotes={investmentRanking.QuoteCount+roadRanking.QuoteCount} joint_checks={jointRanking.BuyerChecks} joint_captures={jointRanking.ConditionalCaptures} joint_best_cash={jointRanking.Alternatives[0].IncrementalCashScaled} joint_selected={jointRanking.Selected is not null} joint_rank_exact=true pm1p_cash_status={cashReceipt.Status} investment_manual_status={manualReceipt.Status} investment_policy_rechecked=true investment_stale_rejected=true investment_cash_native_exact=true pm1q_positive_status={profitableReceipt.Status} positive_revoked_status={deniedReceipt.Status} positive_forecast_cash={profitableForecast.IncrementalCashScaled} positive_native_cash={profitableActualCash} positive_error={profitableError} positive_inputs_exact=true pm1r_turns={profitableHorizon.Turns.Count} horizon_quotes={profitableHorizon.QuoteCount} horizon_cash={profitableHorizon.IncrementalCashScaled} horizon_payback={profitableHorizon.PaybackTurn?.ToString()??"none"} horizon_native_exact=true road_horizon_cash={extendedRoadHorizon.IncrementalCashScaled} road_horizon_payback={extendedRoadHorizon.PaybackTurn?.ToString()??"none"} pm1s_native_closes={productiveNativeFour.NativeCloses+roadNativeFour.NativeCloses} normal_productive_forecast={extendedProductiveHorizon.IncrementalCashScaled} normal_productive_native={productiveNativeFour.IncrementalCashScaled} normal_productive_error={longProductiveError} normal_road_forecast={extendedRoadHorizon.IncrementalCashScaled} normal_road_native={roadNativeFour.IncrementalCashScaled} normal_road_error={longRoadError} normal_supply_max_error_ppm={maxSupplyErrorPpm} normal_demand_exact=true normal_payback_exact=true pm1t_rank_horizon={longRanking.HorizonTurns} long_rank_quotes={longRanking.QuoteCount} long_rank_independent_quotes={extendedProductiveHorizon.QuoteCount+extendedRoadHorizon.QuoteCount} long_rank_exact=true long_rank_selected={longRanking.Selected is not null} positive_long_rank_horizon={longAtMargin.HorizonTurns} positive_long_rank_margin_pass={longAtMargin.Selected is not null} positive_short_rank_margin_pass={shortAtMargin.Selected is not null} pm1u_investment={profitableCoordinated.InvestmentStatus} occupation_deferred_for_investment={profitableCoordinated.Occupation.Status} revoked_occupation={deniedCoordinated.Occupation.Status} coordinated_manual={manualCoordinated.InvestmentStatus} coordinated_occupation_only={occupationOnly.Occupation.Status} coordinated_native_exact=true");
        Assert.Same(opening,genesis.Current);
        Assert.Equal(0UL,opening.Revision);
    }
    [Fact]
    public void ProvincialAutomationScopeIsExplicitImmutableAndOrderIndependent()
    {
        var a=new StrategicCellId(1UL);
        var b=new StrategicCellId(2UL);
        var c=new StrategicCellId(3UL);
        bool Known(StrategicCellId id)=>id==a || id==b || id==c;
        var input=new[]{b,a};
        var scope=SuefTerritorialProvinceScope.Capture(input,Known);
        input[0]=c;
        Assert.True(scope.Includes(a));
        Assert.True(scope.Includes(b));
        Assert.False(scope.Includes(c));
        Assert.True(scope.Matches(SuefTerritorialProvinceScope.Capture(new[]{a,b},Known)));
        Assert.False(scope.Matches(SuefTerritorialProvinceScope.All));
        var manual=SuefTerritorialProvinceScope.Capture(Array.Empty<StrategicCellId>(),Known);
        Assert.True(manual.Disabled);
        Assert.False(manual.Includes(a));
        Assert.False(manual.Matches(SuefTerritorialProvinceScope.All));
        Assert.True(SuefTerritorialProvinceScope.All.Includes(c));
        Assert.Throws<ArgumentException>(()=>SuefTerritorialProvinceScope.Capture(new[]{a,a},Known));
        Assert.Throws<ArgumentException>(()=>SuefTerritorialProvinceScope.Capture(new[]{new StrategicCellId(4UL)},Known));
    }

    [Fact]
    public void ProvincialCapitalSharesKeepOddMicroUnitsAndPendingStockSeparate()
    {
        var half=SuefProvincialCapitalAmounts.Share(11UL,7UL,3UL,1);
        var full=SuefProvincialCapitalAmounts.Share(11UL,7UL,3UL,2);
        Assert.Equal(new BigInteger(11),half.CommissionedTwiceMicro);
        Assert.Equal(new BigInteger(7),half.SurvivingTwiceMicro);
        Assert.Equal(new BigInteger(4),half.LostTwiceMicro);
        Assert.Equal(new BigInteger(3),half.PendingTwiceMicro);
        Assert.Equal(full,SuefProvincialCapitalAmounts.Sum(new[]{half,half}));
        Assert.Throws<ArgumentException>(()=>SuefProvincialCapitalAmounts.Share(1UL,2UL,0UL,2));
        Assert.Throws<ArgumentException>(()=>SuefProvincialCapitalAmounts.Share(1UL,1UL,0UL,3));
    }

    [Fact]
    public void CollectiveOwnerPriorityRotatesAcrossRosterChanges()
    {
        var a=new CivilizationId(1U);
        var b=new CivilizationId(2U);
        var c=new CivilizationId(3U);
        var roster=new[]{c,a,b};
        Assert.Equal(new[]{a,b,c},SuefTerritorialOwnerRotation.Order(roster,null));
        Assert.Equal(new[]{b,c,a},SuefTerritorialOwnerRotation.Order(roster,a));
        Assert.Equal(new[]{c,a,b},SuefTerritorialOwnerRotation.Order(roster,b));
        Assert.Equal(new[]{a,b,c},SuefTerritorialOwnerRotation.Order(roster,c));
        Assert.Equal(new[]{c,a},SuefTerritorialOwnerRotation.Order(new[]{a,c},b));
        Assert.Equal(new[]{b},SuefTerritorialOwnerRotation.Order(new[]{b},b));
        Assert.Throws<ArgumentException>(()=>SuefTerritorialOwnerRotation.Order(new[]{a,a},null));
        Assert.Throws<ArgumentException>(()=>SuefTerritorialOwnerRotation.Order(Array.Empty<CivilizationId>(),null));
    }

    [Fact]
    public void AutomationSweepDrainsIdleFirstWithoutStarvingLaterWorkers()
    {
        var a=new PhysicalWorkerId(1UL);
        var b=new PhysicalWorkerId(2UL);
        var c=new PhysicalWorkerId(3UL);
        var d=new PhysicalWorkerId(4UL);
        var eligible=new[]{(Worker:a,Idle:false),(Worker:b,Idle:true),(Worker:c,Idle:false)};
        var first=SuefTerritorialAutomationSweep.Empty.Select(eligible,1,SuefTerritorialAutomationTrigger.IdleResident);
        Assert.Equal(new[]{b},first.Candidates);
        Assert.Equal(3,first.Sweep.RemainingCount);
        var retry=first.Sweep.Select(eligible,1,SuefTerritorialAutomationTrigger.None);
        Assert.Equal(first.Candidates,retry.Candidates);
        Assert.Equal(SuefTerritorialAutomationTrigger.PendingSweep,retry.Triggers);
        Assert.Throws<InvalidOperationException>(()=>retry.Sweep.Complete(new[]{a}));
        var afterIdle=retry.Sweep.Complete(retry.Candidates);
        Assert.Equal(2,afterIdle.RemainingCount);
        // The idle worker is still idle; a new worker and economic event
        // must not restart the current finite sweep ahead of its tail.
        var expanded=eligible.Append((Worker:d,Idle:true)).ToArray();
        var second=afterIdle.Select(expanded,1,SuefTerritorialAutomationTrigger.IdleResident|
            SuefTerritorialAutomationTrigger.WorkforceChanged);
        Assert.Equal(new[]{a},second.Candidates);
        var third=second.Sweep.Complete(second.Candidates).Select(expanded,1,SuefTerritorialAutomationTrigger.None);
        Assert.Equal(new[]{c},third.Candidates);
        var drained=third.Sweep.Complete(third.Candidates);
        Assert.Equal(0,drained.RemainingCount);
        var next=drained.Select(expanded,2,SuefTerritorialAutomationTrigger.None);
        Assert.Equal(new[]{b,d},next.Candidates);
        Assert.True(next.Triggers.HasFlag(SuefTerritorialAutomationTrigger.PendingSweep));
        var tail=next.Sweep.Complete(next.Candidates).Select(expanded,2,SuefTerritorialAutomationTrigger.None);
        Assert.Equal(new[]{a,c},tail.Candidates);
        var quiet=tail.Sweep.Complete(tail.Candidates).Select(expanded,2,SuefTerritorialAutomationTrigger.None);
        Assert.Empty(quiet.Candidates);
        Assert.Equal(SuefTerritorialAutomationTrigger.None,quiet.Triggers);
        var interrupted=afterIdle.RequestRefresh().Select(new[]{(Worker:c,Idle:false)},1,
            SuefTerritorialAutomationTrigger.None);
        Assert.Equal(new[]{c},interrupted.Candidates);
        Assert.Equal(1,interrupted.Sweep.RemainingCount);
        // Selecting and completing a new value must not mutate an older
        // pending schedule, including a diagnostic fork's shared value.
        Assert.Equal(3,first.Sweep.RemainingCount);
        Assert.Equal(2,afterIdle.RemainingCount);
    }

    [Fact]
    public void FrozenFinancialScenarioKeepsUnknownPriceAndSeparatesCosts()
    {
        var item=new CommodityId(3U);
        BigInteger basis=FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        var observation=new SuefTerritorialFinancialObservation(item,100UL,40UL,20UL,2UL,
            180*basis,30*basis,6*basis);
        var full=SuefTerritorialFinancialPreview.Project(observation,100UL,200UL,10_000U);
        Assert.Equal(80UL,full.LocalSoldMicro);
        Assert.Equal(120UL,full.OutsideSoldMicro);
        Assert.Equal(100UL,full.ReceivedMicro);
        Assert.Equal((BigInteger?)520*basis,full.GrossScaled);
        Assert.Equal(60*basis,full.FreightScaled);
        Assert.Equal(12*basis,full.TollsScaled);
        Assert.Equal((BigInteger?)200*basis,full.MaintenanceScaled);
        Assert.Equal((BigInteger?)248*basis,full.OperatingContributionScaled);
        var interrupted=SuefTerritorialFinancialPreview.Project(observation,100UL,200UL,0U);
        Assert.Equal(80UL,interrupted.ReceivedMicro);
        Assert.Equal((BigInteger?)288*basis,interrupted.OperatingContributionScaled);
        var unknown=new SuefTerritorialFinancialObservation(item,0UL,0UL,0UL,null,0,0,0);
        var newOutput=SuefTerritorialFinancialPreview.Project(unknown,100UL,10UL,10_000U);
        Assert.True(newOutput.UnobservedLocalRetention);
        Assert.Null(newOutput.GrossScaled);
        Assert.Null(newOutput.MaintenanceScaled);
        Assert.Null(newOutput.OperatingContributionScaled);
        Assert.Null(new SuefTerritorialFinancialCase(new[]{full,newOutput}).OperatingContributionScaled);
        Assert.Equal((BigInteger?)BigInteger.Zero,
            SuefTerritorialFinancialPreview.Project(unknown,100UL,0UL,10_000U).OperatingContributionScaled);
    }

    [Fact]
    public void JointEvidenceDistinguishesDominanceTradeoffAndMissingPrice()
    {
        var a=new PhysicalWorkerId(1UL);
        var b=new PhysicalWorkerId(2UL);
        var item=new CommodityId(3U);
        SuefTerritorialDecisionCase Case(BigInteger? money,long h1,long h2,bool unknown=false)=>
            new(money,new[]{new SuefLocalGrowthDiet(a,h1),new SuefLocalGrowthDiet(b,h2)},unknown);
        var normal=Case(100,1_000_000,1_000_000);
        var stress=Case(50,500_000,500_000);
        SuefTerritorialDecisionOption Compare(SuefTerritorialDecisionCase n,SuefTerritorialDecisionCase s)=>
            SuefTerritorialDecisionPreview.Read(item,normal,stress,n,s);
        Assert.Equal(SuefTerritorialDecisionStatus.NoImprovement,Compare(normal,stress).Status);
        Assert.Equal(SuefTerritorialDecisionStatus.ConditionalDominance,
            Compare(Case(110,1_000_000,1_000_000),stress).Status);
        Assert.Equal(SuefTerritorialDecisionStatus.Tradeoff,
            Compare(Case(110,999_999,1_000_001),stress).Status);
        Assert.Equal(SuefTerritorialDecisionStatus.Tradeoff,
            Compare(Case(110,1_000_000,1_000_000),Case(49,500_000,500_000)).Status);
        Assert.Equal(SuefTerritorialDecisionStatus.NoImprovement,
            Compare(Case(99,999_999,1_000_000),stress).Status);
        Assert.Equal(SuefTerritorialDecisionStatus.ConditionalDominance,
            Compare(Case(100,1_000_001,1_000_000),stress).Status);
        Assert.Equal(SuefTerritorialDecisionStatus.Unavailable,
            Compare(Case(null,2_000_000,2_000_000,true),stress).Status);
        Assert.Throws<ArgumentException>(()=>Compare(normal,new(50,
            new[]{new SuefLocalGrowthDiet(a,500_000)},false)));
    }

    [Fact]
    public void CollectiveSelectionRequiresStrictGainAndNoNewZeroH()
    {
        var a=new PhysicalWorkerId(1UL);
        var b=new PhysicalWorkerId(2UL);
        var crop=new CommodityId(3U);
        var other=new CommodityId(4U);
        var risky=new CommodityId(5U);
        SuefTerritorialBilateralClose Close(long money,long h1,long h2)=>
            new(Array.Empty<SuefTwoNodeCommodityEstimate>(),
                new[]{new SuefLocalGrowthDiet(a,h1),new SuefLocalGrowthDiet(b,h2)},money,0);
        var incumbent=new SuefTerritorialBilateralOption(null,Close(10,100,0),Close(10,100,50));
        var first=new SuefTerritorialBilateralOption(crop,Close(20,90,0),Close(20,90,40));
        var tie=new SuefTerritorialBilateralOption(other,Close(20,90,1),Close(20,90,50));
        var loss=new SuefTerritorialBilateralOption(risky,Close(100,100,0),Close(100,100,0));
        var reading=new SuefTerritorialBilateralReading(1UL,0UL,new[]{incumbent,tie,first,loss},10,100L,5L);
        var selected=SuefTerritorialSelectionPreview.Select(reading,0);
        Assert.Equal(SuefTerritorialSelectionStatus.ConditionalSwitch,selected.Status);
        Assert.Equal(crop,selected.Candidate!.Value);
        Assert.Equal(new BigInteger(20),selected.GainScaled);
        Assert.True(selected.Alternatives.Single(o=>o.Item==risky).IntroducesZeroH);
        Assert.False(selected.Alternatives.Single(o=>o.Item==crop).IntroducesZeroH);
        var retained=SuefTerritorialSelectionPreview.Select(reading,20);
        Assert.Equal(SuefTerritorialSelectionStatus.Retain,retained.Status);
        Assert.Null(retained.Candidate);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefTerritorialSelectionPreview.Select(reading,-1));
        var bad=first with {Second=first.Second with {Diets=new[]{new SuefLocalGrowthDiet(a,100)}}};
        Assert.Throws<ArgumentException>(()=>SuefTerritorialSelectionPreview.Select(reading with {Options=new[]{incumbent,bad}},0));
        var equal=first with {First=incumbent.First,Second=incumbent.Second};
        Assert.Equal(SuefTerritorialSelectionStatus.Retain,
            SuefTerritorialSelectionPreview.Select(reading with {Options=new[]{incumbent,equal}},0).Status);
    }

}
