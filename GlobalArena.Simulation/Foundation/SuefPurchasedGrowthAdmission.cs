using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefGrowthPurchaseOrder(CivilizationId Owner,ulong Quantity);
internal sealed record SuefGrowthParent(PhysicalWorkerId Worker,PhysicalTacticalTileId Node);
internal sealed record SuefGrowthPurchaseReservation(CivilizationId Owner,ulong PreviousPurchases,
    BigInteger MoneyMicro,IReadOnlyList<SuefGrowthParent> Parents);
internal sealed record SuefGrowthPurchasePlan(IReadOnlyList<SuefGrowthPurchaseReservation> Reservations,
    FoundationPurchasedDemographyRuntimeState NextLedger);

/// <summary>Detached admission against a real private physical calendar.
/// The supplied historical ledger is a planning input until the canonical
/// purchase/birth publication boundary is implemented. No debit, birth or
/// authority to install NextLedger independently. No waiting counters.
/// </summary>
internal static class SuefPurchasedGrowthAdmission
{
    internal static SuefGrowthPurchasePlan Plan(SuefPhysicalCalendar calendar,
        SuefPreparedWorldGeography geography,FoundationPurchasedDemographyRuntimeState ledger,
        IEnumerable<SuefGrowthPurchaseOrder> orders)
    {
        ArgumentNullException.ThrowIfNull(geography);
        return PlanCore(calendar,RuntimeWorldBinding.FromSuef(geography),geography.Surface.SurfaceAt,ledger,orders);
    }

    internal static SuefGrowthPurchasePlan PlanRecomposed(SuefPhysicalCalendar calendar,
        SuefPreparedFaultWorld world,FoundationPurchasedDemographyRuntimeState ledger,
        IEnumerable<SuefGrowthPurchaseOrder> orders)
    {
        ArgumentNullException.ThrowIfNull(world);
        return PlanCore(calendar,RuntimeWorldBinding.FromRecomposedSuef(world),world.SurfaceAt,ledger,orders);
    }

    // Only the detached finalist review may request a representative.
    // Reuse all admission checks and price, but do not draw a lottery.
    internal static SuefGrowthPurchasePlan PlanHypotheticalRecomposed(SuefPhysicalCalendar calendar,
        SuefPreparedFaultWorld world,FoundationPurchasedDemographyRuntimeState ledger,
        SuefGrowthPurchaseOrder order,PhysicalWorkerId representative)
        =>PlanCore(calendar,RuntimeWorldBinding.FromRecomposedSuef(world),world.SurfaceAt,ledger,
            new[]{order},representative);

