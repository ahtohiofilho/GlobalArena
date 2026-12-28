using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached feasible ground flow, not the accepted canonical trade history.
// Direction and endpoint activity are retained separately from shared load.
internal sealed record SuefProvinceGroundFlowEdge(PhysicalTacticalEdgeId Edge,
    PhysicalTacticalTileId Low,PhysicalTacticalTileId High,ulong LowToHighCargo,ulong HighToLowCargo)
{
    internal ulong TotalCargo=>checked(LowToHighCargo+HighToLowCargo);
}
internal sealed record SuefProvinceGroundFlowSite(PhysicalTacticalTileId Tile,ulong OriginCargo,ulong DestinationCargo,
    ulong IncomingCargo,ulong OutgoingCargo);
internal sealed record SuefProvinceGroundFlowReceipt(int ReceiptOrdinal,BigInteger FreightScaled,
    BigInteger TollScaled,BigInteger NetScaled,BigInteger RemovedCargoEdgeSteps);
internal sealed record SuefProvinceGroundFlowAudit(ulong SourceCycle,
    IReadOnlyList<SuefProvinceGroundFlowEdge> Edges,IReadOnlyList<SuefProvinceGroundFlowSite> Sites,
    IReadOnlyList<SuefProvinceGroundFlowReceipt> Receipts);

internal sealed partial class SuefProvinceGroundCorridors
{
    // Resolve each opaque coarse leg to exactly the witness used to quote
    // it. Do not infer a path from provincial IDs or request a new search.
    private IEnumerable<Arc> GroundLeg(SuefProvinceMixedLeg leg)
    {
        var from=leg.From;var to=leg.To;
        if(from.Domain.Owner!=to.Domain.Owner||from.GatewayOrdinal!=0||to.GatewayOrdinal!=0)
            throw new ArgumentException("Ground audit cannot accept water services.");
        switch(leg.Kind)
        {
            case SuefProvinceMixedLegKind.GroundDeparture:
                if(from.GroundArrival is not null||to.GroundArrival is not { } departure||
                    departure.From!=from.Domain||departure.To!=to.Domain)
                    throw new ArgumentException("Invalid coarse departure.");
                var first=_passages[departure];
                return first.Departure.Append(first.Border);
            case SuefProvinceMixedLegKind.GroundArrival:
                if(from.GroundArrival is not { } arrival||to.GroundArrival is not null||
                    arrival.To!=from.Domain||arrival.To!=to.Domain)
                    throw new ArgumentException("Invalid coarse arrival.");
                return _passages[arrival].Arrival;
            case SuefProvinceMixedLegKind.GroundTransit:
                if(from.GroundArrival is not { } incoming||to.GroundArrival is not { } outgoing||
                    incoming.To!=from.Domain||outgoing.From!=from.Domain||outgoing.To!=to.Domain)
                    throw new ArgumentException("Invalid coarse transit.");
                return _transit[new(incoming,outgoing)].Append(_passages[outgoing].Border);
            default: throw new ArgumentException("Ground audit cannot accept water services.");
        }
    }

