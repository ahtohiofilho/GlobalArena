using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// This physical witness is intentionally separate from the current
// nominal-tile route and border congestion ledger. It can be consumed
// by an arrival-context-aware route search without making the same
// seam a different capacity for every pair of incident contacts.
internal sealed class SuefInteriorWaterTransit
{
    internal readonly record struct SeamKey(StrategicCellId Cell,int FirstFace,int SecondFace)
    {
        internal static SeamKey Of(StrategicCellId cell,int a,int b)
            =>new(cell,Math.Min(a,b),Math.Max(a,b));
    }
    internal sealed record Passage(StrategicCellId From,StrategicCellId Through,StrategicCellId To,
        SuefGeometricWater.Transit Geometry);
    internal sealed record ChannelCargo(ulong CargoMicro,IReadOnlyList<int> Faces);
    internal sealed record Receipt(Passage Passage,ulong CargoMicro,IReadOnlyList<ChannelCargo> Channels);
    internal sealed record Load(SeamKey Resource,ulong CargoMicro,long WidthQuanta)
    {
        internal long WidthScale {get;init;}=1_000_000L;
        internal long WidthMicro=>WidthQuanta/(WidthScale/1_000_000L);
    }
    internal sealed record Congestion(SeamKey Resource,long WidthQuanta,ulong ReferenceCargoMicro,
        ulong ObservedCargoMicro,ulong NextSurchargeHalfMicro)
    {
        internal long WidthScale {get;init;}=1_000_000L;
        internal long WidthMicro=>WidthQuanta/(WidthScale/1_000_000L);
    }


    private readonly SuefGeometricWater.Reading _world;
    private readonly bool _effective;
    private readonly ulong? _cargoDensity;
    internal long WidthScale=>_effective?SuefGeometricWater.EffectiveScale:1_000_000L;
    private long Width(SuefGeometricWater.Section s)=>_effective?
        s.EffectiveWidthPico??throw new ArgumentException("Require calibrated effective section."):s.WidthMicro;
    private readonly Dictionary<(StrategicCellId,StrategicCellId),SuefGeometricWater.Border> _borders=new();
    private readonly Dictionary<SeamKey,long> _seams=new();

