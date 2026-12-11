using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Ordered physical command, not a signed journal event or turn.</summary>
internal readonly record struct SuefFounderStep(CivilizationId Owner, PhysicalWorkerId Worker,
    PhysicalTacticalTileId Origin, PhysicalTacticalTileId Target);

/// <summary>Detached session derived only from explicit bound genesis and
/// accepted physical steps. No arbitrary scout, revealed snapshot or worker
/// replacement is admitted. Shared knowledge is scoped to founder ownership;
/// the existing one-ring scout rule remains provisional. Natural terrestrial
/// transport is a read model only, not a funded or initialized runtime ledger.</summary>
internal sealed class SuefGenesisExploration
{
    private readonly Dictionary<PhysicalWorkerId,(CivilizationId Owner,SuefMovementExplorationCandidate Scout)> _scouts=new();
    private readonly Dictionary<CivilizationId,SuefRevealedTerritoryCandidate> _territories=new();
    private readonly Lazy<SuefPreparedLandTopology> _land;
    internal WorldState Genesis { get; }

    private SuefGenesisExploration(SuefPreparedWorldGeography geography,
        CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders)
    {
        Genesis=WorldState.CreateSuefBound(geography,civilizations,founders);
        _land=new(()=>new SuefPreparedLandTopology(geography.Surface));
        foreach(var worker in Genesis.Workers.Workers.OrderBy(w=>w.Id.Value))
        {
            var scout=new SuefMovementExplorationCandidate(geography.Surface,worker.TacticalTileId!.Value);
            _scouts.Add(worker.Id,(worker.Owner,scout));
            if (_territories.TryGetValue(worker.Owner,out var territory)) territory.Observe(scout);
            else _territories.Add(worker.Owner,new SuefRevealedTerritoryCandidate(scout));
        }
    }

    internal static SuefGenesisExploration Create(SuefPreparedWorldGeography geography,
        CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders) =>
        new(geography,civilizations,founders);

    internal static SuefGenesisExploration Replay(SuefPreparedWorldGeography geography,
        CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,
        IEnumerable<SuefFounderStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var replay=Create(geography,civilizations,founders);
        foreach(var step in steps)
            if (replay.TryStep(step)!=SuefExplorationStepResult.Moved)
                throw new ArgumentException("Replay contains a rejected physical step.",nameof(steps));
        return replay;
    }

    private SuefMovementExplorationCandidate Scout(CivilizationId owner,PhysicalWorkerId worker)
    {
        if (!_scouts.TryGetValue(worker,out var entry) || entry.Owner!=owner)
            throw new ArgumentException("Worker is not in the requested civilization scope.");
        return entry.Scout;
    }

    internal PhysicalTacticalTileId Position(CivilizationId owner,PhysicalWorkerId worker) =>
        Scout(owner,worker).Position;

    internal SuefExplorationStepResult TryStep(SuefFounderStep step)
    {
        var scout=Scout(step.Owner,step.Worker);
        if (scout.Position!=step.Origin)
            throw new ArgumentException("Physical step origin differs from replay position.",nameof(step));
        var result=scout.TryStep(step.Target);
        if (result==SuefExplorationStepResult.Moved) _territories[step.Owner].Observe(scout);
        return result;
    }

    internal SuefRevealedTerritorySnapshot Knowledge(CivilizationId owner)
    {
        if (!_territories.TryGetValue(owner,out var territory))
            throw new ArgumentException("Unknown civilization scope.",nameof(owner));
        return territory.Freeze();
    }

    internal (IReadOnlyList<PhysicalTacticalTileId> Land,IReadOnlyList<SuefPreparedLandCrossing> Crossings)
        KnownLand(CivilizationId owner)
    {
        var known=Knowledge(owner);
        return _land.Value.CaptureTerritory(known);
    }
}
