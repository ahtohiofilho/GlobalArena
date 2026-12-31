using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefNutritionReading(ulong SourceCycle,IReadOnlyList<FoundationWorkerFoodIntake> Intake,
    IReadOnlyList<FoundationWorkerEfficiencyRecord> Records);

/// <summary>First canonical monetary snapshot. Independently reconstruct
/// the entire witness before publishing exact cash once; repeated replay
/// from the same opening returns the same snapshot, not another credit.
/// This is a laboratory snapshot, not a persisted save journal.</summary>
internal sealed class SuefFirstEconomicPublication
{
    internal WorldState State { get; }
    private IReadOnlyDictionary<PhysicalWorkerId,CivilizationId>? SettledWorkerOwners {get;init;}
    internal WorldStateHash Hash { get; }
    internal SuefTimedCloseWitness Witness { get; }
    internal SuefEconomicCycle Economic { get; }
    // The witness verifies the pre-combat proposal. The accepted Economic
    // checkpoint and these actual arrivals are finalized at publication.
    internal IReadOnlyList<SuefMilitaryGroundTraversal> PostCombatGroundTraversals {get;private init;}=Array.Empty<SuefMilitaryGroundTraversal>();
    internal SuefRealizedMaintenance.Reading? Maintenance { get; }
    internal SuefSustainabilityPressure.Reading? Sustainability { get; }

    // On-demand read of accepted unit/item availability, not a movement
    // authority or a stock. Newly acquired units have no opening claim.
    internal SuefMilitaryOperatingReceipts.Reading? ReadMilitaryOperatingReceipts(CivilizationId owner,MilitaryUnitId unit)
    {
        var person=State.Warfare.Units.SingleOrDefault(u=>u.Id==unit&&u.Owner==owner&&u.IsActiveSuefUnit);
        if(person is null||Witness.Provider.MilitaryUnits is not { } catalogue)return null;
        var type=catalogue.Definitions.Single(d=>d.Id==person.UnitType&&d.Family==person.Family);
        if(type.Needs.Any(n=>n.CausalUse==SuefMilitaryNeedUse.Unclassified))return null;
        if(Sustainability is not { } settled||settled.SourceCycle!=State.Revision)
            throw new InvalidOperationException("Require matching accepted military supply close.");
        bool openingClaim=Witness.MilitaryDemand.Any(d=>d.Unit==unit&&d.Owner==owner);
        return SuefMilitaryOperatingReceipts.Read(State.Revision,type,unit,owner,openingClaim,
            settled.Materials.Where(m=>m.Asset.MilitaryUnit==unit));
    }
    internal SuefInstalledDemand.Reading? OpeningInstalledDemand { get; }
    // Post-close assignments for the next cycle, never orders in the
    // settled timeline or a second economic publication.
    internal IReadOnlyList<SuefLocalOccupationOrder> NewbornOccupations { get; private init; }=
        Array.Empty<SuefLocalOccupationOrder>();

    internal IReadOnlyList<PhysicalWorkerId> ArrivalReassessments { get; private init; }=
        Array.Empty<PhysicalWorkerId>();

    internal SuefFirstEconomicPublication WithNextOccupations(WorldState state,
        IReadOnlyList<SuefLocalOccupationOrder> orders,IReadOnlyList<PhysicalWorkerId> arrivals)
        =>new SuefFirstEconomicPublication(state,Witness,Economic,Maintenance,Sustainability,OpeningInstalledDemand)
        {NewbornOccupations=Array.AsReadOnly(orders.ToArray()),ArrivalReassessments=Array.AsReadOnly(arrivals.ToArray()),SettledWorkerOwners=SettledWorkerOwners,PostCombatGroundTraversals=PostCombatGroundTraversals};
    private SuefFirstEconomicPublication(WorldState state,SuefTimedCloseWitness witness,SuefEconomicCycle economic,
        SuefRealizedMaintenance.Reading? maintenance,SuefSustainabilityPressure.Reading? sustainability,SuefInstalledDemand.Reading? openingInstalledDemand)
    {
        State=state; Witness=witness; Economic=economic; Maintenance=maintenance; Sustainability=sustainability;
        OpeningInstalledDemand=openingInstalledDemand;
        Hash=new CanonicalWorldStateHasher().Compute(state);
    }

