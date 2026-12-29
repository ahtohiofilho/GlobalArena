using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Actual first civilian publication on a private ending fork. Derive the
// complete proposal internally; never accept an imported cash, food,
// observation or history row. This is not a persisted replay archive.
internal sealed partial class SuefRecomposedFirstPublication : ISuefRecomposedPhysicalPrior
{
    private readonly Session _accepted;
    internal WorldState State=>_accepted.Current;
    WorldState ISuefRecomposedPhysicalPrior.State=>State;
    FoundationTileSpecializationState ISuefRecomposedPhysicalPrior.Specialization=>Specialization;
    FoundationElectricalInstallation? ISuefRecomposedPhysicalPrior.ElectricalInstallation=>Close.Physical.ElectricalInstallation;
    IReadOnlyList<FoundationPriorNodeWork> ISuefRecomposedPhysicalPrior.ClosedWork=>Close.ClosedWork;
    internal ulong NamingWorldSeed=>_provider.World.Donor.PhysicalIdentity.Seed;
    internal WorldStateHash Hash {get;}
    // Derived naming history; not a new territorial or canonical hash field.
    internal SuefProvincePresenceHistory? ProvincePresence {get;private set;}
    internal SuefLearnedProvinceNames LearnedProvinceNames {get;private set;}=SuefLearnedProvinceNames.Empty;
    // Lightweight accepted batches only, never retain previous world states.
    internal SuefExactCivilianReplayArchive.Entry? ReplayTail {get;private set;}
    internal SuefRecomposedEconomicClose Close {get;}
    internal bool ElectricalConstructionEnabled=>_provider.ElectricalConstruction is not null;
    internal bool IndustrialConstructionEnabled=>_provider.IndustrialConstructionRate is not null;
    internal SuefNutritionReading? Nutrition {get;}
    internal FoundationTileSpecializationState Specialization {get;}
    internal SuefRealizedMaintenance.Reading? Maintenance {get;}
    internal SuefSustainabilityPressure.Reading? Sustainability {get;}
    internal IReadOnlyList<SuefIndustrialOperatingCapacity.Reading> ReadIndustrialOperatingCapacity(CivilizationId owner)
        =>SuefIndustrialOperatingCapacity.Read(State,owner,_provider.IndustrialMaintenance,Maintenance);
    // Planning only: the recomposed session has not activated unit purchases.
    internal IReadOnlyList<SuefMilitaryIndustry.Throughput> PlanIndustrialOperatingThroughput(
        IReadOnlyDictionary<uint,SuefMilitaryUnitDefinition> definitions,IReadOnlyList<SuefMilitaryPurchaseOrder> orders)
    {
        var rows=orders.Select(o=>o.Owner).Distinct().ToDictionary(o=>o,ReadIndustrialOperatingCapacity);
        var installed=rows.ToDictionary(p=>p.Key,p=>(IReadOnlyList<SuefMilitaryIndustryCapacity>)
            p.Value.Select(x=>x.Installed).ToArray());
        var available=rows.SelectMany(p=>p.Value.Select(x=>(Key:(p.Key,x.Installed.Node,x.Installed.Family),x.Available)))
            .ToDictionary(p=>p.Key,p=>p.Available);
        return SuefMilitaryIndustry.PlanThroughput(installed,definitions,orders,available);
    }
    internal IReadOnlyList<SuefGrowthPurchaseReservation> GrowthReservations {get;}
    private readonly SuefPhysicalCalendarPolicy _time;
    private readonly SuefRecomposedCalendarProvider _provider;
    private readonly FoundationAuthoritativeEconomicSettlementPolicy _settlement;
    private readonly SuefEconomicCyclePolicy _policy;
    internal Session Fork()=>_accepted.Fork();

    // Immutable branch continuation: each accepted result can be forked
    // deterministically without crediting its previous treasury twice.
    internal SuefRecomposedFirstPublication Advance(IEnumerable<SuefFounderStep> commands,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefGrowthPurchaseOrder>? growthOrders=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null)
        =>PublishCore(Fork(),commands,_time,_provider,_settlement,_policy,this,productiveFunding,productiveConstruction,
            edgeFunding,edgeConstruction,growthOrders,occupationOrders:occupationOrders,
            electricalFunding:electricalFunding,electricalWork:electricalWork,
            industrialFunding:industrialFunding,industrialWork:industrialWork);

