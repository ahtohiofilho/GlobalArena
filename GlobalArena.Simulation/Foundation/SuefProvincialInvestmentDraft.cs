using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit opt-in expenditure permission, separate from occupation
// automation. Limits are per submitted turn, not recurring reservations.
internal sealed record SuefProvincialInvestmentPermission(StrategicCellId Province,
    bool AllowProductive,bool AllowLogistics,ulong MaxMoneyMicro);
internal sealed record SuefProvincialInvestmentPolicy(CivilizationId Owner,
    IReadOnlyList<SuefProvincialInvestmentPermission> Provinces,ulong MaxMoneyMicro,ulong MinimumCashReserveMoneyMicro);
internal sealed record SuefProvincialInvestmentProposal(StrategicCellId Province,
    SuefEdgeFundingOrder? Ground=null,SuefProductiveFundingOrder? Productive=null);
internal sealed record SuefProvincialInvestmentSpend(StrategicCellId Province,
    BigInteger ProductiveMoneyMicro,BigInteger LogisticsMoneyMicro)
{
    internal BigInteger TotalMoneyMicro=>ProductiveMoneyMicro+LogisticsMoneyMicro;
}

// A trusted host submits prospective funding, not a second treasury.
// All geography, worker presence, cash, title and work checks are
// evaluated against the exact current opening. No market solve here.
internal sealed class SuefProvincialInvestmentDraft
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFirstEconomicPublication _publication;
    internal CivilizationId Owner { get; }
    internal ulong SourceCycle=>_opening.Revision;
    internal IReadOnlyList<SuefEdgeFundingOrder> Ground { get; }
    internal IReadOnlyList<SuefProductiveFundingOrder> Productive { get; }
    internal IReadOnlyList<SuefProvincialInvestmentSpend> Spend { get; }
    internal BigInteger FundingScaled { get; }
    internal BigInteger CashAfterFundingScaled { get; }
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening) &&
        ReferenceEquals(_session.LatestAccepted,_publication);

    private SuefProvincialInvestmentDraft(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefFirstEconomicPublication publication,CivilizationId owner,SuefEdgeFundingOrder[] ground,
        SuefProductiveFundingOrder[] productive,SuefProvincialInvestmentSpend[] spend,BigInteger funding,BigInteger cashAfter)
    {
        _session=session;_opening=opening;_publication=publication;Owner=owner;
        Ground=Array.AsReadOnly(ground);Productive=Array.AsReadOnly(productive);Spend=Array.AsReadOnly(spend);
        FundingScaled=funding;CashAfterFundingScaled=cashAfter;
    }

    internal static SuefProvincialInvestmentDraft Prepare(SuefConsecutiveEconomicSession session,
        SuefProvincialInvestmentPolicy policy,IEnumerable<SuefProvincialInvestmentProposal> proposals)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(policy.Provinces);
        ArgumentNullException.ThrowIfNull(proposals);
        var opening=session.Current;
        var publication=session.LatestAccepted;
        if(publication is null || !ReferenceEquals(opening,publication.State) ||
            !opening.Treasury.HasClosedEconomicCycle)
            throw new InvalidOperationException("Investment requires accepted opening cash.");
        var geography=session.CurrentProvider.Geography;
        var permissions=policy.Provinces.ToArray();
        if(!opening.Civilizations.Civilizations.Contains(policy.Owner) ||
            permissions.Any(p=>p is null || !p.Province.IsValid || !geography.Boards.ContainsKey(p.Province)) ||
            permissions.Select(p=>p.Province).Distinct().Count()!=permissions.Length)
            throw new ArgumentException("Require actual owner and unique known province permissions.");
        var byProvince=permissions.ToDictionary(p=>p.Province);
        var rows=proposals.ToArray();
        if(rows.Length==0 || rows.Any(p=>p is null || !p.Province.IsValid ||
            (p.Ground is null)==(p.Productive is null)))
            throw new ArgumentException("Require a nonempty batch of typed investment proposals.");
        var topology=geography.Surface.Source.World.PhysicalTopology;
        var residents=opening.Workers.Workers.Where(w=>w.Owner==policy.Owner &&
            w.TacticalTileId.HasValue && w.Activity is (PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing))
            .ToLookup(w=>w.CellId,w=>w.TacticalTileId!.Value);
        var edgeIds=rows.Where(p=>p.Ground is not null).Select(p=>p.Ground!.Edge)
            .ToHashSet();
        if(edgeIds.Any(e=>!e.IsValid || e.FineGoldbergParameters!=topology.Parameters))
            throw new ArgumentException("Require a bound logistical edge.");
        var fineIds=edgeIds.Select(e=>e.FineStrategicEdgeId).ToHashSet();
        var edges=topology.Edges.Where(e=>fineIds.Contains(e.Id)).ToDictionary(e=>e.Id);
        var spend=new List<SuefProvincialInvestmentSpend>();
        var ground=new List<SuefEdgeFundingOrder>();
        var productive=new List<SuefProductiveFundingOrder>();
        foreach(var group in rows.GroupBy(p=>p.Province).OrderBy(g=>g.Key.Value))
        {
            if(!byProvince.TryGetValue(group.Key,out var permission))
                throw new InvalidOperationException("Province has no investment permission.");
            BigInteger localProductive=0,localLogistics=0;
            var anchors=residents[group.Key].ToHashSet();
            foreach(var proposal in group)
            {
                if(proposal.Productive is { } site)
                {
                    if(!permission.AllowProductive || site.Investor!=policy.Owner || site.MoneyMicro==0UL ||
                        !site.Target.IsValid || !anchors.Contains(site.Target.Node))
                        throw new InvalidOperationException("Productive investment outside permitted own resident scope.");
                    localProductive+=site.MoneyMicro;
                    productive.Add(site);
                }
                else if(proposal.Ground is { } edge)
                {
                    if(!permission.AllowLogistics || edge.Investor!=policy.Owner || edge.MoneyMicro==0UL ||
                        !edges.TryGetValue(edge.Edge.FineStrategicEdgeId,out var physical) ||
                        !anchors.Any(n=>physical.IncidentCellIds.Contains(n.FineStrategicCellId) &&
                            (!edge.RiverBank.HasValue || edge.RiverBank==n.FineStrategicCellId)))
                        throw new InvalidOperationException("Logistical investment outside permitted own resident scope.");
                    localLogistics+=edge.MoneyMicro;
                    ground.Add(edge);
                }
            }
            var total=new SuefProvincialInvestmentSpend(group.Key,localProductive,localLogistics);
            if(total.TotalMoneyMicro>permission.MaxMoneyMicro)
                throw new InvalidOperationException("Provincial investment limit exceeded.");
            spend.Add(total);
        }
        if(ground.Select(o=>(o.Edge,o.RiverBank)).Distinct().Count()!=ground.Count ||
            productive.Select(o=>o.Target).Distinct().Count()!=productive.Count)
            throw new ArgumentException("Require one funding proposal per physical asset.");
        BigInteger requested=spend.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.TotalMoneyMicro);
        if(requested>policy.MaxMoneyMicro)
            throw new InvalidOperationException("Civilization investment limit exceeded.");
        BigInteger funding=ground.Aggregate(BigInteger.Zero,(sum,o)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(o.MoneyMicro))+
            productive.Aggregate(BigInteger.Zero,(sum,o)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(o.MoneyMicro));
        var cash=opening.Treasury.Get(policy.Owner).CashScaled-funding;
        if(cash<GlobalArenaMoneyScale.FromMoneyMicro(policy.MinimumCashReserveMoneyMicro))
            throw new InvalidOperationException("Investment exceeds opening cash after reserve.");
        if(!ReferenceEquals(session.Current,opening) || !ReferenceEquals(session.LatestAccepted,publication))
            throw new InvalidOperationException("Opening changed during provincial investment preparation.");
        session.ValidateProvincialInvestmentFunding(ground,productive);
        if(!ReferenceEquals(session.Current,opening) || !ReferenceEquals(session.LatestAccepted,publication))
            throw new InvalidOperationException("Opening changed during funding validation.");
        return new(session,opening,publication,policy.Owner,ground.ToArray(),productive.ToArray(),
            spend.ToArray(),funding,cash);
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session))throw new ArgumentException("Investment draft belongs to another session.");
        if(!IsCurrent)throw new InvalidOperationException("Stale provincial investment draft.");
    }
}
