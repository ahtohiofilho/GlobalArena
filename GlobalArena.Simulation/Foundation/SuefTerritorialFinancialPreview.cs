using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialFinancialObservation(CommodityId Item,ulong ProducedMicro,
    ulong LocalSoldMicro,ulong OutsideReceivedMicro,ulong? BuyerPriceMicro,
    BigInteger OutsideGrossScaled,BigInteger FreightScaled,BigInteger TollsScaled);
internal sealed record SuefTerritorialFinancialGood(CommodityId Item,ulong ProducedMicro,
    ulong LocalSoldMicro,ulong OutsideSoldMicro,ulong ReceivedMicro,ulong DemandMicro,
    BigInteger? GrossScaled,BigInteger FreightScaled,BigInteger TollsScaled,BigInteger? MaintenanceScaled,
    bool UnobservedLocalRetention)
{
    internal BigInteger? OperatingContributionScaled=>GrossScaled-FreightScaled-TollsScaled-MaintenanceScaled;
}
internal sealed record SuefTerritorialFinancialCase(IReadOnlyList<SuefTerritorialFinancialGood> Goods)
{
    internal BigInteger? OperatingContributionScaled=>Goods.Any(g=>!g.OperatingContributionScaled.HasValue)?null:
        Goods.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.OperatingContributionScaled!.Value);
}
internal sealed record SuefTerritorialFinancialOption(CommodityId? Item,SuefTerritorialFinancialCase Continuity,
    SuefTerritorialFinancialCase Stress);
internal sealed record SuefTerritorialFinancialReading(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialFinancialObservation> Observations,
    IReadOnlyList<SuefTerritorialFinancialOption> Options,int QuoteCount,
    SuefTerritorialAccessReading Access);

// Frozen observed prices and routing shares, conditional inbound stress.
// No future price clearing, outbound disruption forecast, toll income,
// automatic ranking or second market solve. Unknown price is not zero.
internal static class SuefTerritorialFinancialPreview
{
    internal static SuefTerritorialFinancialGood Project(SuefTerritorialFinancialObservation o,
        ulong demand,ulong produced,uint retention)
    {
        if(retention>10_000U || o.LocalSoldMicro>o.ProducedMicro ||
            o.OutsideGrossScaled.Sign<0 || o.FreightScaled.Sign<0 || o.TollsScaled.Sign<0 ||
            o.FreightScaled+o.TollsScaled>o.OutsideGrossScaled)
            throw new ArgumentException("Invalid settled financial scenario.");
        ulong local=o.ProducedMicro==0UL?produced:checked((ulong)((UInt128)produced*o.LocalSoldMicro/o.ProducedMicro));
        ulong outside=produced-local;
        ulong previousOutside=o.ProducedMicro-o.LocalSoldMicro;
        BigInteger Scale(BigInteger value)=>outside==0UL?BigInteger.Zero:
            previousOutside==0UL?throw new InvalidOperationException("Unobserved outbound share."):
            value*outside/previousOutside;
        ulong received=checked(local+(ulong)((UInt128)o.OutsideReceivedMicro*retention/10_000U));
        BigInteger? localGross=local==0UL?BigInteger.Zero:o.BuyerPriceMicro is { } p?
            (BigInteger)local*p*FoundationPhysicalEconomicAccountingProposal.BasisPoints:null;
        BigInteger? maintenance=received==0UL?BigInteger.Zero:o.BuyerPriceMicro.HasValue?
            FoundationRealizedMaintenance.Evaluate(demand,received,o.BuyerPriceMicro).BurdenScaled:null;
        return new(o.Item,produced,local,outside,received,demand,localGross+Scale(o.OutsideGrossScaled),
            Scale(o.FreightScaled),Scale(o.TollsScaled),maintenance,o.ProducedMicro==0UL&&produced>0UL);
    }

    internal static SuefTerritorialFinancialReading Compare(SuefConsecutiveEconomicSession session,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,uint stressRetention)
    {
        var access=SuefTerritorialAccessPreview.Compare(session,owner,node,worker,maxQuotes,stressRetention);
        var prior=session.LatestAccepted!;
        var connected=SuefConnectedEconomy.Read(session,owner)!;
        if(!connected.MaintenanceSettled || prior.Maintenance is null)
            throw new InvalidOperationException("Require realized settled maintenance evidence.");
        var outbound=prior.Witness.Lines.Where(l=>l.Seller==owner && l.SourceTile==node &&
            (l.Buyer!=owner || l.BuyerTile!=node)).ToLookup(l=>l.Commodity);
        var rows=connected.Rows.Where(r=>r.Node==node).ToDictionary(r=>r.Item);
        var buckets=prior.Maintenance.Buckets.Where(b=>b.Owner==owner && b.Node==node).ToDictionary(b=>b.Item);
        var observations=access.DemandReference.Select(d=>
        {
            var row=rows[d.Item];
            var bucket=buckets[d.Item];
            var sales=outbound[d.Item];
            BigInteger Sum(Func<FoundationPhysicalEconomicAccountingLine,BigInteger> read)=>
                sales.Aggregate(BigInteger.Zero,(sum,l)=>sum+read(l));
            if(row.ProducedMicro!=row.SameNodeSoldMicro+Sum(l=>l.GoodsMicro) ||
                row.SameNodeReceivedMicro!=row.SameNodeSoldMicro)
                throw new InvalidOperationException("Unreconciled local and outbound sales.");
            var o=new SuefTerritorialFinancialObservation(d.Item,checked((ulong)row.ProducedMicro),
                checked((ulong)row.SameNodeSoldMicro),checked((ulong)(row.DomesticIntertileReceivedMicro+row.ImportedMicro)),
                bucket.PriceMicro,Sum(l=>l.GrossScaled),Sum(l=>l.PhysicalFreightScaled),Sum(l=>l.ExternalTollsScaled));
            var check=Project(o,checked((ulong)row.DemandMicro),o.ProducedMicro,10_000U);
            if(check.ReceivedMicro!=(ulong)row.ReceivedMicro || check.MaintenanceScaled!=row.MaintenanceBurdenScaled ||
                check.OperatingContributionScaled!=row.OperatingContributionBeforeTollIncomeScaled)
                throw new InvalidOperationException("Frozen observation does not reconcile accepted local finance.");
            return o;
        }).ToArray();
        SuefTerritorialFinancialCase Evaluate(SuefTerritorialAccessCase candidate)
        {
            var supply=candidate.CurrentProduction.GroupBy(w=>w.Item).ToDictionary(g=>g.Key,
                g=>g.Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro)));
            var goods=observations.Select(o=>Project(o,access.DemandReference.Single(d=>d.Item==o.Item).DemandMicro,
                supply.GetValueOrDefault(o.Item),candidate.ExternalRetentionBasisPoints)).ToArray();
            foreach(var food in candidate.Food)
                if(goods.Single(g=>g.Item==food.Item).ReceivedMicro!=food.ReceivedMicro)
                    throw new InvalidOperationException("Financial and nutrition scenarios disagree on food receipts.");
            return new(Array.AsReadOnly(goods));
        }
        var options=access.Options.Select(o=>new SuefTerritorialFinancialOption(o.Item,
            Evaluate(o.Continuity),Evaluate(o.Stress))).ToArray();
        return new(access.SourceCycle,Array.AsReadOnly(observations),Array.AsReadOnly(options),access.QuoteCount,access);
    }
}
