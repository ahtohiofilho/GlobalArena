using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileOccupationOption(PhysicalWorkerOccupation Occupation,CommodityId Item,
    IReadOnlyList<SuefLocalOccupationOrder> Orders,IReadOnlyList<FoundationTemporalPhysicalProduction> Production,
    BigInteger LocalGrossDeltaMicroSquared);

/// <summary>Bounded stationary own-tile comparison, using the exact native
/// production projector and existing local gross objective. Not a net-profit,
/// network trade, migration or growth forecast. No automatic publication.</summary>
internal sealed class SuefTileOccupationPreview
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    internal IReadOnlyList<FoundationTemporalPhysicalProduction> Baseline {get;}
    internal IReadOnlyList<SuefTileOccupationOption> Options {get;}
    internal SuefTileOccupationOption? Improvement {get;}
    internal int QuoteCount {get;}
    internal bool IsCurrent=>ReferenceEquals(_opening,_session.Current);

    private SuefTileOccupationPreview(SuefConsecutiveEconomicSession session,WorldState opening,
        FoundationTemporalPhysicalProduction[] baseline,SuefTileOccupationOption[] options,int quotes)
    {
        _session=session;_opening=opening;Baseline=Array.AsReadOnly(baseline);
        Options=Array.AsReadOnly(options);QuoteCount=quotes;
        Improvement=options.Where(o=>o.Orders.Count>0&&o.LocalGrossDeltaMicroSquared.Sign>0)
            .OrderByDescending(o=>o.LocalGrossDeltaMicroSquared).ThenBy(o=>o.Item.Value).FirstOrDefault();
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale occupation preview.");
    }

    internal static SuefTileOccupationPreview Prepare(SuefConsecutiveEconomicSession session,
        FoundationActivityCommodityDemandPolicy demand,CivilizationId owner,
        PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes)
    {
        var opening=session.Current;
        var provider=session.CurrentProvider;
        var primary=provider.PrimaryProduction!;
        var selected=session.TileSpecialization!.Read(node);
        primary.Require(opening,demand);
        if(maxQuotes<=0||!owner.IsValid||!worker.IsValid)
            throw new ArgumentException("Require positive quote budget and valid identity.");
        var residents=opening.Workers.Workers.Where(w=>w.TacticalTileId==node)
            .OrderBy(w=>w.Id.Value).ToArray();
        if(!residents.Any(w=>w.Id==worker)||residents.Any(w=>w.Owner!=owner||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))||
            opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require own stationary single-owner tile.");
        var active=residents.Where(w=>w.Activity==PhysicalWorkerActivity.Producing).ToArray();
        if(active.Any(w=>selected is null||w.Commodity!=selected.Item||w.Occupation!=selected.Occupation))
            throw new InvalidOperationException("Opening production does not match specialization.");
        var team=residents;
        var choices=primary.Crops.Values.Select(i=>(Role:PhysicalWorkerOccupation.Agriculture,Item:i))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)
            choices=choices.Concat(FoundationMineralCommodityCatalog.Commodities.Select(i=>
                (Role:PhysicalWorkerOccupation.Mining,Item:i)));
        var catalogue=choices.Where(c=>demand.Commodities.Contains(c.Item)).OrderBy(c=>c.Item.Value).ToArray();
        // One natural viability quote and at most one aggregate native
        // projection per option; count both before evaluating any option.
        int quotes=checked(catalogue.Length*2+1+SuefTileOrdinaryAllocation.StationaryQuoteBound(residents,catalogue.Length));
        if(quotes>maxQuotes)throw new InvalidOperationException("Tile occupation quote budget exceeded.");
        var need=new Dictionary<CommodityId,ulong>();
        foreach(var item in demand.Commodities)
        {
            var rates=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(rates.Length!=1)throw new InvalidOperationException("Require occupation-independent local demand.");
            need[item]=residents.Aggregate(0UL,(sum,w)=>checked(sum+
                (ulong)((UInt128)w.DemandMultiplierMicro*rates[0]/1_000_000UL)));
        }
        if(provider.InventoryDemand is { } inventory)
            foreach(var row in SuefInstalledDemand.Project(opening,provider,inventory).Demand.Where(r=>r.Node==node))
            {
                if(row.Owner!=owner)throw new InvalidOperationException("Foreign installed demand at preview tile.");
                need[row.Commodity]=checked(need[row.Commodity]+row.DemandMicro);
            }
        FoundationTemporalPhysicalProduction[] Project(PhysicalWorkerRuntimeRecord[] producers)
        {
            var timeline=producers.Select(w=>new FoundationPersistentWorkerSlice(w.Id,node,0U,1_000_000U,
                PhysicalWorkerActivity.Producing,w.Occupation!.Value,null)).ToArray();
            return SuefTileProductivityProjection.Project(opening,primary,producers.ToDictionary(w=>w.Id),timeline);
        }
        BigInteger Gross(IEnumerable<FoundationTemporalPhysicalProduction> rows)=>
            rows.GroupBy(r=>r.Commodity).Aggregate(BigInteger.Zero,(sum,g)=>sum+
                FoundationLocalBaseCalendarPlanner.LocalMarginalGross(need[g.Key],0UL,0UL,
                    g.Aggregate(0UL,(total,r)=>checked(total+r.ProducedMicro))));
        var installedRows=provider.InventoryDemand is { } inv?
            SuefInstalledDemand.Project(opening,provider,inv).Demand:Array.Empty<FoundationPhysicalPresenceDemand>();
        var ordinary=SuefTileOrdinaryAllocation.Stationary(opening,primary,demand,residents,installedRows,
            SuefTileOrdinaryAllocation.Signals(session),out _);
        var baseline=Project(ordinary.Where(w=>w.Activity==PhysicalWorkerActivity.Producing).ToArray());
        BigInteger oldGross=Gross(baseline);
        var options=new List<SuefTileOccupationOption>();
        foreach(var choice in catalogue)
        {
            if(primary.Quote(node,choice.Role,choice.Item).WholeTurnOutput==0UL)continue;
            // Ordinary entry is already in the baseline. No explicit
            // order is required merely to join its selected activity.
            bool stay=ordinary.All(w=>w.Activity==PhysicalWorkerActivity.Producing&&w.Occupation==choice.Role&&w.Commodity==choice.Item);
            var orders=team.Where(w=>!stay&&(w.Activity!=PhysicalWorkerActivity.Producing||
                w.Occupation!=choice.Role||w.Commodity!=choice.Item)).Select(w=>
                new SuefLocalOccupationOrder(owner,w.Id,node,choice.Role,choice.Item)).ToArray();
            var people=team.Select(w=>new PhysicalWorkerRuntimeRecord(w.Id,w.Owner,w.CellId,choice.Item,
                w.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,w.DemandMultiplierMicro,node,choice.Role,
                w.NatalNode,w.NatalCity,w.BirthWaitTurns,w.UniformCityDemography)).ToArray();
            var production=Project(people);
            options.Add(new(choice.Role,choice.Item,Array.AsReadOnly(orders),Array.AsReadOnly(production),
                Gross(production)-oldGross));
        }
        if(!ReferenceEquals(opening,session.Current))
            throw new InvalidOperationException("Opening changed during tile preview.");
        return new(session,opening,baseline,options.ToArray(),quotes);
    }
}
