using GlobalArena.World;
using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Arrival-dependent ocean transit for explicitly admitted, resolved
// shoreline resources. No river-rate or submerged incision in this book.
internal sealed class SuefShorelineTransit
{
    internal sealed record Receipt(ulong DeliveryOrdinal,StrategicCellId Through,
        StrategicEdgeId River,StrategicCellId Other,bool TowardOcean,
        SuefInteriorWaterTransit.ShorelineReceipt Allocation);
    private readonly SuefInteriorWaterTransit _book;
    private readonly Dictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.ShorelineResource> _mouths;
    private readonly Dictionary<(ulong River,ulong Water,ulong Other),SuefMouthReceivingWater.Certificate?> _cache=new();
    private readonly Dictionary<FoundationLogisticsResourceKey,FoundationWideMoney> _surcharges;
    private readonly Dictionary<(ulong River,ulong Water,ulong Other),FoundationWideMoney> _prices=new();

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
    private static (ulong River,ulong Water,ulong Other)? Key(FoundationMixedLocation p,
        FoundationMixedLocation at,FoundationMixedLocation next)
        =>p.Kind==FoundationMixedLocationKind.RiverEdge&&next.Kind==FoundationMixedLocationKind.SeaTile?
            (p.Ordinal,at.Ordinal,next.Ordinal):
            p.Kind==FoundationMixedLocationKind.SeaTile&&next.Kind==FoundationMixedLocationKind.RiverEdge?
            (next.Ordinal,at.Ordinal,p.Ordinal):null;

    private SuefMouthReceivingWater.Certificate? Quote((ulong River,ulong Water,ulong Other) key)
    {
        if(_cache.TryGetValue(key,out var prior))return prior;
        var result=_mouths.TryGetValue((key.River,key.Water),out var mouth)?
            _book.QuoteShoreline(new(key.Water),new(key.Other),mouth.NaturalContacts,mouth.LimitingWidthPico):null;
        _cache.Add(key,result);return result;
    }
    internal bool Allows(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
    {
        if(!Mixed(previous,at,next))return _book.Allows(previous,at,next);
        // River-to-river across a water tile has no certified source-to-
        // source passage yet. Missing contacts are not assumed wet.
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
                if(Key(a.From,a.To,b.To) is not { } key||Quote(key) is null)
                    throw new InvalidOperationException("Audited route crosses an unresolved shoreline passage.");
                var mouth=_mouths[(key.River,key.Water)];
                bool toward=a.From.Kind==FoundationMixedLocationKind.RiverEdge;
                var allocation=_book.AllocateShoreline(new(key.Water),new(key.Other),mouth.NaturalContacts,
                    mouth.LimitingWidthPico,delivery.CargoMicro,toward)
                    ??throw new InvalidOperationException("Natural shoreline allocation unavailable.");
                result.Add(new(delivery.DeliveryOrdinal,new(key.Water),new(key.River),new(key.Other),toward,allocation));
            }
        return result.AsReadOnly();
    }
}