    internal SuefInteriorWaterTransit(SuefGeometricWater.Reading world,ulong? cargoDensity=null)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world=world;_cargoDensity=cargoDensity;_effective=cargoDensity.HasValue;
        if(cargoDensity.HasValue)_=SuefAquaticWidthCapacity.ForWidth(SuefGeometricCrossing.Scale,cargoDensity.Value);
        foreach(var b in world.Borders.Values.Where(b=>b.DirectPassage&&Width(b.Wet)>0))
        {
            _borders.Add((b.First,b.Second),b);
            _borders.Add((b.Second,b.First),b);
        }
        foreach(var tile in world.Tiles.Values.Where(t=>t.Open))
            foreach(var s in tile.Seams.Where(s=>Width(s.Cut)>0))
                _seams.Add(SeamKey.Of(tile.Cell,s.First,s.Second),Width(s.Cut));
    }

    // Lazy, bounded by actual adjacent pairs visited by known route
    // searches. Do not build a planet-wide table of max-flow paths.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<
        (StrategicCellId From,StrategicCellId Through,StrategicCellId To),bool> _connectivity=new();

    internal bool CanPass(StrategicCellId from,StrategicCellId through,StrategicCellId to)
    {
        if(from==to||from==through||to==through||!_world.Tiles.TryGetValue(through,out var tile)||
            !tile.Open||!_borders.TryGetValue((from,through),out var entry)||
            !_borders.TryGetValue((through,to),out var exit))return false;
        var key=from.Value<to.Value?(from,through,to):(to,through,from);
        return _connectivity.GetOrAdd(key,_=>
        {
            // Connectivity only: positive-width paths are sufficient.
            // Full max-flow decomposition is reserved for actual receipts.
            var reached=new bool[tile.Faces.Count];
            foreach(var face in tile.Faces)
                if(face.Edge==entry.Edge&&Width(face.Outer)>0&&Width(entry.Quarters[face.Quarter])>0)
                    reached[face.Index]=true;
            bool changed;
            do
            {
                changed=false;
                foreach(var seam in tile.Seams)
                {
                    if(Width(seam.Cut)<=0||reached[seam.First]==reached[seam.Second])continue;
                    reached[seam.First]=reached[seam.Second]=true;changed=true;
                }
            }while(changed);
            return tile.Faces.Any(face=>reached[face.Index]&&face.Edge==exit.Edge&&
                Width(face.Outer)>0&&Width(exit.Quarters[face.Quarter])>0);
        });
    }

    internal bool Allows(FoundationMixedLocation? previous,FoundationMixedLocation at,FoundationMixedLocation next)
        =>previous is not {Kind:FoundationMixedLocationKind.SeaTile} p||
            at.Kind!=FoundationMixedLocationKind.SeaTile||next.Kind!=FoundationMixedLocationKind.SeaTile||
            CanPass(new StrategicCellId(p.Ordinal),new StrategicCellId(at.Ordinal),new StrategicCellId(next.Ordinal));

    // Reconstruct from ordered, already price-audited delivery steps,
    // not the commodity-aggregated directed border load map.
    internal IReadOnlyList<Receipt> ReadReceipts(IEnumerable<FoundationMixedDeliveryReceipt> deliveries)
    {
        var receipts=new List<Receipt>();
        foreach(var delivery in deliveries)
            for(int i=1;i<delivery.Steps.Count;i++)
            {
                var a=delivery.Steps[i-1];var b=delivery.Steps[i];
                if(a.To!=b.From)throw new InvalidOperationException("Discontinuous interior receipt.");
                if(a.Kind!=FoundationMixedFreightLinkKind.Aquatic||b.Kind!=FoundationMixedFreightLinkKind.Aquatic||
                    a.From.Kind!=FoundationMixedLocationKind.SeaTile||a.To.Kind!=FoundationMixedLocationKind.SeaTile||
                    b.To.Kind!=FoundationMixedLocationKind.SeaTile)continue;
                var passage=Quote(new(a.From.Ordinal),new(a.To.Ordinal),new(b.To.Ordinal))
                    ??throw new InvalidOperationException("Audited route crosses an unavailable interior water passage.");
                receipts.Add(Allocate(passage,delivery.CargoMicro));
            }
        return receipts.AsReadOnly();
    }

    // Only actual positive adjacent water contacts; no inland teleport,
    // point contact, same-border U-turn or hidden terrain permission.
    internal Passage? Quote(StrategicCellId from,StrategicCellId through,StrategicCellId to)
    {
        if(from==to||from==through||to==through||!_world.Tiles.TryGetValue(through,out var tile)||
            !tile.Open||!_borders.TryGetValue((from,through),out var entry)||
            !_borders.TryGetValue((through,to),out var exit))return null;
        var transit=_effective?tile.PreciseEffectiveCorridor(entry.Edge,entry.Quarters,exit.Edge,exit.Quarters):
            tile.Corridor(entry.Edge,entry.Quarters,exit.Edge,exit.Quarters);
        return transit.WidthQuanta>0?new(from,through,to,transit):null;
    }

    // Divide cargo in proportion to the deterministic channel widths.
    // Largest remainder uses canonical channel order; reverse traffic
    // follows exactly the reversed same allocation. No unit is lost.
    internal Receipt Allocate(Passage passage,ulong cargo)
    {
        if(cargo==0UL)throw new ArgumentOutOfRangeException(nameof(cargo));
        var verified=Quote(passage.From,passage.Through,passage.To)
            ??throw new ArgumentException("Unavailable interior passage.",nameof(passage));
        if(!Same(verified.Geometry,passage.Geometry))
            throw new ArgumentException("Foreign or altered interior passage.",nameof(passage));
        var g=verified.Geometry;
        var amounts=new ulong[g.Channels.Count];
        var remainders=new ulong[g.Channels.Count];
        ulong sum=0;
        for(int i=0;i<amounts.Length;i++)
        {
            UInt128 numerator=(UInt128)cargo*(ulong)g.Channels[i].WidthQuanta;
            amounts[i]=checked((ulong)(numerator/(ulong)g.WidthQuanta));
            remainders[i]=checked((ulong)(numerator%(ulong)g.WidthQuanta));
            sum=checked(sum+amounts[i]);
        }
        ulong missing=cargo-sum;
        foreach(int i in Enumerable.Range(0,amounts.Length).OrderByDescending(i=>remainders[i]).ThenBy(i=>i))
        {
            if(missing==0)break;
            amounts[i]++;missing--;
        }
        if(missing!=0)throw new InvalidOperationException("Interior cargo allocation did not reconcile.");
        return new(verified,cargo,Array.AsReadOnly(g.Channels.Select((c,i)=>
            new ChannelCargo(amounts[i],c.Faces)).ToArray()));
    }

    private static bool Same(SuefGeometricWater.Transit a,SuefGeometricWater.Transit b)
        =>a.Cell==b.Cell&&a.Entry==b.Entry&&a.Exit==b.Exit&&a.WidthQuanta==b.WidthQuanta&&a.WidthScale==b.WidthScale&&
            a.Channels.Count==b.Channels.Count&&a.Channels.Zip(b.Channels).All(p=>
                p.First.WidthQuanta==p.Second.WidthQuanta&&p.First.WidthScale==p.Second.WidthScale&&p.First.Faces.SequenceEqual(p.Second.Faces));

    // Audited cargo on different pairs, directions or sellers contributes
    // to the very same seam. Borders are deliberately excluded here:
    // they already have their own native resource and observation.
    internal IReadOnlyList<Load> Project(IEnumerable<Receipt> traffic)
    {
        ArgumentNullException.ThrowIfNull(traffic);
        var loads=new Dictionary<SeamKey,ulong>();
        foreach(var receipt in traffic)
        {
            var verified=Allocate(receipt.Passage,receipt.CargoMicro);
            if(verified.Channels.Count!=receipt.Channels.Count||
                !verified.Channels.Zip(receipt.Channels).All(p=>p.First.CargoMicro==p.Second.CargoMicro&&
                    p.First.Faces.SequenceEqual(p.Second.Faces)))
                throw new ArgumentException("Altered interior cargo receipt.",nameof(traffic));
            foreach(var channel in verified.Channels.Where(c=>c.CargoMicro>0))
                for(int i=1;i<channel.Faces.Count;i++)
                {
                    var key=SeamKey.Of(verified.Passage.Through,channel.Faces[i-1],channel.Faces[i]);
                    if(!_seams.ContainsKey(key))throw new InvalidOperationException("Unknown physical seam.");
                    loads[key]=checked(loads.GetValueOrDefault(key)+channel.CargoMicro);
                }
        }
        return Array.AsReadOnly(loads.OrderBy(p=>p.Key.Cell.Value).ThenBy(p=>p.Key.FirstFace)
            .ThenBy(p=>p.Key.SecondFace).Select(p=>new Load(p.Key,p.Value,_seams[p.Key]){WidthScale=WidthScale}).ToArray());
    }

    // Detached commercial transition witness. Start at the physical
    // shoreline contact, then use ONLY the existing natural water
    // geometry. A finite source is an interface bound, not an ocean
    // depth criterion. No river flow, incision or river rate enters
    // the receiving-water resource profiles.
    internal sealed record ShorelineReceipt(ulong CargoMicro,long WidthPico,
        IReadOnlyList<ChannelCargo> Channels,IReadOnlyList<Load> OceanLoads);

    internal SuefMouthReceivingWater.Certificate? QuoteShoreline(StrategicCellId through,StrategicCellId to,
        IReadOnlyDictionary<int,long> contacts,long interfaceWidthPico)
    {
        if(!_effective)throw new ArgumentException("Require calibrated natural geometry.");
        if(!_world.Tiles.TryGetValue(through,out var tile)||!_borders.TryGetValue((through,to),out var border))
            return null;
        var transit=SuefMouthReceivingWater.Certify(tile,contacts,border,interfaceWidthPico);
        return transit.WidthPico>0?transit:null;
    }

    internal ShorelineReceipt? AllocateShoreline(StrategicCellId through,StrategicCellId to,
        IReadOnlyDictionary<int,long> contacts,long interfaceWidthPico,ulong cargo,bool towardOcean)
    {
        if(cargo==0)throw new ArgumentException("Require positive cargo.");
        var transit=QuoteShoreline(through,to,contacts,interfaceWidthPico);
        return transit is null?null:AllocateShoreline(through,transit,cargo,towardOcean);
    }

    internal SuefMouthReceivingWater.Certificate? QuoteBetweenShorelines(StrategicCellId through,
        IReadOnlyDictionary<int,long> first,long firstAperture,
        IReadOnlyDictionary<int,long> second,long secondAperture)
    {
        if(!_effective)throw new ArgumentException("Require calibrated natural geometry.");
        if(!_world.Tiles.TryGetValue(through,out var tile))return null;
        var transit=SuefMouthReceivingWater.CertifyBetween(tile,first,firstAperture,second,secondAperture);
        return transit.WidthPico>0?transit:null;
    }

    // Trusted certificate from the frozen natural geometry book. Only
    // the internal transit adapter may reuse it, never delivery input.
    internal ShorelineReceipt AllocateShoreline(StrategicCellId through,
        SuefMouthReceivingWater.Certificate transit,ulong cargo,bool towardOcean)
    {
        if(cargo==0||transit.WidthPico<=0)throw new ArgumentException("Require positive cargo and certified passage.");
        // Same width-proportional largest-remainder law as ordinary
        // open water; reverse the SAME canonical paths for counterflow.
        var amounts=new ulong[transit.Channels.Count];
        var remainder=new ulong[amounts.Length];
        ulong sum=0;
        for(int i=0;i<amounts.Length;i++)
        {
            UInt128 product=(UInt128)cargo*(ulong)transit.Channels[i].WidthQuanta;
            amounts[i]=checked((ulong)(product/(ulong)transit.WidthPico));
            remainder[i]=checked((ulong)(product%(ulong)transit.WidthPico));
            sum=checked(sum+amounts[i]);
        }
        ulong missing=cargo-sum;
        foreach(int i in Enumerable.Range(0,amounts.Length).OrderByDescending(i=>remainder[i]).ThenBy(i=>i))
        {
            if(missing==0)break;
            amounts[i]++;missing--;
        }
        if(missing!=0)throw new InvalidOperationException("Shoreline cargo allocation did not reconcile.");
        var loads=new Dictionary<SeamKey,ulong>();
        var channels=new List<ChannelCargo>();
        for(int i=0;i<amounts.Length;i++)
        {
            var faces=transit.Channels[i].Faces;
            var path=towardOcean?faces:Array.AsReadOnly(faces.Reverse().ToArray());
            channels.Add(new(amounts[i],path));
            if(amounts[i]==0)continue;
            for(int j=1;j<path.Count;j++)
            {
                var key=SeamKey.Of(through,path[j-1],path[j]);
                if(!_seams.ContainsKey(key))throw new InvalidOperationException("Unknown natural ocean seam.");
                loads[key]=checked(loads.GetValueOrDefault(key)+amounts[i]);
            }
        }
        // The existing border has its own observation. Never charge it
        // again in these interior loads. The receipt is not yet a
        // settled market route or an authoritative opening.
        return new(cargo,transit.WidthPico,channels.AsReadOnly(),
            Array.AsReadOnly(loads.OrderBy(p=>p.Key.FirstFace).ThenBy(p=>p.Key.SecondFace)
                .Select(p=>new Load(p.Key,p.Value,_seams[p.Key]){WidthScale=WidthScale}).ToArray()));
    }

    // Stable seam identity: tile ID, then two one-based face indices
    // packed into the two halves of the secondary ordinal.
    internal static FoundationLogisticsResourceKey Resource(SeamKey seam)
        =>new(FoundationLogisticsResourceKind.InteriorWaterSeam,seam.Cell.Value,
            ((ulong)checked((uint)(seam.FirstFace+1))<<32)|checked((uint)(seam.SecondFace+1)));

    internal FoundationLogisticsResourceProfile Profile(Load load,ulong referenceCargo,uint sensitivity,ulong seaHalfRate)
    {
        if(!_seams.TryGetValue(load.Resource,out long width)||width!=load.WidthQuanta||load.WidthScale!=WidthScale)
            throw new ArgumentException("Foreign interior seam.",nameof(load));
        return new(Resource(load.Resource),seaHalfRate,seaHalfRate,
            SuefAquaticWidthCapacity.ForQuanta(width,WidthScale,_cargoDensity??referenceCargo),
            sensitivity){FractionalReference=_effective?SuefAquaticWidthCapacity.ExactForQuanta(width,WidthScale,_cargoDensity!.Value):null};
    }

    // Quote a transit using the same width shares as the cargo receipt.
    // Only lagged surcharges are added; no extra free-flow sea distance.
    // A sparse price index makes all idle tiles free of max-flow work.
    internal Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,ulong> Price(
        IEnumerable<FoundationLogisticsResourceQuote> quotes)
    {
        var exact=ExactPrice(quotes);
        return (previous,at,next)=>exact(previous,at,next).ToUInt64();
    }

    internal Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,FoundationWideMoney> ExactPrice(
        IEnumerable<FoundationLogisticsResourceQuote> quotes)
    {
        var active=quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam&&
            q.HasSurcharge).ToDictionary(q=>q.Profile.Resource,q=>q.ForwardExact);
        var cells=active.Keys.Select(k=>k.Primary).ToHashSet();
        var cache=new Dictionary<(ulong A,ulong B,ulong C),FoundationWideMoney>();
        return (previous,at,next)=>
        {
            if(previous is not {Kind:FoundationMixedLocationKind.SeaTile} p||
                at.Kind!=FoundationMixedLocationKind.SeaTile||next.Kind!=FoundationMixedLocationKind.SeaTile||
                !cells.Contains(at.Ordinal))return default;
            var key=(Math.Min(p.Ordinal,next.Ordinal),at.Ordinal,Math.Max(p.Ordinal,next.Ordinal));
            if(cache.TryGetValue(key,out var price))return price;
            var passage=Quote(new(key.Item1),new(key.Item2),new(key.Item3))
                ??throw new InvalidOperationException("Cannot price unavailable interior transit.");
            System.Numerics.BigInteger weighted=0;
            foreach(var channel in passage.Geometry.Channels)
            {
                System.Numerics.BigInteger sum=0;
                for(int j=1;j<channel.Faces.Count;j++)
                    sum+=active.GetValueOrDefault(Resource(SeamKey.Of(passage.Through,channel.Faces[j-1],channel.Faces[j]))).Exact;
                weighted+=sum*channel.WidthQuanta;
            }
            price=FoundationWideMoney.From((weighted+passage.Geometry.WidthQuanta/2)/passage.Geometry.WidthQuanta);
            cache.Add(key,price);return price;
        };
    }

    // Detached next-price witness. A single half-sea rate is a diagnostic
    // reference, NOT an extra free-flow charge for each triangle crossed.
    // Actual route quotation must allocate the existing sea distance
    // and aggregate only interior surcharges at the right transit.
    internal IReadOnlyList<Congestion> Next(IEnumerable<Receipt> traffic,ulong referenceCargo,
        uint sensitivity,ulong seaHalfRate,uint relaxation,
        IReadOnlyDictionary<SeamKey,ulong>? prior=null)
    {
        _=SuefAquaticWidthCapacity.ForWidth(SuefGeometricCrossing.Scale,referenceCargo);
        if(seaHalfRate==0UL||relaxation==0U||
            sensitivity>FoundationCapitalSensitiveCongestionPreview.SensitivityScale)
            throw new ArgumentException("Require existing positive aquatic rate and valid relaxation.");
        if(prior is not null&&prior.Keys.Any(k=>!_seams.ContainsKey(k)))
            throw new ArgumentException("Foreign interior surcharge history.",nameof(prior));
        var observed=Project(traffic).ToDictionary(l=>l.Resource,l=>l.CargoMicro);
        var keys=observed.Keys.Union(prior?.Keys??Enumerable.Empty<SeamKey>()).OrderBy(k=>k.Cell.Value)
            .ThenBy(k=>k.FirstFace).ThenBy(k=>k.SecondFace);
        var result=new List<Congestion>();
        foreach(var key in keys)
        {
            long width=_seams[key];
            ulong capacity=SuefAquaticWidthCapacity.ForQuanta(width,WidthScale,_cargoDensity??referenceCargo);
            ulong load=observed.GetValueOrDefault(key);
            ulong previous=prior?.GetValueOrDefault(key)??0UL;
            ulong next;
            if(_effective)
            {
                var fraction=SuefAquaticWidthCapacity.ExactForQuanta(width,WidthScale,_cargoDensity!.Value);
                var wide=FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(seaHalfRate,
                    new FoundationWideMoney(previous),load,fraction,sensitivity,relaxation);
                _=(new FoundationWideMoney(seaHalfRate)+wide).ToUInt64();
                next=wide.ToUInt64();
            }
            else next=FoundationCapitalSensitiveCongestionPreview.NextSurcharge(seaHalfRate,
                previous,load,capacity,sensitivity,relaxation);
            result.Add(new(key,width,capacity,load,next){WidthScale=WidthScale});
        }
        return result.AsReadOnly();
    }

}
