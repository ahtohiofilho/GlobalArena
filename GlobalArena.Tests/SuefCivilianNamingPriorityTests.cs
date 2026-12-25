using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCivilianNamingPriorityTests
{
    [Fact]
    public void ActualMilitaryArrivalLeavesNewProvinceUnnamedUntilCivilianArrival()
    {
        // Deliberately construct a viable border fixture from actual
        // generated geography; do not depend on a random founder at a border.
        // Candidate validates the public QA roster (2–7). Compose is the
        // existing trusted one-civilization fixture entry point.
        var template=SuefExperimentalStartup.Candidate(104729UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World with {Regional=new GoldbergParameters(12,0)},1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var geography=game.Geography;
        var topology=geography.Surface.Source.World.PhysicalTopology;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var owner=config.Human;
        var founder=game.Session.Current.Workers.Workers.Single();
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in geography.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(topology.Parameters,id);
        var border=topology.Edges.Where(e=>e.IncidentCellIds.All(t=>
                geography.Surface.SurfaceAt(t)==FoundationFineSurfaceKind.Land))
            .Where(e=>regions[e.IncidentCellIds[0]]!=regions[e.IncidentCellIds[1]])
            .SelectMany(e=>new[]{(From:Tile(e.IncidentCellIds[0]),To:Tile(e.IncidentCellIds[1])),
                (From:Tile(e.IncidentCellIds[1]),To:Tile(e.IncidentCellIds[0]))})
            .SelectMany(e=>primary.Crops.Values.Select(item=>(e.From,e.To,Item:item)))
            .Select(e=>(e.From,e.To,e.Item,Output:primary.Quote(e.From,PhysicalWorkerOccupation.Agriculture,e.Item).WholeTurnOutput))
            .Where(e=>e.Output>=2_000_000UL)
            .OrderByDescending(e=>e.Output).ThenBy(e=>e.From.FineStrategicCellId.Value)
            .ThenBy(e=>e.To.FineStrategicCellId.Value).ThenBy(e=>e.Item.Value).First();
        var origin=border.From;var target=border.To;
        var province=regions[origin.FineStrategicCellId];
        var destination=regions[target.FineStrategicCellId];
        PhysicalWorkerRuntimeRecord Worker(ulong id)=>new(new PhysicalWorkerId(id),owner,province,
            border.Item,border.Output,PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,
            origin,PhysicalWorkerOccupation.Agriculture,origin);
        var workers=new[]{Worker(1),Worker(2)};
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,topology.Parameters);
        var energy=new SuefElectricalPolicy(topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        // Industry consumes material/electrical inputs, not agricultural
        // goods. The infantry's separate maintenance basket may use food.
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,primary.Wood,1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        var military=new SuefMilitaryUnitPolicy(new[]{
            new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(border.Item,500_000UL)})},
            new SuefCapitalDegradationResponse.Inertia(1UL,10UL),groundEffortUnitsPerTurn:10U,
            // The civilian scout ring already discloses the adjacent
            // destination; no separate ranged-detection policy is needed.
            combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>()));
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,
            settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:energy,
            industrialWorkMoneyMicro:8UL,industrialMaintenance:maintenance,industrialEffects:effects,
            militaryUnits:military);
        var time=rules.Time with {EffortUnitsPerTurn=1_000_000U};
        var session=new SuefConsecutiveEconomicSession(genesis,time,provider,rules.Settlement,rules.Cycle);
        var none=Array.Empty<SuefFounderStep>();
        var opening=session.ReadProvinceNaming().Presence!;
        Assert.Single(opening.Assignment.Names);
        Assert.Equal(destination,opening.ProvinceOf(target));
        Assert.False(opening.Assignment.Names.ContainsKey(destination));
        Assert.Contains(session.KnownGroundCrossings(owner),c=>
            (c.A==origin&&c.B==target)||(c.B==origin&&c.A==target));

        session.Advance(none);
        var commissioned=session.Advance(none,industrialFunding:new[]{
            new SuefIndustrialFundingOrder(owner,origin,SuefIndustrialFamily.Infantry,8UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL)});
        Assert.True(Assert.Single(commissioned.State.Treasury.SuefIndustrialProjects).Activated);
        var acquired=session.Advance(none,militaryPurchases:new[]{
            new SuefMilitaryPurchaseOrder(owner,origin,province,1U)});
        var unit=Assert.Single(acquired.State.Warfare.Units);
        var marched=session.Advance(none,militaryMoves:new[]{new SuefMilitaryMoveOrder(owner,unit.Id,origin,target)});
        Assert.Equal(target,Assert.Single(marched.State.Warfare.Units).TacticalTile!.Value);
        Assert.Empty(marched.Witness.MotionEvents);
        Assert.All(marched.State.Workers.Workers,w=>Assert.Equal(origin,w.TacticalTileId!.Value));
        var militaryOnly=session.ReadProvinceNaming();
        Assert.Single(militaryOnly.Presence!.Assignment.Names);
        Assert.False(militaryOnly.Presence.Assignment.Names.ContainsKey(destination));
        Assert.False(militaryOnly.Learned.Knows(owner,destination));

        // Leave the soldier in place; completed civilian arrival alone
        // changes the previously unnamed province's naming status.
        var step=new SuefFounderStep(owner,workers[0].Id,origin,target);
        var civil=session.Advance(new[]{step});
        Assert.Contains(civil.Witness.MotionEvents,e=>e.Kind==SuefCalendarMotionKind.Arrive&&e.Step==step);
        var named=session.ReadProvinceNaming();
        Assert.Equal(2,named.Presence!.Assignment.Names.Count);
        Assert.Equal(owner,named.Presence.Assignment.Names[destination].FirstOwner);
        Assert.True(named.Learned.Knows(owner,destination));
        Assert.Equal(opening.Assignment.Names[province],named.Presence.Assignment.Names[province]);
        Assert.False(militaryOnly.Presence.Assignment.Names.ContainsKey(destination));
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,geography,time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(civil.Hash,new CanonicalWorldStateHasher().Compute(restored.Current));
        Assert.Equal(SuefNamingReplayCommitment.ComputeNative(session),SuefNamingReplayCommitment.ComputeNative(restored));
        Console.WriteLine("GA_CIVILIAN_NAMING_PRIORITY military_arrival=true unnamed=true civilian_arrival=true named=true replay=true");
    }
}
