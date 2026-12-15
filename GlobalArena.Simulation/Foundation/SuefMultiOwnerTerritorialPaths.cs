using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Trusted laboratory evidence; not a player-visible map. The same
// geographic edge may be independently present in different seller
// graphs, without creating joint title or access rights.
internal sealed class SuefMultiOwnerTerritorialPaths
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly SuefFirstEconomicPublication _publication;
    private readonly IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> _rates;
    private readonly IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>> _tolls;
    internal ulong SourceCycle=>_publication.State.Revision;
    internal SuefEdgeFundingOrder? ConditionalGround { get; }
    internal SuefFounderStep? ConditionalExpansion { get; }
    internal IReadOnlyList<PhysicalTacticalTileId> Nodes { get; }
    internal IReadOnlyList<(CivilizationId Seller,PhysicalTacticalTileId Node)> Origins { get; }
    internal long PairCount { get; }
    internal long GraphLocations { get; }
    internal int OriginSearches { get; }

    internal SuefMultiOwnerTerritorialPaths(SuefConsecutiveEconomicSession session,SuefFirstEconomicPublication publication,
        IEnumerable<PhysicalTacticalTileId> nodes,IEnumerable<(CivilizationId Seller,PhysicalTacticalTileId Node)> origins,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> rates,
        long pairs,long locations,int searches,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>> tolls,SuefEdgeFundingOrder? conditionalGround=null,SuefFounderStep? conditionalExpansion=null)
    {
        _session=session;_publication=publication;ConditionalGround=conditionalGround;ConditionalExpansion=conditionalExpansion;
        Nodes=Array.AsReadOnly(nodes.ToArray());
        Origins=Array.AsReadOnly(origins.ToArray());
        _rates=new System.Collections.ObjectModel.ReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong>(
            rates.ToDictionary(p=>p.Key,p=>p.Value));
        _tolls=new System.Collections.ObjectModel.ReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>>(
            tolls.ToDictionary(p=>p.Key,p=>(IReadOnlyList<SuefOwnerMarketTollRate>)Array.AsReadOnly(p.Value.ToArray())));
        PairCount=pairs;GraphLocations=locations;OriginSearches=searches;
    }

    internal IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> Read(
        SuefConsecutiveEconomicSession session,SuefEdgeFundingOrder? expectedGround=null,SuefFounderStep? expectedExpansion=null)
    {
        if(ConditionalGround!=expectedGround || ConditionalExpansion!=expectedExpansion || !ReferenceEquals(session,_session) || !ReferenceEquals(_publication,session.LatestAccepted) ||
            !ReferenceEquals(_publication.State,session.Current))
            throw new InvalidOperationException("Multi-owner paths no longer belong to the accepted opening.");
        return _rates;
    }

    internal IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>> ReadTolls(SuefConsecutiveEconomicSession session,SuefEdgeFundingOrder? expectedGround=null,SuefFounderStep? expectedExpansion=null)
    {
        _=Read(session,expectedGround,expectedExpansion);
        return _tolls;
    }
}