    private SuefRecomposedFirstPublication(Session accepted,SuefRecomposedEconomicClose close,SuefNutritionReading? nutrition,
        FoundationTileSpecializationState specialization,SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        SuefRealizedMaintenance.Reading? maintenance,SuefSustainabilityPressure.Reading? sustainability,
        IReadOnlyList<SuefGrowthPurchaseReservation> growthReservations)
    {
        _accepted=accepted;Close=close;Nutrition=nutrition;Specialization=specialization;
        Maintenance=maintenance;Sustainability=sustainability;GrowthReservations=growthReservations;
        _time=time;_provider=provider;_settlement=settlement;_policy=policy;
        Hash=new CanonicalWorldStateHasher().Compute(State);
    }

    internal static SuefRecomposedFirstPublication Publish(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy)
        =>PublishCore(session,commands,time,provider,settlement,policy,null);

    private static SuefRecomposedFirstPublication PublishCore(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        SuefRecomposedFirstPublication? previous,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefGrowthPurchaseOrder>? growthOrders=null,PhysicalWorkerId? hypotheticalParent=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null)
    {
        if(provider.NaturalCollectionCandidate)
            throw new ArgumentException("Collection candidate is qualified only by provincial publication.");
        var funding=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var work=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var roads=edgeFunding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var roadWork=edgeConstruction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var purchases=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var energyFunding=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        var factories=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        var steps=commands.ToArray();
        if(occupations.Length!=0)
        {
            // This increment admits one collective stationary conversion,
            // without mixing it with movement, purchases or construction.
            if(previous is null||steps.Length!=0||funding.Length!=0||work.Length!=0||
                roads.Length!=0||roadWork.Length!=0||purchases.Length!=0||hypotheticalParent.HasValue||energyFunding.Length!=0||energyWork.Length!=0||factories.Length!=0||factoryWork.Length!=0)
                throw new ArgumentException("Conversion requires a separate accepted stationary close.");
            previous.RequireCollectiveConversion(occupations);
            occupations=occupations.OrderBy(o=>o.Worker.Value).ToArray();
        }
        if(provider.PurchasedGrowth is null&&(purchases.Length!=0||session.Current.PurchasedDemography.IsInitialized))
            throw new InvalidOperationException("Purchased growth is not enabled.");
        if(hypotheticalParent.HasValue&&(previous is null||purchases.Length!=1||purchases[0].Quantity!=1UL||
            funding.Length!=0||work.Length!=0||roads.Length!=0||roadWork.Length!=0||energyFunding.Length!=0||energyWork.Length!=0||factories.Length!=0||factoryWork.Length!=0))
            throw new InvalidOperationException("Hypothetical growth requires a stationary single-purchase branch.");
        var close=SuefRecomposedEconomicClose.Evaluate(session,steps,time,provider,settlement,policy,previous,funding,work,roads,roadWork,occupations,energyFunding,energyWork,factories,factoryWork);
        var ending=close.Physical.Ending;
        ulong ordinal=close.Economic.Ordinal;
        var reservations=Array.Empty<SuefGrowthPurchaseReservation>();
        if(provider.PurchasedGrowth is { } price)
        {
            var beginning=close.Physical.Beginning;
            var ledger=beginning.PurchasedDemography;
            if(!ledger.IsInitialized)
            {
                if(beginning.Revision!=0UL)throw new InvalidOperationException("Missing purchased growth history.");
                ledger=FoundationPurchasedDemographyRuntimeState.CreateOpening(beginning.Civilizations.Civilizations
                    .Select(owner=>(owner,(ulong)beginning.Workers.Workers.Count(w=>w.Owner==owner))),
                    price.InitialMoneyMicro,1UL);
            }
            if(ledger.InitialMoneyMicro!=price.InitialMoneyMicro)
                throw new InvalidOperationException("Purchased growth price changed.");
            reservations=(hypotheticalParent is { } representative?
                SuefPurchasedGrowthAdmission.PlanHypotheticalRecomposed(close.Physical,provider.World,ledger,purchases.Single(),representative):
                SuefPurchasedGrowthAdmission.PlanRecomposed(close.Physical,provider.World,ledger,purchases))
                .Reservations.ToArray();
        }
        var growthDebits=reservations.ToDictionary(row=>row.Owner,
            row=>row.MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        var priorSpecialization=previous?.Specialization??FoundationTileSpecializationState.FromFounders(
            provider.Binding.SuefPhysicalParameters!.Value,close.Physical.Beginning.Workers.Workers);
        var specialization=SuefTileSpecializationAdmission.AdvanceRecomposed(priorSpecialization,close.Physical);
        if(funding.Any(order=>specialization.Read(order.Target.Node) is not null&&!specialization.UsesCapital(order.Target)))
            throw new InvalidOperationException("New funding conflicts with verified closing specialization.");
        SuefNutritionReading? nutrition=null;
        if(ending.HumanEfficiency is { } efficiency)
        {
            if(!ReferenceEquals(close.Physical.Beginning.HumanEfficiency,efficiency)||efficiency.SourceCycle!=ending.Revision)
                throw new InvalidOperationException("Require actual prior nutrition.");
            nutrition=SuefFirstEconomicPublication.ReadClosingNutritionCore(ending,close.Physical.Timeline,
                close.Economic.Result.Accounting.Lines,close.Physical.Market.SupplyLots,
                close.Physical.Market.DemandByCivilization,Array.Empty<SuefMilitaryUnitDemand>(),
                provider.Primary,settlement.Demand,ordinal,efficiency.SubsistenceMicroPerWholeGood,
                efficiency.BetaNumerator,efficiency.BetaDenominator,0);
        }
        var maintenance=close.Physical.InstalledDemand is null?null:SuefRealizedMaintenance.ReadRecomposed(close);
        var tracking=SuefRecomposedMaintenance.Advance(close,provider,maintenance);
        var sustainability=maintenance is null?null:SuefRecomposedMaintenance.ReadFinance(close,maintenance,growthDebits);
        var industrialLoss=provider.IndustrialEffects?.Close(close.Physical.Beginning,ending,
            sustainability?.Materials??throw new InvalidOperationException("Missing industrial material receipts."));
        var electricalLoss=provider.ElectricalMaintenance?.Close(close.Physical.Beginning.Treasury,ending.Treasury,
            maintenance??throw new InvalidOperationException("Missing electrical maintenance receipts."));
        var digest=EvidenceDigest(close,time,settlement,policy,nutrition,specialization,funding,work,
            provider,tracking,sustainability,roads,roadWork,reservations,occupations,energyFunding,energyWork,factories,factoryWork,industrialLoss,electricalLoss);
        var state=previous is null?ending.PublishVerifiedSuefFirstClose(policy.Cargo.CargoUnitCode,close.Credits,digest,tracking):
            ending.PublishVerifiedSuefNextClose(ordinal,policy.Cargo.CargoUnitCode,close.Credits,digest,tracking,
                close.Physical.ElectricalInstallation is null?null:ending.Treasury.SuefElectricalProjects);
        if(nutrition is not null)state=state.RecordAuditedHumanEfficiency(ordinal,nutrition.Records);
        if(provider.PurchasedGrowth is { } growth)
            state=state.PublishVerifiedSuefGrowthRecomposed(ending,provider.World,growth.InitialMoneyMicro,
                reservations.ToDictionary(row=>row.Owner,row=>row.MoneyMicro),
                reservations.ToDictionary(row=>row.Owner,row=>(IReadOnlyList<PhysicalWorkerId>)
                    Array.AsReadOnly(row.Parents.Select(p=>p.Worker).ToArray())));
        if(provider.SettleMaintenance)
        {
            if(sustainability is null)throw new InvalidOperationException("Maintenance requires actual receipts.");
            state=state.PublishVerifiedSuefMaintenance(sustainability.Finances.ToDictionary(r=>r.Owner,r=>r.BurdenScaled));
        }
        if(industrialLoss is not null)state=state.PublishVerifiedSuefIndustrialLoss(industrialLoss);
        if(electricalLoss is not null)state=state.PublishVerifiedSuefElectricalLoss(electricalLoss);
        foreach(var row in close.Credits)
        {
            var debit=funding.Where(f=>f.Investor==row.Key).Aggregate(BigInteger.Zero,
                (sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro))+
                roads.Where(f=>f.Investor==row.Key).Aggregate(BigInteger.Zero,
                    (sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro))+
                energyFunding.Where(f=>f.Owner==row.Key).Aggregate(BigInteger.Zero,
                    (sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro))+
                factories.Where(f=>f.Owner==row.Key).Aggregate(BigInteger.Zero,
                    (sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro));
            var prior=previous?.State.Treasury.Get(row.Key);
            var account=state.Treasury.Get(row.Key);
            var burden=provider.SettleMaintenance?sustainability!.Finances.Single(r=>r.Owner==row.Key).BurdenScaled:BigInteger.Zero;
            var growthDebit=growthDebits.GetValueOrDefault(row.Key);
            if(account.CashScaled!=row.Value+(prior?.CashScaled??BigInteger.Zero)-debit-burden-growthDebit||
                account.TotalDemographicPurchaseDebitsScaled!=(prior?.TotalDemographicPurchaseDebitsScaled??BigInteger.Zero)+growthDebit||
                account.TotalSuefMaintenanceDebitsScaled!=(prior?.TotalSuefMaintenanceDebitsScaled??BigInteger.Zero)+burden||
                account.TotalInfrastructureInvestmentScaled!=(prior?.TotalInfrastructureInvestmentScaled??BigInteger.Zero)+debit)
                throw new InvalidOperationException("Published balance and investment must reconcile to actual receipts and funding.");
        }
        var accepted=close.Physical.ForkPublished(state,verifiedGrowth:reservations);
        if(!ReferenceEquals(session.Current,close.Physical.Beginning))
            throw new InvalidOperationException("Source changed during first publication.");
        var publication=new SuefRecomposedFirstPublication(accepted,close,nutrition,specialization,time,provider,settlement,
            policy,maintenance,sustainability,Array.AsReadOnly(reservations));
        var presence=previous is null?SuefProvincePresenceHistory.Begin(provider.World,close.Physical.Beginning):
            previous.ProvincePresence;
        publication.ProvincePresence=presence?.Advance(close.Physical,state);
        if(publication.ProvincePresence is { } named)
        {
            var learned=previous?.LearnedProvinceNames??SuefLearnedProvinceNames.Empty;
            // Genesis knowledge is exactly the founders' initial scout rings.
            // Observe against the genesis ledger before any later naming.
            if(previous is null)
                learned=learned.Observe(presence!.Assignment,close.Physical.Beginning.SuefExploration!.Observations
                    .SelectMany(o=>o.KnownTiles.Select(t=>(o.Owner,presence.ProvinceOf(t)))));
            var visibility=SuefVisibilitySnapshot.BuildRecomposed(publication,provider.World);
            publication.LearnedProvinceNames=learned.Observe(named.Assignment,state.Civilizations.Civilizations
                .SelectMany(o=>visibility.For(o).Visible.Select(t=>(o,named.ProvinceOf(t)))));
        }
        // Hypothetical growth branches cannot become a durable accepted
        // command journal. A descendant of such a branch remains ineligible.
        if(policy.ExactCivilianMarket&&!hypotheticalParent.HasValue&&(previous is null||previous.ReplayTail is not null))
            publication.ReplayTail=new(previous?.ReplayTail,close.Physical.Before,publication.Hash,
                new(Array.AsReadOnly(steps),Array.AsReadOnly(funding),Array.AsReadOnly(work),
                    Array.AsReadOnly(roads),Array.AsReadOnly(roadWork),Array.AsReadOnly(purchases),Array.AsReadOnly(occupations))
                    {ElectricalFunding=Array.AsReadOnly(energyFunding),ElectricalWork=Array.AsReadOnly(energyWork),
                     IndustrialFunding=Array.AsReadOnly(factories),IndustrialWork=Array.AsReadOnly(factoryWork)});
        return publication;
    }

    // Distinct in-memory evidence domain. Not a signature or complete
    // persisted policy manifest. Bind actual inputs, receipts and memory
    // to the opening and ending hashes and the selected clock.
    private static string EvidenceDigest(SuefRecomposedEconomicClose close,SuefPhysicalCalendarPolicy time,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,SuefNutritionReading? nutrition,
        FoundationTileSpecializationState specialization,IReadOnlyList<SuefProductiveFundingOrder> funding,
        IReadOnlyList<FoundationProductiveWorkerAssignment> work,SuefRecomposedCalendarProvider provider,
        SuefSurvivingCapitalLedger? tracking,SuefSustainabilityPressure.Reading? sustainability,
        IReadOnlyList<SuefEdgeFundingOrder> roads,IReadOnlyList<FoundationConstructionWorkerAssignment> roadWork,
        IReadOnlyList<SuefGrowthPurchaseReservation> growth,IReadOnlyList<SuefLocalOccupationOrder> occupations,
        IReadOnlyList<SuefElectricalFundingOrder> electricalFunding,IReadOnlyList<SuefElectricalWorkOrder> electricalWork,
        IReadOnlyList<SuefIndustrialFundingOrder> industrialFunding,IReadOnlyList<SuefIndustrialWorkOrder> industrialWork,
        IReadOnlyList<SuefIndustrialCapitalProject>? industrialLoss,IReadOnlyList<SuefElectricalCapitalProject>? electricalLoss)
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.UTF8,true);
        void Money(BigInteger n){var bytes=n.ToByteArray();w.Write(bytes.Length);w.Write(bytes);}
        w.Write(policy.ExactCivilianMarket?
            (provider.PurchasedGrowth is null?"GA-SUEF-RECOMPOSED-CIVILIAN-CLOSE-V9":"GA-SUEF-RECOMPOSED-CIVILIAN-CLOSE-V10"):
            (provider.PurchasedGrowth is null?"GA-SUEF-RECOMPOSED-CIVILIAN-CLOSE-V7":"GA-SUEF-RECOMPOSED-CIVILIAN-CLOSE-V8"));
        if(policy.ExperimentalShorelineMarket)
            w.Write("GA-SUEF-EXPERIMENTAL-SHORELINE-PUBLICATION-V2");
        if(provider.ElectricalConstruction is { } electrical)
        {
            w.Write("GA-SUEF-RECOMPOSED-ELECTRICAL-CONSTRUCTION-V1");
            w.Write(SuefNaturalEnergyGeography.RecomposedAlgorithmVersion);
            electrical.WriteIdentity(w);
            SuefElectricalOrderEncoding.Write(w,electricalFunding,electricalWork);
            if(close.Electrical is { } operation)
            {
                w.Write("GA-SUEF-RECOMPOSED-ELECTRICAL-OPERATION-V1");
                w.Write(operation.Digest());
                if(provider.ElectricalMaintenance is { } upkeep)
                {
                    upkeep.WriteIdentity(w);
                    var rows=electricalLoss??throw new InvalidOperationException("Missing electrical loss evidence.");
                    w.Write(rows.Count);
                    foreach(var p in rows){w.Write(p.GeneratorId);w.Write(p.Edge?.FineStrategicEdgeId.Value??0UL);w.Write(p.LostMoneyMicro);Money(p.LossResidual);}
                }
                if(provider.ElectricalCooling is { } cooling)cooling.WriteIdentity(w);
                if(provider.ElectricalFuel is { } fuel)
                {
                    fuel.WriteIdentity(w);
                    w.Write(close.Physical.ElectricalFuelDemand.Count);
                    foreach(var claim in close.Physical.ElectricalFuelDemand)
                    {w.Write(claim.FuelGeneratorId!.Value);w.Write(claim.DemandMicro);}
                }
                if(provider.ElectricalProductivityBonusMicro is { } bonus)
                {w.Write("GA-SUEF-RECOMPOSED-ELECTRICAL-PRODUCTIVITY-V1");w.Write(bonus);}
            }
        }
        if(provider.IndustrialConstructionRate is { } industrialRate)
        {
            w.Write("GA-SUEF-RECOMPOSED-INDUSTRIAL-CONSTRUCTION-V1");w.Write(industrialRate);
            SuefIndustrialOrderEncoding.Write(w,industrialFunding,industrialWork);
            if(provider.IndustrialMaintenance is { } industry)
            {
                w.Write("GA-SUEF-RECOMPOSED-INDUSTRIAL-MAINTENANCE-V1");
                w.Write(industry.Coefficients.Count);
                foreach(var c in industry.Coefficients)
                {w.Write((uint)c.Family);w.Write(c.Item.Value);w.Write(c.MicroGoodsPerWholeCapital);}
                w.Write("GA-INDUSTRIAL-OPERATING-ELECTRICITY-V1");
                provider.IndustrialEffects!.WriteIdentity(w);
                var lossRows=industrialLoss??throw new InvalidOperationException("Missing industrial loss evidence.");
                w.Write(lossRows.Count);
                foreach(var p in lossRows){w.Write(p.Id);w.Write(p.LostMoneyMicro);Money(p.LossResidual);}
            }
        }
        if(provider.PurchasedGrowth is { } price)
        {
            w.Write(price.InitialMoneyMicro);w.Write(growth.Count);
            foreach(var row in growth)
            {
                w.Write(row.Owner.Value);w.Write(row.PreviousPurchases);Money(row.MoneyMicro);
                w.Write(row.Parents.Count);
                foreach(var parent in row.Parents)
                {w.Write(parent.Worker.Value);w.Write(parent.Node.FineStrategicCellId.Value);}
            }
        }
        w.Write(roads.Count);
        foreach(var order in roads)
        {
            w.Write(order.Investor.Value);w.Write(order.Edge.FineStrategicEdgeId.Value);
            w.Write(order.RiverBank?.Value??0UL);w.Write(order.MoneyMicro);
        }
        w.Write(roadWork.Count);
        foreach(var assignment in roadWork){w.Write(assignment.Worker.Value);w.Write(assignment.ProjectId);}
        w.Write(provider.SettleMaintenance);
        w.Write(provider.LossPolicy is not null);
        if(provider.LossPolicy is { } loss)
        {
            w.Write(loss.ApplyExperimentalLoss);w.Write(loss.Inertia.Numerator);w.Write(loss.Inertia.Denominator);
            w.Write(loss.Weights.Count);
            foreach(var row in loss.Weights){w.Write((uint)row.Source);w.Write(row.Item.Value);w.Write(row.Value);}
        }
        w.Write(tracking is not null);
        if(tracking is not null)
        {
            Money(tracking.ResidualDenominator);w.Write(tracking.SourceCycle);w.Write(tracking.Entries.Count);
            foreach(var entry in tracking.Entries)
            {
                w.Write(entry.Asset.Owner.Value);w.Write(entry.Asset.Target.HasValue);
                if(entry.Asset.Target is { } target)
                {
                    w.Write(target.Node.FineStrategicCellId.Value);
                    w.Write((uint)target.Activity);w.Write(target.Mineral.HasValue);
                    if(target.Mineral is { } mineral)w.Write((uint)mineral);
                }
                else
                {
                    w.Write(entry.Asset.Edge!.Value.FineStrategicEdgeId.Value);
                    w.Write(entry.Asset.RiverBank?.Value??0UL);
                }
                w.Write(entry.CumulativeLossMoneyMicro);Money(entry.ResidualNumerator);
            }
        }
        w.Write(sustainability is not null);
        if(sustainability is not null)
            foreach(var finance in sustainability.Finances.OrderBy(r=>r.Owner.Value))
            {w.Write(finance.Owner.Value);Money(finance.BurdenScaled);}

