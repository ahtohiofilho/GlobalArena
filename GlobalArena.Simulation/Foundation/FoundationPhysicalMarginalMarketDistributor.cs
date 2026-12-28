using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// A real worker-backed market's allocated quantity after one uncommitted
/// progressive distribution pass. D and Q are commodity micro-units;
/// no price, wallet, realized transaction or treasury entry is created.
/// </summary>
public sealed record FoundationPhysicalMarketAllocationTotal(
    PhysicalTacticalTileId Tile, CivilizationId Buyer, CommodityId Commodity,
    ulong DemandMicro, ulong AllocatedGoodsMicro);

/// <summary>
/// Multi-destination CANDIDATE distribution reconciled against PR #388.
/// All amounts are exact; positive deliveries are routed and audited on
/// canonical fine edges. Nothing here is an economic-cycle settlement.
/// </summary>
public sealed class FoundationPhysicalMarginalMarketDistributionPlan
{
    public IReadOnlyList<FoundationPhysicalCommodityDeliveryCandidate> Candidates { get; }
    public IReadOnlyList<FoundationPhysicalMarketAllocationTotal> MarketTotals { get; }
    public FoundationPhysicalDeliveryAllocationAudit AllocationAudit { get; }
    public int ProductiveLotCount { get; }
    public int BuyerCount { get; }

    internal FoundationPhysicalMarginalMarketDistributionPlan(
        FoundationPhysicalCommodityDeliveryCandidate[] candidates,
        FoundationPhysicalMarketAllocationTotal[] totals,
        FoundationPhysicalDeliveryAllocationAudit audit,
        int lotCount, int buyerCount)
    {
        Candidates = Array.AsReadOnly(candidates);
        MarketTotals = Array.AsReadOnly(totals);
        AllocationAudit = audit;
        ProductiveLotCount = lotCount;
        BuyerCount = buyerCount;
    }
}

/// <summary>
/// Fixed-point, deterministic, progressive marginal allocator on the real
/// Goldberg graph. Every producing LOT can split among multiple real buyers.
/// Per-buyer marginal planning signal: P0 * sqrt(D / Q) for Q > 0, where
/// P0 is an EXPLICIT external quote and D is real worker demand. Q=0 is
/// unpriced, NOT seeded with fictional goods. Each lot is solved in canonical
/// sequence with previous deliveries affecting subsequent marginal values.
/// This is NOT a certified simultaneous global equilibrium, final price,
/// congestion-aware route flow, or monetary settlement.
/// </summary>
public static class FoundationPhysicalMarginalMarketDistributor
{
    internal const ulong Micro = 1_000_000UL;
    internal static readonly BigInteger ScoreScale = new(Micro);

    // The marginal arithmetic needs quantities, not geography. Preserve
    // the existing physical buyer contract as an adapter to this interface.
    internal interface IQuantityBuyer
    {
        ulong DemandMicro { get; }
        BigInteger BaseQuoteScaled { get; }
        BigInteger CostScaled { get; }
        ulong PreviousGoodsMicro { get; }
        ulong CargoQuantum { get; }
        ulong MaximumAdditionalGoodsMicro { get; }
    }

    internal interface IMarginalBuyer : IQuantityBuyer
    {
        FoundationPhysicalCommodityDemandLine Demand { get; }
        ulong IQuantityBuyer.DemandMicro => Demand.DemandMicro;
    }

    internal sealed record Buyer(
        FoundationPhysicalCommodityDemandLine Demand,
        FoundationCommodityMarketPlanningQuote Quote,
        FoundationPhysicalTradeRouteCandidatePlanner.RouteTree Route,
        BigInteger BaseQuoteScaled,
        BigInteger CostScaled,
        ulong PreviousGoodsMicro,
        ulong CargoQuantum,
        ulong MaximumAdditionalGoodsMicro = ulong.MaxValue) : IMarginalBuyer;

