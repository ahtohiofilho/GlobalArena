using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit physical closes between birth opportunities; no gameplay
// default. Keep R239D parity boundary in physical turns (1..12).
// Skipped or exhausted opportunities never accumulate birth credits.
internal sealed record SuefDemographicCadence
{
    internal uint IntervalTurns { get; }
    internal SuefDemographicCadence(uint intervalTurns)
    {
        if(intervalTurns==0U) throw new ArgumentOutOfRangeException(nameof(intervalTurns));
        IntervalTurns=intervalTurns;
    }
    internal bool IsBirthClose(ulong turn)
    {
        if(turn==0UL) throw new ArgumentOutOfRangeException(nameof(turn));
        return turn%IntervalTurns==0UL;
    }
}

internal sealed record SuefDemographicPlan(ulong Turn,bool BirthOpportunity,bool GlobalPool,
    IReadOnlyList<(PhysicalWorkerId Parent,FoundationPhysicalPresenceBirth Birth)> Births,
    IReadOnlyList<PhysicalWorkerRuntimeRecord> AgedWorkers)
{
    // Detached evidence only. Births are planned from the accepted physical
    // timeline, not position at the closing instant or fictional cities.
    internal static SuefDemographicPlan Evaluate(WorldState opening,SuefFirstEconomicPublication close,
        SuefPreparedWorldGeography geography,SuefDemographicCadence cadence)
    {
        ArgumentNullException.ThrowIfNull(cadence);
        var settled=close.State;
        var binding=RuntimeWorldBinding.FromSuef(geography);
        if(opening.WorldBinding!=binding || settled.WorldBinding!=binding ||
            opening.SuefExploration is null || settled.SuefExploration is null ||
            close.Witness.Beginning!=new CanonicalWorldStateHasher().Compute(opening) ||
            settled.Revision!=checked(opening.Revision+1UL) ||
            opening.PurchasedDemography.IsInitialized || opening.CityResidences.IsInitialized ||
            opening.Workers.Workers.Any(w=>!w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Birth planning needs the exact accepted individual SUEF census.");
        var before=opening.Workers.Workers.ToDictionary(w=>w.Id);
        if(settled.Workers.Workers.Count!=before.Count || settled.Workers.Workers.Any(w=>
            !before.TryGetValue(w.Id,out var prior) || w.Owner!=prior.Owner || w.BirthWaitTurns!=prior.BirthWaitTurns))
            throw new InvalidOperationException("Census or waiting weights changed before demographic phase.");
        ulong turn=settled.Revision;
        bool opportunity=cadence.IsBirthClose(turn);
        var births=Array.Empty<(PhysicalWorkerId Parent,FoundationPhysicalPresenceBirth Birth)>();
        if(opportunity)
        {
            var eligible=close.Witness.Timeline.Where(s=>s.DurationMicro>0U &&
                s.Activity!=PhysicalWorkerActivity.Traveling &&
                geography.Surface.SurfaceAt(s.Node.FineStrategicCellId)==FoundationFineSurfaceKind.Land)
                .Select(s=>new FoundationWorkerTemporalNodeSlice(s.Worker,s.Node,s.DurationMicro,
                    s.Activity==PhysicalWorkerActivity.Producing?s.DurationMicro:0U,s.Activity,s.Occupation))
                .ToLookup(s=>s.Worker);
            string key="R239C-AUTOMATIC|"+close.Witness.Beginning+"|"+close.Witness.ScheduleDigest;
            births=FoundationPhysicalPresenceDemographicProjector.SelectAutomaticBirths(opening,eligible,key,turn).ToArray();
        }
        var aged=FoundationPurchasedBirthLottery.AdvanceWaitingCounters(settled.Workers.Workers,births.Select(b=>b.Parent));
        return new(turn,opportunity,turn>FoundationPhysicalPresenceDemographicProjector.AutomaticDemographicParityLastTurn,
            Array.AsReadOnly(births),aged);
    }
}
