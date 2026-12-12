using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Derive a sparse next-opening invalidation set from the accepted
/// preceding close. No caller-supplied dirty nodes, polling of all geography,
/// price threshold, second market solve or persistent duplicate event ledger.
/// Only events relevant to the present local productive proxy are included.
/// </summary>
internal static class SuefLocalEconomicEvents
{
    internal static PhysicalTacticalTileId[] AffectedNodes(SuefFirstEconomicPublication? previous)
    {
        if(previous is null) return Array.Empty<PhysicalTacticalTileId>();
        var nodes=new HashSet<PhysicalTacticalTileId>();
        foreach(var reservation in previous.Witness.GrowthReservations)
            foreach(var parent in reservation.Parents) nodes.Add(parent.Node);
        foreach(var motion in previous.Witness.MotionEvents)
            if(motion.Kind==SuefCalendarMotionKind.Arrive)
            {
                nodes.Add(motion.Step.Origin);
                nodes.Add(motion.Step.Target);
            }
        // A completed project cannot have been assigned if already active.
        // Actual positive labor, not mere orders or reserved capital, ties
        // activation to this specific accepted closing calendar.
        var worked=previous.Witness.Timeline.Where(s=>s.ProductiveProjectId.HasValue)
            .Select(s=>s.ProductiveProjectId!.Value).ToHashSet();
        if(worked.Count>0)
            foreach(var project in previous.State.ProductiveInfrastructure.Projects)
                if(project.IsActivated && worked.Contains(project.Id))
                    nodes.Add(project.Target.Node);
        return nodes.OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
    }
}
