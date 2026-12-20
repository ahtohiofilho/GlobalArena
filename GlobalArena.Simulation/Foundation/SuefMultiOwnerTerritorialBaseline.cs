using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMultiOwnerTerritorialReading(ulong SourceCycle,
    FoundationPhysicalCommodityMarketInputs Inputs,IReadOnlyList<SuefMultiOwnerMarketEstimate> Goods,
    IReadOnlyDictionary<CivilizationId,BigInteger> OperatingResultsScaled,SuefNutritionReading Nutrition,
    int QuoteCount,long BuyerChecks,long BuyerCheckBound);

internal sealed record SuefProvincialExpansionMarketReading(SuefFounderStep Candidate,
    SuefMultiOwnerTerritorialReading Stay,SuefMultiOwnerTerritorialReading Expanded,int QuoteBound,long BuyerCheckBound)
{
    internal BigInteger OperatingGainScaled=>Expanded.OperatingResultsScaled[Candidate.Owner]-Stay.OperatingResultsScaled[Candidate.Owner];
    internal int QuoteCount=>checked(Stay.QuoteCount+Expanded.QuoteCount);
    internal long BuyerChecks=>checked(Stay.BuyerChecks+Expanded.BuyerChecks);
    internal bool IntroducesOwnZeroH=>Stay.Nutrition.Records.Where(h=>h.Owner==Candidate.Owner && h.EfficiencyMicro.Sign>0)
        .Any(h=>Expanded.Nutrition.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
}

internal sealed record SuefMultiOwnerTwoCloseReading(SuefMultiOwnerTerritorialReading First,
    SuefMultiOwnerTerritorialReading Second,int QuoteCount,long BuyerChecks,long BuyerCheckBound)
{
    internal BigInteger Result(CivilizationId owner)=>First.OperatingResultsScaled[owner]+Second.OperatingResultsScaled[owner];
}

internal sealed record SuefProvincialInvestmentHorizonTurn(int Turn,
    SuefMultiOwnerTerritorialReading Stay,SuefMultiOwnerTerritorialReading Invested,
    BigInteger IncrementalOperatingResultScaled,BigInteger CumulativeNetCashScaled,bool IntroducesOwnZeroH);

internal sealed record SuefProvincialInvestmentHorizon(SuefProvincialInvestmentCandidate Candidate,
    ulong RequiredWorkMicro,IReadOnlyList<SuefProvincialInvestmentHorizonTurn> Turns,
    int QuoteCount,long BuyerChecks,int QuoteBound,long BuyerCheckBound,
    SuefMultiOwnerTerritorialPaths? ConditionalPaths)
{
    internal BigInteger IncrementalCashScaled=>Turns[^1].CumulativeNetCashScaled;
    internal bool IntroducesOwnZeroH=>Turns.Any(t=>t.IntroducesOwnZeroH);
    internal int? PaybackTurn=>Turns.Where(t=>t.CumulativeNetCashScaled.Sign>=0)
        .Select(t=>(int?)t.Turn).FirstOrDefault();
}

internal sealed record SuefProvincialProductiveForecast(SuefProductiveFundingOrder Funding,PhysicalWorkerId Builder,
    ulong RequiredWorkMicro,SuefMultiOwnerTwoCloseReading Baseline,SuefMultiOwnerTwoCloseReading Invested,
    int QuoteBound,long BuyerCheckBound)
{
    internal int QuoteCount=>checked(Baseline.QuoteCount+Invested.QuoteCount);
    internal long BuyerChecks=>checked(Baseline.BuyerChecks+Invested.BuyerChecks);
    internal BigInteger IncrementalOperatingResultScaled=>Invested.Result(Funding.Investor)-Baseline.Result(Funding.Investor);
    internal BigInteger IncrementalCashScaled=>IncrementalOperatingResultScaled-GlobalArenaMoneyScale.FromMoneyMicro(Funding.MoneyMicro);
    internal bool IntroducesOwnZeroH=>NewZero(Baseline.First,Invested.First)||NewZero(Baseline.Second,Invested.Second);
    private bool NewZero(SuefMultiOwnerTerritorialReading before,SuefMultiOwnerTerritorialReading after)
        =>before.Nutrition.Records.Where(h=>h.Owner==Funding.Investor && h.EfficiencyMicro.Sign>0)
            .Any(h=>after.Nutrition.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
}

internal sealed record SuefProvincialLogisticsForecast(SuefEdgeFundingOrder Funding,PhysicalWorkerId Builder,
    ulong RequiredWorkMicro,SuefMultiOwnerTwoCloseReading Baseline,SuefMultiOwnerTwoCloseReading Invested,
    SuefMultiOwnerTerritorialPaths ConditionalPaths,int QuoteBound,long BuyerCheckBound)
{
    internal int QuoteCount=>checked(Baseline.QuoteCount+Invested.QuoteCount);
    internal long BuyerChecks=>checked(Baseline.BuyerChecks+Invested.BuyerChecks);
    internal BigInteger IncrementalOperatingResultScaled=>Invested.Result(Funding.Investor)-Baseline.Result(Funding.Investor);
    internal BigInteger IncrementalCashScaled=>IncrementalOperatingResultScaled-GlobalArenaMoneyScale.FromMoneyMicro(Funding.MoneyMicro);
    internal bool IntroducesOwnZeroH=>NewZero(Baseline.First,Invested.First)||NewZero(Baseline.Second,Invested.Second);
    private bool NewZero(SuefMultiOwnerTerritorialReading before,SuefMultiOwnerTerritorialReading after)
        =>before.Nutrition.Records.Where(h=>h.Owner==Funding.Investor && h.EfficiencyMicro.Sign>0)
            .Any(h=>after.Nutrition.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
}

internal sealed record SuefProvincialLogisticsRankRow(SuefProvincialLogisticsCandidate Candidate,
    ulong RequiredWorkMicro,BigInteger IncrementalOperatingResultScaled,BigInteger IncrementalCashScaled,
    bool IntroducesOwnZeroH);

internal sealed record SuefProvincialLogisticsRanking(ulong SourceCycle,CivilizationId Owner,
    IReadOnlyList<SuefProvincialLogisticsRankRow> Alternatives,SuefProvincialLogisticsCandidate? Selected,
    int QuoteCount,long BuyerChecks,int QuoteBound,long BuyerCheckBound,
    int ConditionalCaptures,long ConditionalPairs,long ConditionalGraphLocations);

internal sealed record SuefProvincialInvestmentCandidate(SuefProvincialInvestmentDraft Draft,PhysicalWorkerId Builder);

internal sealed record SuefProvincialInvestmentRankRow(SuefProvincialInvestmentCandidate Candidate,
    ulong RequiredWorkMicro,BigInteger IncrementalOperatingResultScaled,BigInteger IncrementalCashScaled,
    bool IntroducesOwnZeroH);

// Trusted kernel reading, immutable and bound to the exact live opening.
// The host may inspect results but cannot use a record copy to change the selection.
internal sealed class SuefProvincialInvestmentRanking
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFirstEconomicPublication _accepted;
    internal ulong SourceCycle=>_opening.Revision;
    internal CivilizationId Owner { get; }
    internal int HorizonTurns { get; }
    internal IReadOnlyList<SuefProvincialInvestmentRankRow> Alternatives { get; }
    internal SuefProvincialInvestmentCandidate? Selected { get; }
    internal int QuoteCount { get; }
    internal long BuyerChecks { get; }
    internal int QuoteBound { get; }
    internal long BuyerCheckBound { get; }
    internal int ConditionalCaptures { get; }
    internal long ConditionalPairs { get; }
    internal long ConditionalGraphLocations { get; }
    internal bool IsCurrent=>ReferenceEquals(_opening,_session.Current) &&
        ReferenceEquals(_accepted,_session.LatestAccepted);

    internal SuefProvincialInvestmentRanking(SuefConsecutiveEconomicSession session,CivilizationId owner,
        IReadOnlyList<SuefProvincialInvestmentRankRow> alternatives,BigInteger marginScaled,
        int quotes,long checks,int quoteBound,long checkBound,int captures,long pairs,long locations,int horizonTurns=2)
    {
        _session=session;_opening=session.Current;
        _accepted=session.LatestAccepted??throw new InvalidOperationException("Require accepted investment ranking opening.");
        Owner=owner;HorizonTurns=horizonTurns;Alternatives=Array.AsReadOnly(alternatives.ToArray());
        Selected=Alternatives.FirstOrDefault(a=>!a.IntroducesOwnZeroH && a.IncrementalCashScaled>marginScaled)?.Candidate;
        QuoteCount=quotes;BuyerChecks=checks;QuoteBound=quoteBound;BuyerCheckBound=checkBound;
        ConditionalCaptures=captures;ConditionalPairs=pairs;ConditionalGraphLocations=locations;
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session))throw new ArgumentException("Investment ranking belongs to another session.");
        if(!IsCurrent)throw new InvalidOperationException("Stale investment ranking.");
    }
}

internal sealed record SuefProvincialProductiveCandidate(SuefProvincialInvestmentDraft Draft,PhysicalWorkerId Builder);

internal sealed record SuefProvincialProductiveRankRow(SuefProvincialProductiveCandidate Candidate,
    ulong RequiredWorkMicro,BigInteger IncrementalOperatingResultScaled,BigInteger IncrementalCashScaled,
    bool IntroducesOwnZeroH);

