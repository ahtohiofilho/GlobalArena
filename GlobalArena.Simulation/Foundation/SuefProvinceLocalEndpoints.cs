using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Physical-side endpoint attribution, not yet accepted deliveries.
// Keep the two legs linked by the opaque receipt ordinal; do not invent
// a fine origin/destination matrix, physical paths, or hub observations.
internal sealed record SuefProvinceDispatch(int ReceiptOrdinal,FoundationPhysicalSupplyLot Lot,
    ulong GoodsMicro,ulong CargoMicro,BigInteger GrossScaled);
internal sealed record SuefProvinceReception(int ReceiptOrdinal,SuefProvincePoolMember Member,
    ulong GoodsMicro,ulong CargoMicro,BigInteger GrossScaled);
internal sealed record SuefProvinceEndpointPlan(ulong SourceCycle,
    IReadOnlyList<SuefProvinceDispatch> Dispatches,IReadOnlyList<SuefProvinceReception> Receptions);

internal static class SuefProvinceLocalEndpoints
{
    private const ulong Micro=1_000_000UL;
    private const uint Basis=10_000U;
    private static ulong Sum<T>(IEnumerable<T> rows,Func<T,ulong> quantity)
        =>rows.Aggregate(0UL,(s,r)=>checked(s+quantity(r)));

    // Allocate a final group total once using exact largest remainders.
    // Then stream the group quotas into its receipt budgets. At most
    // sites + positive receipts - 1 pieces per nonempty group, rather
    // than visiting every producer/consumer for every receipt.
    private static void Split<T>(T[] sites,Func<T,ulong> weight,
        (SuefProvinceMarketReceipt Receipt,int Ordinal)[] receipts,ulong quantum,
        Action<T,(SuefProvinceMarketReceipt Receipt,int Ordinal),ulong> emit,bool balanceReceipts)
    {
        ulong total=Sum(receipts,r=>r.Receipt.GoodsMicro);
        if(total==0UL)return;
        ulong weights=Sum(sites,weight);
        if(weights==0UL||quantum==0UL||total%quantum!=0UL)
            throw new InvalidOperationException("Invalid endpoint split.");
        ulong quanta=total/quantum;
        var amounts=new ulong[sites.Length];
        var remainders=new ulong[sites.Length];
        ulong assigned=0;
        for(int i=0;i<sites.Length;i++)
        {
            UInt128 product=(UInt128)quanta*weight(sites[i]);
            amounts[i]=(ulong)(product/weights);
            remainders[i]=(ulong)(product%weights);
            assigned=checked(assigned+amounts[i]);
        }
        ulong tail=quanta-assigned;
        if(tail>0UL)
            foreach(int i in Enumerable.Range(0,sites.Length).OrderByDescending(i=>remainders[i]).ThenBy(i=>i))
            {
                if(tail==0UL)break;
                amounts[i]=checked(amounts[i]+1UL);tail--;
            }
        if(tail!=0UL)throw new InvalidOperationException("Endpoint remainder not conserved.");
        if(balanceReceipts&&receipts.Length>1&&sites.Length>1)
        {
            // Each quote describes the mean collection/distribution
            // cost of the whole group. Streaming by tile ID can assign
            // an entire expensive site to a small, thin-margin receipt.
            // Apportion each receipt against the remaining exact group
            // quotas, with deterministic largest-remainder rounding.
            // Local site x receipt slices, never producer x buyer pairs.
            ulong available=quanta;
            var take=new ulong[sites.Length];
            foreach(var row in receipts)
            {
                if(row.Receipt.GoodsMicro%quantum!=0UL)
                    throw new InvalidOperationException("Invalid receipt quantum.");
                ulong need=row.Receipt.GoodsMicro/quantum;
                if(need>available||available==0)
                    throw new InvalidOperationException("Receipt exceeds remaining endpoint quota.");
                if(need==available)Array.Copy(amounts,take,amounts.Length);
                else
                {
                    ulong allocated=0;
                    for(int i=0;i<sites.Length;i++)
                    {
                        UInt128 product=(UInt128)need*amounts[i];
                        take[i]=(ulong)(product/available);
                        remainders[i]=(ulong)(product%available);
                        allocated=checked(allocated+take[i]);
                    }
                    ulong left=need-allocated;
                    if(left>0UL)
                        foreach(int i in Enumerable.Range(0,sites.Length)
                            .Where(i=>remainders[i]>0).OrderByDescending(i=>remainders[i]).ThenBy(i=>i))
                        {
                            if(left==0)break;
                            take[i]=checked(take[i]+1);left--;
                        }
                    if(left!=0)throw new InvalidOperationException("Receipt remainder not conserved.");
                }
                ulong emitted=0;
                for(int i=0;i<sites.Length;i++)
                {
                    if(take[i]>amounts[i])throw new InvalidOperationException("Endpoint quota exceeded.");
                    if(take[i]==0)continue;
                    emit(sites[i],row,checked(take[i]*quantum));
                    amounts[i]-=take[i];emitted=checked(emitted+take[i]);
                }
                if(emitted!=need)throw new InvalidOperationException("Receipt quota not conserved.");
                available-=need;
            }
            if(available!=0||amounts.Any(x=>x!=0))
                throw new InvalidOperationException("Unassigned balanced endpoint quota.");
            return;
        }
        int at=0;
        foreach(var receipt in receipts)
        {
            if(receipt.Receipt.GoodsMicro%quantum!=0UL)throw new InvalidOperationException("Invalid receipt quantum.");
            ulong remaining=receipt.Receipt.GoodsMicro/quantum;
            while(remaining>0UL)
            {
                while(at<amounts.Length&&amounts[at]==0UL)at++;
                if(at==amounts.Length)throw new InvalidOperationException("Missing local endpoint.");
                ulong take=Math.Min(remaining,amounts[at]);
                emit(sites[at],receipt,checked(take*quantum));
                amounts[at]-=take;remaining-=take;
            }
        }
        if(amounts.Any(n=>n!=0UL))throw new InvalidOperationException("Unassigned endpoint quota.");
    }

