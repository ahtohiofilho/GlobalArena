using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvincialOccupationCount(PhysicalWorkerOccupation Occupation,CommodityId Item,int Workers);
internal sealed record SuefProvincialWorkforceRow(CivilizationId Owner,StrategicCellId Province,
    IReadOnlyList<PhysicalWorkerId> Residents,IReadOnlyList<PhysicalWorkerId> EligibleCandidates,
    int Producing,int Idle,int Traveling,int Military,IReadOnlyList<SuefProvincialOccupationCount> Production);

// A province is the worker's existing strategic presentation region,
// not a city, a newly minted administrative entity or a title claim.
// Overlapping tactical boards do not duplicate residents. Each actual
// worker contributes to exactly one owner/region row.
internal sealed class SuefProvincialWorkforce
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFirstEconomicPublication? _publication;
    internal CivilizationId Owner { get; }
    internal ulong SourceCycle=>_opening.Revision;
    internal IReadOnlyList<SuefProvincialWorkforceRow> Provinces { get; }
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening) &&
        ReferenceEquals(_session.LatestAccepted,_publication);

    private SuefProvincialWorkforce(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefFirstEconomicPublication? publication,CivilizationId owner,SuefProvincialWorkforceRow[] rows)
    {
        _session=session;_opening=opening;_publication=publication;Owner=owner;Provinces=Array.AsReadOnly(rows);
    }

    internal static SuefProvincialWorkforce Capture(SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        ArgumentNullException.ThrowIfNull(session);
        var opening=session.Current;
        var publication=session.LatestAccepted;
        if(!opening.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Require an actual civilization.");
        var people=opening.Workers.Workers.Where(w=>w.Owner==owner).ToArray();
        var boards=session.CurrentProvider.Geography.Boards;
        if(people.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
            !boards.ContainsKey(w.CellId)))
            throw new InvalidOperationException("Require bound tactical residents with strategic presentation regions.");
        var rows=people.GroupBy(w=>w.CellId).OrderBy(g=>g.Key.Value).Select(g=>
        {
            var residents=g.OrderBy(w=>w.Id.Value).ToArray();
            var candidates=residents.Where(w=>w.Activity is PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing)
                .OrderBy(w=>w.Activity==PhysicalWorkerActivity.Other?0:1).ThenBy(w=>w.Id.Value).Select(w=>w.Id).ToArray();
            var production=residents.Where(w=>w.Activity==PhysicalWorkerActivity.Producing)
                .GroupBy(w=>(Role:w.Occupation!.Value,Item:w.Commodity))
                .OrderBy(x=>x.Key.Role).ThenBy(x=>x.Key.Item.Value)
                .Select(x=>new SuefProvincialOccupationCount(x.Key.Role,x.Key.Item,x.Count())).ToArray();
            return new SuefProvincialWorkforceRow(owner,g.Key,Array.AsReadOnly(residents.Select(w=>w.Id).ToArray()),
                Array.AsReadOnly(candidates),residents.Count(w=>w.Activity==PhysicalWorkerActivity.Producing),
                residents.Count(w=>w.Activity==PhysicalWorkerActivity.Other),
                residents.Count(w=>w.Activity==PhysicalWorkerActivity.Traveling),
                residents.Count(w=>w.Activity==PhysicalWorkerActivity.Military),Array.AsReadOnly(production));
        }).ToArray();
        if(rows.Sum(r=>r.Residents.Count)!=people.Length || !ReferenceEquals(opening,session.Current) ||
            !ReferenceEquals(publication,session.LatestAccepted))
            throw new InvalidOperationException("Provincial workforce did not reconcile with the current opening.");
        return new(session,opening,publication,owner,rows);
    }

    // A trusted management caller may request a bounded plan scoped to a
    // province's own workers. The market comparison remains global, with
    // no restriction on legitimate trade or artificial provincial prices.
    internal SuefTerritorialOccupationDraft PrepareProvince(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,StrategicCellId province,int maxCandidates,
        int maxQuotes,long maxBuyerChecks,BigInteger marginScaled)
    {
        if(!ReferenceEquals(session,_session) || !IsCurrent)
            throw new InvalidOperationException("Stale or foreign provincial workforce reading.");
        if(maxCandidates<=0)throw new ArgumentOutOfRangeException(nameof(maxCandidates));
        var row=Provinces.SingleOrDefault(p=>p.Province==province)
            ??throw new ArgumentException("No own residents in requested province.");
        var selected=row.EligibleCandidates.Take(maxCandidates).ToArray();
        if(selected.Length==0)throw new InvalidOperationException("No eligible own provincial workers.");
        return SuefTerritorialOccupationDraft.Prepare(session,paths,Owner,selected,maxQuotes,maxBuyerChecks,marginScaled);
    }
}
