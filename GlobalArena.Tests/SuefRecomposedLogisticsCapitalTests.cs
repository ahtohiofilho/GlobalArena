using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedLogisticsCapitalTests
{
    [Fact]
    public void VerifiedEdgeConstructionFeedsMarketAndActualSurvivingCapital()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true);
        var empty=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        var fork=first.Fork();
        var worker=first.State.Workers.Workers.Where(w=>fork.KnownLand(w.Owner).Crossings.Any(c=>
            c.A==w.TacticalTileId||c.B==w.TacticalTileId)).OrderByDescending(w=>first.State.Treasury.Get(w.Owner).CashScaled).First();
        var owner=worker.Owner;
        var crossing=fork.KnownLand(owner).Crossings.First(c=>c.A==worker.TacticalTileId||c.B==worker.TacticalTileId);
        var edge=crossing.Edge;var key=new SuefCapitalAssetKey(owner,null,edge,null);
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        ulong funded=checked((ulong)BigInteger.Min(rate/2UL,first.State.Treasury.Get(owner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        Assert.True(funded>0UL);
        var order=new SuefEdgeFundingOrder(owner,edge,funded);
        VerifyLogisticsFinalist(first,order,worker.Id);
        var pending=first.Advance(empty,edgeFunding:new[]{order});
        var project=Assert.Single(pending.State.Constructions.Projects);
        Assert.False(project.IsActivated);Assert.Empty(pending.Close.Physical.InstalledDemand!.Contributions);
        Assert.Equal(funded,project.FundedMoneyMicro);
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,edge.FineStrategicEdgeId.Value);
        // The checkpoint intentionally drops unused resources with no
        // nonzero memory. Inspect the actual market's full closing quotes,
        // not the sparse continuation checkpoint.
        FoundationLogisticsResourceProfile Profile(SuefRecomposedFirstPublication p)
            =>Assert.Single(p.Close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource).Profile;
        Assert.Equal(0UL,Profile(pending).ActivatedCapitalMoneyMicro);
        var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
        var built=pending.Advance(empty,edgeConstruction:new[]{assignment});
        var replay=pending.Advance(empty,edgeConstruction:new[]{assignment});
        Assert.Equal(built.Hash,replay.Hash);
        // The same pending native project is resumable without charging
        // another investment or guessing a project ID in the UI.
        var resumePlayer=new SuefRecomposedPlayerSession(new SuefRecomposedCivilianHost(pending,owner,
            new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4)));
        var resume=Assert.Single(resumePlayer.ConstructionChoices(worker.Id),x=>x.Edge==edge&&x.ProjectId==project.Id);
        Assert.Equal(project.RequiredWorkMicro,resume.RemainingWorkMicro);
        Assert.Throws<ArgumentException>(()=>resumePlayer.ValidateConstruction(pending.Hash,new(resume,1UL)));
        var resumed=resumePlayer.SubmitConstruction(pending.Hash,new(resume,0UL));
        Assert.Equal(built.Hash,resumed.OpeningHash);
        Assert.True(Assert.Single(resumed.Snapshot.OwnGroundProjects).IsActivated);

        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        var slice=Assert.Single(built.Close.Physical.Timeline,s=>s.ProjectId==project.Id);
        Assert.Equal(worker.Id,slice.Worker);
        Assert.Equal(PhysicalWorkerActivity.Other,slice.Activity);
        Assert.Equal((uint)project.RequiredWorkMicro,slice.DurationMicro);
        Assert.Equal(funded,Profile(built).ActivatedCapitalMoneyMicro);
        Assert.Equal(funded,built.State.SuefCapitalTracking!.Read(key,funded).SurvivingMoneyMicro);
        Assert.Empty(built.Close.Physical.InstalledDemand!.Contributions);
        var operated=built.Advance(empty);
        var installed=operated.Close.Physical.InstalledDemand!;
        Assert.Contains(installed.Contributions,r=>r.Edge==edge&&r.Node==crossing.A&&r.DemandMicro>0UL);
        Assert.Contains(installed.Contributions,r=>r.Edge==edge&&r.Node==crossing.B&&r.DemandMicro>0UL);
        var stock=operated.State.SuefCapitalTracking!.Read(key,funded);
        Assert.Equal(funded,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
        var next=operated.Advance(empty);
        Assert.Equal(stock.SurvivingMoneyMicro,Profile(next).ActivatedCapitalMoneyMicro);
        Assert.All(next.Close.Physical.InstalledDemand!.Contributions,r=>Assert.Equal(stock.SurvivingMoneyMicro,r.InstalledMoneyMicro));
        foreach(var p in new[]{pending,built,operated,next})
        {
            Assert.Equal(p.State.Revision,p.State.SuefCapitalTracking!.SourceCycle);
            Assert.Equal(p.State.Revision,p.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
            Assert.Equal(p.Sustainability!.Finances.Single(r=>r.Owner==owner).NetBalanceScaled,p.State.Treasury.Get(owner).CashScaled);
        }
        Assert.Equal(first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled+GlobalArenaMoneyScale.FromMoneyMicro(funded),
            next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Throws<InvalidOperationException>(()=>built.Advance(empty,edgeConstruction:new[]{assignment}));
        Assert.False(first.State.Constructions.IsInitialized);Assert.False(project.IsActivated);
        Assert.Same(source.Genesis,source.Current);
        // Validate the other construction domains against the actual
        // physical inventory, not merely edge or cell identity.
        var bank=consumers.Aquatic.Banks.First();
        var bankEdge=new PhysicalTacticalEdgeId(world.Topology.Parameters,bank.Edge);
        Assert.True(provider.Logistics.HasNavigableRiverBank(bankEdge,bank.Cell));
        Assert.False(provider.Logistics.HasNavigableRiverBank(bankEdge,new StrategicCellId(ulong.MaxValue)));
        var coastal=consumers.Logistics.Quotes.First(q=>!q.GroundEffort.HasValue);
        var coastalEdge=new PhysicalTacticalEdgeId(world.Topology.Parameters,coastal.Edge);
        Assert.True(provider.Logistics.HasFinanceableEdge(coastalEdge));
        Assert.False(provider.Logistics.HasNavigableRiverBank(coastalEdge,bank.Cell));
        Console.WriteLine($"GA_FAULT_LOGISTICS_CAPITAL funded={funded} surviving={stock.SurvivingMoneyMicro} lost={stock.CumulativeLossMoneyMicro} revision={next.State.Revision}");
    }

    private static void VerifyLogisticsFinalist(SuefRecomposedFirstPublication opening,
        SuefEdgeFundingOrder order,PhysicalWorkerId builder)
    {
        var none=Array.Empty<SuefFounderStep>();
        var owner=order.Investor;
        var original=opening.Hash;
        var discovered=opening.DiscoverLogisticsFinalists(owner,order.MoneyMicro,0);
        Assert.Contains(discovered,n=>n.Funding.Edge==order.Edge&&n.Funding.RiverBank==order.RiverBank&&
            n.Funding.Investor==owner&&n.Builder==builder);
        Assert.Equal(discovered.Length,discovered.Select(n=>(n.Funding.Edge,n.Funding.RiverBank)).Distinct().Count());
        var authority=opening.Fork();
        foreach(var nominee in discovered)
        {
            var worker=opening.State.Workers.Workers.Single(w=>w.Id==nominee.Builder);
            Assert.Equal(owner,worker.Owner);
            Assert.Equal(order.MoneyMicro,nominee.Funding.MoneyMicro);
            Assert.True(authority.IsKnownConstructionSite(owner,nominee.Funding.Edge,
                worker.TacticalTileId,nominee.Funding.RiverBank));
        }
        Assert.Empty(opening.DiscoverLogisticsFinalists(owner,order.MoneyMicro,
            opening.State.Treasury.Get(owner).CashScaled));
        Assert.Empty(opening.DiscoverLogisticsFinalists(owner,0UL,0));
        var request=new SuefRecomposedFinalistRequest(owner,2,0,0,
            SuefTileFinalistObjective.CashAndSurvivingCapital,4,EnableGrowth:false,
            Logistics:new SuefTileLogisticsInvestmentNomination(order,builder));
        Assert.Throws<SuefTileShortlistBudgetExceededException>(()=>
            opening.AdvanceWithFinalists(request with {MaxNativeCloses=3}));
        var review=opening.AdvanceWithFinalists(request);
        var choice=Assert.Single(review.Choices);
        Assert.Equal(SuefTileFinalistKind.LogisticsCapital,choice.Kind);
        Assert.Equal(4,review.NativeCloseCount);
        Assert.Empty(review.Deferred);
        var baseline=opening.Advance(none);
        var built=opening.Advance(none,edgeFunding:new[]{order},
            edgeConstruction:new[]{new FoundationConstructionWorkerAssignment(builder,1UL)});
        var project=Assert.Single(built.State.Constructions.Projects);
        Assert.True(project.IsActivated);
        Assert.Equal(order.RiverBank,project.SuefRiverBank);
        var player=new SuefRecomposedPlayerSession(new SuefRecomposedCivilianHost(opening,owner,
            new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4)));
        var site=Assert.Single(player.ConstructionChoices(builder),x=>x.Edge==order.Edge&&x.Bank==order.RiverBank&&!x.ProjectId.HasValue);
        var intent=new SuefRecomposedConstructionIntent(site,order.MoneyMicro);
        var read=player.Read();
        player.ValidateConstruction(opening.Hash,intent);
        Assert.Same(read,player.Read());
        Assert.Throws<ArgumentException>(()=>player.ValidateConstruction(opening.Hash,intent with {MoneyMicro=0UL}));
        var foreign=opening.State.Workers.Workers.First(w=>w.Owner!=owner);
        Assert.Empty(player.ConstructionChoices(foreign.Id));
        Assert.Throws<ArgumentException>(()=>player.ValidateConstruction(opening.Hash,intent with {Site=site with {Worker=foreign.Id}}));
        var accepted=player.SubmitConstruction(opening.Hash,intent);
        Assert.Equal(built.Hash,accepted.OpeningHash);
        Assert.Throws<InvalidOperationException>(()=>player.SubmitConstruction(opening.Hash,intent));
        Assert.Contains(player.Map(1).EdgeAssets,x=>x.Edge==order.Edge&&x.RiverBank==order.RiverBank&&x.Phase==SuefInfrastructurePhase.Active);

        BigInteger Value(SuefRecomposedFirstPublication p)
        {
            var terminal=p.Advance(none);
            return terminal.State.Treasury.Get(owner).CashScaled+
                SuefTileFinalistCapital.Read(terminal.State,owner);
        }
        Assert.Equal(Value(built)-Value(baseline),choice.Numerator);
        Assert.Equal(1,choice.Denominator);
        Assert.Equal((choice.Numerator.Sign>0?built:baseline).Hash,review.Publication.Hash);
        var deferred=opening.AdvanceWithFinalists(request with
            {MinimumCashScaled=opening.State.Treasury.Get(owner).CashScaled,MaxNativeCloses=2});
        Assert.Empty(deferred.Choices);
        Assert.Equal(SuefTileFinalistDeferralReason.ReserveNotSatisfied,Assert.Single(deferred.Deferred).Reason);
        Assert.Equal(baseline.Hash,deferred.Publication.Hash);
        Assert.Equal(original,opening.Hash);
        Console.WriteLine($"GA_FAULT_LOGISTICS_FINALIST riverBank={order.RiverBank} edge={order.Edge.FineStrategicEdgeId.Value} net={choice.Numerator} selected={review.Selected?.Kind}");
    }

    // Select explicit viable founding sites on the actual final geography.
    // This is a deterministic test fixture, not a change to game placement.
    // Neither cash, capital, worker time nor discovery is injected.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VerifiedPortConstructionFeedsMarketAndLocalSurvivingCapital(bool river)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var original=founders.Workers.First();
        var occupied=founders.Workers.Where(w=>w.Id!=original.Id)
            .Select(w=>w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
        var sites=new List<(PhysicalTacticalEdgeId Edge,StrategicCellId Land,StrategicCellId Water)>();
        if(river)
        {
            foreach(var bank in consumers.Aquatic.Banks)
            {
                var edge=new PhysicalTacticalEdgeId(world.Topology.Parameters,bank.Edge);
                if(provider.Logistics.HasNavigableRiverBank(edge,bank.Cell))
                    sites.Add((edge,bank.Cell,default));
            }
        }
        else
        {
            foreach(var row in consumers.Logistics.Quotes.Where(q=>!q.GroundEffort.HasValue))
            {
                var edge=new PhysicalTacticalEdgeId(world.Topology.Parameters,row.Edge);
                if(!provider.Logistics.HasFinanceableEdge(edge))continue;
                var ends=world.Topology.Edges[checked((int)row.Edge.Value-1)].IncidentCellIds;
                var land=ends.Where(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land).ToArray();
                var water=ends.Where(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater).ToArray();
                if(land.Length==1&&water.Length==1)sites.Add((edge,land[0],water[0]));
            }
        }
        var chosen=sites.Where(s=>!occupied.Contains(s.Land))
            .Select(s=>(Site:s,Node:new PhysicalTacticalTileId(world.Topology.Parameters,s.Land)))
            .Select(s=>(s.Site,s.Node,Crop:provider.Primary.Crops.Values.Select(item=>
                provider.Primary.Quote(s.Node,PhysicalWorkerOccupation.Agriculture,item))
                .OrderByDescending(q=>q.WholeTurnOutput).ThenBy(q=>q.Commodity.Value).First()))
            .Where(s=>s.Crop.WholeTurnOutput>0UL&&s.Crop.WholeTurnOutput>=rules.FounderMinimumCropOutputMicro)
            .OrderByDescending(s=>s.Crop.WholeTurnOutput).ThenBy(s=>s.Site.Edge.FineStrategicEdgeId.Value)
            .ThenBy(s=>s.Site.Land.Value).First();
        var region=world.Donor.Boards.Where(p=>p.Value.Contains(chosen.Site.Land))
            .OrderBy(p=>p.Key.Value).First().Key;
        var worker=new PhysicalWorkerRuntimeRecord(original.Id,original.Owner,region,
            chosen.Crop.Commodity,chosen.Crop.WholeTurnOutput,PhysicalWorkerActivity.Producing,
            1_000_000U,chosen.Node,PhysicalWorkerOccupation.Agriculture);
        var census=new PhysicalWorkerRuntimeState(founders.Workers.Select(w=>w.Id==worker.Id?worker:w),true,true);
        var source=WorldState.SuefGenesisExploration.CreateRecomposed(world,config.Roster,census,rules.Nutrition);
        var owner=worker.Owner;
        var edgeId=chosen.Site.Edge;
        StrategicCellId? bankId=river?chosen.Site.Land:null;
        Assert.True(source.IsKnownConstructionSite(owner,edgeId,chosen.Node,bankId));
        var resource=new FoundationLogisticsResourceKey(river?FoundationLogisticsResourceKind.RiverBankAccess:
            FoundationLogisticsResourceKind.MaritimeAccess,chosen.Site.Land.Value,
            river?edgeId.FineStrategicEdgeId.Value:chosen.Site.Water.Value);
        var asset=new SuefCapitalAssetKey(owner,null,edgeId,bankId);
        var empty=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        ulong funded=checked((ulong)BigInteger.Min(rate/2UL,first.State.Treasury.Get(owner).CashScaled/
            GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        Assert.True(funded>0UL);
        var order=new SuefEdgeFundingOrder(owner,edgeId,funded){RiverBank=bankId};
        VerifyLogisticsFinalist(first,order,worker.Id);
        var pending=first.Advance(empty,edgeFunding:new[]{order});
        var project=Assert.Single(pending.State.Constructions.Projects);
        Assert.Equal(bankId,project.SuefRiverBank);
        Assert.False(project.IsActivated);
        Assert.Empty(pending.Close.Physical.InstalledDemand!.Contributions);
        // A natural terminal can be absent before it has earned admission.
        Assert.All(pending.Close.Economic.Result.NextAquaticHistory.Quotes.Where(q=>q.Profile.Resource==resource),
            q=>Assert.Equal(0UL,q.Profile.ActivatedCapitalMoneyMicro));
        var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
        var built=pending.Advance(empty,edgeConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(empty,edgeConstruction:new[]{assignment}).Hash);
        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        var slice=Assert.Single(built.Close.Physical.Timeline,s=>s.ProjectId==project.Id);
        Assert.Equal(worker.Id,slice.Worker);
        Assert.Equal(PhysicalWorkerActivity.Other,slice.Activity);
        Assert.Equal((uint)project.RequiredWorkMicro,slice.DurationMicro);
        FoundationLogisticsResourceProfile Profile(SuefRecomposedFirstPublication p)
            =>Assert.Single(p.Close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource).Profile;
        Assert.Equal(funded,Profile(built).ActivatedCapitalMoneyMicro);
        Assert.Equal(funded,built.State.SuefCapitalTracking!.Read(asset,funded).SurvivingMoneyMicro);
        Assert.Empty(built.Close.Physical.InstalledDemand!.Contributions);
        if(river)
        {
            var transverse=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                edgeId.FineStrategicEdgeId.Value);
            Assert.Equal(0UL,Assert.Single(built.Close.Economic.Result.NextAquaticHistory.Quotes,
                q=>q.Profile.Resource==transverse).Profile.ActivatedCapitalMoneyMicro);
        }
        var operated=built.Advance(empty);
        var rows=operated.Close.Physical.InstalledDemand!.Contributions;
        Assert.Contains(rows,row=>row.DemandMicro>0UL);
        Assert.All(rows,row=>
        {
            Assert.Equal(edgeId,(PhysicalTacticalEdgeId?)row.Edge);
            Assert.Equal(bankId,row.RiverBank);
            Assert.Equal(chosen.Node,row.Node);
            Assert.Equal(FoundationInventoryDemandSource.PortLogistics,row.Source);
            Assert.Equal(funded,row.InstalledMoneyMicro);
        });
        var stock=operated.State.SuefCapitalTracking!.Read(asset,funded);
        Assert.Equal(funded,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
        Assert.True(stock.SurvivingMoneyMicro>0UL);
        var next=operated.Advance(empty);
        Assert.Equal(stock.SurvivingMoneyMicro,Profile(next).ActivatedCapitalMoneyMicro);
        Assert.All(next.Close.Physical.InstalledDemand!.Contributions,
            row=>Assert.Equal(stock.SurvivingMoneyMicro,row.InstalledMoneyMicro));
        foreach(var p in new[]{pending,built,operated,next})
        {
            Assert.Equal(p.State.Revision,p.State.SuefCapitalTracking!.SourceCycle);
            Assert.Equal(p.State.Revision,p.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
            Assert.Equal(p.Sustainability!.Finances.Single(row=>row.Owner==owner).NetBalanceScaled,
                p.State.Treasury.Get(owner).CashScaled);
        }
        Assert.Equal(first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled+
            GlobalArenaMoneyScale.FromMoneyMicro(funded),next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.False(first.State.Constructions.IsInitialized);
        Assert.False(project.IsActivated);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_PORT_CAPITAL river={river} funded={funded} surviving={stock.SurvivingMoneyMicro} lost={stock.CumulativeLossMoneyMicro} revision={next.State.Revision}");
    }
}
