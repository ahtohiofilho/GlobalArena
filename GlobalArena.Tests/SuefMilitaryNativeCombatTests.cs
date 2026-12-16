using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryNativeCombatTests
{
    [Fact]
    public void TwoOwnersFundAcquireDeclareAndFightThroughVerifiedNativeTurns()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,2);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        var a=game.Session.Current.Workers.Workers.First(w=>w.Owner==owners[0]);
        var origin=a.TacticalTileId!.Value;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        // Deliberate native test scenario: neighboring founders, not a new
        // production spawn rule. Choose a revealed viable land neighbor.
        var candidate=game.Session.KnownGroundCrossings(a.Owner)
            .Where(c=>c.A==origin || c.B==origin)
            .Select(c=>c.A==origin?c.B:c.A)
            .SelectMany(t=>Enumerable.Range(3,6).Select(i=>(Node:t,Item:new CommodityId((uint)i))))
            .Where(x=>primary.Quote(x.Node,PhysicalWorkerOccupation.Agriculture,x.Item).WholeTurnOutput>0UL)
            .OrderByDescending(x=>primary.Quote(x.Node,PhysicalWorkerOccupation.Agriculture,x.Item).WholeTurnOutput)
            .ThenBy(x=>x.Node.FineStrategicCellId.Value).ThenBy(x=>x.Item.Value).First();
        var target=candidate.Node;
        var province=game.Geography.Boards.OrderBy(b=>b.Key.Value).First(b=>b.Value.Contains(target.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id,CivilizationId owner,StrategicCellId region,PhysicalTacticalTileId tile,CommodityId item)
            =>new(new PhysicalWorkerId(id),owner,region,item,primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput,
                PhysicalWorkerActivity.Producing,a.DemandMultiplierMicro,tile,
                PhysicalWorkerOccupation.Agriculture,tile);
        var workers=new[]{Worker(1,owners[0],a.CellId,origin,a.Commodity),Worker(2,owners[0],a.CellId,origin,a.Commodity),
            Worker(3,owners[1],province,target,candidate.Item),Worker(4,owners[1],province,target,candidate.Item)};
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,origin.FineGoldbergParameters);
        var energy=new SuefElectricalPolicy(origin.FineGoldbergParameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        var combat=new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true);
        var military=new SuefMilitaryUnitPolicy(new[]{new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
            new[]{new SuefMilitaryUnitNeed(a.Commodity,500_000UL)})},new SuefCapitalDegradationResponse.Inertia(1UL,10UL),combat:combat);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,
            settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:energy,industrialWorkMoneyMicro:2UL,
            industrialMaintenance:maintenance,industrialEffects:effects,militaryUnits:military);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var moves=Array.Empty<SuefFounderStep>();
        session.Advance(moves);
        var commissioned=session.Advance(moves,industrialFunding:new[]{
            new SuefIndustrialFundingOrder(owners[0],origin,SuefIndustrialFamily.Infantry,2UL),
            new SuefIndustrialFundingOrder(owners[1],target,SuefIndustrialFamily.Infantry,2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL),new SuefIndustrialWorkOrder(workers[3].Id,2UL)});
        Assert.Equal(2,commissioned.State.Treasury.SuefIndustrialProjects.Count);
        Assert.All(commissioned.State.Treasury.SuefIndustrialProjects,p=>Assert.True(p.Activated));
        var acquired=session.Advance(moves,militaryPurchases:new[]{
            new SuefMilitaryPurchaseOrder(owners[0],origin,a.CellId,1U),
            new SuefMilitaryPurchaseOrder(owners[1],target,province,1U)});
        var units=acquired.State.Warfare.Units.OrderBy(u=>u.Owner.Value).ToArray();
        Assert.Equal(2,units.Length);
        var order=new SuefMilitaryEngagementOrder(owners[0],units[0].Id,units[1].Id);
        Assert.Equal(BaselineDiplomacyRelationKind.Neutral,acquired.State.Diplomacy.GetRelation(owners[0],owners[1]));
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryEngagements:new[]{order}));
        Assert.Same(acquired.State,session.Current);
        var declaration=new SuefMilitaryHostilityOrder(owners[0],owners[1]);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryEngagements:new[]{order},militaryHostility:new[]{declaration}));
        Assert.Same(acquired.State,session.Current);
        var declared=session.Advance(moves,militaryHostility:new[]{declaration});
        Assert.Equal(BaselineDiplomacyRelationKind.Enemy,declared.State.Diplomacy.GetRelation(owners[1],owners[0]));
        Assert.Single(declared.Witness.MilitaryHostility);
        Assert.Empty(declared.Witness.MilitaryEngagements);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryHostility:new[]{declaration}));
        Assert.Same(declared.State,session.Current);
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var peaceful=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var noExchange=peaceful.Advance(moves);
        var actual=session.Advance(moves,militaryEngagements:new[]{order});
        var expected=combat.Resolve(noExchange.State.Warfare.Units,new[]{order});
        Assert.Single(actual.Witness.MilitaryEngagements);
        Assert.Equal(noExchange.Witness.MilitaryDemand.ToArray(),actual.Witness.MilitaryDemand.ToArray());
        Assert.Equal(noExchange.Witness.Lines.ToArray(),actual.Witness.Lines.ToArray());
        Assert.Equal(noExchange.State.Workers.Workers.ToArray(),actual.State.Workers.Workers.ToArray());
        foreach(var owner in owners)
            Assert.Equal(noExchange.State.Treasury.Get(owner).CashScaled,actual.State.Treasury.Get(owner).CashScaled);
        foreach(var unit in actual.State.Warfare.Units)
        {
            var reference=expected.Single(u=>u.Id==unit.Id);
            Assert.Equal(reference.IntegrityMicro,unit.IntegrityMicro);
            Assert.True(unit.IntegrityMicro<noExchange.State.Warfare.Units.Single(u=>u.Id==unit.Id).IntegrityMicro);
            Assert.Equal(reference.IntegrityResidual,unit.IntegrityResidual);
            Assert.Equal(reference.AcquisitionMoneyMicro,unit.AcquisitionMoneyMicro);
        }
        Assert.NotEqual(noExchange.Hash,actual.Hash);
        using var combatArchive=new MemoryStream();SuefEconomicReplayArchive.Write(combatArchive,session);combatArchive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(combatArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(actual.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(BaselineDiplomacyRelationKind.Enemy,restored.Current.Diplomacy.GetRelation(owners[0],owners[1]));
    }
}
