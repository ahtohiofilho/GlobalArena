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
internal sealed class SuefRecomposedFirstPublication
{
    private readonly Session _accepted;
    internal WorldState State=>_accepted.Current;
    internal WorldStateHash Hash {get;}
    internal SuefRecomposedEconomicClose Close {get;}
    internal SuefNutritionReading? Nutrition {get;}
    internal FoundationTileSpecializationState Specialization {get;}
    private readonly SuefPhysicalCalendarPolicy _time;
    private readonly SuefRecomposedCalendarProvider _provider;
    private readonly FoundationAuthoritativeEconomicSettlementPolicy _settlement;
    private readonly SuefEconomicCyclePolicy _policy;
    internal Session Fork()=>_accepted.Fork();

    // Immutable branch continuation: each accepted result can be forked
    // deterministically without crediting its previous treasury twice.
    internal SuefRecomposedFirstPublication Advance(IEnumerable<SuefFounderStep> commands,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null)
        =>PublishCore(Fork(),commands,_time,_provider,_settlement,_policy,this,productiveFunding,productiveConstruction);

    private SuefRecomposedFirstPublication(Session accepted,SuefRecomposedEconomicClose close,SuefNutritionReading? nutrition,
        FoundationTileSpecializationState specialization,SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy)
    {
        _accepted=accepted;Close=close;Nutrition=nutrition;Specialization=specialization;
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
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null)
    {
        var funding=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var work=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var close=SuefRecomposedEconomicClose.Evaluate(session,commands,time,provider,settlement,policy,previous,funding,work);
        var ending=close.Physical.Ending;
        ulong ordinal=close.Economic.Ordinal;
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
        var digest=EvidenceDigest(close,time,settlement,policy,nutrition,specialization,funding,work);
        var state=previous is null?ending.PublishVerifiedSuefFirstClose(policy.Cargo.CargoUnitCode,close.Credits,digest):
            ending.PublishVerifiedSuefNextClose(ordinal,policy.Cargo.CargoUnitCode,close.Credits,digest);
        if(nutrition is not null)state=state.RecordAuditedHumanEfficiency(ordinal,nutrition.Records);
        foreach(var row in close.Credits)
        {
            var debit=funding.Where(f=>f.Investor==row.Key).Aggregate(BigInteger.Zero,
                (sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro));
            var prior=previous?.State.Treasury.Get(row.Key);
            var account=state.Treasury.Get(row.Key);
            if(account.CashScaled!=row.Value+(prior?.CashScaled??BigInteger.Zero)-debit||
                account.TotalInfrastructureInvestmentScaled!=(prior?.TotalInfrastructureInvestmentScaled??BigInteger.Zero)+debit)
                throw new InvalidOperationException("Published balance and investment must reconcile to actual receipts and funding.");
        }
        var accepted=close.Physical.ForkPublished(state);
        if(!ReferenceEquals(session.Current,close.Physical.Beginning))
            throw new InvalidOperationException("Source changed during first publication.");
        return new(accepted,close,nutrition,specialization,time,provider,settlement,policy);
    }

    // Distinct in-memory evidence domain. Not a signature or complete
    // persisted policy manifest. Bind actual inputs, receipts and memory
    // to the opening and ending hashes and the selected clock.
    private static string EvidenceDigest(SuefRecomposedEconomicClose close,SuefPhysicalCalendarPolicy time,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,SuefNutritionReading? nutrition,
        FoundationTileSpecializationState specialization,IReadOnlyList<SuefProductiveFundingOrder> funding,
        IReadOnlyList<FoundationProductiveWorkerAssignment> work)
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.UTF8,true);
        void Money(BigInteger n){var bytes=n.ToByteArray();w.Write(bytes.Length);w.Write(bytes);}
        w.Write("GA-SUEF-RECOMPOSED-CIVILIAN-CLOSE-V3");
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
        w.Write(close.Credits.Count);
        foreach(var row in close.Credits.OrderBy(p=>p.Key.Value)){w.Write(row.Key.Value);Money(row.Value);}
        var history=close.Economic.History;w.Write(history.SeaReference);
        var surcharges=history.ReadSurcharges();w.Write(surcharges.Count);
        foreach(var row in surcharges.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {w.Write((byte)row.Key.Kind);w.Write(row.Key.Primary);w.Write(row.Key.Secondary);w.Write(row.Value.Forward);w.Write(row.Value.Reverse);}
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
        w.Write(nutrition is not null);
        if(nutrition is not null)
        {
            w.Write(nutrition.SourceCycle);w.Write(nutrition.Records.Count);
            foreach(var row in nutrition.Records.OrderBy(r=>r.Worker.Value))
            {w.Write(row.Worker.Value);w.Write(row.Owner.Value);Money(row.EfficiencyMicro);}
        }
        w.Flush();return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
}
