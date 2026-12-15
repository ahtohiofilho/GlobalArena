using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Civilization-wide, read-only frontier exploration. Physical routes are
// suggestions over known land, not settlement, movement or spending orders.
internal sealed record SuefStrategicExpansionPolicy(CivilizationId Owner,int MaxHops,
    int MaxEdgeChecks,int MaxCandidates);

internal sealed record SuefStrategicExpansionCandidate(SuefFounderStep FirstStep,
    StrategicCellId SourceProvince,StrategicCellId DestinationProvince,
    IReadOnlyList<PhysicalTacticalTileId> Route,ulong FirstCrossingDurationMicro)
{
    internal PhysicalTacticalTileId Destination=>Route[^1];
    internal int Hops=>Route.Count-1;
}

internal sealed record SuefStrategicExpansionDiscovery(ulong SourceCycle,
    IReadOnlyList<SuefStrategicExpansionCandidate> Candidates,int EdgeChecks,bool Truncated);
