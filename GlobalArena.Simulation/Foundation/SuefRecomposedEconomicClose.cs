using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Private first-close proposal using the same physical scheduler,
// allocator, financial reconciliation and shared logistics history as
// native SUEF. No duplicate economic engine and no monetary authority.
internal sealed class SuefRecomposedEconomicClose
{
    internal SuefPhysicalCalendar Physical {get;}
    internal SuefEconomicCycle Economic {get;}
    internal SuefElectricalTurn? Electrical {get;}
    internal IReadOnlyList<FoundationPriorNodeWork> ClosedWork {get;}
    internal IReadOnlyDictionary<CivilizationId,BigInteger> Credits {get;}

    private SuefRecomposedEconomicClose(SuefPhysicalCalendar physical,SuefEconomicCycle economic,SuefElectricalTurn? electrical)
    {
        Physical=physical;Economic=economic;Electrical=electrical;
        var owners=physical.Beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        ClosedWork=Array.AsReadOnly(FoundationClosedNodeWorkProjector.Capture(physical.Timeline,owners));
        var credits=economic.Result.Accounting.Accounts.ToDictionary(a=>a.Civilization,
            a=>a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled);
        if(credits.Values.Any(c=>c.Sign<0)||
            credits.Values.Aggregate(BigInteger.Zero,(sum,c)=>sum+c)!=economic.Result.Market.TreasuryCreditScaled)
            throw new InvalidOperationException("Proposed credits do not reconcile.");
        if(electrical is not null)
            foreach(var finance in electrical.Close.Finances)
                credits[finance.Owner]+=finance.CreditScaled;
        Credits=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,BigInteger>(credits);
    }

    internal static SuefRecomposedEconomicClose Evaluate(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        SuefRecomposedFirstPublication? previous=null,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(settlement);
        ArgumentNullException.ThrowIfNull(policy);
        var beginning=session.Current;
        var roster=beginning.Civilizations.Civilizations;
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        if(beginning.WorldBinding!=provider.Binding||(beginning.Revision==0UL)!=(previous is null)||
            (previous is not null&&!ReferenceEquals(previous.State,beginning))||
            !ReferenceEquals(policy.Cargo,settlement.Cargo)||!roster.ToHashSet().SetEquals(taxes.Keys))
            throw new ArgumentException("Recomposed close requires exact opening, cargo policy and tax roster.");
        policy.RequireValid();
        if(policy.ExperimentalShorelineMarket&&provider.World.CalibratedAquatic is null)
            throw new ArgumentException("Experimental shoreline publication requires calibrated geometry.");
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(session,commands,time,settlement.Demand,provider,previous,
            productiveFunding,productiveConstruction,edgeFunding,edgeConstruction,occupationOrders,electricalFunding,electricalWork,industrialFunding,industrialWork);
        // Power demand is determined by actual worker time and opening
        // industrial capital, not cargo output. Dispatch once before cargo
        // when an explicit productivity experiment is enabled.
        SuefElectricalTurn? electrical=null;
        if(provider.ElectricalProductivityBonusMicro is { } bonus)
        {
            electrical=SuefElectricalTurn.EvaluateRecomposed(physical,provider,previous?.Close.Electrical,taxes,previous?.Maintenance);
            physical.ApplyElectricalProductivity(electrical,bonus);
        }
        var opening=physical.CaptureRecomposedSettlementLogistics(provider.Logistics,previous);
        // Derive the experimental graph from this calendar's verified
        // rights, never from a caller-supplied market or history.
        var scope=policy.ExperimentalShorelineMarket?opening.Shared.ForShorelineShadow():opening.Shared;
        ulong ordinal=checked(beginning.Revision+1UL);
        var economic=policy.ExactCivilianMarket?
            SuefEconomicCycle.CloseExactCivilian(ordinal,previous?.Close.Economic,policy,scope,opening.Land,
                physical.Market,taxes,roster,physical.Calendar.TotalProductionMicro):
            SuefEconomicCycle.Close(ordinal,previous?.Close.Economic,policy,opening.Shared,opening.Land,
                physical.Market,taxes,roster,physical.Calendar.TotalProductionMicro);
        if(!ReferenceEquals(session.Current,beginning))
            throw new InvalidOperationException("Source changed during recomposed close proposal.");
        if(provider.ElectricalOperation&&electrical is null)
            electrical=SuefElectricalTurn.EvaluateRecomposed(physical,provider,previous?.Close.Electrical,taxes,previous?.Maintenance);
        return new(physical,economic,electrical);
    }
}
