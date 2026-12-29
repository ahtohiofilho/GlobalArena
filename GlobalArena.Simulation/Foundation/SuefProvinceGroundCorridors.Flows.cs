using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

using Arc = GlobalArena.Simulation.Foundation.SuefProvinceDirectGroundStep;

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
// Financial attribution of the retained collection portion, not a
// new physical route or an individual commodity shipment.
internal sealed record SuefProvinceCollectionCharge(SuefProvinceDispatch Dispatch,
    BigInteger FreightScaled,BigInteger TollScaled);
internal sealed record SuefProvinceGroundFlowAudit(ulong SourceCycle,
    IReadOnlyList<SuefProvinceGroundFlowEdge> Edges,IReadOnlyList<SuefProvinceGroundFlowSite> Sites,
    IReadOnlyList<SuefProvinceGroundFlowReceipt> Receipts)
{
    internal IReadOnlyList<SuefProvinceCollectionCharge>? CollectionCharges {get;init;}
    internal IReadOnlyList<FoundationMixedRouteAuditResult> AquaticAudits {get;init;}=Array.Empty<FoundationMixedRouteAuditResult>();
    internal IReadOnlyList<FoundationLogisticsResourceLoad> Resources {get;init;}=Array.Empty<FoundationLogisticsResourceLoad>();
    internal IReadOnlyDictionary<CivilizationId,IReadOnlyList<FoundationMixedLocation>> SellerFootprints {get;init;}=
        new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,IReadOnlyList<FoundationMixedLocation>>(
            new Dictionary<CivilizationId,IReadOnlyList<FoundationMixedLocation>>());
    internal IReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefTradeLoad>> SellerTradeLoads {get;init;}=
        new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefTradeLoad>>(
            new Dictionary<CivilizationId,IReadOnlyList<SuefTradeLoad>>());
    internal IReadOnlyList<FoundationMixedOwnerToll> OwnerTolls {get;init;}=Array.Empty<FoundationMixedOwnerToll>();
}

internal sealed partial class SuefProvinceGroundCorridors
{
    // Resolve each opaque coarse leg to exactly the witness used to quote
    // it. Do not infer a path from provincial IDs or request a new search.
    private IEnumerable<Arc> GroundLeg(SuefProvinceMixedLeg leg)
    {
        var from=leg.From;var to=leg.To;
        if(from.Domain.Owner!=to.Domain.Owner)
            throw new ArgumentException("Foreign coarse leg.");
        if(leg.Kind==SuefProvinceMixedLegKind.ToGateway||leg.Kind==SuefProvinceMixedLegKind.FromGateway)
        {
            if(from.Domain!=to.Domain||from.GroundArrival is not null||to.GroundArrival is not null)
                throw new ArgumentException("Invalid gateway access.");
            bool departure=leg.Kind==SuefProvinceMixedLegKind.ToGateway;
            var port=departure?to:from;var anchor=departure?from:to;
            if(port.GatewayOrdinal<=0||anchor.GatewayOrdinal!=0)
                throw new ArgumentException("Invalid gateway access nodes.");
            var paths=_gatewayPaths[new(port.Domain,port.GatewayOrdinal)];
            return departure?paths.Departure:paths.Arrival;
        }
        if(from.GatewayOrdinal!=0||to.GatewayOrdinal!=0)
            throw new ArgumentException("Ground leg cannot accept water services.");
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
        SuefProvinceEndpointPlan endpoints,bool attributeCollection=false,bool freshScratchReference=false)
        =>AuditFlows(shared,endpoints,null,null,null,attributeCollection,freshScratchReference);

    internal SuefProvinceGroundFlowAudit AuditMixedFlows(SuefProvinceSharedMarketPlan shared,
        SuefProvinceEndpointPlan endpoints,SuefProvinceAquaticGateways aquatic,
        IEnumerable<SuefProvinceAquaticBatch> batches,string cargoUnitCode,bool attributeCollection=false,
        bool freshScratchReference=false)
        =>AuditFlows(shared,endpoints,aquatic,batches,cargoUnitCode,attributeCollection,freshScratchReference);

