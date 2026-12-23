using GlobalArena.World;
using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Arrival-dependent ocean transit for explicitly admitted, resolved
// shoreline resources. No river-rate or submerged incision in this book.
internal sealed class SuefShorelineTransit
{
    internal sealed record Receipt(ulong DeliveryOrdinal,StrategicCellId Through,
        StrategicEdgeId River,StrategicCellId Other,bool TowardOcean,
        SuefInteriorWaterTransit.ShorelineReceipt Allocation)
    {
        internal StrategicEdgeId? OtherRiver {get;init;}
        // TowardOcean means canonical source-to-destination for two mouths.
    }
    private readonly record struct PassageKey(ulong River,ulong Water,ulong Other,bool TwoMouths);
    private readonly SuefInteriorWaterTransit _book;
    private readonly Dictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.ShorelineResource> _mouths;
    private readonly Dictionary<PassageKey,SuefMouthReceivingWater.Certificate?> _cache=new();
    private readonly Dictionary<FoundationLogisticsResourceKey,FoundationWideMoney> _surcharges;
    private readonly Dictionary<PassageKey,FoundationWideMoney> _prices=new();

    internal SuefShorelineTransit(SuefInteriorWaterTransit book,
        IReadOnlyDictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.ShorelineResource> mouths,
        IEnumerable<FoundationLogisticsResourceQuote> quotes)
    {
        _book=book;_mouths=mouths.ToDictionary(p=>p.Key,p=>p.Value);
        _surcharges=quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam&&q.HasSurcharge)
            .ToDictionary(q=>q.Profile.Resource,q=>q.ForwardExact);
    }

    private static bool Mixed(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
        =>previous is { } p&&at.Kind==FoundationMixedLocationKind.SeaTile&&
            (p.Kind==FoundationMixedLocationKind.RiverEdge||next.Kind==FoundationMixedLocationKind.RiverEdge)&&
            p.Kind!=FoundationMixedLocationKind.GroundTile&&next.Kind!=FoundationMixedLocationKind.GroundTile;
    private static PassageKey? Key(FoundationMixedLocation p,
        FoundationMixedLocation at,FoundationMixedLocation next)
        =>p.Kind==FoundationMixedLocationKind.RiverEdge&&next.Kind==FoundationMixedLocationKind.SeaTile?
            new(p.Ordinal,at.Ordinal,next.Ordinal,false):
            p.Kind==FoundationMixedLocationKind.SeaTile&&next.Kind==FoundationMixedLocationKind.RiverEdge?
            new(next.Ordinal,at.Ordinal,p.Ordinal,false):
            p.Kind==FoundationMixedLocationKind.RiverEdge&&next.Kind==FoundationMixedLocationKind.RiverEdge&&p!=next?
            new(Math.Min(p.Ordinal,next.Ordinal),at.Ordinal,Math.Max(p.Ordinal,next.Ordinal),true):null;

    private SuefMouthReceivingWater.Certificate? Quote(PassageKey key)
    {
        if(_cache.TryGetValue(key,out var prior))return prior;
        SuefMouthReceivingWater.Certificate? result=null;
        if(_mouths.TryGetValue((key.River,key.Water),out var mouth))
        {
            if(!key.TwoMouths)
                result=_book.QuoteShoreline(new(key.Water),new(key.Other),mouth.NaturalContacts,mouth.LimitingWidthPico);
            else if(_mouths.TryGetValue((key.Other,key.Water),out var destination))
                result=_book.QuoteBetweenShorelines(new(key.Water),mouth.NaturalContacts,mouth.LimitingWidthPico,
                    destination.NaturalContacts,destination.LimitingWidthPico);
        }
        _cache.Add(key,result);return result;
    }
    internal bool Allows(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
    {
        if(!Mixed(previous,at,next))return _book.Allows(previous,at,next);
        // Distinct river mouths may communicate through the same
        // natural ocean network. Missing contacts are not assumed wet.
        return Key(previous!.Value,at,next) is { } key&&Quote(key) is not null;
    }
    internal FoundationWideMoney Price(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
    {
        if(!Mixed(previous,at,next))return default;
        if(Key(previous!.Value,at,next) is not { } key||Quote(key) is not { } transit)
            throw new InvalidOperationException("Unavailable natural shoreline transit.");
        if(_prices.TryGetValue(key,out var prior))return prior;
        BigInteger weighted=0;
        foreach(var channel in transit.Channels)
        {
            BigInteger sum=0;
            for(int j=1;j<channel.Faces.Count;j++)
                sum+=_surcharges.GetValueOrDefault(SuefInteriorWaterTransit.Resource(
                    SuefInteriorWaterTransit.SeamKey.Of(new(key.Water),channel.Faces[j-1],channel.Faces[j]))).Exact;
            weighted+=sum*channel.WidthQuanta;
        }
        var price=FoundationWideMoney.From((weighted+transit.WidthPico/2)/transit.WidthPico);
        _prices.Add(key,price);return price;
    }
    // Reconstruct from independently audited chronological traversals;
    // no seller-supplied channel or cargo distribution is accepted.
    internal IReadOnlyList<Receipt> ReadReceipts(IEnumerable<FoundationMixedDeliveryReceipt> deliveries)
    {
        var result=new List<Receipt>();
        foreach(var delivery in deliveries)
            for(int i=1;i<delivery.Steps.Count;i++)
            {
                var a=delivery.Steps[i-1];var b=delivery.Steps[i];
                if(a.To!=b.From)throw new InvalidOperationException("Discontinuous shoreline receipt.");
                if(a.Kind!=FoundationMixedFreightLinkKind.Aquatic||b.Kind!=FoundationMixedFreightLinkKind.Aquatic||
                    !Mixed(a.From,a.To,b.To))continue;
                if(Key(a.From,a.To,b.To) is not { } key||Quote(key) is not { } certificate)
                    throw new InvalidOperationException("Audited route crosses an unresolved shoreline passage.");
                bool toward=a.From.Kind==FoundationMixedLocationKind.RiverEdge&&a.From.Ordinal==key.River;
                var allocation=_book.AllocateShoreline(new(key.Water),certificate,delivery.CargoMicro,toward);
                result.Add(new(delivery.DeliveryOrdinal,new(key.Water),new(key.River),
                    key.TwoMouths?default:new StrategicCellId(key.Other),toward,allocation)
                    {OtherRiver=key.TwoMouths?new StrategicEdgeId(key.Other):null});
            }
        return result.AsReadOnly();
    }
}
