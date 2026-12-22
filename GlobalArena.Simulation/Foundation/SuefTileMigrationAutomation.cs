using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileMigrationAutomationRequest(CivilizationId Owner,ulong HorizonMicro,
    BigInteger MinimumCashScaled,int MaxCandidateChecks,int MaxQuotes,bool PlanningInputsChanged=false,
    IReadOnlyList<StrategicCellId>? EnabledProvinces=null);

internal sealed record SuefTileMigrationAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,
    IReadOnlyList<SuefFounderStep> SubmittedAutomaticMoves,int ExaminedCandidates,int EstimatedCandidates,
    int QuoteCount,int RemainingCandidates);

internal sealed record SuefTileMigrationSchedule(SuefTileMigrationSweep Sweep,SuefTerritorialProvinceScope Scope,
    ulong Cycle,ulong HorizonMicro,BigInteger MinimumCashScaled);

// Only candidate identities persist, not results, prices or route evidence.
// A finite prefix drains before new events replenish it.
internal sealed class SuefTileMigrationSweep
{
    private readonly SuefFounderStep[] _remaining;
    private readonly bool _refresh;
    internal static SuefTileMigrationSweep Empty {get;}=new(Array.Empty<SuefFounderStep>(),false);
    internal int RemainingCount=>_remaining.Length;
    internal bool NeedsReview=>_refresh||_remaining.Length!=0;

    private SuefTileMigrationSweep(SuefFounderStep[] remaining,bool refresh)
    {
        _remaining=remaining;_refresh=refresh;
    }

    internal SuefTileMigrationSweep RequestRefresh()=>new(_remaining,true);

    internal (SuefTileMigrationSweep Sweep,IReadOnlyList<SuefFounderStep> Candidates,
        SuefTerritorialAutomationTrigger Triggers) Select(IEnumerable<SuefFounderStep> eligible,
            SuefTerritorialAutomationTrigger events)
    {
        var ordered=eligible.Distinct().OrderBy(s=>s.Worker.Value)
            .ThenBy(s=>s.Origin.FineStrategicCellId.Value).ThenBy(s=>s.Target.FineStrategicCellId.Value).ToArray();
        var set=ordered.ToHashSet();
        var remaining=_remaining.Where(set.Contains).ToArray();
        bool continuation=NeedsReview,refresh=_refresh;
        if(remaining.Length==0)
        {
            if(events==SuefTerritorialAutomationTrigger.None&&!refresh)
                return (Empty,Array.Empty<SuefFounderStep>(),events);
            remaining=ordered;refresh=false;
        }
        else if((events&~SuefTerritorialAutomationTrigger.IdleResident)!=SuefTerritorialAutomationTrigger.None)
            refresh=true;
        if(continuation)events|=SuefTerritorialAutomationTrigger.PendingSweep;
        return (new(remaining,refresh),Array.AsReadOnly(remaining),events);
    }

    internal SuefTileMigrationSweep Complete(int examined)
    {
        if(examined<0||examined>_remaining.Length)throw new ArgumentOutOfRangeException(nameof(examined));
        return new(_remaining.Skip(examined).ToArray(),_refresh);
    }
}