internal sealed record SuefProvincialProductiveRanking(ulong SourceCycle,CivilizationId Owner,
    IReadOnlyList<SuefProvincialProductiveRankRow> Alternatives,SuefProvincialProductiveCandidate? Selected,
    int QuoteCount,long BuyerChecks,int QuoteBound,long BuyerCheckBound);

internal sealed record SuefMultiOwnerOccupationComparison(SuefLocalOccupationOrder Order,
    SuefMultiOwnerTwoCloseReading Baseline,SuefMultiOwnerTwoCloseReading Alternative,
    int QuoteCount,long BuyerChecks,long BuyerCheckBound)
{
    internal BigInteger GainScaled=>Alternative.Result(Order.Owner)-Baseline.Result(Order.Owner);
    // Only the acting civilization's nutrition is a decision constraint;
    // foreign changes remain visible in the full market evidence.
    internal bool IntroducesOwnZeroH=>NewZero(Baseline.First,Alternative.First)||
        NewZero(Baseline.Second,Alternative.Second);

    private bool NewZero(SuefMultiOwnerTerritorialReading old,SuefMultiOwnerTerritorialReading next)
        =>old.Nutrition.Records.Where(h=>h.Owner==Order.Owner && h.EfficiencyMicro.Sign>0)
            .Any(h=>next.Nutrition.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
}

internal sealed record SuefMultiOwnerOccupationRankRow(CommodityId Item,bool Viable,
    BigInteger? GainScaled,bool IntroducesOwnZeroH);

internal sealed record SuefMultiOwnerOccupationRanking(ulong SourceCycle,CivilizationId Owner,
    PhysicalWorkerId Worker,CommodityId? Incumbent,SuefLocalOccupationOrder? Candidate,BigInteger GainScaled,
    IReadOnlyList<SuefMultiOwnerOccupationRankRow> Alternatives,int QuoteCount,long BuyerChecks,
    int QuoteBound,long BuyerCheckBound,BigInteger BaselineScaled,int TechnicalEvaluations,int MarketEvaluations,long ActualBuyerChecks);

internal sealed record SuefMultiOwnerSequentialStep(SuefMultiOwnerOccupationRanking Ranking,
    BigInteger BeforeScaled,BigInteger AfterScaled);
internal sealed record SuefMultiOwnerSequentialPlan(ulong SourceCycle,CivilizationId Owner,
    IReadOnlyList<SuefMultiOwnerSequentialStep> Steps,IReadOnlyList<SuefLocalOccupationOrder> ProposedOrders,
    SuefMultiOwnerTwoCloseReading Final,int QuoteCount,long BuyerChecks,int QuoteBound,long BuyerCheckBound,int TechnicalEvaluations,int MarketEvaluations,long ActualBuyerChecks);

internal sealed record SuefTerritorialCollectiveCandidates(CivilizationId Owner,
    IReadOnlyList<PhysicalWorkerId> Workers,BigInteger MarginScaled);

internal sealed record SuefTerritorialCollectivePlan(ulong SourceCycle,
    IReadOnlyList<SuefMultiOwnerSequentialStep> Steps,IReadOnlyList<SuefLocalOccupationOrder> ProposedOrders,
    SuefMultiOwnerTwoCloseReading Final,int QuoteCount,long BuyerChecks,int QuoteBound,long BuyerCheckBound,
    int TechnicalEvaluations,int MarketEvaluations,long ActualBuyerChecks);

// Stationary conditional comparisons, not live orders. Reuse the
// native temporal projector and canonical lot order; no full market close,
// state mutation, route search, or hidden player-facing information.
internal static class SuefMultiOwnerTerritorialBaseline
{
    // Invocation-local cache. The opening and policy are immutable during
    // the forecast. The key includes ALL variable inputs to QuoteTerritorial;
    // H is deliberately excluded because it is applied after the quote.
    private sealed class TechnicalQuotes(bool reuse,bool reuseMarkets)
    {
        private readonly Dictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,
            PhysicalWorkerOccupation Role,CommodityId Item,FoundationTerritorialLoadReading Load),ulong> _values=new();
        internal int Evaluations { get; private set; }
        internal int MarketEvaluations { get; private set; }
        internal long ActualBuyerChecks { get; private set; }

        // The invocation fixes the opening, seller path/toll maps and taxes.
        // Item-specific route filtering depends only on the buyer nodes.
        // Keep a small FIFO per item: exact ordered rows and lots, not an
        // approximate price/quantity key. Never reorder the native lots.
        private sealed record MarketEntry(SuefOwnerMarketDemand[] Rows,SuefOwnerMarketLot[] Lots,
            SuefMultiOwnerMarketEstimate Result,ulong CargoMultiple);
        private const int MarketEntriesPerItem=4;
        private readonly Dictionary<CommodityId,Queue<MarketEntry>> _markets=new();

        internal SuefMultiOwnerMarketEstimate ReadMarket(CommodityId item,SuefOwnerMarketDemand[] rows,
            SuefOwnerMarketLot[] lots,
            IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> rates,
            IReadOnlyDictionary<CivilizationId,uint> taxes,long remaining,
            IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),
                IReadOnlyList<SuefOwnerMarketTollRate>> tolls,ulong cargoMultiple)
        {
            Queue<MarketEntry>? entries=null;
            if(reuseMarkets)
            {
                if(!_markets.TryGetValue(item,out entries))_markets.Add(item,entries=new());
                foreach(var entry in entries)
                    if(entry.CargoMultiple==cargoMultiple&&entry.Rows.SequenceEqual(rows) && entry.Lots.SequenceEqual(lots))
                    {
                        if(entry.Result.BuyerChecks>remaining)
                            throw new InvalidOperationException("Cached market exceeds logical buyer-check budget.");
                        return entry.Result;
                    }
            }
            var result=SuefMultiOwnerSequentialMarket.Evaluate(item,rows,lots,rates,taxes,remaining,tolls,cargoMultiple)
                ??throw new InvalidOperationException("Multi-owner lot not admissible.");
            MarketEvaluations=checked(MarketEvaluations+1);
            ActualBuyerChecks=checked(ActualBuyerChecks+result.BuyerChecks);
            if(entries is not null)
            {
                if(entries.Count==MarketEntriesPerItem)entries.Dequeue();
                entries.Enqueue(new(rows,lots,result,cargoMultiple));
            }
            return result;
        }
        internal ulong Read(WorldState opening,SuefPrimaryProduction primary,FoundationTerritorialProjection projection,
            FoundationTerritorialProductionLoads loads,CivilizationId owner,PhysicalTacticalTileId node,
            PhysicalWorkerOccupation role,CommodityId item)
        {
            var key=(owner,node,role,item,loads.Read(owner,node,role,item));
            if(reuse && _values.TryGetValue(key,out ulong output))return output;
            output=primary.QuoteTerritorial(opening,owner,node,role,item,projection,loads).WholeTurnOutput;
            Evaluations=checked(Evaluations+1);
            if(reuse)_values.Add(key,output);
            return output;
        }
    }

    internal static SuefMultiOwnerTerritorialReading Compare(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,int maxQuotes,long maxBuyerChecks)
        =>CompareCore(session,paths,maxQuotes,maxBuyerChecks,false).First;

    internal static SuefMultiOwnerTwoCloseReading CompareTwoCloses(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,int maxQuotes,long maxBuyerChecks)
    {
        return ReadHorizon(CompareCore(session,paths,maxQuotes,maxBuyerChecks,true));
    }

    internal static SuefProvincialProductiveForecast CompareProductiveInvestment(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder,
        int maxQuotes,long maxBuyerChecks)
    {
        ulong work=ValidateProductiveCandidate(session,draft,builder);
        int producers=session.Current.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int quoteBound=checked(4*producers);
        long checkBound=checked((long)quoteBound*paths.Nodes.Count);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw new InvalidOperationException("Productive forecast budget exceeded.");
        var baseline=CompareTwoCloses(session,paths,2*producers,checkBound/2);
        var alternative=ReadHorizon(CompareCore(session,paths,2*producers,checkBound/2,true,
            investment:draft.Productive[0],builder:builder,builderWork:checked((uint)work)));
        draft.RequireMatches(session);
        return new(draft.Productive[0],builder,work,baseline,alternative,quoteBound,checkBound);
    }

    internal static SuefProvincialLogisticsForecast CompareLogisticsInvestment(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder,
        int maxQuotes,long maxBuyerChecks,int maxOrigins,long maxPairs,long maxGraphLocations)
    {
        ulong work=ValidateLogisticsCandidate(session,paths,draft,builder);
        int producers=session.Current.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int quoteBound=checked(4*producers);
        long checkBound=checked((long)quoteBound*paths.Nodes.Count);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw new InvalidOperationException("Logistics forecast budget exceeded.");
        var road=draft.Ground[0];
        var conditional=CaptureLogisticsAlternative(session,paths,draft,maxOrigins,maxPairs,maxGraphLocations);
        var baseline=CompareTwoCloses(session,paths,2*producers,checkBound/2);
        var alternative=ReadHorizon(CompareCore(session,paths,2*producers,checkBound/2,true,
            builder:builder,builderWork:checked((uint)work),road:road,conditionalPaths:conditional));
        draft.RequireMatches(session);
        return new(road,builder,work,baseline,alternative,conditional,quoteBound,checkBound);
    }

    // Explicit bounded horizon, not an extrapolation of two-turn profit.
    // Recompute each market and H; keep geography, policy, capital and
    // opening/commissioned route rates fixed. No canonical native closes.
    internal static SuefProvincialInvestmentHorizon CompareInvestmentHorizon(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefProvincialInvestmentCandidate candidate,int turns,
        int maxQuotes,long maxBuyerChecks,int maxOrigins,long maxPairs,long maxGraphLocations)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(candidate);
        if(turns is <2 or >8)throw new ArgumentOutOfRangeException(nameof(turns));
        var opening=session.Current;
        var accepted=session.LatestAccepted;
        _=paths.Read(session);
        var draft=candidate.Draft;
        draft.RequireMatches(session);
        bool road=draft.Ground.Count==1 && draft.Productive.Count==0;
        ulong work=road?ValidateLogisticsCandidate(session,paths,draft,candidate.Builder):
            ValidateProductiveCandidate(session,draft,candidate.Builder);
        int armQuotes=checked(turns*opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing));
        long armChecks=checked((long)armQuotes*paths.Nodes.Count);
        int quoteBound=checked(2*armQuotes);
        long checkBound=checked(2*armChecks);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw new InvalidOperationException("Investment horizon budget exceeded.");
        var conditional=road?CaptureLogisticsAlternative(session,paths,draft,maxOrigins,maxPairs,maxGraphLocations):null;
        var stayTail=new List<SuefMultiOwnerTerritorialReading>();
        var investTail=new List<SuefMultiOwnerTerritorialReading>();
        var stay=ReadHorizon(CompareCore(session,paths,armQuotes,armChecks,true,
            additionalCloses:turns-2,continuation:stayTail));
        var invested=ReadHorizon(CompareCore(session,paths,armQuotes,armChecks,true,
            investment:draft.Productive.SingleOrDefault(),builder:candidate.Builder,builderWork:checked((uint)work),
            road:draft.Ground.SingleOrDefault(),conditionalPaths:conditional,additionalCloses:turns-2,continuation:investTail));
        var a=new[]{stay.First,stay.Second}.Concat(stayTail).ToArray();
        var b=new[]{invested.First,invested.Second}.Concat(investTail).ToArray();
        var result=new List<SuefProvincialInvestmentHorizonTurn>(turns);
        var cash=-draft.FundingScaled;
        for(int i=0;i<turns;i++)
        {
            var gain=b[i].OperatingResultsScaled[draft.Owner]-a[i].OperatingResultsScaled[draft.Owner];
            cash+=gain;
            bool zero=a[i].Nutrition.Records.Where(h=>h.Owner==draft.Owner && h.EfficiencyMicro.Sign>0)
                .Any(h=>b[i].Nutrition.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
            result.Add(new(i+1,a[i],b[i],gain,cash,zero));
        }
        int quotes=a.Concat(b).Sum(t=>t.QuoteCount);
        long checks=a.Concat(b).Sum(t=>t.BuyerChecks);
        if(a.Length!=turns || b.Length!=turns || quotes>quoteBound || checks>checkBound ||
            !ReferenceEquals(opening,session.Current) || !ReferenceEquals(accepted,session.LatestAccepted))
            throw new InvalidOperationException("Investment horizon violated opening or work bounds.");
        return new(candidate,work,result.AsReadOnly(),quotes,checks,quoteBound,checkBound,conditional);
    }

    private static ulong ValidateLogisticsCandidate(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(draft);
        draft.RequireMatches(session);
        _=paths.Read(session);
        if(draft.Ground.Count!=1 || draft.Productive.Count!=0 || draft.Ground[0].RiverBank.HasValue)
            throw new ArgumentException("Require one authorized terrestrial funding proposal.");
        var opening=session.Current;
        var provider=session.CurrentProvider;
        var road=draft.Ground[0];
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==builder);
        if(worker is null || worker.Owner!=draft.Owner || worker.TacticalTileId is not { } node ||
            worker.CellId!=draft.Spend.Single().Province || worker.Activity!=PhysicalWorkerActivity.Producing)
            throw new ArgumentException("Require own producing builder in sponsoring province.");
        if(provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate ||
            provider.InventoryDemand is null || provider.LocalNutritionAllocationBudget.HasValue ||
            provider.CapitalLossPreviewPolicy is {ApplyExperimentalLoss:true})
            throw new InvalidOperationException("Require fixed surviving stock and inventory demand.");
        var surface=provider.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var edge=topology.Edges.Single(e=>e.Id==road.Edge.FineStrategicEdgeId);
        if(!edge.IncidentCellIds.Contains(node.FineStrategicCellId) ||
            edge.IncidentCellIds.Any(id=>surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land) ||
            opening.Constructions.Projects.Any(p=>p.Edge==road.Edge && !p.SuefRiverBank.HasValue))
            throw new ArgumentException("Require new incident land-land asset.");
        ulong work=FoundationConstructionWorkPolicy.RequiredWorkMicro(road.MoneyMicro,rate);
        if(work>=1_000_000UL)
            throw new InvalidOperationException("Initial logistics forecast requires a sub-turn project.");
        // Initially restrict to existing destinations, so both arms share
        // the same buyer-check bound and no new maintenance-only node.
        if(edge.IncidentCellIds.Any(id=>!paths.Nodes.Any(n=>n.FineStrategicCellId==id)))
            throw new InvalidOperationException("Initial logistics forecast requires existing endpoint destinations.");
        return work;
    }

    private static SuefMultiOwnerTerritorialPaths CaptureLogisticsAlternative(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefProvincialInvestmentDraft draft,
        int maxOrigins,long maxPairs,long maxGraphLocations)
    {
        var conditional=session.CaptureConditionalGroundPaths(draft,maxOrigins,maxPairs,maxGraphLocations);
        if(!conditional.Nodes.SequenceEqual(paths.Nodes) || !conditional.Origins.SequenceEqual(paths.Origins))
            throw new InvalidOperationException("Conditional road changed market endpoints.");
        return conditional;
    }

    // Independent single-road alternatives. Share the unchanged economy
    // and reuse a conditional graph for identical commissioned additions.
    // Budget conditional graph work cumulatively, not per alternative.
    internal static SuefProvincialLogisticsRanking RankLogisticsInvestments(
        SuefConsecutiveEconomicSession session,SuefMultiOwnerTerritorialPaths paths,
        IReadOnlyList<SuefProvincialLogisticsCandidate> candidates,int maxCandidates,
        int maxQuotes,long maxBuyerChecks,int maxOrigins,int maxConditionalCaptures,
        long maxConditionalPairs,long maxConditionalGraphLocations,BigInteger marginScaled)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(candidates);
        if(maxCandidates<=0 || candidates.Count==0 || candidates.Count>maxCandidates ||
            marginScaled.Sign<0 || maxOrigins<=0 || maxConditionalCaptures<=0 ||
            maxConditionalPairs<0L || maxConditionalGraphLocations<=0L)
            throw new ArgumentException("Require bounded road candidates, graph work and nonnegative margin.");
        var opening=session.Current;
        var accepted=session.LatestAccepted;
        _=paths.Read(session);
        var rows=candidates.ToArray();
        if(rows.Any(c=>c is null || c.Draft is null || c.Draft.Ground.Count!=1 || c.Draft.Productive.Count!=0))
            throw new ArgumentException("Require single road drafts.");
        var owner=rows[0].Draft.Owner;
        if(rows.Any(c=>c.Draft.Owner!=owner) ||
            rows.Select(c=>(c.Draft.Ground[0],c.Builder)).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique road alternatives for one owner.");
        int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int perArm=checked(2*producers);
        int quoteBound=checked(perArm*(rows.Length+1));
        long perArmChecks=checked((long)perArm*paths.Nodes.Count);
        long checkBound=checked(perArmChecks*(rows.Length+1));
        int captures=rows.Select(c=>c.Draft.Ground[0]).Distinct().Count();
        long pairBound=checked(paths.PairCount*captures);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound || paths.Origins.Count>maxOrigins ||
            captures>maxConditionalCaptures || pairBound>maxConditionalPairs)
            throw new InvalidOperationException("Logistics ranking work budget exceeded.");
        var ordered=rows.OrderBy(c=>c.Draft.Ground[0].Edge.FineStrategicEdgeId.Value)
            .ThenBy(c=>c.Draft.Ground[0].MoneyMicro).ThenBy(c=>c.Draft.Spend.Single().Province.Value)
            .ThenBy(c=>c.Builder.Value)
            .Select(c=>(Candidate:c,Work:ValidateLogisticsCandidate(session,paths,c.Draft,c.Builder))).ToArray();
        var baseline=CompareTwoCloses(session,paths,perArm,perArmChecks);
        int quotes=baseline.QuoteCount,actualCaptures=0;
        long checks=baseline.BuyerChecks,pairs=0L,locations=0L;
        var alternatives=new List<SuefProvincialLogisticsRankRow>();
        foreach(var group in ordered.GroupBy(c=>c.Candidate.Draft.Ground[0]))
        {
            var road=group.Key;
            long remaining=maxConditionalGraphLocations-locations;
            if(remaining<=0L)throw new InvalidOperationException("Logistics ranking graph-location budget exhausted.");
            var conditional=CaptureLogisticsAlternative(session,paths,group.First().Candidate.Draft,
                maxOrigins,maxConditionalPairs-pairs,remaining);
            actualCaptures=checked(actualCaptures+1);
            pairs=checked(pairs+conditional.PairCount);
            locations=checked(locations+conditional.GraphLocations);
            foreach(var entry in group)
            {
                var candidate=entry.Candidate;
                var alternative=ReadHorizon(CompareCore(session,paths,perArm,perArmChecks,true,
                    builder:candidate.Builder,builderWork:checked((uint)entry.Work),road:road,conditionalPaths:conditional));
                var forecast=new SuefProvincialLogisticsForecast(road,candidate.Builder,entry.Work,
                    baseline,alternative,conditional,checked(2*perArm),checked(2*perArmChecks));
                quotes=checked(quotes+alternative.QuoteCount);
                checks=checked(checks+alternative.BuyerChecks);
                alternatives.Add(new(candidate,entry.Work,forecast.IncrementalOperatingResultScaled,
                    forecast.IncrementalCashScaled,forecast.IntroducesOwnZeroH));
            }
        }
        var ranked=alternatives.OrderByDescending(a=>a.IncrementalCashScaled).ToArray();
        var selected=ranked.FirstOrDefault(a=>!a.IntroducesOwnZeroH && a.IncrementalCashScaled>marginScaled)?.Candidate;
        if(quotes>quoteBound || checks>checkBound || actualCaptures!=captures || pairs!=pairBound ||
            locations>maxConditionalGraphLocations || !ReferenceEquals(opening,session.Current) ||
            !ReferenceEquals(accepted,session.LatestAccepted))
            throw new InvalidOperationException("Logistics ranking violated opening or work bounds.");
        return new(opening.Revision,owner,Array.AsReadOnly(ranked),selected,quotes,checks,quoteBound,checkBound,
            actualCaptures,pairs,locations);
    }

    private static ulong ValidateProductiveCandidate(SuefConsecutiveEconomicSession session,
        SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.RequireMatches(session);
        if(draft.Ground.Count!=0 || draft.Productive.Count!=1)
            throw new ArgumentException("Require a single authorized productive investment.");
        var opening=session.Current;
        var provider=session.CurrentProvider;
        var funding=draft.Productive[0];
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==builder);
        if(worker is null || worker.Owner!=draft.Owner || worker.TacticalTileId!=funding.Target.Node ||
            worker.CellId!=draft.Spend.Single().Province || worker.Activity!=PhysicalWorkerActivity.Producing)
            throw new ArgumentException("Require own producing builder at the authorized site.");
        if(provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate ||
            provider.InventoryDemand is null || provider.LocalNutritionAllocationBudget.HasValue ||
            provider.CapitalLossPreviewPolicy is {ApplyExperimentalLoss:true} ||
            opening.ProductiveInfrastructure.Projects.Any(p=>p.Target==funding.Target))
            throw new InvalidOperationException("Forecast requires a new target, frozen surviving stock and inventory demand.");
        ulong work=FoundationConstructionWorkPolicy.RequiredWorkMicro(funding.MoneyMicro,rate);
        if(work>=1_000_000UL)
            throw new InvalidOperationException("Initial productive forecast requires a sub-turn project.");
        return work;
    }

    // Compare mutually exclusive single-investment alternatives against
    // ONE shared stay horizon. Never combine independently evaluated
    // projects or reserve their sum. Keep only compact return readings.
    internal static SuefProvincialProductiveRanking RankProductiveInvestments(
        SuefConsecutiveEconomicSession session,SuefMultiOwnerTerritorialPaths paths,
        IReadOnlyList<SuefProvincialProductiveCandidate> candidates,int maxCandidates,
        int maxQuotes,long maxBuyerChecks,BigInteger marginScaled)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(candidates);
        if(maxCandidates<=0 || candidates.Count==0 || candidates.Count>maxCandidates || marginScaled.Sign<0)
            throw new ArgumentException("Require nonempty bounded candidate set and nonnegative margin.");
        var opening=session.Current;
        var accepted=session.LatestAccepted;
        _=paths.Read(session);
        var rows=candidates.ToArray();
        if(rows.Any(c=>c is null || c.Draft is null || c.Draft.Productive.Count!=1 || c.Draft.Ground.Count!=0))
            throw new ArgumentException("Require single productive drafts.");
        var owner=rows[0].Draft.Owner;
        if(rows.Any(c=>c.Draft.Owner!=owner) ||
            rows.Select(c=>(c.Draft.Productive[0],c.Builder)).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique alternatives for one owner.");
        int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int perArm=checked(2*producers);
        int quoteBound=checked(perArm*(rows.Length+1));
        long perArmChecks=checked((long)perArm*paths.Nodes.Count);
        long checkBound=checked(perArmChecks*(rows.Length+1));
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw new InvalidOperationException("Productive ranking budget exceeded.");
        // Validate the complete request before any market evaluations.
        var ordered=rows.OrderBy(c=>c.Draft.Spend.Single().Province.Value)
            .ThenBy(c=>c.Draft.Productive[0].Target.Node.FineStrategicCellId.Value)
            .ThenBy(c=>c.Draft.Productive[0].Target.Activity)
            .ThenBy(c=>c.Draft.Productive[0].Target.Mineral)
            .ThenBy(c=>c.Draft.Productive[0].MoneyMicro)
            .ThenBy(c=>c.Builder.Value)
            .Select(c=>(Candidate:c,Work:ValidateProductiveCandidate(session,c.Draft,c.Builder))).ToArray();
        var baseline=CompareTwoCloses(session,paths,perArm,perArmChecks);
        int quotes=baseline.QuoteCount;
        long checks=baseline.BuyerChecks;
        var alternatives=new List<SuefProvincialProductiveRankRow>();
        foreach(var entry in ordered)
        {
            var candidate=entry.Candidate;
            var funding=candidate.Draft.Productive[0];
            var alternative=ReadHorizon(CompareCore(session,paths,perArm,perArmChecks,true,
                investment:funding,builder:candidate.Builder,builderWork:checked((uint)entry.Work)));
            var forecast=new SuefProvincialProductiveForecast(funding,candidate.Builder,entry.Work,
                baseline,alternative,checked(2*perArm),checked(2*perArmChecks));
            quotes=checked(quotes+alternative.QuoteCount);
            checks=checked(checks+alternative.BuyerChecks);
            alternatives.Add(new(candidate,entry.Work,forecast.IncrementalOperatingResultScaled,
                forecast.IncrementalCashScaled,forecast.IntroducesOwnZeroH));
        }
        // Stable tie-breaking follows the normalized candidate ordering.
        var ranked=alternatives.OrderByDescending(a=>a.IncrementalCashScaled).ToArray();
        var selected=ranked.FirstOrDefault(a=>!a.IntroducesOwnZeroH && a.IncrementalCashScaled>marginScaled)?.Candidate;
        if(quotes>quoteBound || checks>checkBound || !ReferenceEquals(opening,session.Current) ||
            !ReferenceEquals(accepted,session.LatestAccepted))
            throw new InvalidOperationException("Productive ranking violated opening or work bounds.");
        return new(opening.Revision,owner,Array.AsReadOnly(ranked),selected,quotes,checks,quoteBound,checkBound);
    }

    // Unified decision basis for mutually exclusive productive and road
    // proposals. Reuse the existing single-domain validation and forecast
    // laws; share the stay horizon and aggregate both work budgets.
    internal static SuefProvincialInvestmentRanking RankInvestments(
        SuefConsecutiveEconomicSession session,SuefMultiOwnerTerritorialPaths paths,
        IReadOnlyList<SuefProvincialInvestmentCandidate> candidates,int maxCandidates,
        int maxQuotes,long maxBuyerChecks,int maxOrigins,int maxConditionalCaptures,
        long maxConditionalPairs,long maxConditionalGraphLocations,BigInteger marginScaled,int horizonTurns=2)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(candidates);
        if(maxCandidates<=0 || candidates.Count==0 || candidates.Count>maxCandidates ||
            marginScaled.Sign<0 || maxOrigins<=0 || maxConditionalCaptures<0 ||
            maxConditionalPairs<0L || maxConditionalGraphLocations<0L)
            throw new ArgumentException("Require bounded investment alternatives and nonnegative margin.");
        if(horizonTurns is <2 or >8)throw new ArgumentOutOfRangeException(nameof(horizonTurns));
        var opening=session.Current;
        var accepted=session.LatestAccepted;
        _=paths.Read(session);
        var rows=candidates.ToArray();
        if(rows.Any(c=>c is null || c.Draft is null ||
            !((c.Draft.Ground.Count==1 && c.Draft.Productive.Count==0) ||
              (c.Draft.Ground.Count==0 && c.Draft.Productive.Count==1))))
            throw new ArgumentException("Require exactly one funding order per alternative.");
        var owner=rows[0].Draft.Owner;
        if(rows.Any(c=>c.Draft.Owner!=owner) ||
            rows.Select(c=>(Road:c.Draft.Ground.SingleOrDefault(),Productive:c.Draft.Productive.SingleOrDefault(),c.Builder))
                .Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique investment alternatives for one owner.");
        int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int perArm=checked(horizonTurns*producers);
        int quoteBound=checked(perArm*(rows.Length+1));
        long perArmChecks=checked((long)perArm*paths.Nodes.Count);
        long checkBound=checked(perArmChecks*(rows.Length+1));
        int captures=rows.SelectMany(c=>c.Draft.Ground).Distinct().Count();
        long pairBound=checked(paths.PairCount*captures);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound || paths.Origins.Count>maxOrigins ||
            captures>maxConditionalCaptures || pairBound>maxConditionalPairs ||
            (captures>0 && maxConditionalGraphLocations==0L))
            throw new InvalidOperationException("Joint investment ranking work budget exceeded.");

        // Complete validation before any market or conditional graph work.
        var productive=rows.Where(c=>c.Draft.Productive.Count==1)
            .OrderBy(c=>c.Draft.Spend.Single().Province.Value)
            .ThenBy(c=>c.Draft.Productive[0].Target.Node.FineStrategicCellId.Value)
            .ThenBy(c=>c.Draft.Productive[0].Target.Activity)
            .ThenBy(c=>c.Draft.Productive[0].Target.Mineral)
            .ThenBy(c=>c.Draft.Productive[0].MoneyMicro).ThenBy(c=>c.Builder.Value)
            .Select(c=>(Candidate:c,Work:ValidateProductiveCandidate(session,c.Draft,c.Builder))).ToArray();
        var roads=rows.Where(c=>c.Draft.Ground.Count==1)
            .OrderBy(c=>c.Draft.Ground[0].Edge.FineStrategicEdgeId.Value)
            .ThenBy(c=>c.Draft.Ground[0].MoneyMicro).ThenBy(c=>c.Draft.Spend.Single().Province.Value)
            .ThenBy(c=>c.Builder.Value)
            .Select(c=>(Candidate:c,Work:ValidateLogisticsCandidate(session,paths,c.Draft,c.Builder))).ToArray();
        // One full stay trajectory for all alternatives. Retain only
        // compact results after each invested trajectory is compared.
        SuefMultiOwnerTerritorialReading[] ProjectArm(SuefProvincialInvestmentCandidate? candidate=null,
            ulong work=0UL,SuefMultiOwnerTerritorialPaths? conditional=null)
        {
            var tail=new List<SuefMultiOwnerTerritorialReading>();
            var draft=candidate?.Draft;
            var head=ReadHorizon(CompareCore(session,paths,perArm,perArmChecks,true,
                investment:draft?.Productive.SingleOrDefault(),builder:candidate?.Builder,builderWork:checked((uint)work),
                road:draft?.Ground.SingleOrDefault(),conditionalPaths:conditional,
                additionalCloses:horizonTurns-2,continuation:tail));
            var trajectory=new[]{head.First,head.Second}.Concat(tail).ToArray();
            if(trajectory.Length!=horizonTurns)throw new InvalidOperationException("Incomplete ranked horizon.");
            return trajectory;
        }
        var baseline=ProjectArm();
        int quotes=baseline.Sum(t=>t.QuoteCount),actualCaptures=0;
        long checks=baseline.Sum(t=>t.BuyerChecks),pairs=0L,locations=0L;
        var alternatives=new List<SuefProvincialInvestmentRankRow>();
        void Add(SuefProvincialInvestmentCandidate candidate,ulong work,SuefMultiOwnerTerritorialPaths? conditional=null)
        {
            var alternative=ProjectArm(candidate,work,conditional);
            BigInteger operating=BigInteger.Zero;
            bool zeroH=false;
            for(int i=0;i<horizonTurns;i++)
            {
                operating+=alternative[i].OperatingResultsScaled[owner]-baseline[i].OperatingResultsScaled[owner];
                zeroH|=baseline[i].Nutrition.Records.Where(h=>h.Owner==owner && h.EfficiencyMicro.Sign>0)
                    .Any(h=>alternative[i].Nutrition.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
            }
            quotes=checked(quotes+alternative.Sum(t=>t.QuoteCount));
            checks=checked(checks+alternative.Sum(t=>t.BuyerChecks));
            alternatives.Add(new(candidate,work,operating,operating-candidate.Draft.FundingScaled,zeroH));
        }
        foreach(var entry in productive)Add(entry.Candidate,entry.Work);
        foreach(var group in roads.GroupBy(c=>c.Candidate.Draft.Ground[0]))
        {
            long remaining=maxConditionalGraphLocations-locations;
            if(remaining<=0L)throw new InvalidOperationException("Joint investment graph-location budget exhausted.");
            var conditional=CaptureLogisticsAlternative(session,paths,group.First().Candidate.Draft,
                maxOrigins,maxConditionalPairs-pairs,remaining);
            actualCaptures=checked(actualCaptures+1);
            pairs=checked(pairs+conditional.PairCount);
            locations=checked(locations+conditional.GraphLocations);
            foreach(var entry in group)Add(entry.Candidate,entry.Work,conditional);
        }
        // Stable order only breaks exact financial ties; no category bonus.
        var ranked=alternatives.OrderByDescending(a=>a.IncrementalCashScaled).ToArray();
        if(quotes>quoteBound || checks>checkBound || actualCaptures!=captures || pairs!=pairBound ||
            locations>maxConditionalGraphLocations || !ReferenceEquals(opening,session.Current) ||
            !ReferenceEquals(accepted,session.LatestAccepted))
            throw new InvalidOperationException("Joint investment ranking violated opening or work bounds.");
        return new(session,owner,ranked,marginScaled,quotes,checks,quoteBound,checkBound,
            actualCaptures,pairs,locations,horizonTurns);
    }

    private static SuefMultiOwnerTwoCloseReading ReadHorizon(
        (SuefMultiOwnerTerritorialReading First,SuefMultiOwnerTerritorialReading? Second) reading)
    {
        var first=reading.First;
        var next=reading.Second??throw new InvalidOperationException("Missing second projected close.");
        return new(first,next,checked(first.QuoteCount+next.QuoteCount),
            checked(first.BuyerChecks+next.BuyerChecks),checked(first.BuyerCheckBound+next.BuyerCheckBound));
    }

    // Compare one explicitly requested occupation against the unchanged
    // economy. Preflight both full horizons plus the native admission quote.
    internal static SuefMultiOwnerOccupationComparison CompareOccupation(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,SuefLocalOccupationOrder order,int maxQuotes,long maxBuyerChecks)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(order);
        _=paths.Read(session);
        var opening=session.Current;
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==order.Worker);
        if(worker is null || worker.Owner!=order.Owner || worker.TacticalTileId!=order.Node ||
            worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
            !order.Commodity.IsValid || order.Occupation!=SuefLocalGrowthSurplus.Role(order.Commodity) ||
            (worker.Activity==PhysicalWorkerActivity.Producing && worker.Commodity==order.Commodity))
            throw new ArgumentException("Require a different primary occupation of an actual own stationary resident.");
        if(session.LatestAccepted is not { } prior || !prior.Witness.Settlement.Demand.Commodities.Contains(order.Commodity) ||
            session.CurrentProvider.PrimaryProduction is not { } primary)
            throw new InvalidOperationException("Require configured primary commodity.");
        int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int alternativeProducers=checked(producers+(worker.Activity==PhysicalWorkerActivity.Other?1:0));
        int quoteBound=checked(1+2*producers+2*alternativeProducers);
        long checkBound=checked(2L*(producers+alternativeProducers)*paths.Nodes.Count);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw new InvalidOperationException("Occupation comparison budget exceeded.");
        // Match the authoritative local occupation admission without
        // applying an order, altering census or publishing anything.
        if(primary.QuoteWithCapital(opening,order.Owner,order.Node,order.Occupation,order.Commodity).WholeTurnOutput==0UL)
            throw new InvalidOperationException("No viable local productive output for the requested commodity.");
        var baseline=CompareTwoCloses(session,paths,2*producers,2L*producers*paths.Nodes.Count);
        var alternative=ReadHorizon(CompareCore(session,paths,2*alternativeProducers,
            2L*alternativeProducers*paths.Nodes.Count,true,order));
        return new(order,baseline,alternative,checked(1+baseline.QuoteCount+alternative.QuoteCount),
            checked(baseline.BuyerChecks+alternative.BuyerChecks),checkBound);
    }

    // Rank the entire primary catalog against ONE common unchanged
    // baseline. No per-alternative native close, and no retained full
    // market snapshot for every alternative. Reserve worst case before
    // any quote; nonviable geographic options still consume admission work.
    internal static SuefMultiOwnerOccupationRanking RankOccupations(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,CivilizationId owner,PhysicalTacticalTileId node,
        PhysicalWorkerId workerId,int maxQuotes,long maxBuyerChecks,BigInteger marginScaled,bool reuseTechnicalQuotes=true,bool reuseMarkets=true)
        =>RankCore(session,paths,owner,node,workerId,maxQuotes,maxBuyerChecks,marginScaled,
            new Dictionary<PhysicalWorkerId,SuefLocalOccupationOrder>(),new TechnicalQuotes(reuseTechnicalQuotes,reuseMarkets));

    private static SuefMultiOwnerOccupationRanking RankCore(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,CivilizationId owner,PhysicalTacticalTileId node,
        PhysicalWorkerId workerId,int maxQuotes,long maxBuyerChecks,BigInteger marginScaled,
        IReadOnlyDictionary<PhysicalWorkerId,SuefLocalOccupationOrder> planned,TechnicalQuotes technical)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        _=paths.Read(session);
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==workerId);
        if(worker is null || worker.Owner!=owner || worker.TacticalTileId!=node ||
            worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            throw new ArgumentException("Require actual own stationary resident.");
        if(prior is null || session.CurrentProvider.PrimaryProduction is not { } primary || primary.Minerals is null)
            throw new InvalidOperationException("Require complete primary production catalog.");
        var items=prior.Witness.Settlement.Demand.Commodities.OrderBy(i=>i.Value).ToArray();
        if(!items.Select(i=>i.Value).SequenceEqual(Enumerable.Range(1,20).Select(i=>(uint)i)))
            throw new InvalidOperationException("Require canonical twenty-item catalog.");
        CommodityId? incumbent=worker.Activity==PhysicalWorkerActivity.Producing?worker.Commodity:null;
        var alternatives=items.Where(i=>i!=incumbent).ToArray();
        int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing || planned.ContainsKey(w.Id));
        int alternativeProducers=checked(producers+(incumbent.HasValue?0:1));
        int quoteBound=checked(2*producers+alternatives.Length*(1+2*alternativeProducers));
        long checkBound=checked(2L*(producers+(long)alternatives.Length*alternativeProducers)*paths.Nodes.Count);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw new InvalidOperationException("Full occupation ranking budget exceeded.");
        int technicalBefore=technical.Evaluations;
        int marketBefore=technical.MarketEvaluations;
        long actualBefore=technical.ActualBuyerChecks;
        var baseline=ReadHorizon(CompareCore(session,paths,checked(2*producers),
            checked(2L*producers*paths.Nodes.Count),true,planned:planned,technical:technical));
        int quotes=baseline.QuoteCount;
        long checks=baseline.BuyerChecks;
        var rows=new List<SuefMultiOwnerOccupationRankRow>();
        if(incumbent is { } stay)rows.Add(new(stay,true,BigInteger.Zero,false));
        foreach(var item in alternatives)
        {
            var role=SuefLocalGrowthSurplus.Role(item);
            quotes=checked(quotes+1);
            if(primary.QuoteWithCapital(opening,owner,node,role,item).WholeTurnOutput==0UL)
            {
                rows.Add(new(item,false,null,false));
                continue;
            }
            var order=new SuefLocalOccupationOrder(owner,workerId,node,role,item);
            var alternative=ReadHorizon(CompareCore(session,paths,checked(2*alternativeProducers),
                checked(2L*alternativeProducers*paths.Nodes.Count),true,order,planned,technical));
            var comparison=new SuefMultiOwnerOccupationComparison(order,baseline,alternative,
                alternative.QuoteCount,alternative.BuyerChecks,alternative.BuyerCheckBound);
            quotes=checked(quotes+alternative.QuoteCount);
            checks=checked(checks+alternative.BuyerChecks);
            rows.Add(new(item,true,comparison.GainScaled,comparison.IntroducesOwnZeroH));
        }
        var best=rows.Where(row=>row.Item!=incumbent && row.Viable && !row.IntroducesOwnZeroH &&
                row.GainScaled is { } gain && gain>marginScaled)
            .OrderByDescending(row=>row.GainScaled).ThenBy(row=>row.Item.Value).FirstOrDefault();
        SuefLocalOccupationOrder? candidate=best is null?null:
            new(owner,workerId,node,SuefLocalGrowthSurplus.Role(best.Item),best.Item);
        if(quotes>quoteBound || checks>checkBound || !ReferenceEquals(opening,session.Current) ||
            !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Occupation ranking violated opening or work bounds.");
        return new(opening.Revision,owner,workerId,incumbent,candidate,best?.GainScaled??BigInteger.Zero,
            Array.AsReadOnly(rows.OrderBy(row=>row.Item.Value).ToArray()),quotes,checks,quoteBound,checkBound,baseline.Result(owner),
            checked(alternatives.Length+technical.Evaluations-technicalBefore),
            checked(technical.MarketEvaluations-marketBefore),checked(technical.ActualBuyerChecks-actualBefore));
    }

    // One deterministic pass, only own workers. Each accepted provisional
    // assignment becomes part of the next worker's matched baseline.
    // Reserve worst case including a final independent detached forecast.
    internal static SuefMultiOwnerSequentialPlan PlanOccupations(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,CivilizationId owner,IReadOnlyList<PhysicalWorkerId> candidates,
        int maxQuotes,long maxBuyerChecks,BigInteger marginScaled,bool reuseTechnicalQuotes=true,bool reuseMarkets=true,
        bool distinguishBudget=false)
    {
        var plan=PlanCollectiveOccupations(session,paths,new[]{new SuefTerritorialCollectiveCandidates(owner,candidates,marginScaled)},
            maxQuotes,maxBuyerChecks,reuseTechnicalQuotes,reuseMarkets,distinguishBudget);
        return new(plan.SourceCycle,owner,plan.Steps,plan.ProposedOrders,plan.Final,plan.QuoteCount,
            plan.BuyerChecks,plan.QuoteBound,plan.BuyerCheckBound,plan.TechnicalEvaluations,plan.MarketEvaluations,plan.ActualBuyerChecks);
    }

    // One shared provisional economy and one aggregate budget. Owner blocks
    // are deterministic; each ranks its own gain, not world surplus.
    internal static SuefTerritorialCollectivePlan PlanCollectiveOccupations(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,IReadOnlyList<SuefTerritorialCollectiveCandidates> groups,
        int maxQuotes,long maxBuyerChecks,bool reuseTechnicalQuotes=true,bool reuseMarkets=true,bool distinguishBudget=false,
        CivilizationId? previousFirst=null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(groups);
        _=paths.Read(session);
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var people=opening.Workers.Workers.ToDictionary(w=>w.Id);
        if(groups.Count==0 || groups.Any(g=>g is null || g.Workers is null || g.Workers.Count==0 ||
            g.MarginScaled.Sign<0 || !opening.Civilizations.Civilizations.Contains(g.Owner) ||
            g.Workers.Distinct().Count()!=g.Workers.Count ||
            g.Workers.Any(id=>!people.TryGetValue(id,out var w) || w.Owner!=g.Owner || !w.TacticalTileId.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))) ||
            groups.Select(g=>g.Owner).Distinct().Count()!=groups.Count)
            throw new ArgumentException("Require distinct owner groups, unique own stationary candidates and nonnegative margins.");
        var byOwner=groups.ToDictionary(g=>g.Owner);
        var ordered=SuefTerritorialOwnerRotation.Order(byOwner.Keys,previousFirst).Select(id=>byOwner[id])
            .SelectMany(g=>g.Workers.Select(id=>people[id])
            .OrderBy(w=>w.Activity==PhysicalWorkerActivity.Other?0:1).ThenBy(w=>w.Id.Value)
            .Select(w=>(Worker:w,Margin:g.MarginScaled))).ToArray();
        int potential=people.Values.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int quoteBound=0;
        long checkBound=0;
        foreach(var entry in ordered)
        {
            var worker=entry.Worker;
            bool idle=worker.Activity==PhysicalWorkerActivity.Other;
            int alternatives=idle?20:19;
            int next=checked(potential+(idle?1:0));
            quoteBound=checked(quoteBound+2*potential+alternatives*(1+2*next));
            checkBound=checked(checkBound+2L*(potential+(long)alternatives*next)*paths.Nodes.Count);
            potential=next;
        }
        quoteBound=checked(quoteBound+2*potential);
        checkBound=checked(checkBound+2L*potential*paths.Nodes.Count);
        if(maxQuotes<quoteBound || maxBuyerChecks<checkBound)
            throw SuefTerritorialBudgetExceededException.For(distinguishBudget,SuefTerritorialBudgetLimit.OccupationWork,
                "Sequential occupation plan budget exceeded.");
        var planned=new Dictionary<PhysicalWorkerId,SuefLocalOccupationOrder>();
        var technical=new TechnicalQuotes(reuseTechnicalQuotes,reuseMarkets);
        var steps=new List<SuefMultiOwnerSequentialStep>();
        int quotes=0;
        long checks=0;
        foreach(var entry in ordered)
        {
            var worker=entry.Worker;
            var rank=RankCore(session,paths,worker.Owner,worker.TacticalTileId!.Value,worker.Id,
                maxQuotes-quotes,maxBuyerChecks-checks,entry.Margin,planned,technical);
            if(steps.Count!=0 && steps[^1].Ranking.Owner==worker.Owner &&
                steps[^1].AfterScaled!=rank.BaselineScaled)
                throw new InvalidOperationException("Sequential baseline did not preserve the prior projected result.");
            if(rank.Candidate is { } candidate)planned.Add(worker.Id,candidate);
            steps.Add(new(rank,rank.BaselineScaled,rank.BaselineScaled+rank.GainScaled));
            quotes=checked(quotes+rank.QuoteCount);
            checks=checked(checks+rank.BuyerChecks);
        }
        int technicalBeforeFinal=technical.Evaluations;
        var final=ReadHorizon(CompareCore(session,paths,maxQuotes-quotes,maxBuyerChecks-checks,true,planned:planned,technical:technical));
        quotes=checked(quotes+final.QuoteCount);
        checks=checked(checks+final.BuyerChecks);
        if(final.Result(steps[^1].Ranking.Owner)!=steps[^1].AfterScaled || quotes>quoteBound || checks>checkBound ||
            !ReferenceEquals(opening,session.Current) || !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Sequential plan violated final reconciliation or opening/work bounds.");
        return new(opening.Revision,steps.AsReadOnly(),
            Array.AsReadOnly(steps.Select(s=>s.Ranking.Candidate).OfType<SuefLocalOccupationOrder>().ToArray()),
            final,quotes,checks,quoteBound,checkBound,
            checked(steps.Sum(s=>s.Ranking.TechnicalEvaluations)+technical.Evaluations-technicalBeforeFinal),
            technical.MarketEvaluations,technical.ActualBuyerChecks);
    }

    // Conditional steady-state comparison: one full productive close after
    // arrival, with opening H, capital and routes held fixed. No travel-turn
    // revenue estimate and no canonical state publication.
    internal static SuefProvincialExpansionMarketReading CompareExpansion(
        SuefConsecutiveEconomicSession session,SuefMultiOwnerTerritorialPaths baseline,
        SuefMultiOwnerTerritorialPaths alternative,SuefFounderStep candidate,int maxQuotes,long maxBuyerChecks,
        bool allowDormantWork=false)
    {
        _=baseline.Read(session);
        _=alternative.Read(session,expectedExpansion:candidate);
        int producers=session.Current.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        int quoteBound=checked(2*producers);
        long buyerBound=checked((long)producers*(baseline.Nodes.Count+(long)alternative.Nodes.Count));
        if(maxQuotes<quoteBound || maxBuyerChecks<buyerBound)
            throw new InvalidOperationException("Expansion market forecast budget exceeded.");
        var stay=CompareCore(session,baseline,producers,checked((long)producers*baseline.Nodes.Count),false,
            allowDormantExpansionWork:allowDormantWork).First;
        var move=CompareCore(session,alternative,producers,checked((long)producers*alternative.Nodes.Count),false,
            expansion:candidate,allowDormantExpansionWork:allowDormantWork).First;
        return new(candidate,stay,move,quoteBound,buyerBound);
    }

    private static (SuefMultiOwnerTerritorialReading First,SuefMultiOwnerTerritorialReading? Second) CompareCore(
        SuefConsecutiveEconomicSession session,SuefMultiOwnerTerritorialPaths paths,int maxQuotes,long maxBuyerChecks,
        bool twoCloses,SuefLocalOccupationOrder? order=null,
        IReadOnlyDictionary<PhysicalWorkerId,SuefLocalOccupationOrder>? planned=null,TechnicalQuotes? technical=null,
        SuefProductiveFundingOrder? investment=null,PhysicalWorkerId? builder=null,uint builderWork=0U,
        SuefEdgeFundingOrder? road=null,SuefMultiOwnerTerritorialPaths? conditionalPaths=null,
        int additionalCloses=0,List<SuefMultiOwnerTerritorialReading>? continuation=null,SuefFounderStep? expansion=null,
        bool allowDormantExpansionWork=false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        var rates=paths.Read(session,expectedExpansion:expansion);
        var tolls=paths.ReadTolls(session,expectedExpansion:expansion);
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(prior is null || !ReferenceEquals(prior.State,opening) || prior.Maintenance is null ||
            provider.PrimaryProduction is not { } primary || provider.TerritorialProduction is not { } projection ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision ||
            !provider.SettleExperimentalMaintenance || provider.AutomaticIdleAllocation ||
            provider.AutomaticMigration is not null || opening.EdgeTravels.Pending.Count!=0 ||
            !allowDormantExpansionWork && (opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)))
            throw new InvalidOperationException("Require accepted stationary territorial economy without pending work or automatic changes.");
        var people=opening.Workers.Workers.OrderBy(w=>w.Id.Value).ToArray();
        PhysicalTacticalTileId Node(PhysicalWorkerRuntimeRecord w)=>
            expansion is { } move && w.Id==move.Worker?move.Target:w.TacticalTileId!.Value;
        if(allowDormantExpansionWork && (twoCloses || order is not null || planned is not null ||
            technical is not null || investment is not null || road is not null || builder.HasValue ||
            additionalCloses!=0))
            throw new ArgumentException("Dormant work is supported only by the isolated expansion screen.");
        if(expansion is not null && (twoCloses || order is not null || planned is not null ||
            technical is not null || investment is not null || road is not null || builder.HasValue))
            throw new ArgumentException("Expansion forecast requires isolated post-arrival close.");
        if(people.Length==0 || people.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            !people.Select(w=>(w.Owner,Node(w))).ToHashSet().SetEquals(paths.Origins))
            throw new InvalidOperationException("Require exact stationary resident origins.");
        var demand=prior.Witness.Settlement.Demand;
        var items=demand.Commodities.OrderBy(i=>i.Value).ToArray();
        if(items.Length!=20 || primary.Minerals is null ||
            items.Any(i=>prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)==0UL || prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)%1_000_000UL!=0UL))
            throw new InvalidOperationException("Require complete integer-cargo catalog.");
        var cargoMultiples=items.ToDictionary(i=>i,i=>prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)/1_000_000UL);
        var assignments=planned?.ToDictionary(p=>p.Key,p=>p.Value)??new Dictionary<PhysicalWorkerId,SuefLocalOccupationOrder>();
        if(order is not null)assignments.Add(order.Worker,order);
        int quotes=people.Count(w=>w.Activity==PhysicalWorkerActivity.Producing || assignments.ContainsKey(w.Id));
        // Each productive worker yields at most one lot in one commodity.
        // Every lot can inspect at most the complete set of physical nodes.
        long bound=checked((long)quotes*paths.Nodes.Count);
        if(additionalCloses<0 || additionalCloses>6 ||
            (additionalCloses!=0 && (!twoCloses || continuation is null || continuation.Count!=0 ||
                assignments.Count!=0 || technical is not null)))
            throw new ArgumentException("Require bounded isolated continuation.");
        int horizon=checked((twoCloses?2:1)+additionalCloses);
        if(maxQuotes<0 || maxBuyerChecks<0L || checked(quotes*horizon)>maxQuotes || checked(bound*horizon)>maxBuyerChecks)
            throw new InvalidOperationException("Multi-owner baseline quote or buyer-check budget exceeded.");
        if(provider.InventoryDemand is null &&
            (opening.Constructions.Projects.Count!=0 || opening.ProductiveInfrastructure.Projects.Count!=0))
            throw new InvalidOperationException("Require installed-capital maintenance policy.");
        var installed=provider.InventoryDemand is { } inventory
            ? SuefInstalledDemand.Project(opening,provider,inventory).Demand
            : Array.Empty<FoundationPhysicalPresenceDemand>();
        var industrial=provider.IndustrialMaintenance?.Project(opening.Treasury);
        installed=SuefIndustrialMaintenancePolicy.MergeCargo(installed,industrial);
        // The current six-crop nutrition model assigns all food receipts
        // to real residents. Do not silently treat installed food demand
        // as human consumption if a future inventory profile adds it.
        var foods=Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i)).ToArray();
        if(!foods.All(items.Contains) || installed.Any(d=>foods.Contains(d.Commodity)))
            throw new InvalidOperationException("Require resident-only six-crop nutrition demand.");
        var military=provider.MilitaryUnits?.Project(opening)??Array.Empty<SuefMilitaryUnitDemand>();
        installed=SuefMilitaryUnitPolicy.MergeCargo(installed,military);
        var timeline=people.Select(w=>new FoundationPersistentWorkerSlice(w.Id,Node(w),
            0U,1_000_000U,assignments.ContainsKey(w.Id)?PhysicalWorkerActivity.Producing:w.Activity,
            assignments.TryGetValue(w.Id,out var assigned)?assigned.Occupation:w.Occupation!.Value,null)).ToArray();
        var workers=people.ToDictionary(w=>w.Id);
        bool building=investment is not null || road is not null;
        if((road is null)!=(conditionalPaths is null) || (road is not null && investment is not null))
            throw new ArgumentException("Require exact conditional road evidence.");
        if(building && (assignments.Count!=0 || technical is not null || !twoCloses || !builder.HasValue || builderWork==0U))
            throw new ArgumentException("Investment forecast is isolated from occupation changes and caches.");
        var uses=timeline.Where(t=>t.Activity==PhysicalWorkerActivity.Producing).Select(t=>
            new FoundationTerritorialProductiveUse(t.Worker,workers[t.Worker].Owner,t.Node,t.Occupation,
                assignments.TryGetValue(t.Worker,out var assigned)?assigned.Commodity:workers[t.Worker].Commodity,t.DurationMicro)).ToArray();
        var loads=FoundationTerritorialProductionLoads.FromUses(projection.Policy,uses);
        FoundationTemporalEconomicTurnInputs temporal;
        if(building)
        {
            var slices=timeline.Select(t=>new FoundationWorkerTemporalNodeSlice(t.Worker,t.Node,t.DurationMicro,
                t.Activity==PhysicalWorkerActivity.Producing?t.DurationMicro:0U,t.Activity,t.Occupation)).ToArray();
            var presence=FoundationPhysicalPresenceDemographicProjector.Project(opening,slices,demand,retainWorkerDemand:true);
            // No unused full-effort technical quotes: the second close
            // projects production only after its nutrition and capital are known.
            temporal=new FoundationTemporalEconomicTurnInputs(presence,slices,Array.Empty<FoundationTemporalPhysicalProduction>());
        }
        else if(assignments.Count==0 && technical is null && expansion is null)
            temporal=FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening,timeline,demand,
                retainWorkerDemand:provider.InventoryDemand is not null,suefProduction:primary,territorial:projection);
        else
        {
            // Project real resident presence with the requested activity
            // and role. Supply uses the same close-wide load and opening H
            // law, with only the chosen worker's commodity overridden.
            var slices=timeline.Select(t=>new FoundationWorkerTemporalNodeSlice(t.Worker,t.Node,t.DurationMicro,
                t.Activity==PhysicalWorkerActivity.Producing?t.DurationMicro:0U,t.Activity,t.Occupation)).ToArray();
            var presence=FoundationPhysicalPresenceDemographicProjector.Project(opening,slices,demand,
                retainWorkerDemand:provider.InventoryDemand is not null);
            var production=uses.Select(u=>
            {
                ulong output=technical is null
                    ?primary.QuoteTerritorial(opening,u.Owner,u.Node,u.Occupation,u.Item,projection,loads).WholeTurnOutput
                    :technical.Read(opening,primary,projection,loads,u.Owner,u.Node,u.Occupation,u.Item);
                return new FoundationTemporalPhysicalProduction(u.Worker,u.Owner,u.Node,u.Item,checked((uint)u.EffortMicro),
                    FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,workers[u.Worker],
                        output,u.EffortMicro),u.Occupation);
            }).ToArray();
            temporal=new FoundationTemporalEconomicTurnInputs(presence,slices,production);
        }
        var taxes=prior.Witness.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
        SuefMultiOwnerTerritorialReading Close(FoundationTemporalEconomicTurnInputs projected,ulong cycle,
            IReadOnlyList<FoundationPhysicalPresenceDemand>? installedOverride=null,bool commissionedRoad=false)
        {
            var closeRates=commissionedRoad?conditionalPaths!.Read(session,road):rates;
            var closeTolls=commissionedRoad?conditionalPaths!.ReadTolls(session,road):tolls;
            var inputs=FoundationTemporalNativeMarketInputs.FromTemporal(opening,projected,demand,installedOverride??installed);
            if(!inputs.DemandByCivilization.Select(d=>d.Tile).ToHashSet().SetEquals(paths.Nodes))
                throw new InvalidOperationException("Market inputs do not match captured destinations.");
            var results=new List<SuefMultiOwnerMarketEstimate>();
            long checks=0;
            foreach(var item in items)
            {
                var rows=inputs.DemandByCivilization.Where(d=>d.Commodity==item)
                    .Select(d=>new SuefOwnerMarketDemand(d.Owner,d.Tile,d.DemandMicro)).ToArray();
                var lots=inputs.SupplyLots.Where(l=>l.Commodity==item)
                    .Select(l=>new SuefOwnerMarketLot(l.Owner,l.Tile,l.CapacityMicroPerTurn)).ToArray();
                if(rows.Length==0)
                {
                    if(lots.Length!=0)throw new InvalidOperationException("Supply without demand.");
                    continue;
                }
                var destinations=rows.Select(d=>d.Node).ToHashSet();
                var itemRates=closeRates.Where(p=>destinations.Contains(p.Key.Source)&&destinations.Contains(p.Key.Target))
                    .ToDictionary(p=>p.Key,p=>p.Value);
                var itemTolls=closeTolls.Where(p=>itemRates.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
                var result=technical is null
                    ?SuefMultiOwnerSequentialMarket.Evaluate(item,rows,lots,itemRates,taxes,bound-checks,itemTolls,cargoMultiples[item])
                        ??throw new InvalidOperationException("Multi-owner lot not admissible.")
                    :technical.ReadMarket(item,rows,lots,itemRates,taxes,bound-checks,itemTolls,cargoMultiples[item]);
                checks=checked(checks+result.BuyerChecks);
                results.Add(result);
            }
            var finances=taxes.Keys.OrderBy(o=>o.Value).ToDictionary(o=>o,o=>results.Aggregate(BigInteger.Zero,
                (sum,g)=>sum+g.Finances.Single(f=>f.Owner==o).OperatingResultScaled));
            // Native food attribution is scoped by actual buyer owner AND node.
            // Imported food contributes exactly like domestic food; seller
            // ownership never changes the receiving worker's diet. The result
            // belongs to the projected closing cycle, not the opening H.
            var intake=SuefMilitaryUnitPolicy.AttributeCivilianFood(people,
                timeline.Select(s=>(s.Worker,s.Node,(ulong)s.DurationMicro)),
                results.SelectMany(g=>g.Shipments.Select(s=>(s.Buyer,s.Target,g.Item,s.GoodsMicro))),foods,
                food=>inputs.SupplyLots.Where(l=>l.Commodity==food)
                    .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn)),inputs.DemandByCivilization,military);
            var byWorker=intake.ToLookup(r=>r.Worker);
            var records=people.Select(w=>new FoundationWorkerEfficiencyRecord(w.Id,w.Owner,
                FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,byWorker[w.Id].Select(r=>
                    new FoundationRootNutritionInput(r.Commodity,r.ConsumedMicro,nutrition.SubsistenceMicroPerWholeGood)),
                    nutrition.BetaNumerator,nutrition.BetaDenominator).EfficiencyMicro)).ToArray();
            var nextNutrition=new SuefNutritionReading(checked(cycle+1UL),
                Array.AsReadOnly(intake),Array.AsReadOnly(records));
            if(checks>bound || projected.Production.Count!=quotes ||
                !ReferenceEquals(opening,session.Current) || !ReferenceEquals(prior,session.LatestAccepted))
                throw new InvalidOperationException("Multi-owner baseline violated opening or work bounds.");
            return new(cycle,inputs,results.AsReadOnly(),
                new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,BigInteger>(finances),nextNutrition,quotes,checks,bound);
        }
        // Beyond the second close retain the same full-effort stock and
        // installed basket. Recompute output using the immediately prior H.
        void Extend(SuefMultiOwnerTerritorialReading previous,FoundationTemporalEconomicTurnInputs fullEffort,
            IReadOnlyList<FoundationPhysicalPresenceDemand> stockDemand,bool commissionedRoad)
        {
            for(int i=0;i<additionalCloses;i++)
            {
                var nextH=previous.Nutrition.Records.ToDictionary(h=>h.Worker,h=>h.EfficiencyMicro);
                var output=uses.Select(u=>
                {
                    ulong quote=primary.QuoteTerritorial(opening,u.Owner,u.Node,u.Occupation,u.Item,
                        projection,loads,investment).WholeTurnOutput;
                    return new FoundationTemporalPhysicalProduction(u.Worker,u.Owner,u.Node,u.Item,
                        checked((uint)u.EffortMicro),checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                            quote,u.EffortMicro,nextH[u.Worker])),u.Occupation);
                }).ToArray();
                var next=new FoundationTemporalEconomicTurnInputs(fullEffort.Presence,fullEffort.Slices.ToArray(),
                    output,fullEffort.EffectiveOccupations);
                previous=Close(next,checked(previous.SourceCycle+1UL),stockDemand,commissionedRoad);
                continuation!.Add(previous);
            }
        }
        if(building)
        {
            // Production and installed maintenance use opening stock.
            // Settlement logistics instead uses the verified ending calendar:
            // a road completed within this turn already serves its market.
            var builderId=builder??throw new InvalidOperationException("Investment forecast requires a builder.");
            var construction=timeline.Single(t=>t.Worker==builderId);
            var firstTimeline=timeline.Where(t=>t.Worker!=builderId).Append(
                construction with {StartMicro=builderWork,DurationMicro=1_000_000U-builderWork}).Append(
                new FoundationPersistentWorkerSlice(builderId,construction.Node,0U,builderWork,
                    PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null))
                .OrderBy(t=>t.Worker.Value).ThenBy(t=>t.StartMicro).ToArray();
            var firstInputs=FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening,firstTimeline,demand,
                retainWorkerDemand:true,suefProduction:primary,territorial:projection);
            var constructionClose=Close(firstInputs,opening.Revision,commissionedRoad:road is not null);
            var closingH=constructionClose.Nutrition.Records.ToDictionary(h=>h.Worker,h=>h.EfficiencyMicro);
            // At the next opening the completed asset contributes both
            // productive capacity and the full integrated maintenance basket.
            var secondProduction=uses.Select(u=>
            {
                ulong output=primary.QuoteTerritorial(opening,u.Owner,u.Node,u.Occupation,
                    u.Item,projection,loads,investment).WholeTurnOutput;
                return new FoundationTemporalPhysicalProduction(u.Worker,u.Owner,u.Node,u.Item,checked((uint)u.EffortMicro),
                    checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(output,u.EffortMicro,closingH[u.Worker])),
                    u.Occupation);
            }).ToArray();
            var nextInstalled=SuefIndustrialMaintenancePolicy.MergeCargo(
                SuefInstalledDemand.Project(opening,provider,provider.InventoryDemand!,investment,road).Demand,industrial);
            if(nextInstalled.Any(d=>foods.Contains(d.Commodity)))
                throw new InvalidOperationException("Conditional capital cannot add human food demand.");
            nextInstalled=SuefMilitaryUnitPolicy.MergeCargo(nextInstalled,military);
            var secondInputs=new FoundationTemporalEconomicTurnInputs(temporal.Presence,temporal.Slices.ToArray(),
                secondProduction,temporal.EffectiveOccupations);
            var commissioned=Close(secondInputs,checked(opening.Revision+1UL),nextInstalled,road is not null);
            Extend(commissioned,secondInputs,nextInstalled,road is not null);
            return (constructionClose,commissioned);
        }
        var first=Close(temporal,opening.Revision);
        if(!twoCloses)return (first,null);
        // Freeze technical stock, demand and seller routes at the accepted
        // opening. Only H changes. Requote once per productive worker using
        // the same native close-wide pressure and owner-specific asset load.
        var h=first.Nutrition.Records.ToDictionary(row=>row.Worker,row=>row.EfficiencyMicro);
        var nextProduction=temporal.Production.Select(p=>
        {
            var worker=workers[p.Worker];
            ulong output=technical is null
                ?primary.QuoteTerritorial(opening,worker.Owner,p.Node,p.SliceOccupation!.Value,p.Commodity,projection,loads).WholeTurnOutput
                :technical.Read(opening,primary,projection,loads,worker.Owner,p.Node,p.SliceOccupation!.Value,p.Commodity);
            return p with {ProducedMicro=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                output,p.EffortMicro,h[p.Worker]))};
        }).ToArray();
        var nextTemporal=new FoundationTemporalEconomicTurnInputs(temporal.Presence,temporal.Slices.ToArray(),
            nextProduction,temporal.EffectiveOccupations);
        var second=Close(nextTemporal,checked(opening.Revision+1UL));
        Extend(second,nextTemporal,installed,false);
        return (first,second);
    }
}