    private SuefProvinceGroundFlowAudit AuditFlows(SuefProvinceSharedMarketPlan shared,
        SuefProvinceEndpointPlan endpoints,SuefProvinceAquaticGateways? aquatic,
        IEnumerable<SuefProvinceAquaticBatch>? batches,string? cargoUnitCode,bool attributeCollection,bool freshScratchReference)
    {
        var market=shared.Market;
        if(SourceCycle!=market.SourceCycle||SourceCycle!=endpoints.SourceCycle||
            shared.ReceiptRoutes.Count!=market.Receipts.Count||_settlementTrees.Count==0&&market.Receipts.Count>0)
            throw new ArgumentException("Require matching ground settlement witnesses.");
        if(endpoints.Dispatches.Any(d=>d.ReceiptOrdinal<=0||d.ReceiptOrdinal>market.Receipts.Count)||
            endpoints.Receptions.Any(d=>d.ReceiptOrdinal<=0||d.ReceiptOrdinal>market.Receipts.Count))
            throw new ArgumentException("Unknown receipt ordinal.");
        var waterUses=new List<SuefProvinceWaterUse>();
        var waterOrdinals=new Dictionary<(int Receipt,int Leg),ulong>();
        for(int i=0;i<shared.ReceiptRoutes.Count;i++)
        {
            var legs=shared.ReceiptRoutes[i].Route.Legs;
            for(int j=0;j<legs.Count;j++)
            {
                var leg=legs[j];
                if(leg.Kind!=SuefProvinceMixedLegKind.Water)continue;
                if(aquatic is null||aquatic.SourceCycle!=SourceCycle||
                    leg.From.GatewayOrdinal<=0||leg.To.GatewayOrdinal<=0||
                    leg.From.GroundArrival is not null||leg.To.GroundArrival is not null||
                    leg.From.Domain.Owner!=market.Receipts[i].Source.Domain.Owner||
                    leg.To.Domain.Owner!=leg.From.Domain.Owner)
                    throw new ArgumentException("Require matching admitted aquatic services.");
                ulong ordinal=checked((ulong)waterUses.Count+1);
                waterOrdinals.Add((i,j),ordinal);
                waterUses.Add(new(ordinal,new(leg.From.Domain,leg.From.GatewayOrdinal),
                    new(leg.To.Domain,leg.To.GatewayOrdinal),market.Receipts[i].Source.Commodity,
                    market.Receipts[i].CargoMicro,leg.PhysicalHalfMicro,leg.TariffHalfMicro));
            }
        }
        var water=waterUses.Count==0?null:aquatic!.AuditUses(batches!,waterUses,cargoUnitCode!);
        var sent=endpoints.Dispatches.ToLookup(d=>d.ReceiptOrdinal);
        var received=endpoints.Receptions.ToLookup(d=>d.ReceiptOrdinal);
        // Aggregate in value storage and materialize immutable published
        // rows once per edge. Keep the old replacement path in the existing
        // diagnostic reference, not in ordinary turn execution.
        var loads=new Dictionary<PhysicalTacticalEdgeId,(PhysicalTacticalTileId Low,PhysicalTacticalTileId High,ulong AB,ulong BA)>();
        var referenceLoads=freshScratchReference?new Dictionary<PhysicalTacticalEdgeId,SuefProvinceGroundFlowEdge>():null;
        var sites=new Dictionary<PhysicalTacticalTileId,(ulong Origin,ulong Destination,ulong In,ulong Out)>();
        var audits=new List<SuefProvinceGroundFlowReceipt>(market.Receipts.Count);
        // Scratch belongs to this audit invocation only. Never publish
        // it or share it across turns/threads. Reuse backing storage
        // across receipts, but reset both maps BEFORE any contribution.
        // Each receipt still cancels only its own opposing ground cargo.
        var flowScratch=freshScratchReference?null:
            new Dictionary<PhysicalTacticalEdgeId,(Arc? Forward,Arc? Reverse,ulong AB,ulong BA)>();
        var balanceScratch=freshScratchReference?null:
            new Dictionary<PhysicalTacticalTileId,BigInteger>();
        var collection=attributeCollection?new List<SuefProvinceCollectionCharge>():null;
        var tollOwners=new Dictionary<CivilizationId,BigInteger>();
        var footprints=new Dictionary<CivilizationId,HashSet<FoundationMixedLocation>>();
        var sellerLoads=new Dictionary<CivilizationId,Dictionary<SuefTradeTraversal,ulong>>();
        void CreditToll(CivilizationId owner,BigInteger amount)
            =>tollOwners[owner]=tollOwners.GetValueOrDefault(owner)+amount;
        if(water is not null)
            foreach(var row in water.Sellers.SelectMany(a=>a.OwnerTolls))CreditToll(row.Owner,row.IncomeScaled);
        void Site(PhysicalTacticalTileId tile,ulong origin=0,ulong destination=0,ulong incoming=0,ulong outgoing=0)
        {
            var s=sites.GetValueOrDefault(tile);
            sites[tile]=(checked(s.Origin+origin),checked(s.Destination+destination),
                checked(s.In+incoming),checked(s.Out+outgoing));
        }
        for(int i=0;i<market.Receipts.Count;i++)
        {
            int ordinal=i+1;var receipt=market.Receipts[i];var route=shared.ReceiptRoutes[i];
            var source=route.PhysicalSource??receipt.Source.Domain;var destination=route.Destination;
            if(source.Owner!=receipt.Source.Domain.Owner||source.Province!=receipt.Source.Domain.Province||
                route.DirectGround is not null&&(attributeCollection||route.Route.Legs.Count!=0))
                throw new ArgumentException("Invalid hybrid settlement witness.");
            if(source.Owner!=destination.Owner||destination.Province!=receipt.Target.Province)
                throw new ArgumentException("Foreign or mismatched route witness.");
            if(!footprints.TryGetValue(source.Owner,out var footprint))
                footprints.Add(source.Owner,footprint=new());
            if(!sellerLoads.TryGetValue(source.Owner,out var ownLoads))
                sellerLoads.Add(source.Owner,ownLoads=new());
            void Trade(FoundationMixedLocation a,FoundationMixedLocation b,FoundationMixedFreightLinkKind kind,ulong cargo)
            {
                var key=SuefTradeTraversal.Canonical(a,b,kind);
                ownLoads[key]=checked(ownLoads.GetValueOrDefault(key)+cargo);
            }
            void Mark(PhysicalTacticalTileId tile)=>footprint.Add(FoundationMixedLocation.Ground(tile.FineStrategicCellId));
            var originTree=_settlementTrees[source];var targetTree=_settlementTrees[destination];
            var flows=flowScratch??new Dictionary<PhysicalTacticalEdgeId,(Arc? Forward,Arc? Reverse,ulong AB,ulong BA)>();
            var balance=balanceScratch??new Dictionary<PhysicalTacticalTileId,BigInteger>();
            flows.Clear();balance.Clear();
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
            PhysicalTacticalTileId? directOrigin=null,directTarget=null;
            foreach(var d in sent[ordinal])
            {
                if(d.Lot.Owner!=source.Owner||d.Lot.Commodity!=receipt.Source.Commodity||
                    !originTree.Reverse.ContainsKey(d.Lot.Tile)||d.CargoMicro==0)
                    throw new ArgumentException("Unadmitted dispatch site.");
                dispatchCargo=checked(dispatchCargo+d.CargoMicro);
                Mark(d.Lot.Tile);Site(d.Lot.Tile,origin:d.CargoMicro);Balance(d.Lot.Tile,d.CargoMicro);
                if(route.DirectGround is not null)
                {
                    if(directOrigin is { } priorOrigin&&priorOrigin!=d.Lot.Tile)throw new ArgumentException("Regional quote requires one physical source.");
                    directOrigin=d.Lot.Tile;continue;
                }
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
                Mark(d.Member.Tile);Site(d.Member.Tile,destination:d.CargoMicro);Balance(d.Member.Tile,-new BigInteger(d.CargoMicro));
                if(route.DirectGround is not null)
                {
                    if(directTarget is { } priorTarget&&priorTarget!=d.Member.Tile)throw new ArgumentException("Regional quote requires one physical destination.");
                    directTarget=d.Member.Tile;continue;
                }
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
            BigInteger waterFreight=0,waterToll=0;
            for(int j=0;j<route.Route.Legs.Count;j++)
            {
                var leg=route.Route.Legs[j];
                if(leg.From!=node)throw new ArgumentException("Disconnected coarse itinerary.");
                if(leg.Kind==SuefProvinceMixedLegKind.Water)
                {
                    var from=aquatic!.TileOf(new(leg.From.Domain,leg.From.GatewayOrdinal));
                    var to=aquatic.TileOf(new(leg.To.Domain,leg.To.GatewayOrdinal));
                    if(at!=from)throw new InvalidOperationException("Disconnected water departure.");
                    var voyage=water!.Voyages[waterOrdinals[(i,j)]];
                    // Ground site balance includes every actual boarding
                    // and landing; water-side continuity is native-audited.
                    foreach(var step in voyage.Steps)
                    {
                        footprint.Add(step.From);footprint.Add(step.To);
                        Trade(step.From,step.To,step.Kind,receipt.CargoMicro);
                        if(step.From.Kind==FoundationMixedLocationKind.GroundTile)
                        {
                            var tile=new PhysicalTacticalTileId(from.FineGoldbergParameters,new StrategicCellId(step.From.Ordinal));
                            Balance(tile,-new BigInteger(receipt.CargoMicro));Site(tile,outgoing:receipt.CargoMicro);
                        }
                        if(step.To.Kind==FoundationMixedLocationKind.GroundTile)
                        {
                            var tile=new PhysicalTacticalTileId(from.FineGoldbergParameters,new StrategicCellId(step.To.Ordinal));
                            Balance(tile,receipt.CargoMicro);Site(tile,incoming:receipt.CargoMicro);
                        }
                    }
                    waterFreight+=voyage.PhysicalFreightScaled;waterToll+=voyage.ExternalTollsScaled;
                    coarsePhysical+=leg.PhysicalHalfMicro;coarseTariff+=leg.TariffHalfMicro;
                    at=to;node=leg.To;continue;
                }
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
            if(route.DirectGround is { } regionalPath)
            {
                var cursor=directOrigin??throw new InvalidOperationException("Missing regional source.");
                foreach(var step in regionalPath)
                {
                    if(step.From!=cursor)throw new InvalidOperationException("Disconnected regional witness.");
                    // Existing diagnostic reference retains the old copy.
                    Add(freshScratchReference?step with {}:step,receipt.CargoMicro);
                    coarsePhysical+=step.Rate;coarseTariff+=step.Tariff;cursor=step.To;
                }
                if(cursor!=directTarget)throw new InvalidOperationException("Regional witness does not reach actual destination.");
            }
            else if(node!=new SuefProvinceMixedNode(destination)||at!=targetTree.Anchor)
                throw new InvalidOperationException("Ground witness does not reach the intended destination.");
            if(coarsePhysical!=route.Route.PhysicalHalfMicro||coarseTariff!=route.Route.TariffHalfMicro)
                throw new InvalidOperationException("Route witness rate mismatch.");
            BigInteger freight=waterFreight,toll=waterToll,removed=0;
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
                    Mark(step.From);Mark(step.To);
                    Trade(FoundationMixedLocation.Ground(step.From.FineStrategicCellId),
                        FoundationMixedLocation.Ground(step.To.FineStrategicCellId),FoundationMixedFreightLinkKind.Ground,cargo);
                    Balance(step.From,-new BigInteger(cargo));Balance(step.To,cargo);
                    Site(step.From,outgoing:cargo);Site(step.To,incoming:cargo);
                    freight+=new BigInteger(cargo)*step.Rate*5000;
                    var charge=new BigInteger(cargo)*step.Tariff*5000;
                    toll+=charge;
                    // Unassigned or self-tolls remain visible in the audit,
                    // but cannot pass the financial reconciliation gate.
                    if(charge.Sign>0&&step.InfrastructureOwner is { } owner&&owner.IsValid&&owner!=source.Owner)
                        CreditToll(owner,charge);
                }
                if(ab>0)Account(flow.Forward!,ab);
                if(ba>0)Account(flow.Reverse!,ba);
                if(referenceLoads is not null)
                {
                    if(referenceLoads.TryGetValue(edge,out var prior))
                    {
                        if(prior.Low!=low||prior.High!=high)throw new InvalidOperationException("Conflicting shared resource identity.");
                        ab=checked(ab+prior.LowToHighCargo);ba=checked(ba+prior.HighToLowCargo);
                    }
                    referenceLoads[edge]=new(edge,low,high,ab,ba);
                }
                else
                {
                    if(loads.TryGetValue(edge,out var prior))
                    {
                        if(prior.Low!=low||prior.High!=high)throw new InvalidOperationException("Conflicting shared resource identity.");
                        ab=checked(ab+prior.AB);ba=checked(ba+prior.BA);
                    }
                    loads[edge]=(low,high,ab,ba);
                }
            }
            if(balance.Values.Any(v=>!v.IsZero))
                throw new InvalidOperationException("Ground flow does not conserve cargo at every site.");
            if(collection is not null)
            {
                // Apply the same cancellation fraction to every original
                // contribution in the retained direction. Only actual
                // surviving edge charges can be assigned to collection.
                // Round each financial share down, leaving the exact
                // remainder in the shared receipt charge. No extra search.
                BigInteger collectionFreight=0,collectionToll=0;
                foreach(var d in sent[ordinal])
                {
                    BigInteger p=0,t=0;
                    var cursor=d.Lot.Tile;
                    while(cursor!=originTree.Anchor)
                    {
                        var step=originTree.Reverse[cursor].Step!;
                        var original=flows[step.Edge];
                        bool forward=step.From.FineStrategicCellId.Value<step.To.FineStrategicCellId.Value;
                        ulong direct=forward?original.AB:original.BA;
                        ulong opposite=forward?original.BA:original.AB;
                        if(direct<d.CargoMicro)throw new InvalidOperationException("Missing original collection contribution.");
                        if(direct>opposite)
                        {
                            BigInteger retained=new BigInteger(d.CargoMicro)*(direct-opposite)*5000;
                            p+=retained*step.Rate/direct;
                            t+=retained*step.Tariff/direct;
                        }
                        cursor=step.To;
                    }
                    collection.Add(new(d,p,t));collectionFreight+=p;collectionToll+=t;
                }
                if(collectionFreight>freight||collectionToll>toll)
                    throw new InvalidOperationException("Collection charge exceeds retained physical flow.");
            }
            // Negative reconstructed returns are exposed, not hidden by the
            // market's estimated rates. No actual money is posted here.
            audits.Add(new(ordinal,freight,toll,receipt.GrossScaled-receipt.TaxScaled-freight-toll,removed));
        }
        var edgeRows=(referenceLoads is not null?referenceLoads.Values.AsEnumerable():
            loads.Select(p=>new SuefProvinceGroundFlowEdge(p.Key,p.Value.Low,p.Value.High,p.Value.AB,p.Value.BA)))
            .OrderBy(e=>e.Edge.FineStrategicEdgeId.Value).ToArray();
        var resources=edgeRows.ToDictionary(e=>new FoundationLogisticsResourceKey(
            FoundationLogisticsResourceKind.GroundCrossing,e.Edge.FineStrategicEdgeId.Value),e=>e.TotalCargo);
        if(water is not null)
            foreach(var row in water.Resources)
                resources[row.Resource]=checked(resources.GetValueOrDefault(row.Resource)+row.CargoMicro);
        return new(SourceCycle,Array.AsReadOnly(edgeRows),
            Array.AsReadOnly(sites.OrderBy(p=>p.Key.FineStrategicCellId.Value)
                .Select(p=>new SuefProvinceGroundFlowSite(p.Key,p.Value.Origin,p.Value.Destination,p.Value.In,p.Value.Out)).ToArray()),
            audits.AsReadOnly())
        {
            CollectionCharges=collection?.AsReadOnly(),
            SellerFootprints=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,IReadOnlyList<FoundationMixedLocation>>(
                footprints.ToDictionary(p=>p.Key,p=>(IReadOnlyList<FoundationMixedLocation>)Array.AsReadOnly(
                    p.Value.OrderBy(t=>t.Kind).ThenBy(t=>t.Ordinal).ToArray()))),
            SellerTradeLoads=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefTradeLoad>>(
                sellerLoads.ToDictionary(p=>p.Key,p=>(IReadOnlyList<SuefTradeLoad>)Array.AsReadOnly(
                    p.Value.OrderBy(t=>t.Key.A.Kind).ThenBy(t=>t.Key.A.Ordinal)
                        .ThenBy(t=>t.Key.B.Kind).ThenBy(t=>t.Key.B.Ordinal).ThenBy(t=>t.Key.Kind)
                        .Select(t=>new SuefTradeLoad(t.Key,t.Value)).ToArray()))),
            AquaticAudits=water?.Sellers??Array.Empty<FoundationMixedRouteAuditResult>(),
            OwnerTolls=Array.AsReadOnly(tollOwners.OrderBy(p=>p.Key.Value)
                .Select(p=>new FoundationMixedOwnerToll(p.Key,p.Value)).ToArray()),
            Resources=Array.AsReadOnly(resources.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary)
                .Select(p=>new FoundationLogisticsResourceLoad(p.Key,p.Value)).ToArray())
        };
    }
}
