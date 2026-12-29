using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Read-only installed-capital demand on the actual SUEF geography.
/// Reuse the existing integrated basket and aggregate floor. No automatic
/// market insertion, finance, capital loss or new demand coefficients.</summary>
internal static class SuefInstalledDemand
{
    internal sealed record Contribution(CivilizationId Owner,PhysicalTacticalTileId Node,
        CommodityId Commodity,FoundationInventoryDemandSource Source,
        FoundationProductiveTarget? Target,PhysicalTacticalEdgeId? Edge,
        StrategicCellId? RiverBank,ulong InstalledMoneyMicro,BigInteger Numerator,ulong DemandMicro=0UL);
    internal sealed record Reading(IReadOnlyList<FoundationPhysicalPresenceDemand> Demand,
        IReadOnlyList<Contribution> Contributions,BigInteger Denominator);

    internal static Reading Project(WorldState opening,SuefBoundNaturalLogistics provider,
        FoundationInventoryDemandPolicy policy,SuefProductiveFundingOrder? commissionedAddition=null,
        SuefEdgeFundingOrder? groundAddition=null)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(policy);
        var geography=provider.Geography;
        var primary=provider.PrimaryProduction;
        if(opening.WorldBinding!=RuntimeWorldBinding.FromSuef(geography) || primary?.Minerals is null)
            throw new InvalidOperationException("Installed demand requires bound twenty-item SUEF geography and policy.");
        return ProjectCore(opening,geography.Surface.Source.World.PhysicalTopology,geography.Surface.SurfaceAt,
            provider.PrimaryProduction,provider.HasNavigableRiverBank,policy,null,commissionedAddition,groundAddition);
    }

    // A full basket may be audited on the basic profile but cannot be
    // inserted into its eight-item market. No silent filtering of minerals.
    internal static Reading Audit(WorldState opening,SuefBoundNaturalLogistics provider,
        FoundationInventoryDemandPolicy policy,SuefSurvivingCapitalLedger? detached=null)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(policy);
        if(opening.WorldBinding!=RuntimeWorldBinding.FromSuef(provider.Geography))
            throw new InvalidOperationException("Installed demand requires bound SUEF geography.");
        return ProjectCore(opening,provider.Geography.Surface.Source.World.PhysicalTopology,provider.Geography.Surface.SurfaceAt,
            provider.PrimaryProduction,provider.HasNavigableRiverBank,policy,detached);
    }

    internal static Reading ProjectRecomposed(WorldState opening,SuefPreparedFaultWorld world,
        SuefPrimaryProduction primary,FoundationInventoryDemandPolicy policy,
        Func<PhysicalTacticalEdgeId,StrategicCellId,bool> navigableBank)
    {
        if(opening.WorldBinding!=primary.Binding||primary.Binding!=RuntimeWorldBinding.FromRecomposedSuef(world)||
            primary.Minerals is null)
            throw new InvalidOperationException("Recomposed installed demand requires bound twenty-item opening.");
        return ProjectCore(opening,world.Topology,world.SurfaceAt,primary,navigableBank,policy,null);
    }

    private static Reading ProjectCore(WorldState opening,StrategicTopology topology,
        Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,SuefPrimaryProduction? primary,
        Func<PhysicalTacticalEdgeId,StrategicCellId,bool> navigableBank,
        FoundationInventoryDemandPolicy policy,SuefSurvivingCapitalLedger? detached,
        SuefProductiveFundingOrder? commissionedAddition=null,SuefEdgeFundingOrder? groundAddition=null)
    {
         var owners=opening.Civilizations.Civilizations.ToHashSet();
        var raw=new List<Contribution>();
        PhysicalTacticalTileId Node(StrategicCellId id)=>new(topology.Parameters,id);
        bool Land(StrategicCellId id)=>surfaceAt(id)==FoundationFineSurfaceKind.Land;
        void Add(CivilizationId owner,PhysicalTacticalTileId node,FoundationInventoryDemandSource source,
            ulong capital,uint halves,FoundationProductiveTarget? target=null,PhysicalTacticalEdgeId? edge=null,
            StrategicCellId? bank=null)
        {
            if(!owners.Contains(owner) || !Land(node.FineStrategicCellId))
                throw new InvalidOperationException("Invalid installed demand owner, location or capital.");
            if(capital==0UL) return;
            foreach(var row in policy.Integrate(source,capital))
                raw.Add(new(owner,node,row.Commodity,source,target,edge,bank,capital,row.Numerator*halves));
        }

        foreach(var group in opening.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated)
            .GroupBy(p=>(p.Target,p.Investor)))
        {
            var target=group.Key.Target;
            if(target.Node.FineGoldbergParameters!=topology.Parameters ||
                primary?.SupportsTarget(target)!=true)
                throw new InvalidOperationException("Invalid installed productive target.");
            Add(group.Key.Investor,target.Node,FoundationInventoryDemandProjector.Source(target),
                SuefCapitalRead.Surviving(opening,new(group.Key.Investor,target,null,null),
                    group.Aggregate(0UL,(sum,p)=>checked(sum+p.StructuralCapitalMoneyMicro)),detached),2U,target:target);
        }

        if(commissionedAddition is { } addition)
        {
            if(addition.MoneyMicro==0UL || addition.Target.Node.FineGoldbergParameters!=topology.Parameters ||
                primary?.SupportsTarget(addition.Target)!=true ||
                opening.ProductiveInfrastructure.Projects.Any(p=>p.Target==addition.Target))
                throw new InvalidOperationException("Conditional installed demand requires a new viable productive target.");
            Add(addition.Investor,addition.Target.Node,FoundationInventoryDemandProjector.Source(addition.Target),
                addition.MoneyMicro,2U,target:addition.Target);
        }

        // Native SUEF logistics freezes capital from commissioned projects,
        // not reserved money or a duplicate transport inventory subtotal.
        var activated=opening.Constructions.Projects.Where(p=>p.IsActivated).ToArray();
        var edgeIds=activated.Select(p=>p.Edge.FineStrategicEdgeId).ToHashSet();
        var edges=topology.Edges.Where(e=>edgeIds.Contains(e.Id)).ToDictionary(e=>e.Id);
        foreach(var group in activated.GroupBy(p=>(p.Edge,p.SuefRiverBank,p.Investor)))
        {
            var key=group.Key;
            if(key.Edge.FineGoldbergParameters!=topology.Parameters)
                throw new InvalidOperationException("Foreign installed edge.");
            if(!edges.TryGetValue(key.Edge.FineStrategicEdgeId,out var edge))
                throw new InvalidOperationException("Unknown installed edge.");
            var a=edge.IncidentCellIds[0]; var b=edge.IncidentCellIds[1];
            ulong capital=SuefCapitalRead.Surviving(opening,new(key.Investor,null,key.Edge,key.SuefRiverBank),
                group.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)),detached);
            if(key.SuefRiverBank is { } bank)
            {
                if(!edge.IncidentCellIds.Contains(bank) || !navigableBank(key.Edge,bank))
                    throw new InvalidOperationException("Invalid installed river bank.");
                Add(key.Investor,Node(bank),FoundationInventoryDemandSource.PortLogistics,capital,2U,edge:key.Edge,bank:bank);
            }
            else if(Land(a)&&Land(b))
            {
                Add(key.Investor,Node(a),FoundationInventoryDemandSource.GroundLogistics,capital,1U,edge:key.Edge);
                Add(key.Investor,Node(b),FoundationInventoryDemandSource.GroundLogistics,capital,1U,edge:key.Edge);
            }
            else if((Land(a)&&surfaceAt(b)==FoundationFineSurfaceKind.OpenWater)||
                (Land(b)&&surfaceAt(a)==FoundationFineSurfaceKind.OpenWater))
                Add(key.Investor,Node(Land(a)?a:b),FoundationInventoryDemandSource.PortLogistics,capital,2U,edge:key.Edge);
            else throw new InvalidOperationException("Invalid installed land/coastal crossing.");
        }

        if(groundAddition is { } road)
        {
            if(road.RiverBank.HasValue || road.MoneyMicro==0UL || road.Edge.FineGoldbergParameters!=topology.Parameters ||
                opening.Constructions.Projects.Any(p=>p.Edge==road.Edge && !p.SuefRiverBank.HasValue))
                throw new InvalidOperationException("Conditional road demand requires a new bound ground asset.");
            var physical=topology.Edges.Single(e=>e.Id==road.Edge.FineStrategicEdgeId);
            foreach(var id in physical.IncidentCellIds)
                Add(road.Investor,Node(id),FoundationInventoryDemandSource.GroundLogistics,road.MoneyMicro,1U,edge:road.Edge);
        }
        BigInteger denominator=2_000_000UL*policy.IntegrationDenominator;
        var rows=new List<Contribution>();
        var demand=new List<FoundationPhysicalPresenceDemand>();
        foreach(var group in raw.GroupBy(r=>(r.Owner,r.Node,r.Commodity))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value)
            .ThenBy(g=>g.Key.Commodity.Value))
        {
            var ordered=group.OrderByDescending(r=>r.Numerator%denominator).ThenBy(r=>r.Source)
                .ThenBy(r=>r.Edge?.FineStrategicEdgeId.Value??0UL)
                .ThenBy(r=>r.RiverBank?.Value??0UL).ToArray();
            if(ordered.Select(r=>(r.Target,r.Edge,r.RiverBank)).Distinct().Count()!=ordered.Length)
                throw new InvalidOperationException("Duplicate installed contribution.");
            BigInteger total=ordered.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator);
            BigInteger residual=ordered.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator%denominator)/denominator;
            for(int i=0;i<ordered.Length;i++)
                rows.Add(ordered[i] with {DemandMicro=checked((ulong)(ordered[i].Numerator/denominator+
                    (i<residual?BigInteger.One:BigInteger.Zero)))});
            ulong quantity=checked((ulong)(total/denominator));
            if(quantity>0UL) demand.Add(new(group.Key.Owner,group.Key.Node,group.Key.Commodity,quantity));
        }
        return new(demand.AsReadOnly(),rows.AsReadOnly(),denominator);
    }
}