    // On demand from an accepted publication: no retained physical fork,
    // second market solve, new canonical state or caller-supplied receipts.
    // Post-close newborns have no own diet until their first actual close.
    internal SuefNutritionReading ReadNutrition(ulong conversion,ulong betaNumerator,ulong betaDenominator)
        => ReadClosingNutrition(State,Witness,Economic.Ordinal,conversion,betaNumerator,betaDenominator,
            Witness.GrowthReservations.Sum(r=>r.Parents.Count),SettledWorkerOwners);

    private static SuefNutritionReading ReadClosingNutrition(WorldState state,SuefTimedCloseWitness witness,
        ulong ordinal,ulong conversion,ulong betaNumerator,ulong betaDenominator,int excludedBirths,
        IReadOnlyDictionary<PhysicalWorkerId,CivilizationId>? settledOwners=null)
        =>ReadClosingNutritionCore(state,witness.Timeline,witness.Lines,witness.Supply,witness.Demand,
            witness.MilitaryProcurement,witness.Provider.PrimaryProduction,witness.Settlement.Demand,
            ordinal,conversion,betaNumerator,betaDenominator,excludedBirths,settledOwners);

    // Shared actual food attribution and H update. Both publication
    // paths use exactly the same lagged nutrition law.
    internal static SuefNutritionReading ReadClosingNutritionCore(WorldState state,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,
        IReadOnlyList<FoundationPhysicalEconomicAccountingLine> lines,
        IReadOnlyList<FoundationPhysicalSupplyLot> supply,
        IReadOnlyList<FoundationPhysicalCommodityDemandLine> demand,
        IReadOnlyList<SuefMilitaryUnitDemand> militaryProcurement,
        SuefPrimaryProduction? primary,FoundationActivityCommodityDemandPolicy demandPolicy,
        ulong ordinal,ulong conversion,ulong betaNumerator,ulong betaDenominator,int excludedBirths,
        IReadOnlyDictionary<PhysicalWorkerId,CivilizationId>? settledOwners=null)
        =>ReadClosingNutritionFromReceipts(state,timeline,
            lines.Select(l=>(l.Buyer,l.BuyerTile,l.Commodity,l.GoodsMicro)),supply,demand,
            militaryProcurement,primary,demandPolicy,ordinal,conversion,betaNumerator,betaDenominator,
            excludedBirths,settledOwners);