        w.Write(funding.Count);
        foreach(var order in funding)
        {
            w.Write(order.Investor.Value);w.Write(order.Target.Node.FineStrategicCellId.Value);
            w.Write((uint)order.Target.Activity);w.Write(order.Target.Mineral.HasValue);
            if(order.Target.Mineral is { } mineral)w.Write((uint)mineral);
            w.Write(order.MoneyMicro);
        }
        w.Write(work.Count);
        foreach(var assignment in work){w.Write(assignment.Worker.Value);w.Write(assignment.ProjectId);}
        w.Write(close.Economic.Ordinal);
        w.Write(specialization.Rows.Count);
        foreach(var row in specialization.Rows)
        {w.Write(row.Node.FineStrategicCellId.Value);w.Write((uint)row.Occupation);w.Write(row.Item.Value);}
        w.Write(close.Physical.Before.ToString());w.Write(close.Physical.After.ToString());
        w.Write(close.Physical.Calendar.Presence.ScheduleDigest);
        w.Write(time.EffortUnitsPerTurn);w.Write(time.PhysicalGroundEffort);
        w.Write(policy.Cargo.CargoUnitCode);
        w.Write(policy.ReferenceAutonomyHalfEdges);w.Write((uint)policy.AutonomyLaw);
        w.Write(policy.PenaltyMicro);w.Write(policy.CongestionRelaxation);w.Write(policy.LearningRelaxation);
        w.Write(policy.RiverReferenceFlowRaw);w.Write(policy.RiverReferenceCargoMicro);w.Write(policy.SeaLearningCargoMicro);
        w.Write(policy.Sensitivity.GroundMicro);w.Write(policy.Sensitivity.PortMicro);w.Write(policy.Sensitivity.RiverMicro);
        var taxes=settlement.TaxRates.OrderBy(r=>r.Civilization.Value).ToArray();
        w.Write(taxes.Length);
        foreach(var tax in taxes){w.Write(tax.Civilization.Value);w.Write(tax.GrossRevenueBasisPoints);}
        w.Write(close.Physical.Commands.Count);
        foreach(var step in close.Physical.Commands)
        {w.Write(step.Owner.Value);w.Write(step.Worker.Value);w.Write(step.Origin.FineStrategicCellId.Value);w.Write(step.Target.FineStrategicCellId.Value);}
        w.Write(close.ClosedWork.Count);
        foreach(var interval in close.ClosedWork)
        {w.Write(interval.Owner.Value);w.Write(interval.Node.FineStrategicCellId.Value);w.Write(interval.StartMicro);w.Write(interval.DurationMicro);}
        var demand=close.Physical.Market.DemandByCivilization;w.Write(demand.Count);
        foreach(var row in demand)
        {w.Write(row.Owner.Value);w.Write(row.Tile.FineStrategicCellId.Value);w.Write(row.Commodity.Value);w.Write(row.WorkerCount);w.Write(row.DemandMicro);}
        var supply=close.Physical.Market.SupplyLots;w.Write(supply.Count);
        foreach(var row in supply)
        {w.Write(row.Owner.Value);w.Write(row.Tile.FineStrategicCellId.Value);w.Write((uint)row.Occupation);w.Write(row.Commodity.Value);w.Write(row.CapacityMicroPerTurn);}
        var lines=close.Economic.Result.Accounting.Lines;w.Write(lines.Count);
        foreach(var row in lines)
        {
            w.Write(row.DeliveryOrdinal);w.Write(row.Seller.Value);w.Write(row.Buyer.Value);
            w.Write(row.SourceTile.FineStrategicCellId.Value);w.Write(row.BuyerTile.FineStrategicCellId.Value);
            w.Write(row.Commodity.Value);w.Write(row.GoodsMicro);w.Write(row.MarketPriceMicroPerWholeGood);
            Money(row.GrossScaled);Money(row.PhysicalFreightScaled);Money(row.ExternalTollsScaled);
            Money(row.SellerTaxScaled);Money(row.SellerNetScaled);
        }
        if(policy.ExactCivilianMarket)
        {
            // Bind the accepted directed chronological witness, not the
            // baseline geometry link's narrow price. Canonical integer
            // bytes are independent of the adaptive arithmetic tier.
            var sales=close.Economic.Result.Market.Sales.OrderBy(s=>s.Ordinal).ToArray();
            w.Write(sales.Length);
            foreach(var sale in sales)
            {
                var route=sale.ExactAutonomyRoute??throw new InvalidOperationException("Missing verified exact sale.");
                w.Write(sale.Ordinal);Money(route.Cost.Exact);w.Write(route.Steps.Count);
                foreach(var step in route.Steps)
                {
                    w.Write((byte)step.From.Kind);w.Write(step.From.Ordinal);
                    w.Write((byte)step.To.Kind);w.Write(step.To.Ordinal);
                    w.Write(step.Link is not null);
                    if(step.Link is { } link)
                    {
                        w.Write((byte)link.Kind);
                        w.Write(link.GroundEdge?.Value??0UL);
                        w.Write(link.InventoryEdge?.FineStrategicEdgeId.Value??0UL);
                        w.Write(link.InfrastructureOwner?.Value??0UL);
                        w.Write(link.SellerTariffHalfMicro);
                        w.Write(link.PortAccess.HasValue);
                        if(link.PortAccess is { } port)
                        {w.Write(port.Land.Value);w.Write((byte)port.Water.Kind);w.Write(port.Water.Ordinal);}
                    }
                    w.Write(step.Stop is not null);
                    if(step.Stop is { } stop)
                    {
                        w.Write(stop.Access.Land.Value);w.Write((byte)stop.Access.Water.Kind);w.Write(stop.Access.Water.Ordinal);
                        w.Write(stop.InventoryEdge.FineStrategicEdgeId.Value);w.Write(stop.InfrastructureOwner?.Value??0UL);
                        w.Write(stop.PhysicalHalfMicro);w.Write(stop.TariffHalfMicro);
                    }
                    Money(step.Additive.Exact);Money(step.Interior.Exact);w.Write(step.SeaDistance);
                    if(policy.ExperimentalShorelineMarket)w.Write(step.SeaDistanceScale);
                    w.Write(step.Capability);Money(step.TotalAfter.Exact);
                }
            }
        }
        w.Write(close.Credits.Count);
        foreach(var row in close.Credits.OrderBy(p=>p.Key.Value)){w.Write(row.Key.Value);Money(row.Value);}
        var history=close.Economic.History;w.Write(history.SeaReference);
        var surcharges=history.ReadExactSurcharges();w.Write(surcharges.Count);
        foreach(var row in surcharges.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {
            w.Write((byte)row.Key.Kind);w.Write(row.Key.Primary);w.Write(row.Key.Secondary);
            // Use the canonical length-prefixed integer encoding already
            // used by financial evidence. No tier-dependent digest.
            Money(row.Value.Forward.Exact);Money(row.Value.Reverse.Exact);
        }
        var residuals=history.ReadResiduals();w.Write(residuals.Count);
        foreach(var row in residuals.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {w.Write((byte)row.Key.Kind);w.Write(row.Key.Primary);w.Write(row.Key.Secondary);w.Write(row.Value);w.Write(history.References[row.Key]);}
        w.Write(history.Profiles.Count);
        foreach(var p in history.Profiles)
        {
            w.Write((byte)p.Resource.Kind);w.Write(p.Resource.Primary);w.Write(p.Resource.Secondary);
            w.Write(p.ForwardFreeHalfMicro);w.Write(p.ReverseFreeHalfMicro);
            w.Write(p.NaturalReferenceCargoMicro);w.Write(p.PrimitiveSensitivityMicro);
            w.Write(p.ActivatedCapitalMoneyMicro);w.Write(p.ReferenceConstructionMoneyMicro.HasValue);
            if(p.ReferenceConstructionMoneyMicro.HasValue)w.Write(p.ReferenceConstructionMoneyMicro.Value);
        }
        var fractional=history.Profiles.Where(p=>p.FractionalReference.HasValue).ToArray();
        if(fractional.Length!=0)
        {
            w.Write("GA-SUEF-FRACTIONAL-CAPACITY-V1");w.Write(fractional.Length);
            foreach(var p in fractional)
            {
                w.Write((byte)p.Resource.Kind);w.Write(p.Resource.Primary);w.Write(p.Resource.Secondary);
                Money((BigInteger)p.FractionalReference!.Value.Numerator);w.Write(p.FractionalReference.Value.Denominator);
            }
        }
        w.Write(nutrition is not null);
        if(nutrition is not null)
        {
            w.Write(nutrition.SourceCycle);w.Write(nutrition.Records.Count);
            foreach(var row in nutrition.Records.OrderBy(r=>r.Worker.Value))
            {w.Write(row.Worker.Value);w.Write(row.Owner.Value);Money(row.EfficiencyMicro);}
        }
        if(occupations.Count!=0)
        {
            w.Write("GA-SUEF-RECOMPOSED-COLLECTIVE-CONVERSION-V1");
            w.Write(occupations.Count);
            foreach(var order in occupations)
            {
                w.Write(order.Owner.Value);w.Write(order.Worker.Value);
                w.Write(order.Node.FineStrategicCellId.Value);w.Write((uint)order.Occupation);w.Write(order.Commodity.Value);
            }
        }
        w.Flush();return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
}
