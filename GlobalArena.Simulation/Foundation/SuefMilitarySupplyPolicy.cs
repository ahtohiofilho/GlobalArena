using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Provisional last-leg delivery, not a new market or a stockpile. All
// routes use the opening, so order permutations cannot alter procurement.
internal sealed class SuefMilitarySupplyPolicy
{
    internal const uint Scale=1_000_000U;
    internal bool NativeProcurement {get;}
    internal bool LastLegWork {get;}
    internal bool SettleSeaFreight {get;}
    internal bool SharedSeaHistory {get;}
    internal bool TemporalSupply {get;}
    internal uint SeaCostPerHopMicro {get;}
    internal uint AirCostPerHopMicro {get;}
    internal uint MaximumSeaHops {get;}
    internal uint MaximumAirHops {get;}
    internal SuefMilitarySupplyPolicy(uint seaCostPerHopMicro,uint airCostPerHopMicro,
        uint maximumSeaHops,uint maximumAirHops,bool nativeProcurement=false,bool lastLegWork=false,bool settleSeaFreight=false,bool sharedSeaHistory=false,bool temporalSupply=false)
    {
        if(nativeProcurement ? seaCostPerHopMicro!=0U || airCostPerHopMicro!=0U || maximumSeaHops!=uint.MaxValue || maximumAirHops!=uint.MaxValue:
            seaCostPerHopMicro==0U || airCostPerHopMicro==0U || maximumSeaHops==0U || maximumAirHops==0U)
            throw new ArgumentException("Require positive delivery costs and bounded reach.");
        if(lastLegWork && !nativeProcurement)throw new ArgumentException("Last-leg workload requires native procurement.");
        if(settleSeaFreight && !lastLegWork)throw new ArgumentException("Sea freight requires last-leg workload.");
        if(sharedSeaHistory && !settleSeaFreight)throw new ArgumentException("Shared history requires native sea freight.");
        if(temporalSupply && !sharedSeaHistory)throw new ArgumentException("Temporal supply requires shared history.");
        NativeProcurement=nativeProcurement;LastLegWork=lastLegWork;SettleSeaFreight=settleSeaFreight;SharedSeaHistory=sharedSeaHistory;TemporalSupply=temporalSupply;
        SeaCostPerHopMicro=seaCostPerHopMicro;AirCostPerHopMicro=airCostPerHopMicro;
        MaximumSeaHops=maximumSeaHops;MaximumAirHops=maximumAirHops;
    }

    internal static SuefMilitarySupplyPolicy Native(bool lastLegWork=false,bool settleSeaFreight=false,bool sharedSeaHistory=false,bool temporalSupply=false)=>new(0U,0U,uint.MaxValue,uint.MaxValue,true,lastLegWork,settleSeaFreight,sharedSeaHistory,temporalSupply);

    internal static uint DeliveryMicro(uint? hops,uint costPerHopMicro)
        =>hops is { } distance?checked((uint)((UInt128)Scale*Scale/
            ((UInt128)Scale+(UInt128)distance*costPerHopMicro))):0U;

    // Breadth-first, bounded, one graph per owner/base/domain. Callers supply
    // only the verified opening's legal next tiles.
    internal static Dictionary<PhysicalTacticalTileId,uint> Distances(PhysicalTacticalTileId origin,uint maximum,
        Func<PhysicalTacticalTileId,IEnumerable<PhysicalTacticalTileId>> neighbors,
        Action<PhysicalTacticalTileId,PhysicalTacticalTileId>? discovered=null)
    {
        var result=new Dictionary<PhysicalTacticalTileId,uint>{{origin,0U}};
        var pending=new Queue<PhysicalTacticalTileId>();pending.Enqueue(origin);
        while(pending.TryDequeue(out var at))
        {
            uint depth=result[at];
            if(depth>=maximum)continue;
            foreach(var n in neighbors(at))
                if(result.TryAdd(n,depth+1U)){discovered?.Invoke(at,n);pending.Enqueue(n);}
        }
        return result;
    }