    // Consumption-only boundary: native and provincial settlement can
    // supply actual buyer/site/item quantities without fabricating any
    // fine producer-to-buyer accounting lines.
    internal static SuefNutritionReading ReadClosingNutritionFromReceipts(WorldState state,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,
        IEnumerable<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro)> receipts,
        IReadOnlyList<FoundationPhysicalSupplyLot> supply,
        IReadOnlyList<FoundationPhysicalCommodityDemandLine> demand,
        IReadOnlyList<SuefMilitaryUnitDemand> militaryProcurement,
        SuefPrimaryProduction? primary,FoundationActivityCommodityDemandPolicy demandPolicy,
        ulong ordinal,ulong conversion,ulong betaNumerator,ulong betaDenominator,int excludedBirths,
        IReadOnlyDictionary<PhysicalWorkerId,CivilizationId>? settledOwners=null)
    {
        if(conversion==0UL || betaDenominator==0UL)
            throw new ArgumentOutOfRangeException(nameof(conversion));
        var foods=Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i)).ToArray();
        if(primary is null || !foods.All(demandPolicy.Commodities.Contains))
            throw new InvalidOperationException("Nutrition requires the bound six-crop market.");
        var times=timeline.GroupBy(s=>s.Worker).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro)));
        var census=state.Workers.Workers.Where(w=>times.ContainsKey(w.Id)).Select(w=>settledOwners is null?w:
            w.WithConquestOwner(settledOwners.GetValueOrDefault(w.Id,w.Owner))).ToArray();
        if(census.Length!=times.Count || times.Values.Any(t=>t!=1_000_000UL) ||
            state.Workers.Workers.Count-census.Length!=excludedBirths)
            throw new InvalidOperationException("Nutrition must cover the closing census, excluding post-close births.");
        var intake=SuefMilitaryUnitPolicy.AttributeCivilianFood(census,
            timeline.Select(s=>(s.Worker,s.Node,(ulong)s.DurationMicro)),
            receipts,foods,
            food=>supply.Where(l=>l.Commodity==food)
                .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn)),demand,militaryProcurement);
        var grouped=intake.ToLookup(r=>r.Worker);
        var records=census.Select(w=>new FoundationWorkerEfficiencyRecord(w.Id,w.Owner,
            FoundationRootNutritionFixedPoint.Evaluate(times[w.Id],grouped[w.Id].Select(r=>
                new FoundationRootNutritionInput(r.Commodity,r.ConsumedMicro,conversion)),
                betaNumerator,betaDenominator).EfficiencyMicro)).ToArray();
        return new(ordinal,Array.AsReadOnly(intake),Array.AsReadOnly(records));
    }

    internal static SuefFirstEconomicPublication Publish(Session session,SuefTimedCloseWitness expected)
    {
        var verified=SuefTimedEconomicClose.ReplayAndVerify(session,expected);
        return PublishVerified(verified);
    }

    internal static SuefFirstEconomicPublication PublishVerified(SuefTimedEconomicClose verified)
    {
        var result=verified.Economic.Result;
        var credits=result.Accounting.Accounts.ToDictionary(a=>a.Civilization,
            a=>a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled);
        if (credits.Values.Any(c=>c.Sign<0) ||
            credits.Values.Aggregate(BigInteger.Zero,(sum,c)=>sum+c)!=result.Market.TreasuryCreditScaled)
            throw new InvalidOperationException("Verified credits do not reconcile.");
        var energy=verified.Witness.Electrical;
        if(energy is not null)
            foreach(var finance in energy.Close.Finances)credits[finance.Owner]+=finance.CreditScaled;
        var ending=verified.Physical.Ending;
        var code=verified.Economic.Policy.Cargo.CargoUnitCode;
        var digest=EvidenceDigest(verified.Witness,verified.EffectiveProvider);
        var maintenance=verified.Physical.InstalledDemand is not null?SuefRealizedMaintenance.Read(verified):null;
        var tracking=SuefCapitalTrackingPublication.Advance(verified,maintenance);
        var state=verified.Economic.Ordinal==1UL
            ? ending.PublishVerifiedSuefFirstClose(code,credits,digest,tracking)
            : ending.PublishVerifiedSuefNextClose(verified.Economic.Ordinal,code,credits,digest,tracking,
                energy is null?null:SuefElectricalTurn.CapitalProjects(energy.Installation,ending.Treasury));
        if(ending.HumanEfficiency is { } efficiency)
        {
            if(!ReferenceEquals(verified.Physical.Beginning.HumanEfficiency,efficiency) ||
                efficiency.SourceCycle!=verified.Economic.Ordinal-1UL)
                throw new InvalidOperationException("Nutrition requires exact prior-close efficiency.");
            var reading=ReadClosingNutrition(state,verified.Witness,verified.Economic.Ordinal,
                efficiency.SubsistenceMicroPerWholeGood,efficiency.BetaNumerator,efficiency.BetaDenominator,0);
            state=state.RecordAuditedHumanEfficiency(reading.SourceCycle,reading.Records);
        }
        if(verified.EffectiveProvider.PurchasedGrowth is { } growth)
            state=state.PublishVerifiedSuefGrowth(ending,verified.EffectiveProvider.Geography,growth.InitialMoneyMicro,
                verified.Witness.GrowthReservations.ToDictionary(r=>r.Owner,r=>r.MoneyMicro),
                verified.Witness.GrowthReservations.ToDictionary(r=>r.Owner,r=>(IReadOnlyList<PhysicalWorkerId>)
                    Array.AsReadOnly(r.Parents.Select(p=>p.Worker).ToArray())));
        var sustainability=maintenance is null?null:SuefSustainabilityPressure.Read(verified,state,maintenance);
        bool settleFinance=verified.EffectiveProvider.SettleExperimentalMaintenance;
        if(ending.Revision!=0UL && ending.Treasury.LastSuefMaintenanceSettlementCycleOrdinal.HasValue!=settleFinance)
            throw new InvalidOperationException("Cannot change maintenance settlement authority after the first close.");
        if(settleFinance)
        {
            if(sustainability is null) throw new InvalidOperationException("Finance requires verified maintenance.");
            var before=state.Treasury;
            state=state.PublishVerifiedSuefMaintenance(sustainability.Finances.ToDictionary(f=>f.Owner,f=>f.BurdenScaled));
            foreach(var row in sustainability.Finances)
            {
                var account=state.Treasury.Get(row.Owner);
                if(account.CashScaled!=row.NetBalanceScaled ||
                    account.TotalSuefMaintenanceDebitsScaled-before.Get(row.Owner).TotalSuefMaintenanceDebitsScaled!=row.BurdenScaled)
                    throw new InvalidOperationException("Verified realized maintenance debit does not reconcile.");
            }
        }
        if(verified.EffectiveProvider.IndustrialEffects is { } industry)
        {
            if(sustainability is null)throw new InvalidOperationException("Industrial loss requires settled maintenance.");
            state=state.PublishVerifiedSuefIndustrialLoss(industry.Close(verified.Physical.Beginning,verified.Physical.Ending,sustainability.Materials));
        }
        if(verified.EffectiveProvider.MilitaryUnits is {LossInertia:not null} military)
        {
            if(sustainability is null)throw new InvalidOperationException("Military loss requires settled maintenance.");
            state=state.PublishVerifiedSuefMilitaryLoss(military.Close(verified.Physical.Beginning,verified.Physical.Ending,sustainability.Materials));
        }
        var finalEconomic=verified.Economic;
        IReadOnlyList<SuefMilitaryGroundTraversal> postCombat=Array.Empty<SuefMilitaryGroundTraversal>();
        if(verified.EffectiveProvider.MilitaryUnits is {SimultaneousCombat:true} simultaneous)
        {
            if(verified.Witness.MilitaryEngagements.Count!=0 || verified.Witness.MilitaryContacts.Count!=0)
            {
                var beforeCombat=state.Warfare.Units;
                state=state.PublishVerifiedSuefMilitaryLoss(SuefSimultaneousCombat.Resolve(state.Warfare.Units,
                    verified.Physical.Beginning.Warfare.Units,verified.Witness.MilitaryEngagements,
                    verified.Witness.MilitaryContacts,verified.Witness.MilitaryInfrastructure.Select(o=>o.Unit),simultaneous,
                    verified.Witness.MilitaryRetaliations,
                    tile=>verified.EffectiveProvider.Geography.Surface.TerrainAt(tile.FineStrategicCellId),
                    simultaneous.Environment?.PhysicalCover==true?
                        tile=>simultaneous.Environment.Cover(verified.EffectiveProvider.Geography.Surface,tile):null));
                if(simultaneous.AdvanceAfterVictory)
                {
                    var advances=SuefPostCombatAdvance.Resolve(beforeCombat,state.Warfare.Units,
                        verified.Physical.DeferredMilitaryAdvances,verified.Witness.MilitaryContacts,simultaneous.GroundCapacity);
                    string? finalDigest=null;
                    if(verified.EffectiveProvider.Policy.RiverLoadCongestion&&advances.Count!=0)
                    {
                        var candidates=verified.Physical.DeferredGroundTraversals.ToDictionary(t=>t.Unit);
                        postCombat=Array.AsReadOnly(advances.Select(u=>candidates[u.Id]).OrderBy(t=>t.Unit.Value).ToArray());
                        finalEconomic=verified.Economic.CompleteGroundAdvances(verified.PriorLogisticsHistory,postCombat);
                        finalDigest=EvidenceDigest(verified.Witness with {History=finalEconomic.History,
                            MilitaryGroundTraversals=Array.AsReadOnly(verified.Witness.MilitaryGroundTraversals.Concat(postCombat).ToArray())},
                            verified.EffectiveProvider);
                    }
                    state=state.PublishVerifiedSuefMilitaryAdvances(advances,simultaneous.GroundCapacity,finalDigest);
                }
            }
        }
        else if(verified.Witness.MilitaryEngagements.Count!=0)
        {
            var combat=verified.EffectiveProvider.MilitaryUnits?.Combat??throw new InvalidOperationException("Missing verified combat policy.");
            state=state.PublishVerifiedSuefMilitaryLoss(combat.Resolve(state.Warfare.Units,verified.Witness.MilitaryEngagements,verified.EffectiveProvider.MilitaryUnits));
        }
        if(verified.EffectiveProvider.MilitaryUnits?.MilitaryExploration==true)
            state=state.PublishVerifiedSuefMilitaryExploration(verified.EffectiveProvider.Geography);
        IReadOnlyDictionary<PhysicalWorkerId,CivilizationId>? settledOwners=null;
        if(verified.EffectiveProvider.MilitaryUnits is {PersistentConquest:true} conquest)
        {
            if(conquest.CaptureWorkers)settledOwners=ending.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
            state=state.PublishVerifiedSuefConquests(verified.EffectiveProvider.Geography,conquest.CaptureWorkers,conquest.CaptureIndustry,conquest.CaptureProductive,conquest.CaptureGenerators,conquest.CaptureEdges,verified.Physical.LandArrivals);
            if(conquest.CaptureWorkers)state=state.CompleteVerifiedConquestLifecycle();
        }
        var publication=new SuefFirstEconomicPublication(state,verified.Witness,finalEconomic,
            maintenance,sustainability,verified.Physical.InstalledDemand){SettledWorkerOwners=settledOwners,PostCombatGroundTraversals=postCombat};
        var arrivals=SuefConsecutiveEconomicSession.CompletedAutomaticArrivals(verified);
        return (verified.EffectiveProvider.TerritorialProduction is {AllocateNewborns:true} &&
            verified.Witness.GrowthReservations.Count!=0) || arrivals.Count!=0
            ?SuefConsecutiveEconomicSession.AssignVerifiedNextOccupations(verified,publication,arrivals):publication;
    }

    // Deterministic evidence commitment; no policy object identity or
    // arbitrary hash code. The verified witness is retained in memory.
    // This is not a signature or a complete persisted policy manifest.
    private static string EvidenceDigest(SuefTimedCloseWitness witness,SuefBoundNaturalLogistics effectiveProvider)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("GA-SUEF-CLOSE-V12");
        writer.Write(witness.Beginning.ToString()); writer.Write(witness.Ending.ToString());
        writer.Write(witness.ScheduleDigest); writer.Write(witness.TimePolicy.EffortUnitsPerTurn);
        writer.Write(witness.CyclePolicy.Cargo.CargoUnitCode);
        // Commit both the resulting agreement policy (even if no route uses
        // it) and the accepted ordered changes to the canonical close.
        writer.Write(SuefEconomicReplayArchive.PolicyDigest(witness.TimePolicy,effectiveProvider,
            witness.Settlement,witness.CyclePolicy,tileProductivity:witness.TileProductivity));
        writer.Write(witness.ServiceOrders.Count);
        foreach(var order in witness.ServiceOrders)
        { writer.Write((byte)order.Kind); writer.Write(order.Owner.Value); writer.Write(order.Seller.Value);
          writer.Write(order.TariffMicroPerWholeCargoUnit); }
        writer.Write(witness.ActivityOrders.Count);
        foreach(var order in witness.ActivityOrders)
        { writer.Write(order.Owner.Value); writer.Write(order.Worker.Value);
          writer.Write(order.Node.FineStrategicCellId.Value); writer.Write((uint)order.Activity); }
        writer.Write(witness.ProductiveFunding.Count);
        foreach(var order in witness.ProductiveFunding)
        { writer.Write(order.Investor.Value); writer.Write(order.Target.Node.FineStrategicCellId.Value);
          writer.Write((uint)order.Target.Activity); writer.Write((uint)(order.Target.Mineral??0)); writer.Write(order.MoneyMicro); }
        writer.Write(witness.ProductiveConstruction.Count);
        foreach(var assignment in witness.ProductiveConstruction)
        { writer.Write(assignment.Worker.Value); writer.Write(assignment.ProjectId); }
        writer.Write(witness.OccupationOrders.Count);
        foreach(var order in witness.OccupationOrders)
        { writer.Write(order.Owner.Value); writer.Write(order.Worker.Value); writer.Write(order.Node.FineStrategicCellId.Value);
          writer.Write((uint)order.Occupation); writer.Write(order.Commodity.Value); }
        writer.Write(witness.AutomaticMigrationCommands.Count);
        foreach(var step in witness.AutomaticMigrationCommands)
        { writer.Write(step.Owner.Value); writer.Write(step.Worker.Value); writer.Write(step.Origin.FineStrategicCellId.Value); writer.Write(step.Target.FineStrategicCellId.Value); }
        writer.Write(witness.GrowthOrders.Count);
        foreach(var order in witness.GrowthOrders) { writer.Write(order.Owner.Value); writer.Write(order.Quantity); }
        writer.Write(witness.GrowthReservations.Count);
        foreach(var reservation in witness.GrowthReservations)
        {
            writer.Write(reservation.Owner.Value); writer.Write(reservation.PreviousPurchases);
            var bytes=reservation.MoneyMicro.ToByteArray(); writer.Write(bytes.Length); writer.Write(bytes);
            writer.Write(reservation.Parents.Count);
            foreach(var parent in reservation.Parents)
            { writer.Write(parent.Worker.Value); writer.Write(parent.Node.FineStrategicCellId.Value); }
        }
        writer.Write(witness.ReassessActive);
        writer.Write(witness.LocalEventNodes.Count);
        foreach(var node in witness.LocalEventNodes) writer.Write(node.FineStrategicCellId.Value);
        writer.Write(witness.MarketEventNodes.Count);
        foreach(var node in witness.MarketEventNodes) writer.Write(node.FineStrategicCellId.Value);
        writer.Write(witness.LogisticsEventNodes.Count);
        foreach(var node in witness.LogisticsEventNodes) writer.Write(node.FineStrategicCellId.Value);
        writer.Write(witness.ClosedWork.Count);
        foreach(var work in witness.ClosedWork)
        {
            writer.Write(work.Owner.Value); writer.Write(work.Node.FineStrategicCellId.Value);
            writer.Write(work.StartMicro); writer.Write(work.DurationMicro);
        }
        writer.Write(witness.AdmittedTerminals.Count);
        foreach(var terminal in witness.AdmittedTerminals)
        {
            writer.Write(terminal.Seller.Value); writer.Write(terminal.Access.Land.Value);
            writer.Write((uint)terminal.Access.Water.Kind); writer.Write(terminal.Access.Water.Ordinal);
        }
        void Money(BigInteger n) { var bytes=n.ToByteArray(); writer.Write(bytes.Length); writer.Write(bytes); }
        writer.Write(witness.Lines.Count);
        foreach(var row in witness.Lines)
        {
            writer.Write(row.DeliveryOrdinal); writer.Write(row.Seller.Value); writer.Write(row.Buyer.Value);
            writer.Write(row.SourceTile.FineStrategicCellId.Value); writer.Write(row.BuyerTile.FineStrategicCellId.Value);
            writer.Write(row.Commodity.Value); writer.Write(row.GoodsMicro); writer.Write(row.MarketPriceMicroPerWholeGood);
            Money(row.GrossScaled); Money(row.PhysicalFreightScaled); Money(row.ExternalTollsScaled);
            Money(row.SellerTaxScaled); Money(row.SellerNetScaled);
        }
        var history=witness.History;
        writer.Write(history.SeaReference);
        var surcharges=history.ReadSurcharges();
        writer.Write(surcharges.Count);
        foreach(var row in surcharges.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {
            writer.Write((byte)row.Key.Kind); writer.Write(row.Key.Primary); writer.Write(row.Key.Secondary);
            writer.Write(row.Value.Forward); writer.Write(row.Value.Reverse);
        }
        var residuals=history.ReadResiduals();
        writer.Write(residuals.Count);
        foreach(var row in residuals.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {
            writer.Write((byte)row.Key.Kind); writer.Write(row.Key.Primary); writer.Write(row.Key.Secondary);
            writer.Write(row.Value); writer.Write(history.References[row.Key]);
        }
        writer.Write(history.Profiles.Count);
        foreach(var p in history.Profiles)
        {
            writer.Write((byte)p.Resource.Kind); writer.Write(p.Resource.Primary); writer.Write(p.Resource.Secondary);
            writer.Write(p.ForwardFreeHalfMicro); writer.Write(p.ReverseFreeHalfMicro);
            writer.Write(p.NaturalReferenceCargoMicro); writer.Write(p.PrimitiveSensitivityMicro);
            writer.Write(p.ActivatedCapitalMoneyMicro); writer.Write(p.ReferenceConstructionMoneyMicro.HasValue);
            if(p.ReferenceConstructionMoneyMicro.HasValue) writer.Write(p.ReferenceConstructionMoneyMicro.Value);
        }
        if(witness.Provider.Electrical?.ManualOrders==true)
            SuefElectricalOrderEncoding.Write(writer,witness.ElectricalFunding,witness.ElectricalWork);
        if(witness.Electrical is { } electrical)writer.Write(electrical.Digest());
        if(witness.Provider.IndustrialWorkMoneyMicro.HasValue)
            SuefIndustrialOrderEncoding.Write(writer,witness.IndustrialFunding,witness.IndustrialWork);
        if(effectiveProvider.MilitaryUnits is not null)
        {
            SuefMilitaryUnitPolicy.WriteOrders(writer,witness.MilitaryPurchases);
            if(effectiveProvider.MilitaryUnits.GroundEffortUnitsPerTurn.HasValue)
            {
                bool qualifiedMoves=witness.MilitaryMoves.Any(o=>o.IsQualified);
                if(qualifiedMoves)writer.Write("GA-SUEF-QUALIFIED-MILITARY-MOVES-V1");
                SuefMilitaryUnitPolicy.WriteMoves(writer,witness.MilitaryMoves,qualifiedMoves);
            }
            if(effectiveProvider.MilitaryUnits.Combat is not null)
                SuefMilitaryCombatPolicy.WriteOrders(writer,witness.MilitaryEngagements);
            if(effectiveProvider.MilitaryUnits.Combat?.UseRuntimeDiplomacy==true)
                SuefMilitaryCombatPolicy.WriteHostility(writer,witness.MilitaryHostility);
            if(effectiveProvider.MilitaryUnits.Combat?.InfrastructureDamageMicro.HasValue==true)
                SuefMilitaryInfrastructureDamage.WriteOrders(writer,witness.MilitaryInfrastructure);
            if(effectiveProvider.MilitaryUnits.SimultaneousGroundMovement)
            {
                writer.Write(witness.MilitaryContacts.Count);
                foreach(var c in witness.MilitaryContacts){writer.Write(c.First.Value);writer.Write(c.Second.Value);}
            }
            if(effectiveProvider.Policy.RiverLoadCongestion)
            {
                writer.Write(witness.MilitaryGroundTraversals.Count);
                foreach(var row in witness.MilitaryGroundTraversals)
                {writer.Write(row.Unit.Value);writer.Write(row.Owner.Value);writer.Write(row.Edge.FineStrategicEdgeId.Value);writer.Write(row.CargoMicro);}
                bool qualifiedBank=witness.MilitaryCoastalTraversals.Any(t=>t.Access.Water.Kind==FoundationAquaticLocationKind.RiverEdge);
                if(qualifiedBank)writer.Write("GA-SUEF-QUALIFIED-MILITARY-BANK-TRAVERSALS-V1");
                writer.Write(witness.MilitaryCoastalTraversals.Count);
                foreach(var row in witness.MilitaryCoastalTraversals)
                {writer.Write(row.Unit.Value);writer.Write(row.Owner.Value);writer.Write(row.Access.Land.Value);
                 if(qualifiedBank)writer.Write((byte)row.Access.Water.Kind);
                 writer.Write(row.Access.Water.Ordinal);writer.Write(row.CargoMicro);writer.Write(row.Embarking);}
                if(witness.MilitaryNauticalTraversals.Count!=0)
                {
                    writer.Write("GA-SUEF-MILITARY-NAUTICAL-TRAVERSALS-V1");
                    writer.Write(witness.MilitaryNauticalTraversals.Count);
                    foreach(var row in witness.MilitaryNauticalTraversals)
                    {
                        writer.Write(row.Unit.Value);writer.Write(row.Owner.Value);
                        writer.Write((byte)row.From.Kind);writer.Write(row.From.Ordinal);
                        writer.Write((byte)row.To.Kind);writer.Write(row.To.Ordinal);
                        writer.Write((byte)row.Resource.Kind);writer.Write(row.Resource.Primary);writer.Write(row.Resource.Secondary);
                        writer.Write(row.Downstream);writer.Write(row.CargoMicro);
                    }
                }
            }
            if(effectiveProvider.MilitaryUnits.GroundRangeEnabled)
                SuefMilitaryCombatPolicy.WriteOrders(writer,witness.MilitaryRetaliations);
            bool qualified=witness.MilitaryDemand.Concat(witness.UnreachableMilitaryDemand)
                .Concat(witness.MilitaryLastLeg.Select(r=>r.Need)).Any(d=>d.Remote?.Position.River.HasValue==true)
                ||witness.MilitaryLastLeg.Any(r=>r.AquaticRoute is not null);
            // Old tile-only evidence remains byte-identical. A qualified
            // witness gets an explicit marker and tagged remote positions.
            if(qualified)writer.Write("GA-SUEF-QUALIFIED-MILITARY-SUPPLY-V1");
            void Remote(SuefMilitaryUnitDemand d)
            {
                if(effectiveProvider.MilitaryUnits.Supply?.TemporalSupply!=true)return;
                writer.Write(d.Remote is not null);
                if(d.Remote is { } r)
                {
                    if(qualified)SuefMilitaryPositionEncoding.Write(writer,r.Position);
                    else writer.Write(r.Tile.FineStrategicCellId.Value);
                    writer.Write(r.Air);
                }
            }
            writer.Write(witness.MilitaryDemand.Count);
            foreach(var d in witness.MilitaryDemand)
            {writer.Write(d.Unit.Value);writer.Write(d.Owner.Value);writer.Write(d.Node.FineStrategicCellId.Value);
                writer.Write(d.Province.Value);writer.Write(d.Item.Value);writer.Write(d.DemandMicro);Remote(d);}
            if(effectiveProvider.MilitaryUnits.Supply?.SettleSeaFreight==true)
            {
                writer.Write(witness.MilitaryLastLeg.Count);
                foreach(var r in witness.MilitaryLastLeg)
                {
                    var d=r.Need;writer.Write(d.Unit.Value);writer.Write(d.Owner.Value);writer.Write(d.Node.FineStrategicCellId.Value);
                    writer.Write(d.Province.Value);writer.Write(d.Item.Value);writer.Write(d.DemandMicro);Remote(d);writer.Write(r.Hops);writer.Write(r.Air);
                    writer.Write(r.Port is not null);
                    if(r.Port is { } p){writer.Write(p.Edge.FineStrategicEdgeId.Value);writer.Write(p.Capital);}
                    if(effectiveProvider.MilitaryUnits.Supply.SharedSeaHistory)
                    {
                        writer.Write(r.Path?.Water.Count??0);
                        if(r.Path is { } path)foreach(var tile in path.Water)writer.Write(tile.FineStrategicCellId.Value);
                    }
                    if(qualified)
                    {
                        writer.Write(r.AquaticRoute is not null);
                        if(r.AquaticRoute is { } route)SuefMilitaryPositionEncoding.WriteSupplyRoute(writer,route);
                    }
                }
            }
            if(effectiveProvider.MilitaryUnits.Supply?.NativeProcurement==true)
            {
                writer.Write(witness.UnreachableMilitaryDemand.Count);
                foreach(var d in witness.UnreachableMilitaryDemand)
                {writer.Write(d.Unit.Value);writer.Write(d.Owner.Value);writer.Write(d.Node.FineStrategicCellId.Value);
                    writer.Write(d.Province.Value);writer.Write(d.Item.Value);writer.Write(d.DemandMicro);Remote(d);}
            }
        }
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
