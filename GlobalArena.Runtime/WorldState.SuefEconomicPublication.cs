using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

public sealed partial class WorldState
{
    /// <summary>Trusted simulation boundary, only after independent
    /// SUEF calendar/market replay. Publish once from a verified revision
    /// zero ending state. No public arbitrary cash setter; legacy ledgers
    /// remain blocked. This first-close snapshot cannot advance further
    /// through the legacy revision API.</summary>
    internal WorldState PublishVerifiedSuefFirstClose(string cargoUnitCode,
        IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled,string evidenceDigest,
        SuefSurvivingCapitalLedger? capitalTracking=null)
    {
        if (WorldBinding?.IsSuefWorld!=true || SuefExploration is null ||
            Revision!=0UL || Treasury.IsInitialized || Transport.IsInitialized ||
            SuefEconomicCloseDigest is not null || string.IsNullOrWhiteSpace(evidenceDigest))
            throw new InvalidOperationException("First SUEF close requires an unused bound ending state.");
        var opening=CivilizationTreasuryRuntimeState.CreateOpening(
            Civilizations.Civilizations.Select(c=>(c,0UL)));
        var closed=opening.CloseVerifiedSuefFirstCycle(cargoUnitCode,creditsScaled);
        return new WorldState(1UL,WorldBinding,Civilizations,Territory,Diplomacy,
            Economy,Population,Warfare,Workers,Transport,closed,CityResidences,
            EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,evidenceDigest,capitalTracking);
    }

    // Private final publication after independent economic/admission replay.
    // No intermediate close, debit or ledger escapes to the live session.
    internal WorldState PublishVerifiedSuefGrowth(WorldState staged,SuefPreparedWorldGeography geography,
        ulong initialMoneyMicro,IReadOnlyDictionary<CivilizationId,BigInteger> moneyMicro,
        IReadOnlyDictionary<CivilizationId,IReadOnlyList<PhysicalWorkerId>> parents)
        =>PublishVerifiedSuefGrowthCore(staged,RuntimeWorldBinding.FromSuef(geography),
            geography.Surface.Source.World.PhysicalTopology,geography.Surface.SurfaceAt,initialMoneyMicro,moneyMicro,parents);

    internal WorldState PublishVerifiedSuefGrowthRecomposed(WorldState staged,SuefPreparedFaultWorld world,
        ulong initialMoneyMicro,IReadOnlyDictionary<CivilizationId,BigInteger> moneyMicro,
        IReadOnlyDictionary<CivilizationId,IReadOnlyList<PhysicalWorkerId>> parents)
        =>PublishVerifiedSuefGrowthCore(staged,RuntimeWorldBinding.FromRecomposedSuef(world),
            world.Topology,world.SurfaceAt,initialMoneyMicro,moneyMicro,parents);

