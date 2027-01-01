using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvinceProducerCredit(SuefProvinceDispatch Dispatch,
    BigInteger TaxScaled,BigInteger NetScaled)
{
    internal SuefProvinceCollectionCharge? CollectionCharge {get;init;}
    internal BigInteger? SharedCostScaled {get;init;}
}
internal sealed record SuefProvinceTreasuryCredit(CivilizationId Owner,BigInteger ProducerNetScaled,
    BigInteger TaxScaled,BigInteger TollIncomeScaled)
{
    internal BigInteger TotalScaled=>ProducerNetScaled+TaxScaled+TollIncomeScaled;
}

// Qualified detached accounting, not authority to modify WorldState.
// Keep local receipts and history out of the coarse market itself.
internal sealed record SuefProvinceFinancialClose(ulong Cycle,IReadOnlyList<SuefProvinceProducerCredit> Producers,
    IReadOnlyList<SuefProvinceTreasuryCredit> Treasuries,SuefProvinceConsumptionHistory Consumption,
    BigInteger GrossScaled,BigInteger FreightScaled,BigInteger TollScaled,BigInteger TaxScaled,BigInteger NetScaled);

internal static class SuefProvinceFinancialSettlement
{
    private const uint Basis=10_000U;

    // Use only the already reconstructed physical costs, never the
    // planning freight estimate. A blocked candidate does not generate
    // consumption history, fictitious stock, or treasury credits.
    internal static SuefProvinceFinancialClose Close(SuefProvinceMarketPlan market,
        SuefProvinceEndpointPlan endpoints,SuefProvinceGroundFlowAudit flow,
        IReadOnlyDictionary<CivilizationId,uint> taxes,bool allowUnsoldOutput=false)
    {
        if(market.SourceCycle==0UL||market.SourceCycle!=endpoints.SourceCycle||market.SourceCycle!=flow.SourceCycle||
            taxes.Any(p=>!p.Key.IsValid||p.Value>Basis))
            throw new ArgumentException("Invalid financial close opening.");
        // Historical publication remains strict. The detached progressive
        // candidate may settle actual sales only; unallocated output is
        // a turn-local disposition, never carried stock or a free buyer.
        if(!allowUnsoldOutput&&market.Supply.Any(s=>s.ProducedMicro!=s.SoldMicro))
            throw new InvalidOperationException("Provincial close blocked: unsold output.");
        if(allowUnsoldOutput)SuefProvinceOutputConservation.Require(market);
        var audits=flow.Receipts.ToDictionary(r=>r.ReceiptOrdinal);
        if(audits.Count!=market.Receipts.Count||endpoints.Dispatches.Any(d=>d.ReceiptOrdinal<=0||d.ReceiptOrdinal>market.Receipts.Count)||
            endpoints.Receptions.Any(d=>d.ReceiptOrdinal<=0||d.ReceiptOrdinal>market.Receipts.Count))
            throw new ArgumentException("Incomplete receipt accounting.");
        var sent=endpoints.Dispatches.ToLookup(d=>d.ReceiptOrdinal);
        var received=endpoints.Receptions.ToLookup(d=>d.ReceiptOrdinal);
        var charges=flow.CollectionCharges?.ToDictionary(x=>x.Dispatch);
        if(charges is not null&&(charges.Count!=endpoints.Dispatches.Count||
            charges.Values.Any(x=>x.FreightScaled.Sign<0||x.TollScaled.Sign<0)||
            endpoints.Dispatches.Any(d=>!charges.ContainsKey(d))))
            throw new ArgumentException("Incomplete individual collection accounting.");
        var producers=new List<SuefProvinceProducerCredit>();
        var treasuries=new Dictionary<CivilizationId,(BigInteger Net,BigInteger Tax,BigInteger Toll)>();
        void Credit(CivilizationId owner,BigInteger net,BigInteger tax,BigInteger toll)
        {
            if(!taxes.ContainsKey(owner))throw new ArgumentException("Unknown treasury owner.");
            var old=treasuries.GetValueOrDefault(owner);
            treasuries[owner]=(old.Net+net,old.Tax+tax,old.Toll+toll);
        }
        BigInteger gross=0,freight=0,tolls=0,taxTotal=0,netTotal=0;
        ulong goodsTotal=0;
        for(int i=0;i<market.Receipts.Count;i++)
        {
            int ordinal=i+1;var r=market.Receipts[i];var a=audits[ordinal];
            var seller=r.Source.Domain.Owner;
            if(!taxes.TryGetValue(seller,out uint rate)||r.GoodsMicro==0||r.CargoMicro==0||
                r.GrossScaled!=new BigInteger(r.GoodsMicro)*r.PriceMicro*Basis||
                r.TaxScaled!=new BigInteger(r.GoodsMicro)*r.PriceMicro*rate||
                a.FreightScaled.Sign<0||a.TollScaled.Sign<0||
                a.NetScaled!=r.GrossScaled-r.TaxScaled-a.FreightScaled-a.TollScaled)
                throw new ArgumentException("Invalid reconstructed monetary receipt.");
            if(a.NetScaled.Sign<0)
                throw new InvalidOperationException("Provincial close blocked: negative reconstructed seller return.");
            BigInteger sharedCost=a.FreightScaled+a.TollScaled;
            if(charges is not null)
            {
                BigInteger collectionFreight=0,collectionToll=0;
                foreach(var d in sent[ordinal])
                {
                    var charge=charges[d];
                    collectionFreight+=charge.FreightScaled;collectionToll+=charge.TollScaled;
                }
                if(collectionFreight>a.FreightScaled||collectionToll>a.TollScaled)
                    throw new ArgumentException("Individual collection exceeds actual receipt cost.");
                sharedCost-=collectionFreight+collectionToll;
            }
            ulong cumulative=0,sentCargo=0,receivedGoods=0,receivedCargo=0;
            BigInteger creditedShared=0;
            BigInteger creditedNet=0,creditedGross=0,creditedTax=0,receivedGross=0;
            foreach(var d in sent[ordinal])
            {
                if(d.Lot.Owner!=seller||d.Lot.Commodity!=r.Source.Commodity||d.GoodsMicro==0||d.CargoMicro==0||
                    d.GrossScaled!=new BigInteger(d.GoodsMicro)*r.PriceMicro*Basis)
                    throw new ArgumentException("Invalid dispatch accounting.");
                cumulative=checked(cumulative+d.GoodsMicro);sentCargo=checked(sentCargo+d.CargoMicro);
                // Split the reconstructed net proportionally by delivered
                // quantity. Cumulative integer division conserves every
                // scaled unit without a second per-lot route computation.
                var tax=new BigInteger(d.GoodsMicro)*r.PriceMicro*rate;
                BigInteger net;
                if(charges is null)
                {
                    // Historical detached control.
                    var next=a.NetScaled*cumulative/r.GoodsMicro;
                    net=next-creditedNet;
                    if(net.Sign<0||net+tax>d.GrossScaled)
                        throw new InvalidOperationException("Invalid proportional producer credit.");
                    producers.Add(new(d,tax,net));
                }
                else
                {
                    var charge=charges[d];
                    var nextShared=sharedCost*cumulative/r.GoodsMicro;
                    var share=nextShared-creditedShared;creditedShared=nextShared;
                    net=d.GrossScaled-tax-charge.FreightScaled-charge.TollScaled-share;
                    // Keep the native nonnegative sale contract. A coarse
                    // viable receipt need not be viable for every producer.
                    // Do not hide that failure in another producer's credit.
                    if(net.Sign<0)
                        throw new InvalidOperationException("Provincial close blocked: negative individual producer return.");
                    producers.Add(new(d,tax,net){CollectionCharge=charge,SharedCostScaled=share});
                }
                creditedNet+=net;creditedGross+=d.GrossScaled;creditedTax+=tax;
            }
            foreach(var d in received[ordinal])
            {
                if(d.Member.Pool!=r.Target||!taxes.ContainsKey(d.Member.Buyer)||d.GoodsMicro==0||d.CargoMicro==0||
                    d.GrossScaled!=new BigInteger(d.GoodsMicro)*r.PriceMicro*Basis)
                    throw new ArgumentException("Invalid reception accounting.");
                receivedGoods=checked(receivedGoods+d.GoodsMicro);receivedCargo=checked(receivedCargo+d.CargoMicro);
                receivedGross+=d.GrossScaled;
            }
            if(cumulative!=r.GoodsMicro||receivedGoods!=r.GoodsMicro||sentCargo!=r.CargoMicro||receivedCargo!=r.CargoMicro||
                charges is not null&&creditedShared!=sharedCost||
                creditedNet!=a.NetScaled||creditedTax!=r.TaxScaled||creditedGross!=r.GrossScaled||receivedGross!=r.GrossScaled)
                throw new InvalidOperationException("Financial endpoint reconciliation failed.");
            Credit(seller,a.NetScaled,r.TaxScaled,BigInteger.Zero);
            goodsTotal=checked(goodsTotal+r.GoodsMicro);
            gross+=r.GrossScaled;freight+=a.FreightScaled;tolls+=a.TollScaled;taxTotal+=r.TaxScaled;netTotal+=a.NetScaled;
        }
        BigInteger assignedTolls=0;
        foreach(var t in flow.OwnerTolls)
        {
            if(t.IncomeScaled.Sign<=0)throw new ArgumentException("Invalid toll credit.");
            Credit(t.Owner,BigInteger.Zero,BigInteger.Zero,t.IncomeScaled);assignedTolls+=t.IncomeScaled;
        }
        if(assignedTolls!=tolls)
            throw new InvalidOperationException("Provincial close blocked: toll beneficiaries do not reconcile.");
        var credits=treasuries.OrderBy(p=>p.Key.Value).Select(p=>new SuefProvinceTreasuryCredit(p.Key,p.Value.Net,p.Value.Tax,p.Value.Toll)).ToArray();
        if(market.Supply.Aggregate(0UL,(sum,s)=>checked(sum+s.SoldMicro))!=goodsTotal||
            market.Prices.Aggregate(0UL,(sum,p)=>checked(sum+p.ReceivedMicro))!=goodsTotal||
            gross!=freight+credits.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.TotalScaled)||
            gross!=freight+tolls+taxTotal+netTotal)
            throw new InvalidOperationException("Provincial close totals do not reconcile.");
        var history=SuefProvinceConsumptionHistory.FromSettled(market.SourceCycle,
            endpoints.Receptions.Select(r=>new SuefProvinceConsumedValue(r.Member.Buyer,r.Member.Tile,r.GrossScaled)));
        return new(market.SourceCycle,producers.AsReadOnly(),Array.AsReadOnly(credits),history,
            gross,freight,tolls,taxTotal,netTotal);
    }
}