    internal static SuefProvinceEndpointPlan Prepare(SuefProvinceLocalEconomy local,
        SuefProvinceSharedDemand shared,FoundationPhysicalCommodityMarketInputs physical,
        SuefProvinceMarketPlan plan,FoundationCommodityCargoConversionPolicy cargo,bool balanceReceipts=false)
    {
        if(plan.SourceCycle!=local.Gross.SourceCycle||plan.SourceCycle!=shared.SourceCycle)
            throw new ArgumentException("Endpoint inputs must refer to the same opening.");
        var sources=physical.SupplyLots.Where(l=>l.CapacityMicroPerTurn>0UL)
            .GroupBy(l=>new SuefProvinceSupplyKey(local.DomainOf(l.Owner,l.Tile),l.Commodity))
            .ToDictionary(g=>g.Key,g=>g.OrderBy(l=>l.Tile.FineStrategicCellId.Value).ThenBy(l=>l.Occupation).ToArray());
        var balances=plan.Supply.ToDictionary(s=>s.Source);
        var prices=plan.Prices.ToDictionary(p=>p.Pool);
        var members=shared.Members.GroupBy(m=>m.Pool).ToDictionary(g=>g.Key,
            g=>g.OrderBy(m=>m.Tile.FineStrategicCellId.Value).ThenBy(m=>m.Buyer.Value).ToArray());
        if(sources.Count!=balances.Count||sources.Any(p=>!balances.TryGetValue(p.Key,out var b)||
            b.ProducedMicro!=Sum(p.Value,l=>l.CapacityMicroPerTurn)||b.SoldMicro>b.ProducedMicro)||
            shared.Pools.Count!=prices.Count||shared.Pools.Any(p=>!prices.TryGetValue(p.Key,out var price)||
                price.DemandMicro!=p.DemandMicro||!members.TryGetValue(p.Key,out var m)||
                Sum(m,x=>x.DemandMicro)!=p.DemandMicro||
                (price.ReceivedMicro==0UL)!=(price.PriceMicro is null)))
            throw new ArgumentException("Endpoint quantities do not reconcile with physical opening.");
        var physicalDemand=physical.DemandByCivilization.Where(d=>d.DemandMicro>0UL)
            .ToDictionary(d=>(d.Owner,d.Tile,d.Commodity),d=>d.DemandMicro);
        var memberDemand=shared.Members.ToDictionary(m=>(m.Buyer,m.Tile,m.Pool.Commodity),m=>m.DemandMicro);
        if(physicalDemand.Count!=memberDemand.Count||physicalDemand.Any(p=>memberDemand.GetValueOrDefault(p.Key)!=p.Value))
            throw new ArgumentException("Pool membership does not match physical demand.");
        var admissions=local.Domains.SelectMany(d=>shared.SitesFor(d.Key)
            .Select(s=>(s.Pool,d.Key.Owner))).ToHashSet();
        var indexed=plan.Receipts.Select((r,i)=>(Receipt:r,Ordinal:checked(i+1))).ToArray();
        foreach(var row in indexed)
        {
            var r=row.Receipt;
            if(!balances.ContainsKey(r.Source)||!prices.TryGetValue(r.Target,out var price)||
                !admissions.Contains((r.Target,r.Source.Domain.Owner))||r.Source.Commodity!=r.Target.Commodity||
                r.GoodsMicro==0UL||price.PriceMicro!=r.PriceMicro||
                cargo.CargoMicro(r.Source.Commodity,r.GoodsMicro)!=r.CargoMicro||
                r.GrossScaled!=new BigInteger(r.GoodsMicro)*r.PriceMicro*Basis)
                throw new ArgumentException("Invalid aggregate receipt for local attribution.");
        }
        var bySource=indexed.ToLookup(r=>r.Receipt.Source);var byPool=indexed.ToLookup(r=>r.Receipt.Target);
        if(balances.Any(p=>Sum(bySource[p.Key],r=>r.Receipt.GoodsMicro)!=p.Value.SoldMicro)||
            prices.Any(p=>Sum(byPool[p.Key],r=>r.Receipt.GoodsMicro)!=p.Value.ReceivedMicro))
            throw new ArgumentException("Receipt totals do not reconcile.");
        var dispatches=new List<SuefProvinceDispatch>();var receptions=new List<SuefProvinceReception>();
        ulong Quantum(CommodityId item)=>Micro/FoundationPhysicalMarginalMarketDistributor.Gcd(Micro,cargo.CargoMicro(item,Micro));
        foreach(var b in plan.Supply)
        {
            ulong quantum=Quantum(b.Source.Commodity);
            var lots=sources[b.Source];
            if(lots.Any(l=>l.CapacityMicroPerTurn%quantum!=0UL))
                throw new ArgumentException("Physical lot cannot be represented in cargo quanta.");
            Split(lots,l=>l.CapacityMicroPerTurn,bySource[b.Source].ToArray(),quantum,(lot,row,goods)=>
                dispatches.Add(new(row.Ordinal,lot,goods,cargo.CargoMicro(lot.Commodity,goods),
                    new BigInteger(goods)*row.Receipt.PriceMicro*Basis)),balanceReceipts);
        }
        foreach(var p in plan.Prices)
        {
            Split(members[p.Pool],m=>m.DemandMicro,byPool[p.Pool].ToArray(),Quantum(p.Pool.Commodity),(member,row,goods)=>
                receptions.Add(new(row.Ordinal,member,goods,cargo.CargoMicro(p.Pool.Commodity,goods),
                    new BigInteger(goods)*row.Receipt.PriceMicro*Basis)),balanceReceipts);
        }
        var sent=dispatches.ToLookup(d=>d.ReceiptOrdinal);var received=receptions.ToLookup(d=>d.ReceiptOrdinal);
        foreach(var row in indexed)
        {
            var r=row.Receipt;var a=sent[row.Ordinal];var b=received[row.Ordinal];
            if(Sum(a,x=>x.GoodsMicro)!=r.GoodsMicro||Sum(b,x=>x.GoodsMicro)!=r.GoodsMicro||
                Sum(a,x=>x.CargoMicro)!=r.CargoMicro||Sum(b,x=>x.CargoMicro)!=r.CargoMicro||
                a.Aggregate(BigInteger.Zero,(s,x)=>s+x.GrossScaled)!=r.GrossScaled||
                b.Aggregate(BigInteger.Zero,(s,x)=>s+x.GrossScaled)!=r.GrossScaled)
                throw new InvalidOperationException("Local endpoint receipt not conserved.");
        }
        return new(plan.SourceCycle,dispatches.AsReadOnly(),receptions.AsReadOnly());
    }
}