    // Value equality is required by close verification and archive replay.
    internal sealed class SeaPath : IEquatable<SeaPath>
    {
        internal IReadOnlyList<PhysicalTacticalTileId> Water {get;}
        internal SeaPath(IEnumerable<PhysicalTacticalTileId> water)
        {
            var rows=water.ToArray();
            if(rows.Length==0 || rows.Distinct().Count()!=rows.Length)
                throw new ArgumentException("Sea path must contain distinct water tiles.");
            Water=Array.AsReadOnly(rows);
        }
        public bool Equals(SeaPath? other)=>other is not null && Water.SequenceEqual(other.Water);
        public override bool Equals(object? obj)=>obj is SeaPath other && Equals(other);
        public override int GetHashCode()
        {
            var hash=new HashCode();foreach(var tile in Water)hash.Add(tile);return hash.ToHashCode();
        }
    }
    internal sealed record Launch(PhysicalTacticalEdgeId Edge,ulong Capital);
    internal sealed record Delivery(PhysicalTacticalTileId Anchor,uint FractionMicro,uint? Hops=null,bool Air=false,Launch? Port=null,SeaPath? Path=null,
        SuefMilitaryAquaticSupplyRoute? AquaticRoute=null);

    // Requested cargo workload, not actual receipts or monetary charges.
    internal sealed record LastLegClaim(SuefMilitaryUnitDemand Need,uint Hops,bool Air,Launch? Port=null,SeaPath? Path=null,
        SuefMilitaryAquaticSupplyRoute? AquaticRoute=null)
    {
        // Legacy unit-cargo diagnostic; retained for historical callers.
        // New physical consumers must use the accepted cargo conversion.
        internal UInt128 CargoHopMicro=>(UInt128)Need.DemandMicro*Hops;
        internal UInt128 RequestedCargoHopMicro(FoundationCommodityCargoConversionPolicy cargo)
            =>(UInt128)cargo.CargoMicro(Need.Item,Need.DemandMicro)*Hops;
    }

    internal static IReadOnlyList<LastLegClaim> RequestedLastLeg(
        IReadOnlyList<SuefMilitaryUnitDemand> admitted,IReadOnlyDictionary<MilitaryUnitId,Delivery> access)
    {
        var result=new List<LastLegClaim>();
        foreach(var need in admitted)
        {
            if(need.Item==FoundationElectricityCommodity.Item ||
                !access.TryGetValue(need.Unit,out var route) || route.Anchor!=need.Node)continue;
            if(route.FractionMicro!=Scale || !route.Hops.HasValue)
                throw new InvalidOperationException("Admitted remote cargo lacks a verified last-leg distance.");
            result.Add(new(need,route.Hops.Value,route.Air,route.Port,route.Path,route.AquaticRoute));
        }
        return Array.AsReadOnly(result.OrderBy(r=>r.Need.Unit.Value)
            .ThenBy(r=>r.Need.Node.FineStrategicCellId.Value).ThenBy(r=>r.Need.Province.Value)
            .ThenBy(r=>r.Need.Item.Value).ThenBy(r=>r.Need.DemandMicro).ToArray());
    }

    internal static IReadOnlyList<SuefMilitaryUnitDemand> UnreachableClaims(
        IReadOnlyList<SuefMilitaryUnitDemand> needs,IReadOnlyDictionary<MilitaryUnitId,Delivery> access)
    {
        if(access.Values.Any(d=>d.FractionMicro!=0U && d.FractionMicro!=Scale))
            throw new InvalidOperationException("Native procurement requires binary physical access, not delivery discounts.");
        return Array.AsReadOnly(needs.Where(d=>access.TryGetValue(d.Unit,out var route) &&
            route.Anchor==d.Node && route.FractionMicro==0U).ToArray());
    }

    internal static IReadOnlyList<SuefMilitaryUnitDemand> AdmittedClaims(
        IReadOnlyList<SuefMilitaryUnitDemand> needs,IReadOnlyList<SuefMilitaryUnitDemand> unreachable)
        =>unreachable.Count==0?needs:Array.AsReadOnly(needs.Except(unreachable).ToArray());

    internal sealed record RemoteRequest(CivilizationId Owner,PhysicalTacticalTileId Anchor,SuefMilitaryRemotePosition Position);
    private static RemoteRequest Request(SuefMilitaryUnitDemand need)=>new(need.Owner,need.Node,need.Remote!);