    // Worst-case final price uses all real supply of this commodity at the
    // destination. This is a conservative admissibility bound, not a quote
    // or a market solve. Later sellers cannot invalidate an admitted route.
    internal static bool IsSafeAtFinalSupplyBound(ulong demand, ulong totalSupply,
        BigInteger cargoCostScaled, uint sellerTaxBasisPoints)
    {
        if (demand == 0UL || totalSupply == 0UL || cargoCostScaled < 0 || sellerTaxBasisPoints > 10_000U)
            throw new ArgumentException("Invalid safe route inputs.");
        var minimumPrice = FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
            new BigInteger(demand) * Micro * Micro / totalSupply);
        return minimumPrice * Micro * (10_000U - sellerTaxBasisPoints) >= cargoCostScaled * 10_000U;
    }

    // Invert the exact existing floor-price safety inequality. The cap
    // is total destination goods, not just the incoming shipment.
    internal static ulong SafeDestinationCapacity(ulong demand,
        BigInteger cargoCostScaled, uint sellerTaxBasisPoints, uint scoreScaleMultiplier = 1U)
    {
        if (demand == 0 || cargoCostScaled.Sign < 0 || sellerTaxBasisPoints > 10_000U || scoreScaleMultiplier == 0U)
            throw new ArgumentException("Invalid safe capacity inputs.");
        if (cargoCostScaled.IsZero) return ulong.MaxValue;
        if (sellerTaxBasisPoints == 10_000U) return 0UL;
        BigInteger denominator = new BigInteger(Micro) * scoreScaleMultiplier * (10_000U - sellerTaxBasisPoints);
        BigInteger price = (cargoCostScaled * 10_000U + denominator - 1) / denominator;
        BigInteger cap = new BigInteger(demand) * Micro * Micro / (price * price);
        return cap >= ulong.MaxValue ? ulong.MaxValue : (ulong)cap;
    }

    internal static ulong RemainingSafeCapacity(ulong cap, ulong delivered, ulong reservedLocal)
    {
        if (delivered >= cap || reservedLocal >= cap - delivered) return 0UL;
        return cap - delivered - reservedLocal;
    }

    internal static ulong Gcd(ulong a, ulong b)
    {
        while (b != 0UL)
            (a, b) = (b, a % b);
        return a;
    }

    /// <summary>
    /// Exact maximally admissible NEW transport quanta at a threshold lambda:
    /// P0*sqrt(D/(Qprevious+Qnew)) - freight >= lambda.
    /// Squaring the strictly-positive side removes all floats/square roots.
    /// </summary>
    private static ulong AtThreshold(
        IQuantityBuyer buyer, BigInteger lambda, ulong supplyQuanta)
    {
        var right = lambda + buyer.CostScaled;
        ulong limit = Math.Min(supplyQuanta, buyer.MaximumAdditionalGoodsMicro / buyer.CargoQuantum);
        if (right <= 0)
            return limit;
        BigInteger numerator = buyer.BaseQuoteScaled *
            buyer.BaseQuoteScaled * buyer.DemandMicro;
        BigInteger maximumGoodsMicro = numerator / (right * right);
        var availableGoodsMicro = maximumGoodsMicro -
            buyer.PreviousGoodsMicro;
        if (availableGoodsMicro <= 0)
            return 0UL;
        var quanta = availableGoodsMicro / buyer.CargoQuantum;
        if (quanta >= limit)
            return limit;
        return checked((ulong)quanta);
    }

    // Precompute invariant terms once per lot. The common fixed-width
    // branch is EXACT: no floating-point approximation or changed bracket.
    private readonly struct PreparedThreshold
    {
        private static readonly BigInteger MaxFixedNumerator=(BigInteger)UInt128.MaxValue;
        private readonly BigInteger _numerator,_cost;
        private readonly ulong _previous,_quantum,_limit;
        private readonly UInt128 _fixedNumerator;
        private readonly long _fixedCost;
        private readonly bool _fixed;

        internal PreparedThreshold(IQuantityBuyer buyer,ulong supplyQuanta)
        {
            _numerator=buyer.BaseQuoteScaled*buyer.BaseQuoteScaled*buyer.DemandMicro;
            _cost=buyer.CostScaled;
            _previous=buyer.PreviousGoodsMicro;
            _quantum=buyer.CargoQuantum;
            _limit=Math.Min(supplyQuanta,buyer.MaximumAdditionalGoodsMicro/_quantum);
            _fixed=_numerator.Sign>=0 && _numerator<=MaxFixedNumerator &&
                _cost>=long.MinValue && _cost<=long.MaxValue;
            _fixedNumerator=_fixed?(UInt128)_numerator:0;
            _fixedCost=_fixed?(long)_cost:0;
        }

        internal ulong At(BigInteger lambda,bool fixedLambda,long smallLambda)
        {
            if(_fixed && fixedLambda)
            {
                // Sum of two signed 64-bit values fits Int128. Its positive
                // range fits ulong, so its square fits UInt128 exactly.
                Int128 right=(Int128)smallLambda+_fixedCost;
                if(right<=0) return _limit;
                UInt128 positive=(UInt128)right;
                UInt128 maximum=_fixedNumerator/(positive*positive);
                if(maximum<=_previous) return 0UL;
                UInt128 quanta=(maximum-_previous)/_quantum;
                return quanta>=_limit?_limit:(ulong)quanta;
            }
            BigInteger wideRight=lambda+_cost;
            if(wideRight.Sign<=0) return _limit;
            BigInteger available=_numerator/(wideRight*wideRight)-_previous;
            if(available.Sign<=0) return 0UL;
            var wideQuanta=available/_quantum;
            return wideQuanta>=_limit?_limit:checked((ulong)wideQuanta);
        }
    }

    internal static ulong[] DistributeOneLot(
        IReadOnlyList<IQuantityBuyer> buyers, ulong quantityMicro,
        IReadOnlyList<ulong>? incumbentQuanta = null) =>
        DistributeOneLotCore(buyers,quantityMicro,incumbentQuanta,false);

    // Reference path for differential tests: original threshold expression
    // and exact same bracket, caps, tie-breaking and conservation checks.
    internal static ulong[] DistributeOneLotReference(
        IReadOnlyList<IQuantityBuyer> buyers,ulong quantityMicro,
        IReadOnlyList<ulong>? incumbentQuanta=null) =>
        DistributeOneLotCore(buyers,quantityMicro,incumbentQuanta,true);

    private static ulong[] DistributeOneLotCore(
        IReadOnlyList<IQuantityBuyer> buyers,ulong quantityMicro,
        IReadOnlyList<ulong>? incumbentQuanta,bool reference)
    {
        if (buyers.Count == 0)
            throw new InvalidOperationException(
                "Real commodity output has no physically reachable buyer.");

        // All destinations of this commodity use the SAME exact cargo
        // representability quantum, determined by its explicit conversion.
        if (incumbentQuanta is not null &&
            incumbentQuanta.Count != buyers.Count)
            throw new ArgumentException(
                "Every real eligible buyer needs an incumbent quota.",
                nameof(incumbentQuanta));
        ulong quantum = buyers[0].CargoQuantum;
        if (quantityMicro % quantum != 0UL)
            throw new InvalidOperationException(
                "The source lot cannot be partitioned exactly in the " +
                "declared common cargo micro-unit.");
        ulong supplyQuanta = quantityMicro / quantum;
        if (supplyQuanta == 0UL)
            throw new InvalidOperationException("Positive supply is below cargo quantum.");

        // Lambda is measured in micro-money * 1e6. This extra comparison
        // precision handles fractional physical/toll costs without rounding.
        // High is above the highest first-micro price, low is below all costs:
        // the two endpoints strictly bracket every finite positive allocation.
        BigInteger maxScaledQuoteDemand = BigInteger.Zero;
        BigInteger maxCost = BigInteger.Zero;
        foreach (var buyer in buyers)
        {
            BigInteger high = buyer.BaseQuoteScaled *
                (new BigInteger(buyer.DemandMicro) + BigInteger.One);
            if (high > maxScaledQuoteDemand)
                maxScaledQuoteDemand = high;
            if (buyer.CostScaled > maxCost)
                maxCost = buyer.CostScaled;
        }
        BigInteger low = -maxCost - BigInteger.One;
        BigInteger highBound = maxScaledQuoteDemand + BigInteger.One;

        var prepared=reference?null:buyers.Select(b=>new PreparedThreshold(b,supplyQuanta)).ToArray();

        ulong Threshold(int index,BigInteger lambda,bool fixedLambda,long smallLambda) =>
            prepared is null?AtThreshold(buyers[index],lambda,supplyQuanta):
                prepared[index].At(lambda,fixedLambda,smallLambda);

        BigInteger SumAt(BigInteger lambda)
        {
            bool fixedLambda=lambda>=long.MinValue && lambda<=long.MaxValue;
            long smallLambda=fixedLambda?(long)lambda:0;
            // Count is an int; even Count * ulong.MaxValue fits UInt128.
            UInt128 sum=0;
            for(int i=0;i<buyers.Count;i++)
                sum+=Threshold(i,lambda,fixedLambda,smallLambda);
            return (BigInteger)sum;
        }

        ulong ThresholdAt(int index,BigInteger lambda)
        {
            bool fixedLambda=lambda>=long.MinValue && lambda<=long.MaxValue;
            return Threshold(index,lambda,fixedLambda,fixedLambda?(long)lambda:0);
        }

        if (SumAt(low) < supplyQuanta || SumAt(highBound) != BigInteger.Zero)
            throw new InvalidOperationException(
                "Marginal allocation price bracket failed its conservation checks.");

        // Integer bisection, not iteration per produced micro-unit. Find the
        // highest lambda whose combined desired quantities cover this lot.
        while (highBound - low > BigInteger.One)
        {
            BigInteger middle = (low + highBound) / 2;
            if (SumAt(middle) >= supplyQuanta)
                low = middle;
            else
                highBound = middle;
        }
        var allocations = Enumerable.Range(0,buyers.Count).Select(i=>
            ThresholdAt(i,highBound)).ToArray();
        BigInteger sumInitial = allocations.Aggregate(BigInteger.Zero,
            (sum, value) => sum + value);
        if (sumInitial >= supplyQuanta)
            throw new InvalidOperationException("Nonconservative marginal bracket.");
        ulong remaining = checked((ulong)(supplyQuanta - sumInitial));
        var capacities = Enumerable.Range(0,buyers.Count).Select(i=>
            ThresholdAt(i,low)-allocations[i]).ToArray();
        BigInteger totalCapacity = capacities.Aggregate(BigInteger.Zero,
            (sum, value) => sum + value);
        if (totalCapacity < remaining)
            throw new InvalidOperationException(
                "Marginal allocation cannot distribute the full real production.");

        // A multi-seller response can optionally preserve the seller's
        // previous holdings ONLY within the EXACT threshold plateau. This
        // prevents unnecessary cross-producer churn caused by canonical
        // proportional tie-breaking; it never overrides a quantity forced
        // by the higher marginal threshold or invents new demand.
        // The historical single-pass solver passes null and is unchanged.
        if (incumbentQuanta is not null)
        {
            for (int i = 0; i < allocations.Length && remaining > 0UL; i++)
            {
                ulong keep = incumbentQuanta[i] > allocations[i]
                    ? Math.Min(capacities[i],
                        incumbentQuanta[i] - allocations[i])
                    : 0UL;
                keep = Math.Min(keep, remaining);
                allocations[i] = checked(allocations[i] + keep);
                capacities[i] -= keep;
                totalCapacity -= keep;
                remaining -= keep;
            }
        }

        // Remaining exact-threshold quanta use proportional division and
        // canonical tail; only a marginal PRICE TIE is resolved differently.
        ulong assigned = 0UL;
        for (int i = 0; i < allocations.Length; i++)
        {
            ulong share = remaining == 0UL ? 0UL : checked((ulong)(
                (new BigInteger(remaining) * capacities[i]) / totalCapacity));
            allocations[i] = checked(allocations[i] + share);
            capacities[i] -= share;
            assigned = checked(assigned + share);
        }
        ulong tail = remaining - assigned;
        for (int i = 0; i < allocations.Length && tail > 0UL; i++)
        {
            if (capacities[i] == 0UL) continue;
            allocations[i] = checked(allocations[i] + 1UL);
            tail--;
        }
        if (tail != 0UL ||
            allocations.Aggregate(BigInteger.Zero,
                (sum, value) => sum + value) != supplyQuanta)
            throw new InvalidOperationException(
                "Marginal allocator did not conserve the complete real lot.");
        return allocations;
    }

    /// <summary>
    /// Index ACTUAL buyer participants once per physical market. Do not scan
    /// all owner lines again for every producer-market pair: world sizes may
    /// reach many thousands of tiles and lots.
    /// </summary>
    internal static Dictionary<
        (PhysicalTacticalTileId Tile, CommodityId Commodity),
        FoundationPhysicalCommodityDemandLine[]> IndexRealBuyers(
            FoundationPhysicalCommodityMarketInputs inputs)
    {
        var index = inputs.DemandByCivilization
            .GroupBy(line => (line.Tile, line.Commodity))
            .ToDictionary(group => group.Key, group => group.ToArray());
        if (index.Count != inputs.MarketDemand.Count)
            throw new InvalidOperationException(
                "The physical market index lost a real worker destination.");
        return index;
    }

    /// <summary>
    /// The marginal solver sees ONE destination per physical (tile, commodity).
    /// The representative owner is a REAL participant and never partitions
    /// D, Q, pricing, or the physical route.
    /// </summary>
    internal static FoundationPhysicalCommodityDemandLine SharedDemand(
        FoundationPhysicalCommodityMarketDemand market,
        IReadOnlyDictionary<(PhysicalTacticalTileId Tile,
            CommodityId Commodity), FoundationPhysicalCommodityDemandLine[]>
            ownersByMarket)
    {
        var participant = ownersByMarket[(market.Tile, market.Commodity)][0];
        return new FoundationPhysicalCommodityDemandLine(
            market.Tile, participant.Owner, market.Commodity,
            market.WorkerCount, market.DemandMicro);
    }

    /// <summary>
    /// Attribute a market's already-decided physical shipment to its ACTUAL
    /// demand participants. Largest remainders conserve exact cargo quanta;
    /// buyer ownership never enters marginal price or route comparisons.
    /// This is neither a buyer wallet nor a consumption ceiling.
    /// </summary>
    internal static (CivilizationId Owner, ulong GoodsMicro)[] AttributeRealBuyers(
        IReadOnlyDictionary<(PhysicalTacticalTileId Tile,
            CommodityId Commodity), FoundationPhysicalCommodityDemandLine[]>
            ownersByMarket,
        PhysicalTacticalTileId tile, CommodityId commodity,
        ulong goodsMicro, ulong quantum)
    {
        if (quantum == 0UL || goodsMicro == 0UL ||
            goodsMicro % quantum != 0UL)
            throw new InvalidOperationException(
                "Physical attribution requires positive exact cargo quanta.");
        if (!ownersByMarket.TryGetValue((tile, commodity), out var owners) ||
            owners.Length == 0)
            throw new InvalidOperationException(
                "A physical destination has no real worker demand.");
        if (owners.Length == 1)
            return new[] { (owners[0].Owner, goodsMicro) };

        ulong demand = owners.Aggregate(0UL,
            (sum, line) => checked(sum + line.DemandMicro));
        ulong totalQuanta = goodsMicro / quantum;
        var counts = new ulong[owners.Length];
        var fractions = new BigInteger[owners.Length];
        BigInteger allocated = BigInteger.Zero;
        for (int i = 0; i < owners.Length; i++)
        {
            BigInteger count = BigInteger.DivRem(
                new BigInteger(totalQuanta) * owners[i].DemandMicro,
                demand, out var remainder);
            counts[i] = checked((ulong)count);
            fractions[i] = remainder;
            allocated += count;
        }
        int tail = checked((int)(new BigInteger(totalQuanta) - allocated));
        foreach (int i in Enumerable.Range(0, owners.Length)
            .OrderByDescending(i => fractions[i])
            .ThenBy(i => owners[i].Owner.Value).Take(tail))
            counts[i] = checked(counts[i] + 1UL);
        if (counts.Aggregate(BigInteger.Zero, (sum, value) => sum + value) !=
            totalQuanta)
            throw new InvalidOperationException(
                "Buyer attribution lost physical cargo quanta.");
        return owners.Select((line, i) =>
            (line.Owner, checked(counts[i] * quantum))).ToArray();
    }

    /// <summary>
    /// The shared complete real-worker and quote preflight. It intentionally
    /// does NOT solve the sequential marginal market; a global flow optimizer
    /// only needs these validated inputs, not an unused provisional allocation.
    /// Both planners must reject phantom or duplicated demand identities.
    /// Physical reachability, exact cargo granularity and all shipments are
    /// independently verified by their routing solver and final auditor.
    /// </summary>
    internal static (FoundationPhysicalCommodityMarketInputs Market,
        Dictionary<(PhysicalTacticalTileId Tile, CivilizationId Owner,
            CommodityId Commodity), FoundationCommodityMarketPlanningQuote> Quotes)
        ValidateMarketAndQuotes(
            PhysicalWorkerRuntimeState census,
            FoundationActivityCommodityDemandPolicy demandPolicy,
            FoundationCommodityCargoConversionPolicy conversionPolicy,
            IEnumerable<FoundationCommodityMarketPlanningQuote> quotes)
    {
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(demandPolicy);
        ArgumentNullException.ThrowIfNull(conversionPolicy);
        ArgumentNullException.ThrowIfNull(quotes);
        var market = FoundationPhysicalCommodityDemandProjector.Project(
            census, demandPolicy);
        return ValidateMarketAndQuotes(market, conversionPolicy, quotes);
    }

    internal static (FoundationPhysicalCommodityMarketInputs Market,
        Dictionary<(PhysicalTacticalTileId Tile, CivilizationId Owner,
            CommodityId Commodity), FoundationCommodityMarketPlanningQuote> Quotes)
        ValidateMarketAndQuotes(
            FoundationPhysicalCommodityMarketInputs market,
            FoundationCommodityCargoConversionPolicy conversionPolicy,
            IEnumerable<FoundationCommodityMarketPlanningQuote> quotes)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(conversionPolicy);
        ArgumentNullException.ThrowIfNull(quotes);
        if (!market.Commodities.SequenceEqual(conversionPolicy.Commodities))
            throw new ArgumentException(
                "Marginal distribution requires identical demand/cargo catalogs.",
                nameof(conversionPolicy));

        var lines = market.DemandByCivilization.ToDictionary(
            line => (line.Tile, line.Owner, line.Commodity));
        var quoteMap = new Dictionary<
            (PhysicalTacticalTileId Tile, CivilizationId Owner,
             CommodityId Commodity), FoundationCommodityMarketPlanningQuote>();
        foreach (var quote in quotes)
        {
            if (quote is null || quote.QuoteMicroPerWholeCommodityUnit == 0UL ||
                !quote.BuyerTile.IsValid || !quote.Buyer.IsValid ||
                !quote.Commodity.IsValid ||
                !lines.ContainsKey((quote.BuyerTile, quote.Buyer, quote.Commodity)) ||
                !quoteMap.TryAdd((quote.BuyerTile, quote.Buyer, quote.Commodity),
                    quote))
                throw new ArgumentException(
                    "Every real buyer/commodity needs one unique explicit " +
                    "positive marginal scaling quote.", nameof(quotes));
        }
        if (quoteMap.Count != lines.Count)
            throw new ArgumentException(
                "Every real physical demand line needs a scaling quote.",
                nameof(quotes));
        foreach (var physical in market.DemandByCivilization
            .GroupBy(line => (line.Tile, line.Commodity)))
        {
            var first = physical.First();
            ulong common = quoteMap[(first.Tile, first.Owner, first.Commodity)]
                .QuoteMicroPerWholeCommodityUnit;
            if (physical.Any(line => quoteMap[
                (line.Tile, line.Owner, line.Commodity)]
                .QuoteMicroPerWholeCommodityUnit != common))
                throw new ArgumentException(
                    "Civilization-specific reference quotes cannot partition " +
                    "one shared physical tile/commodity market.",
                    nameof(quotes));
        }

        return (market, quoteMap);
    }

    public static FoundationPhysicalMarginalMarketDistributionPlan Distribute(
        PhysicalWorkerRuntimeState census,
        PhysicalTacticalIncidenceMap incidence,
        FoundationActivityCommodityDemandPolicy demandPolicy,
        FoundationCommodityCargoConversionPolicy conversionPolicy,
        IEnumerable<FoundationCommodityMarketPlanningQuote> quotes,
        IEnumerable<FoundationPhysicalRoutingEdgeCost> edgeCosts)
    {
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(incidence);
        ArgumentNullException.ThrowIfNull(demandPolicy);
        ArgumentNullException.ThrowIfNull(conversionPolicy);
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(edgeCosts);

        var market = FoundationPhysicalCommodityDemandProjector.Project(
            census, demandPolicy);
        return Distribute(market, incidence, conversionPolicy, quotes, edgeCosts);
    }

    /// <summary>
    /// Native temporal input entry to the SAME progressive water-filling and
    /// canonical freight audit. No worker records are fabricated.
    /// </summary>
    public static FoundationPhysicalMarginalMarketDistributionPlan Distribute(
        FoundationPhysicalCommodityMarketInputs market,
        PhysicalTacticalIncidenceMap incidence,
        FoundationCommodityCargoConversionPolicy conversionPolicy,
        IEnumerable<FoundationCommodityMarketPlanningQuote> quotes,
        IEnumerable<FoundationPhysicalRoutingEdgeCost> edgeCosts,
        IReadOnlyList<FoundationPhysicalEconomicTaxRate>? safeRouteTaxes = null,
        bool useBoundedSafeRoutes = false)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(incidence);
        ArgumentNullException.ThrowIfNull(conversionPolicy);
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(edgeCosts);
        var (_, quoteMap) = ValidateMarketAndQuotes(
            market, conversionPolicy, quotes);
        var ownersByMarket = IndexRealBuyers(market);

        var (graph, ownership) =
            FoundationPhysicalTradeRouteCandidatePlanner.BuildGraph(
                incidence, edgeCosts);
        int cellCount = incidence.FineTopology.Cells.Count;
        var routes = new Dictionary<
            (PhysicalTacticalTileId Tile, CivilizationId Seller),
            FoundationPhysicalTradeRouteCandidatePlanner.RouteTree>();
        var delivered = market.MarketDemand.ToDictionary(
            line => (line.Tile, line.Commodity), _ => 0UL);
        var deliveredByOwner = market.DemandByCivilization.ToDictionary(
            line => (line.Tile, line.Owner, line.Commodity), _ => 0UL);
        var candidates = new List<FoundationPhysicalCommodityDeliveryCandidate>();
        var supplyByCommodity = safeRouteTaxes is null ? null : market.SupplyLots.GroupBy(l => l.Commodity)
            .ToDictionary(g => g.Key, g => g.Aggregate(0UL, (sum, l) => checked(sum + l.CapacityMicroPerTurn)));
        var taxes = safeRouteTaxes?.ToDictionary(t => t.Civilization, t => t.GrossRevenueBasisPoints);
        if (useBoundedSafeRoutes && taxes is null)
            throw new ArgumentException("Bounded safe routes require explicit seller tax rates.");
        // Reserve unsold local supply before admitting imports. This guarantees
        // a local outlet for subsequent lots even after an import locks a cap.
        // Released reservation from exports may be used by later lots only.
        var localRemaining = useBoundedSafeRoutes ? market.SupplyLots
            .GroupBy(l => (l.Tile, l.Commodity))
            .ToDictionary(x => x.Key, x => x.Aggregate(0UL, (sum,l) => checked(sum + l.CapacityMicroPerTurn))) : null;
        var lockedCaps = new Dictionary<(PhysicalTacticalTileId, CommodityId), ulong>();
        if (localRemaining is not null && localRemaining.Keys.Any(k => !delivered.ContainsKey(k)))
            throw new InvalidOperationException("Bounded progressive mode requires positive local demand at each supply site.");

        foreach (var lot in market.SupplyLots)
        {
            if (lot.Tile.FineGoldbergParameters !=
                    incidence.Refinement.FineParameters ||
                lot.Tile.FineStrategicCellId.Value == 0UL ||
                lot.Tile.FineStrategicCellId.Value > (ulong)cellCount)
                throw new InvalidOperationException(
                    "A worker produces outside the current fine topology.");
            if (localRemaining is not null)
                localRemaining[(lot.Tile, lot.Commodity)] -= lot.CapacityMicroPerTurn;
            var routeKey = (lot.Tile, lot.Owner);
            if (!routes.TryGetValue(routeKey, out var tree))
            {
                tree = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(
                    lot.Tile.FineStrategicCellId.Value, lot.Owner, graph,
                    cellCount);
                routes.Add(routeKey, tree);
            }

            ulong cargoPerWholeGood = conversionPolicy.CargoMicro(
                lot.Commodity, Micro);
            ulong quantum = Micro / Gcd(Micro, cargoPerWholeGood);
            var eligible = new List<Buyer>();
            foreach (var physical in market.MarketDemand)
            {
                if (physical.Commodity != lot.Commodity) continue;
                var line = SharedDemand(physical, ownersByMarket);
                var idx = checked((int)line.Tile.FineStrategicCellId.Value);
                if (line.Tile.FineGoldbergParameters !=
                        incidence.Refinement.FineParameters ||
                    idx < 1 || idx > cellCount)
                    throw new InvalidOperationException(
                        "Buyer location is outside the current fine topology.");
                if (tree.TotalRate[idx] == ulong.MaxValue)
                    continue;
                var quote = quoteMap[(line.Tile, line.Owner, line.Commodity)];
                // Both terms are micro-money per whole cargo unit and must
                // be converted to a comparable goods rate. BigInteger
                // preserves the exact fractional micro-money comparison.
                BigInteger goodsCargoFactor = new(cargoPerWholeGood);
                BigInteger costScaled = goodsCargoFactor *
                    (new BigInteger(tree.PhysicalRate[idx]) +
                     tree.TariffRate[idx]);
                ulong additional = ulong.MaxValue;
                if (useBoundedSafeRoutes)
                {
                    var marketKey = (line.Tile, line.Commodity);
                    ulong cap = Math.Min(lockedCaps.GetValueOrDefault(marketKey, ulong.MaxValue),
                        SafeDestinationCapacity(line.DemandMicro, costScaled, taxes![lot.Owner]));
                    additional = RemainingSafeCapacity(cap, delivered[marketKey],
                        localRemaining!.GetValueOrDefault(marketKey));
                    if (additional < quantum) continue;
                }
                else if (taxes is not null && !IsSafeAtFinalSupplyBound(line.DemandMicro,
                    supplyByCommodity![lot.Commodity], costScaled, taxes[lot.Owner])) continue;
                eligible.Add(new Buyer(line, quote, tree,
                    new BigInteger(quote.QuoteMicroPerWholeCommodityUnit) *
                        ScoreScale, costScaled,
                    delivered[(line.Tile, line.Commodity)], quantum, additional));
            }
            ulong[] allocation = DistributeOneLot(
                eligible, lot.CapacityMicroPerTurn);

            for (int i = 0; i < eligible.Count; i++)
            {
                ulong quantity = checked(allocation[i] * quantum);
                if (quantity == 0UL) continue;
                var buyer = eligible[i];
                var key = (buyer.Demand.Tile, buyer.Demand.Commodity);
                delivered[key] = checked(delivered[key] + quantity);
                if (useBoundedSafeRoutes)
                {
                    ulong cap = Math.Min(lockedCaps.GetValueOrDefault(key, ulong.MaxValue),
                        SafeDestinationCapacity(buyer.Demand.DemandMicro, buyer.CostScaled, taxes![lot.Owner]));
                    lockedCaps[key] = cap;
                    if (delivered[key] > cap || localRemaining!.GetValueOrDefault(key) > cap - delivered[key])
                        throw new InvalidOperationException("Bounded route exceeded its safe final destination capacity.");
                }
                var route =
                    FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(
                        lot.Tile, buyer.Demand.Tile, buyer.Route);
                foreach (var share in AttributeRealBuyers(
                    ownersByMarket, buyer.Demand.Tile, lot.Commodity,
                    quantity, quantum))
                {
                    if (share.GoodsMicro == 0UL) continue;
                    var ownerKey = (buyer.Demand.Tile, share.Owner, lot.Commodity);
                    deliveredByOwner[ownerKey] = checked(
                        deliveredByOwner[ownerKey] + share.GoodsMicro);
                    var ordinal = checked((ulong)candidates.Count + 1UL);
                    candidates.Add(new FoundationPhysicalCommodityDeliveryCandidate(
                        ordinal, lot.Owner, lot.Occupation, lot.Tile,
                        share.Owner, buyer.Demand.Tile, lot.Commodity,
                        share.GoodsMicro, Array.AsReadOnly(route)));
                }
            }
        }

        // The hard conservation, exact cargo conversion, physical adjacency
        // and ownership gates of PR #388 are mandatory, not best-effort.
        var audit = FoundationPhysicalDeliveryAllocationAuditor.Audit(
            market, incidence, conversionPolicy,
            candidates, ownership);
        var totals = market.DemandByCivilization.Select(line =>
            new FoundationPhysicalMarketAllocationTotal(
                line.Tile, line.Owner, line.Commodity,
                line.DemandMicro,
                deliveredByOwner[(line.Tile, line.Owner, line.Commodity)])).ToArray();
        var attributed = totals
            .GroupBy(line => (line.Tile, line.Commodity))
            .ToDictionary(group => group.Key,
                group => group.Aggregate(0UL, (sum, line) =>
                    checked(sum + line.AllocatedGoodsMicro)));
        if (totals.Aggregate(BigInteger.Zero,
                (sum, line) => sum + line.AllocatedGoodsMicro) !=
                audit.TotalAllocatedGoodsMicro ||
            market.MarketDemand.Any(physical =>
                delivered[(physical.Tile, physical.Commodity)] !=
                attributed[(physical.Tile, physical.Commodity)]))
            throw new InvalidOperationException(
                "Market delivery totals lost or duplicated real produced goods.");

        return new FoundationPhysicalMarginalMarketDistributionPlan(
            candidates.ToArray(), totals, audit, market.SupplyLots.Count,
            market.DemandByCivilization.Count);
    }
}