    // One sparse receipt-flow accumulator, with exact opposite-direction
    // cancellation inside that receipt only. This is legal for fungible
    // ground cargo with additive rates; not a rule for stateful water legs.
    // Never cancel different owners, goods or receipts against one another.
    internal SuefProvinceGroundFlowAudit AuditGroundFlows(SuefProvinceSharedMarketPlan shared,
        SuefProvinceEndpointPlan endpoints)
    {
        var market=shared.Market;
        if(SourceCycle!=market.SourceCycle||SourceCycle!=endpoints.SourceCycle||
            shared.ReceiptRoutes.Count!=market.Receipts.Count||_settlementTrees.Count==0&&market.Receipts.Count>0)
            throw new ArgumentException("Require matching ground settlement witnesses.");
        if(endpoints.Dispatches.Any(d=>d.ReceiptOrdinal<=0||d.ReceiptOrdinal>market.Receipts.Count)||
            endpoints.Receptions.Any(d=>d.ReceiptOrdinal<=0||d.ReceiptOrdinal>market.Receipts.Count))
            throw new ArgumentException("Unknown receipt ordinal.");
        var sent=endpoints.Dispatches.ToLookup(d=>d.ReceiptOrdinal);
        var received=endpoints.Receptions.ToLookup(d=>d.ReceiptOrdinal);
        var loads=new Dictionary<PhysicalTacticalEdgeId,SuefProvinceGroundFlowEdge>();
        var sites=new Dictionary<PhysicalTacticalTileId,(ulong Origin,ulong Destination,ulong In,ulong Out)>();
        var audits=new List<SuefProvinceGroundFlowReceipt>();
        void Site(PhysicalTacticalTileId tile,ulong origin=0,ulong destination=0,ulong incoming=0,ulong outgoing=0)
        {
            var s=sites.GetValueOrDefault(tile);
            sites[tile]=(checked(s.Origin+origin),checked(s.Destination+destination),
                checked(s.In+incoming),checked(s.Out+outgoing));
        }
        for(int i=0;i<market.Receipts.Count;i++)
        {
            int ordinal=i+1;var receipt=market.Receipts[i];var route=shared.ReceiptRoutes[i];
            var source=receipt.Source.Domain;var destination=route.Destination;
            if(source.Owner!=destination.Owner||destination.Province!=receipt.Target.Province)
                throw new ArgumentException("Foreign or mismatched route witness.");
            var originTree=_settlementTrees[source];var targetTree=_settlementTrees[destination];
            var flows=new Dictionary<PhysicalTacticalEdgeId,(Arc? Forward,Arc? Reverse,ulong AB,ulong BA)>();
            var balance=new Dictionary<PhysicalTacticalTileId,BigInteger>();
            void Balance(PhysicalTacticalTileId tile,BigInteger delta)
                =>balance[tile]=balance.GetValueOrDefault(tile)+delta;
            void Add(Arc arc,ulong cargo)
            {
                if(cargo==0)throw new ArgumentException("Require positive cargo.");
                var old=flows.GetValueOrDefault(arc.Edge);
                bool forward=arc.From.FineStrategicCellId.Value<arc.To.FineStrategicCellId.Value;
                if(forward)
                {
                    if(old.Forward is not null&&old.Forward!=arc)throw new InvalidOperationException("Inconsistent edge rate.");
                    flows[arc.Edge]=(arc,old.Reverse,checked(old.AB+cargo),old.BA);
                }
                else
                {
                    if(old.Reverse is not null&&old.Reverse!=arc)throw new InvalidOperationException("Inconsistent edge rate.");
                    flows[arc.Edge]=(old.Forward,arc,old.AB,checked(old.BA+cargo));
                }
            }
            ulong dispatchCargo=0,receptionCargo=0;
            foreach(var d in sent[ordinal])
            {
                if(d.Lot.Owner!=source.Owner||d.Lot.Commodity!=receipt.Source.Commodity||
                    !originTree.Reverse.ContainsKey(d.Lot.Tile)||d.CargoMicro==0)
                    throw new ArgumentException("Unadmitted dispatch site.");
                dispatchCargo=checked(dispatchCargo+d.CargoMicro);
                Site(d.Lot.Tile,origin:d.CargoMicro);Balance(d.Lot.Tile,d.CargoMicro);
                var cursor=d.Lot.Tile;
                while(cursor!=originTree.Anchor)
                {
                    var step=originTree.Reverse[cursor].Step!;
                    Add(step,d.CargoMicro);cursor=step.To;
                }
            }
            foreach(var d in received[ordinal])
            {
                if(d.Member.Pool!=receipt.Target||!targetTree.Forward.ContainsKey(d.Member.Tile)||d.CargoMicro==0)
                    throw new ArgumentException("Unadmitted reception site.");
                receptionCargo=checked(receptionCargo+d.CargoMicro);
                Site(d.Member.Tile,destination:d.CargoMicro);Balance(d.Member.Tile,-new BigInteger(d.CargoMicro));
                var cursor=d.Member.Tile;
                while(cursor!=targetTree.Anchor)
                {
                    var step=targetTree.Forward[cursor].Step!;
                    Add(step,d.CargoMicro);cursor=step.From;
                }
            }
            if(dispatchCargo!=receipt.CargoMicro||receptionCargo!=receipt.CargoMicro||receipt.CargoMicro==0)
                throw new ArgumentException("Endpoint cargo does not reconcile.");
            var node=new SuefProvinceMixedNode(source);
            var at=originTree.Anchor;
            BigInteger coarsePhysical=0,coarseTariff=0;
            foreach(var leg in route.Route.Legs)
            {
                if(leg.From!=node)throw new ArgumentException("Disconnected coarse itinerary.");
                var path=GroundLeg(leg);
                BigInteger physical=0,tariff=0;
                foreach(var step in path)
                {
                    if(step.From!=at)throw new InvalidOperationException("Disconnected ground witness.");
                    Add(step,receipt.CargoMicro);at=step.To;
                    physical+=step.Rate;tariff+=step.Tariff;
                }
                if(physical!=leg.PhysicalHalfMicro||tariff!=leg.TariffHalfMicro)
                    throw new InvalidOperationException("Coarse leg rate mismatch.");
                coarsePhysical+=physical;coarseTariff+=tariff;node=leg.To;
            }
            if(node!=new SuefProvinceMixedNode(destination)||at!=targetTree.Anchor||
                coarsePhysical!=route.Route.PhysicalHalfMicro||coarseTariff!=route.Route.TariffHalfMicro)
                throw new InvalidOperationException("Ground witness does not reach the intended destination.");
            BigInteger freight=0,toll=0,removed=0;
            foreach(var (edge,flow) in flows)
            {
                ulong cancel=Math.Min(flow.AB,flow.BA);
                ulong ab=flow.AB-cancel,ba=flow.BA-cancel;
                removed+=2*new BigInteger(cancel);
                if(ab==0&&ba==0)continue;
                var arc=flow.Forward??flow.Reverse!;
                var low=flow.Forward is not null?arc.From:arc.To;
                var high=flow.Forward is not null?arc.To:arc.From;
                if(flow.Reverse is not null&&(flow.Reverse.From!=high||flow.Reverse.To!=low))
                    throw new InvalidOperationException("Inconsistent physical edge endpoints.");
                void Account(Arc step,ulong cargo)
                {
                    Balance(step.From,-new BigInteger(cargo));Balance(step.To,cargo);
                    Site(step.From,outgoing:cargo);Site(step.To,incoming:cargo);
                    freight+=new BigInteger(cargo)*step.Rate*5000;
                    toll+=new BigInteger(cargo)*step.Tariff*5000;
                }
                if(ab>0)Account(flow.Forward!,ab);
                if(ba>0)Account(flow.Reverse!,ba);
                if(loads.TryGetValue(edge,out var prior))
                {
                    if(prior.Low!=low||prior.High!=high)throw new InvalidOperationException("Conflicting shared resource identity.");
                    ab=checked(ab+prior.LowToHighCargo);ba=checked(ba+prior.HighToLowCargo);
                }
                loads[edge]=new(edge,low,high,ab,ba);
            }
            if(balance.Values.Any(v=>!v.IsZero))
                throw new InvalidOperationException("Ground flow does not conserve cargo at every site.");
            // Negative reconstructed returns are exposed, not hidden by the
            // market's estimated rates. No actual money is posted here.
            audits.Add(new(ordinal,freight,toll,receipt.GrossScaled-receipt.TaxScaled-freight-toll,removed));
        }
        return new(SourceCycle,Array.AsReadOnly(loads.Values.OrderBy(e=>e.Edge.FineStrategicEdgeId.Value).ToArray()),
            Array.AsReadOnly(sites.OrderBy(p=>p.Key.FineStrategicCellId.Value)
                .Select(p=>new SuefProvinceGroundFlowSite(p.Key,p.Value.Origin,p.Value.Destination,p.Value.In,p.Value.Out)).ToArray()),
            audits.AsReadOnly());
    }
}
