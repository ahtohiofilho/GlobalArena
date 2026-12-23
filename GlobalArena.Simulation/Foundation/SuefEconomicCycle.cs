using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Fixed detached logistics policy for consecutive economic
/// cycles. The immutable cargo conversion instance is retained in memory,
/// not represented by the unit code alone. Taxes remain explicit inputs
/// to each cycle; no new gameplay defaults or native policy mutation.</summary>
internal sealed record SuefEconomicCyclePolicy(
    FoundationCommodityCargoConversionPolicy Cargo,
    FoundationLogisticsSensitivityReferences Sensitivity,
    long RiverReferenceFlowRaw,ulong RiverReferenceCargoMicro,ulong SeaLearningCargoMicro,
    ulong ReferenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw AutonomyLaw,
    uint PenaltyMicro,uint CongestionRelaxation,uint LearningRelaxation)
{
    // Explicit opt-in only for the recomposed civilian publication family.
    // This is a representation/implementation choice, not a balance knob.
    internal bool ExactCivilianMarket {get;init;}
    // Explicit internal coupled pilot; not a gameplay default or balance knob.
    internal bool ExperimentalShorelineMarket {get;init;}

    internal void RequireValid()
    {
        ArgumentNullException.ThrowIfNull(Cargo);
        ArgumentNullException.ThrowIfNull(Sensitivity);
        if ((ExperimentalShorelineMarket&&!ExactCivilianMarket)||Sensitivity.GroundMicro>FoundationCapitalSensitiveCongestionPreview.SensitivityScale ||
            Sensitivity.PortMicro>FoundationCapitalSensitiveCongestionPreview.SensitivityScale ||
            Sensitivity.RiverMicro>FoundationCapitalSensitiveCongestionPreview.SensitivityScale ||
            RiverReferenceFlowRaw<=0L || RiverReferenceCargoMicro==0UL ||
            RiverReferenceCargoMicro==ulong.MaxValue || SeaLearningCargoMicro==0UL ||
            SeaLearningCargoMicro==ulong.MaxValue || ReferenceAutonomyHalfEdges==0UL ||
            !Enum.IsDefined(AutonomyLaw) || PenaltyMicro>FoundationGroundUseConsolidationPreview.ShareScale ||
            CongestionRelaxation==0U || LearningRelaxation==0U || LearningRelaxation>uint.MaxValue/2U)
            throw new ArgumentException("Invalid fixed economic cycle policy.");
    }
}

/// <summary>Consecutive detached cycle boundary. The only way to produce
/// a next checkpoint through this contract is a complete audited close.
/// Never take a caller-quoted opening or an arbitrary prior history.
/// Deterministic replay from an earlier checkpoint is intentionally valid;
/// preventing duplicate publication requires the future signed journal.
/// No treasury mutation, actual save encoding, or verified calendar claim.</summary>
internal sealed class SuefEconomicCycle
{
    internal ulong Ordinal { get; }
    internal SuefEconomicCyclePolicy Policy { get; }
    internal SuefEconomicCloseResult Result { get; }
    internal SuefAquaticResourceScope.Shared.Checkpoint History { get; }

    private SuefEconomicCycle(ulong ordinal,SuefEconomicCyclePolicy policy,SuefEconomicCloseResult result)
    {
        Ordinal=ordinal; Policy=policy; Result=result;
        History=result.NextAquaticHistory.CaptureCheckpoint();
    }

    internal SuefEconomicCycle CompleteGroundAdvances(SuefAquaticResourceScope.Shared.Checkpoint? prior,
        IReadOnlyList<SuefMilitaryGroundTraversal> arrivals)
    {
        if(arrivals.Count==0)return this;
        if(Policy.ExactCivilianMarket)throw new InvalidOperationException("Military arrivals are not part of the exact civilian pilot.");
        var history=Result.NextAquaticHistory.Owner.CompleteGroundAdvances(Result.NextAquaticHistory,prior,
            arrivals,Policy.CongestionRelaxation,Policy.LearningRelaxation);
        return new(Ordinal,Policy,Result with {NextAquaticHistory=history});
    }

    internal static SuefEconomicCycle CloseExactCivilian(ulong ordinal,SuefEconomicCycle? previous,
        SuefEconomicCyclePolicy policy,SuefAquaticResourceScope.Shared scope,
        IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> land,
        FoundationPhysicalCommodityMarketInputs market,IReadOnlyDictionary<CivilizationId,uint> taxes,
        IEnumerable<CivilizationId> civilizations,ulong expectedProductionMicro)
    {
        ArgumentNullException.ThrowIfNull(policy);ArgumentNullException.ThrowIfNull(scope);
        policy.RequireValid();
        if(!policy.ExactCivilianMarket||ordinal==0UL||ordinal!=checked((previous?.Ordinal??0UL)+1UL)||
            (previous is not null&&previous.Policy!=policy))
            throw new ArgumentException("Exact civilian cycles require consecutive unchanged opt-in policy.");
        scope.RequireCyclePolicy(policy);
        var prior=previous is null?null:scope.Restore(previous.History);
        var opening=scope.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,
            prior,policy.PenaltyMicro);
        var result=SuefEconomicClose.EvaluateExact(opening,market,policy.Cargo,taxes,civilizations,
            expectedProductionMicro,policy.CongestionRelaxation,policy.LearningRelaxation);
        return new(ordinal,policy,result);
    }

    internal static SuefEconomicCycle Close(ulong ordinal,SuefEconomicCycle? previous,
        SuefEconomicCyclePolicy policy,SuefAquaticResourceScope.Shared scope,
        IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> land,
        FoundationPhysicalCommodityMarketInputs market,IReadOnlyDictionary<CivilizationId,uint> taxes,
        IEnumerable<CivilizationId> civilizations,ulong expectedProductionMicro,
        SuefBoundNaturalLogistics? provider=null,IReadOnlyList<SuefMilitarySupplyPolicy.LastLegClaim>? lastLeg=null,IReadOnlyList<SuefMilitaryGroundTraversal>? groundTraversals=null,
        IReadOnlyList<SuefMilitaryCoastalTraversal>? coastalTraversals=null,
        SuefAquaticResourceScope.Shared.Opening? militarySupplyOpening=null,
        IReadOnlyList<SuefMilitaryNauticalTraversal>? nauticalTraversals=null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(scope);
        policy.RequireValid();
        if (policy.ExactCivilianMarket || ordinal==0UL || ordinal!=checked((previous?.Ordinal ?? 0UL)+1UL) ||
            (previous is not null && previous.Policy!=policy))
            throw new ArgumentException("Economic cycles must be consecutive with unchanged logistics policy.");
        scope.RequireCyclePolicy(policy);
        var prior=previous is null?null:scope.Restore(previous.History);
        var opening=scope.Freeze(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,
            prior,policy.PenaltyMicro);
        var result=SuefEconomicClose.Evaluate(opening,market,policy.Cargo,taxes,civilizations,
            expectedProductionMicro,policy.CongestionRelaxation,policy.LearningRelaxation,
            provider?.MilitaryUnits?.Supply?.SharedSeaHistory==true
                ?(f,a)=>SuefMilitarySeaFreight.ReadShared(f,market,a,provider,policy,lastLeg??throw new InvalidOperationException("Missing military last leg.")):null,groundTraversals,coastalTraversals,militarySupplyOpening,nauticalTraversals);
        return new(ordinal,policy,result);
    }
}