    private static SuefGrowthPurchasePlan PlanCore(SuefPhysicalCalendar calendar,RuntimeWorldBinding binding,
        Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,FoundationPurchasedDemographyRuntimeState ledger,
        IEnumerable<SuefGrowthPurchaseOrder> orders,PhysicalWorkerId? representative=null)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(orders);
        var opening=calendar.Beginning; var ending=calendar.Ending;
        var roster=opening.Civilizations.Civilizations.ToHashSet();
        if(!ledger.IsInitialized || opening.WorldBinding!=binding || ending.WorldBinding!=binding ||
            opening.SuefExploration is null || ending.SuefExploration is null ||
            opening.Revision!=ending.Revision ||
            !ledger.Accounts.Select(a=>a.Civilization).ToHashSet().SetEquals(roster) ||
            opening.Workers.Workers.Any(w=>w.BirthWaitTurns.HasValue || w.UniformCityDemography) ||
            ending.Workers.Workers.Any(w=>w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Purchased growth requires a matching unweighted SUEF census and history.");
        var before=opening.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        if(ending.Workers.Workers.Count!=before.Count ||
            ending.Workers.Workers.Any(w=>!before.TryGetValue(w.Id,out var owner)||owner!=w.Owner) ||
            opening.SuefExploration.Observations.GroupBy(w=>w.AcquisitionOwner)
                .Any(g=>(ulong)g.Count()>ledger.Get(g.Key).HistoricalAcquisitions))
            throw new InvalidOperationException("Population must reconcile with opening and lifetime acquisitions.");
        var requests=orders.ToArray();
        if(requests.Any(o=>o is null || !roster.Contains(o.Owner) || o.Quantity==0UL))
            throw new ArgumentException("Purchases require positive quantities and real civilization owners.");
        if(representative.HasValue&&(requests.Length!=1||requests[0].Quantity!=1UL))
            throw new ArgumentException("Hypothetical admission requires one purchase.");
        if(requests.Length==0) return new(Array.Empty<SuefGrowthPurchaseReservation>(),ledger);
        if(!opening.Treasury.HasClosedEconomicCycle || !ending.Treasury.HasClosedEconomicCycle ||
            opening.Treasury.LastSettledEconomicCycleOrdinal!=ending.Treasury.LastSettledEconomicCycleOrdinal)
            throw new InvalidOperationException("Purchases require earned pre-sale cash, not future income.");
        var pricing=new SuefPurchasedGrowthPricePolicy(ledger.InitialMoneyMicro);
        var reservations=new List<SuefGrowthPurchaseReservation>();
        var next=ledger;
        foreach(var group in requests.GroupBy(o=>o.Owner).OrderBy(g=>g.Key.Value))
        {
            var owner=group.Key;
            ulong quantity=group.Aggregate(0UL,(sum,o)=>checked(sum+o.Quantity));
            var account=ledger.Get(owner);
            var budget=BigInteger.Max(BigInteger.Zero,BigInteger.Min(opening.Treasury.Get(owner).CashScaled,
                ending.Treasury.Get(owner).CashScaled))/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
            var price=pricing.QuoteBatchWithinBudget(account,quantity,budget)
                ?? throw new InvalidOperationException("Insufficient pre-sale cash for the entire purchase batch.");
            var pool=EligibleParentsCore(ending,surfaceAt,owner);
            if(pool.Length==0) throw new InvalidOperationException("No eligible existing worker on land.");
            next=next.RecordAcquisitions(owner,quantity);
            // Identical opening, owner and lifetime ordinal produce identical
            // draws, regardless of splitting the requested batch. Sampling
            // WITH replacement; only pre-birth existing workers in the pool.
            var parents=new SuefGrowthParent[checked((int)quantity)];
            string key="GA-SUEF-PURCHASE-PARENT-V1|"+calendar.Before;
            if(representative is { } id)
                parents[0]=pool.Single(p=>p.Worker==id);
            else
                for(int i=0;i<parents.Length;i++)
                    parents[i]=pool[checked((int)Draw(key,owner,checked(account.PurchasedWorkers+(ulong)i),(ulong)pool.Length))];
            reservations.Add(new(owner,account.PurchasedWorkers,price,Array.AsReadOnly(parents)));
        }
        return new(Array.AsReadOnly(reservations.ToArray()),next);
    }

    // Shared eligibility for settlement and owner-only planning. The
    // latter exposes a count, never the identities or the lottery outcome.
    internal static SuefGrowthParent[] EligibleParents(WorldState ending,
        SuefPreparedWorldGeography geography,CivilizationId owner)
    {
        return EligibleParentsCore(ending,geography.Surface.SurfaceAt,owner);
    }

    internal static SuefGrowthParent[] EligibleParentsRecomposed(WorldState ending,
        SuefPreparedFaultWorld world,CivilizationId owner)
    {
        if(ending.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world))
            throw new ArgumentException("Foreign recomposed growth census.");
        return EligibleParentsCore(ending,world.SurfaceAt,owner);
    }

    private static SuefGrowthParent[] EligibleParentsCore(WorldState ending,
        Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,CivilizationId owner)
    {
        var pending=ending.EdgeTravels.Pending.Select(p=>p.Worker).ToHashSet();
        return ending.Workers.Workers.Where(w=>w.Owner==owner && w.TacticalTileId.HasValue &&
            w.Activity!=PhysicalWorkerActivity.Traveling && !pending.Contains(w.Id) &&
            surfaceAt(w.TacticalTileId.Value.FineStrategicCellId)==FoundationFineSurfaceKind.Land)
            .OrderBy(w=>w.Id.Value).Select(w=>new SuefGrowthParent(w.Id,w.TacticalTileId!.Value)).ToArray();
    }

    private static ulong Draw(string key,CivilizationId owner,ulong purchaseOrdinal,ulong bound)
    {
        byte[] prefix=Encoding.UTF8.GetBytes(key);
        byte[] bytes=new byte[checked(prefix.Length+24)];
        prefix.CopyTo(bytes,0);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(prefix.Length,8),owner.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(prefix.Length+8,8),purchaseOrdinal);
        ulong threshold=unchecked(0UL-bound)%bound;
        for(ulong retry=0UL;;retry=checked(retry+1UL))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(prefix.Length+16,8),retry);
            ulong sample=BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(bytes).AsSpan(0,8));
            if(sample>=threshold) return sample%bound;
        }
    }
}