    private WorldState PublishVerifiedSuefGrowthCore(WorldState staged,RuntimeWorldBinding binding,
        StrategicTopology topology,Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,
        ulong initialMoneyMicro,IReadOnlyDictionary<CivilizationId,BigInteger> moneyMicro,
        IReadOnlyDictionary<CivilizationId,IReadOnlyList<PhysicalWorkerId>> parents)
    {
        if(WorldBinding?.IsSuefWorld!=true || WorldBinding!=binding ||
            staged.WorldBinding!=WorldBinding || Revision!=checked(staged.Revision+1UL) ||
            !ReferenceEquals(staged.Workers,Workers) || !ReferenceEquals(staged.PurchasedDemography,PurchasedDemography) ||
            !parents.Keys.ToHashSet().SetEquals(moneyMicro.Keys) || initialMoneyMicro==0UL ||
            Workers.Workers.Any(w=>w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Growth must attach to the exact verified unweighted close.");
        var ledger=PurchasedDemography;
        if(!ledger.IsInitialized)
        {
            if(Revision!=1UL || parents.Count!=0)
                throw new InvalidOperationException("Purchased growth deploys only on the first close.");
            ledger=FoundationPurchasedDemographyRuntimeState.CreateOpening(Civilizations.Civilizations
                .Select(c=>(c,(ulong)Workers.Workers.Count(w=>w.Owner==c))),initialMoneyMicro,1UL);
        }
        if(ledger.InitialMoneyMicro!=initialMoneyMicro || ledger.ReferenceAcquisitions!=1UL)
            throw new InvalidOperationException("Purchased growth policy changed.");
        var byId=Workers.Workers.ToDictionary(w=>w.Id);
        var pending=EdgeTravels.Pending.Select(p=>p.Worker).ToHashSet();
        var children=new List<PhysicalWorkerRuntimeRecord>();
        var origins=new List<PhysicalWorkerId>();
        ulong next=Workers.Workers.Max(w=>w.Id.Value);
        foreach(var group in parents.OrderBy(p=>p.Key.Value))
        {
            var account=ledger.Get(group.Key);
            var amount=moneyMicro[group.Key];
            if(group.Value.Count==0 || amount.Sign<=0 || !staged.Treasury.HasClosedEconomicCycle ||
                amount*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro>staged.Treasury.Get(group.Key).CashScaled ||
                account.PurchasedWorkers>=checked((ulong)amount.GetBitLength()))
                throw new InvalidOperationException("Invalid verified pre-sale growth debit.");
            var expected=(new BigInteger(initialMoneyMicro)<<checked((int)account.PurchasedWorkers))*
                ((BigInteger.One<<group.Value.Count)-BigInteger.One);
            if(expected!=amount) throw new InvalidOperationException("Growth debit must match lifetime exponential price.");
            foreach(var id in group.Value)
            {
                if(!byId.TryGetValue(id,out var parent) || parent.Owner!=group.Key || pending.Contains(id) ||
                    parent.Activity==PhysicalWorkerActivity.Traveling || parent.TacticalTileId is not { } node ||
                    surfaceAt(node.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)
                    throw new InvalidOperationException("Growth parent is outside verified land eligibility.");
                children.Add(new(new PhysicalWorkerId(checked(++next)),parent.Owner,parent.CellId,
                    parent.Commodity,parent.OutputMicroPerTurn,PhysicalWorkerActivity.Other,1_000_000U,
                    node,PhysicalWorkerOccupation.Unassigned,node));
                origins.Add(id);
            }
            ledger=ledger.RecordAcquisitions(group.Key,(ulong)group.Value.Count);
        }
        var cash=Treasury.DebitVerifiedSuefGrowth(moneyMicro);
        var census=children.Count==0?Workers:new PhysicalWorkerRuntimeState(Workers.Workers.Concat(children),true,true);
        var efficiency=HumanEfficiency;
        if(efficiency is not null)
        {
            if(efficiency.SourceCycle!=Revision)
                throw new InvalidOperationException("Growth requires its own verified closing diet before inheritance.");
            if(children.Count>0) efficiency=efficiency.RecordBirths(children,origins);
        }
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,Warfare,
            census,Transport,cash,CityResidences,EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            ledger,efficiency,SuefExploration!.AppendNewborns(topology,children,origins),SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    // The final optional finance step is part of the same verified close.
    // It cannot publish another revision or alter assets, diet or market.
    internal WorldState PublishVerifiedSuefMaintenance(
        IReadOnlyDictionary<CivilizationId,BigInteger> realizedBurdens)
    {
        if(WorldBinding?.IsSuefWorld!=true || SuefEconomicCloseDigest is null ||
            Revision!=Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Maintenance requires exact verified SUEF publication.");
        var cash=Treasury.DebitVerifiedSuefMaintenance(Revision,realizedBurdens);
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,Warfare,
            Workers,Transport,cash,CityResidences,EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    // A closing loss can alter only the integrity of existing units, not
    // purchases, positions, population or financial balances.
    internal WorldState PublishVerifiedSuefMilitaryLoss(IReadOnlyList<MilitaryUnitRuntimeState> units)
    {
        if(WorldBinding?.IsSuefWorld!=true || SuefEconomicCloseDigest is null ||
            Revision!=Treasury.LastSettledEconomicCycleOrdinal || units.Count!=Warfare.Units.Count ||
            !Warfare.Units.Zip(units,MilitaryUnitRuntimeState.MatchesVerifiedLoss).All(ok=>ok))
            throw new InvalidOperationException("Require verified monotone military loss on the closing units.");
        if(Warfare.Units.Zip(units,ReferenceEquals).All(ok=>ok))return this;
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,
            Warfare.WithUnits(units),Workers,Transport,Treasury,CityResidences,EdgeTravels,Constructions,WorkerOrders,
            ProductiveInfrastructure,PurchasedDemography,HumanEfficiency,SuefExploration,SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    // Trusted closing relocation of surviving units only. No change to the
    // already settled demand, finance, integrity or civilian state.
    internal WorldState PublishVerifiedSuefMilitaryAdvances(IReadOnlyList<MilitaryUnitRuntimeState> advances,int capacity,string? finalEvidenceDigest=null)
    {
        if(advances.Count==0)
        {
            if(finalEvidenceDigest is not null)throw new ArgumentException("Final ground evidence requires actual advances.");
            return this;
        }
        if(finalEvidenceDigest is not null&&string.IsNullOrWhiteSpace(finalEvidenceDigest))
            throw new ArgumentException("Invalid final ground evidence digest.");
        if(WorldBinding?.IsSuefWorld!=true || SuefEconomicCloseDigest is null || Revision!=Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Military advances require a settled SUEF close.");
        var byId=advances.ToDictionary(u=>u.Id);
        var before=Warfare.Units.ToDictionary(u=>u.Id);
        if(advances.Any(u=>!before.TryGetValue(u.Id,out var prior) ||
            !MilitaryUnitRuntimeState.MatchesVerifiedRelocation(prior,u) || prior.TacticalTile==u.TacticalTile))
            throw new InvalidOperationException("Require verified relocation of surviving closing units.");
        var next=Warfare.Units.Select(u=>byId.GetValueOrDefault(u.Id,u)).ToArray();
        if(next.Where(u=>u.IsActiveSuefUnit).GroupBy(u=>u.Position)
            .Any(g=>!WarfareRuntimeState.ValidTacticalSlot(g,capacity)))
            throw new InvalidOperationException("Post-combat advance exceeds compatible occupancy.");
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,
            Warfare.WithUnits(next),Workers,Transport,Treasury,CityResidences,EdgeTravels,Constructions,WorkerOrders,
            ProductiveInfrastructure,PurchasedDemography,HumanEfficiency,SuefExploration,finalEvidenceDigest??SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    internal IReadOnlyList<SuefConquestTitle> DeriveSuefConquestTitles(
        IReadOnlyList<SuefConquestTitle> prior,SuefPreparedWorldGeography geography,
        IReadOnlyList<PhysicalWorkerRuntimeRecord>? workerEvidence=null,
        IReadOnlyList<SuefIndustrialCapitalProject>? industrialEvidence=null,
        IReadOnlyList<FoundationProductiveConstructionProject>? productiveEvidence=null,
        IReadOnlyList<SuefElectricalCapitalProject>? electricalEvidence=null,
        bool captureEdges=false,IReadOnlyList<FoundationConstructionProject>? constructionEvidence=null,
        IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        if(WorldBinding!=RuntimeWorldBinding.FromSuef(geography))
            throw new InvalidOperationException("Conquest requires the exact bound physical world.");
        var pending=EdgeTravels.Pending.Select(p=>p.Worker).ToHashSet();
        var owners=(workerEvidence??Workers.Workers).Where(w=>w.TacticalTileId.HasValue &&
                w.Activity is (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) && !pending.Contains(w.Id))
            .Select(w=>(Node:w.TacticalTileId!.Value,Owner:w.Owner))
            .Concat((productiveEvidence??ProductiveInfrastructure.Projects).Select(p=>(Node:p.Target.Node,Owner:p.Investor)))
            .Concat((industrialEvidence??Treasury.SuefIndustrialProjects).Select(p=>(Node:p.Node,Owner:p.Owner)))
            .Concat((electricalEvidence??Treasury.SuefElectricalProjects).Where(p=>p.Node.HasValue)
                .Select(p=>(Node:p.Node!.Value,Owner:p.Owner))).ToLookup(p=>p.Node,p=>p.Owner);
        var edgeOwners=captureEdges?(constructionEvidence??Constructions.Projects)
            .SelectMany(p=>SuefEdgeConquest.LandAnchors(geography,p.Edge,p.SuefRiverBank).Select(t=>(Node:t,Owner:p.Investor)))
            .Concat((electricalEvidence??Treasury.SuefElectricalProjects).Where(p=>p.GeneratorId==0UL && p.Edge.HasValue)
                .SelectMany(p=>SuefEdgeConquest.LandAnchors(geography,p.Edge!.Value,null).Select(t=>(Node:t,Owner:p.Owner))))
            .ToLookup(p=>p.Node,p=>p.Owner):null;
        bool IsLand(PhysicalTacticalTileId t)=>geography.Surface.SurfaceAt(t.FineStrategicCellId)==FoundationFineSurfaceKind.Land;
        IEnumerable<CivilizationId> Owners(PhysicalTacticalTileId t)=>owners.Contains(t)?owners[t]:edgeOwners?[t]??Enumerable.Empty<CivilizationId>();
        if(landArrivals is null)return SuefConquestTitles.Resolve(prior,Warfare.Units,Diplomacy,IsLand,Owners);
        // Unambiguous local economic occupation establishes a first title;
        // a connection alone does not establish a civilian tile claim.
        var civilianClaims=owners.Select(g=>(Tile:g.Key,Owners:g.Distinct().Take(2).ToArray()))
            .Where(g=>g.Owners.Length==1).Select(g=>new SuefConquestTitle(g.Tile,g.Owners[0]));
        return SuefConquestTitles.ResolveTerritory(prior,civilianClaims,landArrivals,Warfare.Units,Diplomacy,IsLand,Owners);
    }

    private ILookup<PhysicalTacticalTileId,CivilizationId> ConquestOccupants(IReadOnlyList<SuefConquestTitle>? arrivals)
        =>Warfare.Units.Where(u=>u.IsActiveSuefUnit && !u.IsAtSea && !u.IsAir &&
            WarfareRuntimeState.IsGroundFamily(u.Family)).Select(u=>new SuefConquestTitle(u.TacticalTile!.Value,u.Owner))
            .Concat(arrivals??Array.Empty<SuefConquestTitle>()).ToLookup(t=>t.Tile,t=>t.Owner);

    internal IReadOnlyDictionary<PhysicalWorkerId,CivilizationId> DeriveSuefWorkerTransfers(
        IReadOnlyList<PhysicalWorkerRuntimeRecord> census,IReadOnlyList<SuefConquestTitle> titles,IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        var owners=titles.ToDictionary(t=>t.Tile,t=>t.Owner);
        var garrisons=ConquestOccupants(landArrivals);
        var pending=EdgeTravels.Pending.Select(p=>p.Worker).ToHashSet();
        var result=new Dictionary<PhysicalWorkerId,CivilizationId>();
        foreach(var w in census)
            if(w.TacticalTileId is { } tile && w.Activity is (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) &&
                !pending.Contains(w.Id) && owners.TryGetValue(tile,out var owner) && owner!=w.Owner &&
                garrisons[tile].Contains(owner) && Diplomacy.GetRelation(owner,w.Owner)==BaselineDiplomacyRelationKind.Enemy)
                result.Add(w.Id,owner);
        return result;
    }

    internal IReadOnlyDictionary<ulong,CivilizationId> DeriveSuefIndustrialTransfers(
        IReadOnlyList<SuefIndustrialCapitalProject> projects,IReadOnlyList<SuefConquestTitle> titles,IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        var owners=titles.ToDictionary(t=>t.Tile,t=>t.Owner);
        var garrisons=ConquestOccupants(landArrivals);
        var result=new Dictionary<ulong,CivilizationId>();
        foreach(var p in projects)
            if(owners.TryGetValue(p.Node,out var owner) && owner!=p.Owner && garrisons[p.Node].Contains(owner) &&
                Diplomacy.GetRelation(owner,p.Owner)==BaselineDiplomacyRelationKind.Enemy)
                result.Add(p.Id,owner);
        return result;
    }

    internal IReadOnlyDictionary<FoundationProductiveTarget,CivilizationId> DeriveSuefProductiveTransfers(
        IReadOnlyList<FoundationProductiveConstructionProject> projects,IReadOnlyList<SuefConquestTitle> titles,IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        var owners=titles.ToDictionary(t=>t.Tile,t=>t.Owner);
        var garrisons=ConquestOccupants(landArrivals);
        var result=new Dictionary<FoundationProductiveTarget,CivilizationId>();
        foreach(var group in projects.GroupBy(p=>p.Target))
        {
            var tile=group.Key.Node;var investor=group.First().Investor;
            if(owners.TryGetValue(tile,out var owner) && owner!=investor && garrisons[tile].Contains(owner) &&
                Diplomacy.GetRelation(owner,investor)==BaselineDiplomacyRelationKind.Enemy)
                result.Add(group.Key,owner);
        }
        return result;
    }

    internal IReadOnlyDictionary<ulong,CivilizationId> DeriveSuefGeneratorTransfers(
        IReadOnlyList<SuefElectricalCapitalProject> projects,IReadOnlyList<SuefConquestTitle> titles,IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        var owners=titles.ToDictionary(t=>t.Tile,t=>t.Owner);
        var garrisons=ConquestOccupants(landArrivals);
        var result=new Dictionary<ulong,CivilizationId>();
        foreach(var p in projects)
            if(p.GeneratorId!=0UL && p.Node is { } tile && owners.TryGetValue(tile,out var owner) &&
                owner!=p.Owner && garrisons[tile].Contains(owner) && Diplomacy.GetRelation(owner,p.Owner)==BaselineDiplomacyRelationKind.Enemy)
                result.Add(p.GeneratorId,owner);
        return result;
    }

    internal (IReadOnlyDictionary<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank),CivilizationId> Logistics,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,CivilizationId> Lines) DeriveSuefEdgeTransfers(
        SuefPreparedWorldGeography geography,IReadOnlyList<FoundationConstructionProject> projects,
        IReadOnlyList<SuefElectricalCapitalProject> electrical,IReadOnlyList<SuefConquestTitle> titles,IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        var titleOwners=titles.ToDictionary(t=>t.Tile,t=>t.Owner);
        var garrisons=ConquestOccupants(landArrivals);
        var pending=EdgeTravels.Pending.Select(p=>p.Worker).ToHashSet();
        var local=Workers.Workers.Where(w=>w.TacticalTileId.HasValue &&
                w.Activity is (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) && !pending.Contains(w.Id))
            .Select(w=>(Node:w.TacticalTileId!.Value,Owner:w.Owner))
            .Concat(ProductiveInfrastructure.Projects.Select(p=>(Node:p.Target.Node,Owner:p.Investor)))
            .Concat(Treasury.SuefIndustrialProjects.Select(p=>(Node:p.Node,Owner:p.Owner)))
            .Concat(Treasury.SuefElectricalProjects.Where(p=>p.Node.HasValue).Select(p=>(Node:p.Node!.Value,Owner:p.Owner)))
            .ToLookup(p=>p.Node,p=>p.Owner);
        CivilizationId? Recipient(CivilizationId owner,PhysicalTacticalEdgeId edge,StrategicCellId? bank)
            =>SuefEdgeConquest.Recipient(owner,SuefEdgeConquest.LandAnchors(geography,edge,bank),titleOwners,
                tile=>local[tile],(tile,civ)=>garrisons[tile].Contains(civ),Diplomacy);
        var logistics=new Dictionary<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank),CivilizationId>();
        foreach(var group in projects.GroupBy(p=>(p.Edge,p.SuefRiverBank)))
            if(Recipient(group.First().Investor,group.Key.Edge,group.Key.SuefRiverBank) is { } owner)
                logistics.Add(group.Key,owner);
        var lines=new Dictionary<PhysicalTacticalEdgeId,CivilizationId>();
        foreach(var p in electrical.Where(p=>p.GeneratorId==0UL && p.Edge.HasValue))
            if(Recipient(p.Owner,p.Edge!.Value,null) is { } owner)lines.Add(p.Edge.Value,owner);
        return (logistics,lines);
    }

    internal WorldState PublishVerifiedSuefConquests(SuefPreparedWorldGeography geography,bool captureWorkers=false,bool captureIndustry=false,bool captureProductive=false,bool captureGenerators=false,bool captureEdges=false,IReadOnlyList<SuefConquestTitle>? landArrivals=null)
    {
        if(SuefEconomicCloseDigest is null || Revision!=Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Conquest requires a settled close.");
        var titles=DeriveSuefConquestTitles(Warfare.ConquestTitles,geography,captureEdges:captureEdges,landArrivals:landArrivals);
        var transfers=captureWorkers?DeriveSuefWorkerTransfers(Workers.Workers,titles,landArrivals):new Dictionary<PhysicalWorkerId,CivilizationId>();
        var industrialTransfers=captureIndustry?DeriveSuefIndustrialTransfers(Treasury.SuefIndustrialProjects,titles,landArrivals):
            new Dictionary<ulong,CivilizationId>();
        var productiveTransfers=captureProductive?DeriveSuefProductiveTransfers(ProductiveInfrastructure.Projects,titles,landArrivals):
            new Dictionary<FoundationProductiveTarget,CivilizationId>();
        var generatorTransfers=captureGenerators?DeriveSuefGeneratorTransfers(Treasury.SuefElectricalProjects,titles,landArrivals):
            new Dictionary<ulong,CivilizationId>();
        var (edgeTransfers,lineTransfers)=captureEdges?DeriveSuefEdgeTransfers(geography,Constructions.Projects,Treasury.SuefElectricalProjects,titles,landArrivals):
            ((IReadOnlyDictionary<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank),CivilizationId>)new Dictionary<(PhysicalTacticalEdgeId,StrategicCellId?),CivilizationId>(),
             (IReadOnlyDictionary<PhysicalTacticalEdgeId,CivilizationId>)new Dictionary<PhysicalTacticalEdgeId,CivilizationId>());
        if(titles.SequenceEqual(Warfare.ConquestTitles) && transfers.Count==0 && industrialTransfers.Count==0 && productiveTransfers.Count==0 && generatorTransfers.Count==0 && edgeTransfers.Count==0 && lineTransfers.Count==0)return this;
        var productive=ProductiveInfrastructure.AfterConquest(productiveTransfers);
        var capital=SuefCapitalTracking?.AfterProductiveConquest(productiveTransfers).AfterEdgeConquest(edgeTransfers);
        var constructions=Constructions.AfterConquest(edgeTransfers);
        var treasury=Treasury.ApplyVerifiedSuefIndustrialTransfers(industrialTransfers).ApplyVerifiedSuefGeneratorTransfers(generatorTransfers).ApplyVerifiedSuefLineTransfers(lineTransfers);
        var census=transfers.Count==0?Workers:new PhysicalWorkerRuntimeState(Workers.Workers.Select(w=>
            w.WithConquestOwner(transfers.GetValueOrDefault(w.Id,w.Owner))),true,true);
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,
            Warfare.WithConquestTitles(titles),census,Transport,treasury,CityResidences,EdgeTravels,constructions,WorkerOrders,
            productive,PurchasedDemography,HumanEfficiency?.AfterWorkerTransfers(transfers),
            SuefExploration!.AfterWorkerTransfers(transfers),SuefEconomicCloseDigest,capital);
    }

    internal WorldState PublishVerifiedSuefMilitaryExploration(SuefPreparedWorldGeography geography)
    {
        if(WorldBinding!=RuntimeWorldBinding.FromSuef(geography) || SuefExploration is null ||
            SuefEconomicCloseDigest is null || Revision!=Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Military discovery requires an exact bound closing state.");
        var knowledge=SuefExploration.AfterMilitaryObservation(geography,Warfare.Units);
        if(ReferenceEquals(knowledge,SuefExploration))return this;
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,Warfare,
            Workers,Transport,Treasury,CityResidences,EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,knowledge,SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    internal WorldState PublishVerifiedSuefIndustrialLoss(IReadOnlyList<SuefIndustrialCapitalProject> projects)
    {
        if(WorldBinding?.IsSuefWorld!=true || SuefEconomicCloseDigest is null ||
            Revision!=Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Require verified industrial loss close.");
        var treasury=Treasury.ApplyVerifiedSuefIndustrialLoss(Revision,projects);
        if(ReferenceEquals(treasury,Treasury))return this;
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,Warfare,
            Workers,Transport,treasury,CityResidences,EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    internal WorldState PublishVerifiedSuefElectricalLoss(IReadOnlyList<SuefElectricalCapitalProject> projects)
    {
        if(WorldBinding?.IsRecomposedSuefWorld!=true || SuefEconomicCloseDigest is null ||
            Revision!=Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Require verified electrical loss close.");
        var treasury=Treasury.ApplyVerifiedSuefElectricalLoss(Revision,projects);
        if(ReferenceEquals(treasury,Treasury))return this;
        return new WorldState(Revision,WorldBinding,Civilizations,Territory,Diplomacy,Economy,Population,Warfare,
            Workers,Transport,treasury,CityResidences,EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,SuefEconomicCloseDigest,SuefCapitalTracking);
    }

    internal WorldState PublishVerifiedSuefNextClose(ulong ordinal,string cargoUnitCode,
        IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled,string evidenceDigest,
        SuefSurvivingCapitalLedger? capitalTracking=null,
        IReadOnlyList<SuefElectricalCapitalProject>? electricalProjects=null)
    {
        if (WorldBinding?.IsSuefWorld!=true || SuefExploration is null ||
            SuefEconomicCloseDigest is null || !Treasury.HasClosedEconomicCycle ||
            Revision!=Treasury.LastSettledEconomicCycleOrdinal || ordinal!=checked(Revision+1UL) ||
            Transport.IsInitialized || string.IsNullOrWhiteSpace(evidenceDigest))
            throw new InvalidOperationException("Next SUEF close requires the exact preceding closed state.");
        if((SuefCapitalTracking is null)!=(capitalTracking is null) ||
            (SuefCapitalTracking is { } prior && capitalTracking!.ResidualDenominator!=prior.ResidualDenominator))
            throw new InvalidOperationException("Capital tracking policy cannot change after the first close.");
        if(electricalProjects is null && Treasury.SuefElectricalProjects.Count!=0)
            throw new InvalidOperationException("Electrical construction cannot disappear from the next close.");
        var opening=electricalProjects is null?Treasury: Treasury.ApplyVerifiedSuefElectricalProjects(electricalProjects);
        var closed=opening.CloseVerifiedSuefNextCycle(ordinal,cargoUnitCode,creditsScaled);
        return new WorldState(ordinal,WorldBinding,Civilizations,Territory,Diplomacy,
            Economy,Population,Warfare,Workers,Transport,closed,CityResidences,
            EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,evidenceDigest,capitalTracking);
    }
}
