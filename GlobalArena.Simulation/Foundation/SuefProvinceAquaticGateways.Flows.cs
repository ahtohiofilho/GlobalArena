using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvinceWaterUse(ulong Ordinal,SuefProvinceAquaticGatewayKey From,
    SuefProvinceAquaticGatewayKey To,CommodityId Commodity,ulong CargoMicro,BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro);
internal sealed record SuefProvinceWaterAudit(IReadOnlyDictionary<ulong,FoundationMixedDeliveryReceipt> Voyages,
    IReadOnlyList<FoundationMixedRouteAuditResult> Sellers,IReadOnlyList<FoundationLogisticsResourceLoad> Resources);

internal sealed partial class SuefProvinceAquaticGateways
{
    // Replay only used services, once per seller batch, with the native
    // chronological auditor. Do not search again or linearize autonomy.
    internal SuefProvinceWaterAudit AuditUses(IEnumerable<SuefProvinceAquaticBatch> batches,
        IEnumerable<SuefProvinceWaterUse> uses,string cargoUnitCode)
    {
        var book=new Dictionary<(SuefProvinceAquaticGatewayKey From,SuefProvinceAquaticGatewayKey To),
            (SuefProvinceAquaticQuote Quote,FoundationExactAutonomySearchResult Witness)>();
        foreach(var batch in batches)
        {
            if(!ReferenceEquals(batch.Opening,this))throw new ArgumentException("Foreign aquatic witness opening.");
            foreach(var q in batch.Quotes)
                book.Add((q.From,q.To),(q,batch.Witness(q.To)));
        }
        var rows=uses.ToArray();
        if(string.IsNullOrWhiteSpace(cargoUnitCode)||rows.Select(r=>r.Ordinal).Distinct().Count()!=rows.Length||
            rows.Any(r=>r.Ordinal==0||r.CargoMicro==0||!r.Commodity.IsValid))
            throw new ArgumentException("Invalid aquatic use.");
        var audited=new List<FoundationMixedRouteAuditResult>();
        var loads=new Dictionary<FoundationLogisticsResourceKey,ulong>();
        foreach(var group in rows.GroupBy(r=>r.From.Domain.Owner).OrderBy(g=>g.Key.Value))
        {
            var opening=_openings[group.Key];
            var inputs=group.Select(r=>
            {
                if(!book.TryGetValue((r.From,r.To),out var entry)||
                    r.PhysicalHalfMicro!=entry.Quote.PhysicalHalfMicro||r.TariffHalfMicro!=entry.Quote.TariffHalfMicro)
                    throw new ArgumentException("Unqualified aquatic service.");
                return new FoundationExactAutonomyDeliveryEvidence(r.Ordinal,r.Commodity,r.CargoMicro,cargoUnitCode,
                    FoundationMixedLocation.Ground(TileOf(r.From).FineStrategicCellId),
                    FoundationMixedLocation.Ground(TileOf(r.To).FineStrategicCellId),entry.Witness);
            }).ToArray();
            var audit=FoundationMixedRouteAuditor.AuditSuefExact(opening,cargoUnitCode,inputs);
            audited.Add(audit);
            foreach(var load in opening.Scope.ReadAuditedAquaticLoads(audit))
                loads[load.Resource]=checked(loads.GetValueOrDefault(load.Resource)+load.CargoMicro);
        }
        var receipts=audited.SelectMany(a=>a.Deliveries).ToDictionary(d=>d.DeliveryOrdinal);
        foreach(var row in rows)
        {
            var receipt=receipts[row.Ordinal];
            if(receipt.PhysicalFreightScaled!=row.PhysicalHalfMicro*row.CargoMicro*5000||
                receipt.ExternalTollsScaled!=row.TariffHalfMicro*row.CargoMicro*5000||
                receipt.Steps.Any(s=>s.Kind==FoundationMixedFreightLinkKind.Ground))
                throw new InvalidOperationException("Aquatic replay does not reconcile.");
        }
        return new(new System.Collections.ObjectModel.ReadOnlyDictionary<ulong,FoundationMixedDeliveryReceipt>(receipts),
            audited.AsReadOnly(),Array.AsReadOnly(loads.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary)
                .ThenBy(p=>p.Key.Secondary).Select(p=>new FoundationLogisticsResourceLoad(p.Key,p.Value)).ToArray()));
    }
}
