using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// An owner/node is a local economic nucleus, not a new title, treasury,
// residence ledger, metropolitan district or claim to the surrounding land.
internal sealed record SuefAdministrativeNode(PhysicalTacticalTileId Node,
    IReadOnlyList<PhysicalWorkerId> StationaryWorkers,BigInteger SurvivingProductiveMoneyMicro)
{
    internal bool HasProductiveCapital=>SurvivingProductiveMoneyMicro.Sign>0;
}
internal sealed record SuefAdministrativeTradeObservation(CivilizationId Seller,CivilizationId Buyer,
    PhysicalTacticalTileId Source,PhysicalTacticalTileId Destination,CommodityId Item,
    BigInteger GoodsMicro,BigInteger PhysicalFreightScaled,BigInteger ExternalTollsScaled);
internal sealed record SuefAdministrativeTradeLink(PhysicalTacticalTileId Source,
    PhysicalTacticalTileId Destination,CommodityId Item,BigInteger GoodsMicro,
    BigInteger PhysicalFreightScaled,BigInteger ExternalTollsScaled);
internal sealed record SuefLocalAdministrationReading(CivilizationId Owner,ulong Revision,bool HasAcceptedClose,
    IReadOnlyList<SuefAdministrativeNode> Nodes,IReadOnlyList<SuefAdministrativeTradeLink> DomesticLinks);

internal static class SuefLocalAdministration
{
    // Derive only from the accepted opening and its actual previous receipts.
    // No market solve, hidden geology, funding authorization or plan mutation.
    internal static SuefLocalAdministrationReading Read(SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        var close=session.LatestAccepted;
        if(!state.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Unknown administration owner.",nameof(owner));
        if(close is null?state.Revision!=0UL:!ReferenceEquals(close.State,state))
            throw new InvalidOperationException("Administration requires an exact accepted opening.");

        var pending=state.EdgeTravels.Pending.Where(p=>p.Owner==owner).Select(p=>p.Worker).ToHashSet();
        var surface=session.CurrentProvider.Geography.Surface;
        var workers=state.Workers.Workers.Where(w=>w.Owner==owner && w.TacticalTileId.HasValue &&
            w.Activity!=PhysicalWorkerActivity.Traveling && !pending.Contains(w.Id) &&
            surface.SurfaceAt(w.TacticalTileId.Value.FineStrategicCellId)==FoundationFineSurfaceKind.Land)
            .GroupBy(w=>w.TacticalTileId!.Value).ToDictionary(g=>g.Key,
                g=>g.Select(w=>w.Id).OrderBy(id=>id.Value).ToArray());
        var stock=new Dictionary<PhysicalTacticalTileId,BigInteger>();
        foreach(var asset in SuefPlayerSession.ReadOwnCapital(state,owner))
            if(asset.Target is { } target && asset.SurvivingMoneyMicro>0UL)
                stock[target.Node]=stock.GetValueOrDefault(target.Node)+asset.SurvivingMoneyMicro;
        var nodes=workers.Keys.Concat(stock.Keys).Distinct().OrderBy(n=>n.FineStrategicCellId.Value)
            .Select(n=>new SuefAdministrativeNode(n,
                Array.AsReadOnly(workers.GetValueOrDefault(n)??Array.Empty<PhysicalWorkerId>()),
                stock.GetValueOrDefault(n))).ToArray();

        var links=close is null?Array.Empty<SuefAdministrativeTradeLink>():
            ProjectLinks(owner,close.Witness.Lines.Select(l=>new SuefAdministrativeTradeObservation(
                l.Seller,l.Buyer,l.SourceTile,l.BuyerTile,l.Commodity,l.GoodsMicro,
                l.PhysicalFreightScaled,l.ExternalTollsScaled))).ToArray();
        return new(owner,state.Revision,close is not null,Array.AsReadOnly(nodes),Array.AsReadOnly(links));
    }

    // Distinct physical endpoints, direction and commodity retained.
    // An observed flow is evidence of one closed interval, never an
    // administrative dependency, future entitlement or connectivity guarantee.
    internal static IReadOnlyList<SuefAdministrativeTradeLink> ProjectLinks(CivilizationId owner,
        IEnumerable<SuefAdministrativeTradeObservation> observations)
        =>Array.AsReadOnly(observations.Where(l=>l.Seller==owner && l.Buyer==owner &&
                l.Source!=l.Destination && l.GoodsMicro.Sign>0)
            .GroupBy(l=>(l.Source,l.Destination,l.Item))
            .OrderBy(g=>g.Key.Source.FineStrategicCellId.Value)
            .ThenBy(g=>g.Key.Destination.FineStrategicCellId.Value).ThenBy(g=>g.Key.Item.Value)
            .Select(g=>new SuefAdministrativeTradeLink(g.Key.Source,g.Key.Destination,g.Key.Item,
                g.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
                g.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled),
                g.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.ExternalTollsScaled))).ToArray());
}