    internal (IReadOnlyList<SuefMilitaryUnitDemand> Unreachable,IReadOnlyList<LastLegClaim> LastLeg) TemporalClaims(
        WorldState opening,SuefPreparedWorldGeography geography,SuefMilitaryUnitPolicy catalogue,
        IReadOnlyList<SuefMilitaryUnitDemand> needs,BaselineDiplomacyRuntimeState? declaredDiplomacy,
        SuefAquaticResourceScope.Shared.Opening? aquaticOpening=null)
    {
        var remote=needs.Where(n=>n.Remote is not null).ToArray();
        var requests=remote.Select(Request).Distinct().ToArray();
        var access=ProjectRequests(opening,geography,catalogue,
            requests.Where(r=>!r.Position.Position.River.HasValue).ToArray(),declaredDiplomacy);
        // Preserve the accepted ocean-only route when available. A
        // vessel supplied from a river port can also reach open sea
        // through its actual mouth; that is the same mixed witness.
        var riverRequests=requests.Where(r=>r.Position.Position.River.HasValue||
            aquaticOpening is not null&&!r.Position.Air&&access[r].FractionMicro==0U).ToArray();
        if(riverRequests.Length!=0)
        {
            if(!TemporalSupply||aquaticOpening is null||opening.WorldBinding!=RuntimeWorldBinding.FromSuef(geography))
                throw new InvalidOperationException("River procurement requires the verified temporal aquatic opening.");
            var diplomacy=declaredDiplomacy??opening.Diplomacy;
            var operationalAccess=catalogue.HostileBorderAccess
                ?new SuefOperationalAccess(geography,opening.Warfare.ConquestTitles,diplomacy):null;
            var hostiles=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit&&u.IsSurfaceWarship&&
                (catalogue.ProfileFor(u)!.EngageableDomains&SuefMilitaryDomain.SurfaceNaval)!=0).ToArray();
            foreach(var pair in ProjectRiverRequests(aquaticOpening,riverRequests,owner=>
                hostiles.Where(u=>diplomacy.GetRelation(owner,u.Owner)==BaselineDiplomacyRelationKind.Enemy)
                    .Select(u=>u.Position!.Value).ToHashSet(),r=>
                    operationalAccess is null||operationalAccess.Allows(r.Owner,r.Owner,new[]{r.Anchor})))
                access[pair.Key]=pair.Value;
        }
        return ClassifyTemporalClaims(needs,access);
    }

    // Same qualified request can support several commodities or presence
    // slices. Quote it once against the frozen graph, not once per need.
    internal static IReadOnlyDictionary<RemoteRequest,Delivery> ProjectRiverRequests(
        SuefAquaticResourceScope.Shared.Opening opening,IReadOnlyList<RemoteRequest> requests,
        Func<CivilizationId,IReadOnlySet<SuefMilitaryPosition>> blocked,Func<RemoteRequest,bool> anchorAllowed)
    {
        var result=new Dictionary<RemoteRequest,Delivery>();
        foreach(var group in requests.Distinct().GroupBy(r=>r.Owner))
        {
            if(!opening.Sellers.TryGetValue(group.Key,out var seller))
                throw new InvalidOperationException("Missing owner aquatic opening.");
            var blockade=blocked(group.Key);
            foreach(var request in group)
            {
                if(request.Position.Air||!request.Position.Position.IsValid)
                    throw new InvalidOperationException("Aquatic request must identify a maritime position.");
                var route=anchorAllowed(request)?seller.Autonomy.FindMilitaryAquaticSupply(
                    request.Anchor,request.Position.Position,blockade):null;
                // The fallback extends access through river geometry,
                // not an alternate admission law for legacy sea-only routes.
                if(route is not null&&!request.Position.Position.River.HasValue&&
                    route.Origin.Water.Kind!=FoundationAquaticLocationKind.RiverEdge&&
                    !route.AquaticWitness.Any(l=>l.A.Kind==FoundationMixedLocationKind.RiverEdge||
                        l.B.Kind==FoundationMixedLocationKind.RiverEdge))
                    route=null;
                result.Add(request,route is null?new(request.Anchor,0U):
                    new(request.Anchor,Scale,checked((uint)route.AquaticWitness.Count+1U),AquaticRoute:route));
            }
        }
        return result;
    }

    internal static (IReadOnlyList<SuefMilitaryUnitDemand> Unreachable,IReadOnlyList<LastLegClaim> LastLeg) ClassifyTemporalClaims(
        IReadOnlyList<SuefMilitaryUnitDemand> needs,IReadOnlyDictionary<RemoteRequest,Delivery> access)
    {
        var unreachable=new List<SuefMilitaryUnitDemand>();
        var legs=new List<LastLegClaim>();
        foreach(var need in needs.Where(n=>n.Remote is not null))
        {
            var route=access[Request(need)];
            if(route.Anchor!=need.Node)
                throw new InvalidOperationException("Temporal procurement anchor mismatch.");
            if(route.FractionMicro==0U){unreachable.Add(need);continue;}
            if(route.FractionMicro!=Scale || !route.Hops.HasValue)
                throw new InvalidOperationException("Temporal remote claim lacks binary access.");
            if(need.Item!=FoundationElectricityCommodity.Item)
                legs.Add(new(need,route.Hops.Value,route.Air,route.Port,route.Path,route.AquaticRoute));
        }
        return (unreachable.AsReadOnly(),legs.AsReadOnly());
    }

    internal IReadOnlyDictionary<MilitaryUnitId,Delivery> Project(WorldState opening,
        SuefPreparedWorldGeography geography,SuefMilitaryUnitPolicy catalogue,BaselineDiplomacyRuntimeState? declaredDiplomacy=null)
    {
        var remote=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit && (u.IsAtSea || u.IsAir)).ToArray();
        RemoteRequest Key(MilitaryUnitRuntimeState u)=>new(u.Owner,u.SupplyTile,new(u.Position!.Value,u.IsAir));
        var routes=ProjectRequests(opening,geography,catalogue,remote.Select(Key).Distinct().ToArray(),declaredDiplomacy);
        return remote.ToDictionary(u=>u.Id,u=>routes[Key(u)]);
    }

    private Dictionary<RemoteRequest,Delivery> ProjectRequests(WorldState opening,
        SuefPreparedWorldGeography geography,SuefMilitaryUnitPolicy catalogue,IReadOnlyList<RemoteRequest> remote,
        BaselineDiplomacyRuntimeState? declaredDiplomacy)
    {
        var result=new Dictionary<RemoteRequest,Delivery>();
        if(remote.Count==0)return result;
        if(opening.WorldBinding!=RuntimeWorldBinding.FromSuef(geography) || opening.SuefExploration is null)
            throw new InvalidOperationException("Supply requires exact bound opening.");
        var diplomacy=SharedSeaHistory?declaredDiplomacy??opening.Diplomacy:opening.Diplomacy;
        var operationalAccess=LastLegWork && catalogue.HostileBorderAccess?new SuefOperationalAccess(geography,opening.Warfare.ConquestTitles,diplomacy):null;
        var surface=geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        IEnumerable<PhysicalTacticalTileId> Neighbors(PhysicalTacticalTileId at)
            =>topology.Cells[checked((int)at.FineStrategicCellId.Value-1)].AdjacentCellIds
                .Select(n=>new PhysicalTacticalTileId(topology.Parameters,n));
        bool Ocean(PhysicalTacticalTileId tile)=>surface.SurfaceAt(tile.FineStrategicCellId)==FoundationFineSurfaceKind.OpenWater &&
            !surface.IsProposedLake(tile.FineStrategicCellId);
        var ports=opening.Constructions.Projects.Where(p=>p.IsActivated && !p.SuefRiverBank.HasValue)
            .GroupBy(p=>(p.Investor,p.Edge)).ToDictionary(g=>g.Key,g=>SuefCapitalRead.Surviving(opening,
                new(g.Key.Investor,null,g.Key.Edge,null),g.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro))));
        var hostiles=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit && u.IsSurfaceWarship &&
            (catalogue.ProfileFor(u)!.EngageableDomains & SuefMilitaryDomain.SurfaceNaval)!=0).ToArray();
        foreach(var ownerGroup in remote.GroupBy(u=>u.Owner))
        {
            var owner=ownerGroup.Key;
            var known=opening.SuefExploration.KnownByOwner(owner).ToHashSet();
            var blocked=hostiles.Where(u=>diplomacy.GetRelation(owner,u.Owner)==BaselineDiplomacyRelationKind.Enemy)
                .Where(u=>u.Position?.Tile.HasValue==true).Select(u=>u.Position!.Value.Tile!.Value).ToHashSet();
            var industry=SuefMilitaryIndustry.Read(opening.Treasury,owner);
            foreach(var group in ownerGroup.GroupBy(u=>(u.Anchor,u.Position.Air)))
            {
                var anchor=group.Key.Anchor;
                var launch=new HashSet<PhysicalTacticalTileId>();
                var launchPorts=new Dictionary<PhysicalTacticalTileId,Launch>();
                var selectedPorts=new Dictionary<PhysicalTacticalTileId,Launch>();
                var parents=new Dictionary<PhysicalTacticalTileId,PhysicalTacticalTileId>();
                var paths=new Dictionary<PhysicalTacticalTileId,SeaPath>();
                if(!group.Key.Air)
                    foreach(var id in topology.Cells[checked((int)anchor.FineStrategicCellId.Value-1)].IncidentEdgeIds)
                    {
                        var edge=new PhysicalTacticalEdgeId(topology.Parameters,id);
                        if(ports.GetValueOrDefault((owner,edge))==0UL)continue;
                        foreach(var cell in topology.Edges[checked((int)id.Value-1)].IncidentCellIds)
                        {
                            var n=new PhysicalTacticalTileId(topology.Parameters,cell);
                            if(n!=anchor && known.Contains(n) && Ocean(n) && !blocked.Contains(n))
                            {
                                launch.Add(n);
                                if(SettleSeaFreight)launchPorts.Add(n,new(edge,ports[(owner,edge)]));
                            }
                        }
                    }
                bool operating=(operationalAccess is null || operationalAccess.Allows(owner,owner,new[]{anchor})) && (group.Key.Air
                    ?industry.Any(c=>c.Node==anchor && c.Family==SuefIndustrialFamily.Aeronautics && c.SurvivingMoneyMicro>0)
                    :launch.Count!=0);
                var distances=operating && known.Contains(anchor)
                    ?Distances(anchor,group.Key.Air?MaximumAirHops:MaximumSeaHops,at=>
                        group.Key.Air?Neighbors(at).Where(known.Contains):
                        at==anchor?(SettleSeaFreight?launch.OrderByDescending(n=>launchPorts[n].Capital).ThenBy(n=>n.FineStrategicCellId.Value):launch):Neighbors(at).Where(n=>known.Contains(n) && Ocean(n) && !blocked.Contains(n)),
                        SettleSeaFreight && !group.Key.Air?(at,n)=>{selectedPorts.Add(n,at==anchor?launchPorts[n]:selectedPorts[at]);if(SharedSeaHistory)parents.Add(n,at);}:null)
                    :new Dictionary<PhysicalTacticalTileId,uint>();
                foreach(var u in group)
                {
                    uint? hops=distances.TryGetValue(u.Position.Tile,out var distance)?distance:null;
                    SeaPath? path=null;
                    if(SharedSeaHistory && !group.Key.Air && hops is >0U)
                    {
                        var at=u.Position.Tile;
                        if(!paths.TryGetValue(at,out path))
                        {
                            var water=new List<PhysicalTacticalTileId>();
                            for(var cursor=at;cursor!=anchor;cursor=parents[cursor])water.Add(cursor);
                            water.Reverse();path=new SeaPath(water);paths.Add(at,path);
                        }
                    }
                    result.Add(u,new(anchor,DeliveryMicro(hops,group.Key.Air?AirCostPerHopMicro:SeaCostPerHopMicro),LastLegWork?hops:null,LastLegWork && group.Key.Air,selectedPorts.GetValueOrDefault(u.Position.Tile),path));
                }
            }
        }
        return result;
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write(SeaCostPerHopMicro);w.Write(AirCostPerHopMicro);w.Write(MaximumSeaHops);w.Write(MaximumAirHops);
        if(NativeProcurement)w.Write("GA-SUEF-NATIVE-SUPPLY-ADMISSION-V1");
        if(LastLegWork)w.Write("GA-SUEF-MILITARY-LAST-LEG-WORK-V1");
        if(SettleSeaFreight)w.Write("GA-SUEF-MILITARY-SEA-FREIGHT-V1");
        if(SharedSeaHistory)w.Write("GA-SUEF-MILITARY-SHARED-SEA-HISTORY-V1");
        if(TemporalSupply)w.Write("GA-SUEF-MILITARY-TEMPORAL-SUPPLY-V1");
    }
}
