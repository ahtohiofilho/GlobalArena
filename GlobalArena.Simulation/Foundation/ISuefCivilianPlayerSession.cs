using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// The host selects one accepted civilian calendar. Presentation consumes
// this scoped contract, not either calendar or a parallel economic ledger.
// These flags describe host-level features, not local project availability.
internal sealed record SuefCivilianSessionCapabilities(bool CollectiveConversion,
    bool GeographyReview,bool AutonomousStrategicOrders);

internal interface ISuefCivilianPlayerSession
{
    CivilizationId Owner {get;}
    SuefCivilianSessionCapabilities Capabilities {get;}
    SuefRecomposedPlayerView Read();
    SuefPlayerMap Map(long riverCutoffRaw);
    SuefPlayerMap ReviewGeography(long riverCutoffRaw);
    IReadOnlyList<PhysicalTacticalTileId> MoveChoices(PhysicalWorkerId worker);
    IReadOnlyList<SuefTileConversionNomination> ConversionChoices(PhysicalWorkerId worker);
    IReadOnlyList<SuefRecomposedConstructionChoice> ConstructionChoices(PhysicalWorkerId worker);
    SuefPlayerElectricalSite? ElectricalSite(PhysicalWorkerId worker);
    IReadOnlyList<SuefPlayerElectricalChoice> ElectricalChoices(PhysicalWorkerId worker);
    IReadOnlyList<SuefMilitaryIndustryCapacity> MilitaryIndustryCapacity();
    void ValidateConstruction(WorldStateHash expectedOpening,SuefRecomposedConstructionIntent intent);
    SuefRecomposedPlayerView SubmitConstruction(WorldStateHash expectedOpening,SuefRecomposedConstructionIntent intent);
    void ValidateElectricalConstruction(WorldStateHash expectedOpening,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money);
    SuefRecomposedPlayerView SubmitElectricalConstruction(WorldStateHash expectedOpening,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money);
    SuefRecomposedPlayerView Submit(WorldStateHash expectedOpening,IEnumerable<SuefFounderStep> moves,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        ulong purchases=0,SuefTileConversionNomination? conversion=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null);
}
