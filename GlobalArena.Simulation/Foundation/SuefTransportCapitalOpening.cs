using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One immutable read adapter for native transport stock and its
/// construction evidence. WorldState.FundConstruction only debits treasury
/// and reserves a project. ActivateCompletedConstruction writes transport
/// capital exactly once. Thus committed transport stock is already total
/// activated capital (including earlier immediate investment). The project
/// subtotal is a consistency check, never a second capital ledger.
/// Detached inventory/ledger input does not establish signed world identity.</summary>
internal sealed class SuefTransportCapitalOpening
{
    internal PhysicalTransportInfrastructureRuntimeState Inventory { get; }
    internal IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> ActivatedCapital { get; }

    private SuefTransportCapitalOpening(PhysicalTransportInfrastructureRuntimeState inventory,
        Dictionary<PhysicalTacticalEdgeId,ulong> activated)
    {
        Inventory=inventory;
        ActivatedCapital=new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalTacticalEdgeId,ulong>(activated);
    }

    internal static SuefTransportCapitalOpening Capture(WorldState snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Capture(snapshot.Transport,snapshot.Constructions);
    }

    internal static SuefTransportCapitalOpening Capture(PhysicalTransportInfrastructureRuntimeState inventory,
        FoundationConstructionRuntimeState construction)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(construction);
        if (!inventory.IsInitialized || !construction.IsInitialized)
            throw new ArgumentException("Initialized transport inventory and construction evidence required.");
        var assets=inventory.Edges.ToDictionary(p=>p.Edge);
        // Only nonzero committed entries are needed; missing means zero.
        var capital=assets.Values.Where(p=>p.CommittedInvestmentMoneyMicro.GetValueOrDefault()>0UL)
            .ToDictionary(p=>p.Edge,p=>p.CommittedInvestmentMoneyMicro.GetValueOrDefault());
        var projectCapital=new Dictionary<PhysicalTacticalEdgeId,ulong>();
        foreach(var project in construction.Projects)
        {
            if (!assets.TryGetValue(project.Edge,out var asset) ||
                asset.CargoMicroAtReferenceLoad==ulong.MaxValue ||
                asset.NaturalConstructionCostMoneyMicro is not >0UL ||
                asset.OwnershipKind==PhysicalTransportOwnershipKind.UnownedInfrastructure ||
                (asset.OwnershipKind==PhysicalTransportOwnershipKind.Owned &&
                    asset.InfrastructureOwner!=project.Investor))
                throw new ArgumentException("Construction project lacks compatible physical stock.",nameof(construction));
            if (!project.IsActivated) continue;
            if (asset.OwnershipKind!=PhysicalTransportOwnershipKind.Owned ||
                asset.InfrastructureOwner!=project.Investor)
                throw new ArgumentException("Activated construction lacks matching title.",nameof(construction));
            ulong subtotal=checked(projectCapital.GetValueOrDefault(project.Edge)+project.FundedMoneyMicro);
            if (subtotal>capital.GetValueOrDefault(project.Edge))
                throw new ArgumentException("Activated project subtotal exceeds transport capital.",nameof(construction));
            projectCapital[project.Edge]=subtotal;
        }
        return new(inventory,capital);
    }
}
