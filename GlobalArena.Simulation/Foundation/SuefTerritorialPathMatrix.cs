using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Immutable rates from the native opening route search. Identity is
// session-local: even a replay with the same hash is not a new authority.
internal sealed class SuefTerritorialPathMatrix
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly SuefFirstEconomicPublication _publication;
    private readonly IReadOnlyDictionary<(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> _rates;
    internal CivilizationId Owner { get; }
    internal ulong SourceCycle=>_publication.State.Revision;
    internal IReadOnlyList<PhysicalTacticalTileId> Nodes { get; }
    internal int GraphLocations { get; }
    internal long PairCount { get; }
    internal int OriginSearches { get; }

    internal SuefTerritorialPathMatrix(SuefConsecutiveEconomicSession session,SuefFirstEconomicPublication publication,
        CivilizationId owner,IEnumerable<PhysicalTacticalTileId> nodes,
        IReadOnlyDictionary<(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> rates,
        int graphLocations,long pairCount,int originSearches)
    {
        _session=session;_publication=publication;Owner=owner;
        Nodes=Array.AsReadOnly(nodes.ToArray());
        _rates=new System.Collections.ObjectModel.ReadOnlyDictionary<(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong>(
            rates.ToDictionary(p=>p.Key,p=>p.Value));
        GraphLocations=graphLocations;PairCount=pairCount;OriginSearches=originSearches;
    }

    internal IReadOnlyDictionary<(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> Read(
        SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        if(!ReferenceEquals(_session,session) || !ReferenceEquals(_publication,session.LatestAccepted) ||
            !ReferenceEquals(_publication.State,session.Current) || owner!=Owner)
            throw new InvalidOperationException("Territorial path matrix no longer belongs to the accepted opening.");
        return _rates;
    }
}
