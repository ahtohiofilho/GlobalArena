namespace GlobalArena.World;

/// <summary>
/// Detached bank-aware relief contract. Unchanged samples are read from
/// the immutable shared field; only changed common profiles and actual
/// discontinuities require additional edge storage. No canonical routing,
/// water levels or physical signature changes in this increment.
/// </summary>
public sealed class SuefFaultBankRelief
{
    public readonly record struct Profile(long StartRaw,long QuarterRaw,long MidpointRaw,
        long ThreeQuarterRaw,long EndRaw)
    {
        public long At(int sample)=>sample switch
        {
            0=>StartRaw,1=>QuarterRaw,2=>MidpointRaw,3=>ThreeQuarterRaw,4=>EndRaw,
            _=>throw new ArgumentOutOfRangeException(nameof(sample))
        };
    }

    public readonly record struct Crossing(long DepartureRaw,long NearBankRaw,long FarBankRaw,long ArrivalRaw)
    {
        public long ApproachDeltaRaw=>checked(NearBankRaw-DepartureRaw);
        public long JumpRaw=>checked(FarBankRaw-NearBankRaw);
        public long ExitDeltaRaw=>checked(ArrivalRaw-FarBankRaw);
        public long AscentRaw=>checked(Math.Max(0,ApproachDeltaRaw)+Math.Max(0,JumpRaw)+Math.Max(0,ExitDeltaRaw));
        public long DescentRaw=>checked(Math.Max(0,-ApproachDeltaRaw)+Math.Max(0,-JumpRaw)+Math.Max(0,-ExitDeltaRaw));
        public long VariationRaw=>checked(AscentRaw+DescentRaw);
    }

    private readonly StrategicTopology _topology;
    private readonly SuefPhysicalReliefProjection _shared;
    private readonly Dictionary<StrategicCellId,long> _centers=new();
    private readonly Dictionary<StrategicEdgeId,Profile> _commonOverrides=new();
    private readonly Dictionary<StrategicEdgeId,Profile> _secondBanks=new();

    private readonly int _amplitudePercent;
    private readonly long _datum;
    private readonly bool _compressHighRelief;
    private SuefFaultBankRelief(StrategicTopology topology,SuefPhysicalReliefProjection shared,
        int amplitudePercent=100,long datum=0L,bool compressHighRelief=false)
    { _topology=topology;_shared=shared;_amplitudePercent=amplitudePercent;_datum=datum;_compressHighRelief=compressHighRelief; }

    // A common monotone transform of the signed elevation relative to sea.
    // Integer rounding away from zero preserves the side of the datum.
    // No clipping, no independent modification of coincident samples.
    private long ScaleHeight(long h)
    {
        if(_amplitudePercent!=100)
        {
            Int128 delta=((Int128)h-_datum)*_amplitudePercent;
            h=checked((long)(_datum+(delta>=0?(delta+50)/100:(delta-50)/100)));
        }
        return _compressHighRelief?SuefHighReliefCompression.Apply(h,_datum):h;
    }
    private Profile ScaleProfile(Profile p)=>new(ScaleHeight(p.StartRaw),ScaleHeight(p.QuarterRaw),
        ScaleHeight(p.MidpointRaw),ScaleHeight(p.ThreeQuarterRaw),ScaleHeight(p.EndRaw));
    private long OriginalCenter(StrategicCellId id)=>ScaleHeight(_shared.Tiles[I(id.Value)].CenterRaw);

    public int ChangedCenterCount=>_centers.Count;
    public int CommonOverrideCount=>_commonOverrides.Count;
    public int SplitEdgeCount=>_secondBanks.Count;
    public IEnumerable<StrategicEdgeId> SplitEdges=>_secondBanks.Keys.OrderBy(id=>id.Value);

    private static int I(ulong id)=>checked((int)id-1);
    private Profile Original(StrategicEdgeId id)
    {
        var edge=_topology.Edges[I(id.Value)];
        var row=_shared.Boundaries[I(id.Value)];
        return ScaleProfile(new(_shared.VertexElevationRaw[I(edge.IncidentVertexIds[0].Value)],
            row.Quarter.HeightRaw,row.Midpoint.HeightRaw,row.ThreeQuarter.HeightRaw,
            _shared.VertexElevationRaw[I(edge.IncidentVertexIds[1].Value)]));
    }

    // Compress the existing dense experimental projection losslessly.
    // The dense intermediate is temporary; a later generator can build
    // this representation directly without allocating duplicate banks.
    public static SuefFaultBankRelief FromProjection(StrategicTopology topology,
        SuefPhysicalReliefProjection shared,SuefRegionalFaultLab projection,int amplitudePercent=100,long datum=0L,bool compressHighRelief=false)
    {
        if(amplitudePercent is not (100 or 150 or 200))throw new ArgumentOutOfRangeException(nameof(amplitudePercent));
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(projection);
        if(shared.Tiles.Count!=topology.Cells.Count||shared.Boundaries.Count!=topology.Edges.Count||
            shared.VertexElevationRaw.Count!=topology.Vertices.Count||
            projection.CenterElevationRaw.Count!=topology.Cells.Count||
            projection.Boundaries.Count!=topology.Edges.Count)
            throw new ArgumentException("Require complete matching topology and relief.");
        var result=new SuefFaultBankRelief(topology,shared,amplitudePercent,datum,compressHighRelief);
        for(int i=0;i<topology.Cells.Count;i++)
        {
            var id=topology.Cells[i].Id;
            if(shared.Tiles[i].Id!=id)throw new ArgumentException("Mismatched center identity.");
            if(projection.CenterElevationRaw[i]!=shared.Tiles[i].CenterRaw)
                result._centers.Add(id,result.ScaleHeight(projection.CenterElevationRaw[i]));
        }
        static Profile Read(SuefRegionalFaultLab.Bank bank)=>new(bank.StartRaw,bank.QuarterRaw,
            bank.MidpointRaw,bank.ThreeQuarterRaw,bank.EndRaw);
        for(int i=0;i<topology.Edges.Count;i++)
        {
            var edge=topology.Edges[i];var row=projection.Boundaries[i];var original=shared.Boundaries[i];
            if(row.Edge!=edge.Id||original.Id!=edge.Id||row.First.Cell!=edge.IncidentCellIds[0]||
                row.Second.Cell!=edge.IncidentCellIds[1]||original.First!=row.First.Cell||original.Second!=row.Second.Cell||
                result.ScaleHeight(row.First.CenterRaw)!=result.Center(row.First.Cell)||result.ScaleHeight(row.Second.CenterRaw)!=result.Center(row.Second.Cell))
                throw new ArgumentException("Mismatched bank identity.");
            var first=result.ScaleProfile(Read(row.First));var second=result.ScaleProfile(Read(row.Second));
            if(first!=result.Original(edge.Id))result._commonOverrides.Add(edge.Id,first);
            if(second!=first)result._secondBanks.Add(edge.Id,second);
        }
        return result;
    }

    // Apply one existing continuous incision transform to each actual
    // bank, not to a collapsed corner. Recompress against the same donor.
    public SuefFaultBankRelief ApplyIncisions(StrategicSphericalGeometry geometry,
        IReadOnlyList<SuefOutletIncision> cuts)
    {
        if(cuts.Count==0)return this;
        var transform=SuefHydrographicMaturation.CreateHeightTransform(_topology,geometry,cuts);
        var result=new SuefFaultBankRelief(_topology,_shared,_amplitudePercent,_datum,_compressHighRelief);
        foreach(var cell in _topology.Cells)
        {
            long h=transform(geometry.GetCell(cell.Id).Center,Center(cell.Id));
            if(h!=result.OriginalCenter(cell.Id))result._centers.Add(cell.Id,h);
        }
        foreach(var edge in _topology.Edges)
        {
            var u=geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
            var v=geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
            SphericalPoint3 At(double f)=>new(u.X*(1d-f)+v.X*f,u.Y*(1d-f)+v.Y*f,u.Z*(1d-f)+v.Z*f);
            // Match the existing continuous field incision sample
            // positions, including its midpoint representation.
            var q=At(.25d);var m=new SphericalPoint3(u.X+v.X,u.Y+v.Y,u.Z+v.Z);var t=At(.75d);
            Profile Read(StrategicCellId cell)
            {
                var p=Bank(edge.Id,cell);
                return new(transform(u,p.StartRaw),transform(q,p.QuarterRaw),
                    transform(m,p.MidpointRaw),transform(t,p.ThreeQuarterRaw),transform(v,p.EndRaw));
            }
            var a=Read(edge.IncidentCellIds[0]);var b=Read(edge.IncidentCellIds[1]);
            if(a!=result.Original(edge.Id))result._commonOverrides.Add(edge.Id,a);
            if(a!=b)result._secondBanks.Add(edge.Id,b);
        }
        return result;
    }

    public long Center(StrategicCellId cell)=>_centers.TryGetValue(cell,out long value)?
        value:OriginalCenter(cell);

    public bool IsSplit(StrategicEdgeId edge)=>_secondBanks.ContainsKey(edge);

    public Profile Bank(StrategicEdgeId id,StrategicCellId cell)
    {
        var edge=_topology.Edges[I(id.Value)];
        if(cell!=edge.IncidentCellIds[0]&&cell!=edge.IncidentCellIds[1])
            throw new ArgumentException("Cell is not incident to this edge.",nameof(cell));
        if(cell==edge.IncidentCellIds[1]&&_secondBanks.TryGetValue(id,out var second))return second;
        return _commonOverrides.TryGetValue(id,out var common)?common:Original(id);
    }

    // Cross at one of the three measured interior points, explicitly
    // accounting for approach, wall and exit. Never average the two banks.
    public Crossing Cross(StrategicEdgeId id,StrategicCellId from,int sample)
    {
        if(sample is <1 or >3)throw new ArgumentOutOfRangeException(nameof(sample));
        var edge=_topology.Edges[I(id.Value)];
        var near=Bank(id,from);
        var to=from==edge.IncidentCellIds[0]?edge.IncidentCellIds[1]:edge.IncidentCellIds[0];
        var far=Bank(id,to);
        return new(Center(from),near.At(sample),far.At(sample),Center(to));
    }

    public long MinimumCrossingVariation(StrategicEdgeId id,StrategicCellId from)
        =>Math.Min(Cross(id,from,1).VariationRaw,
            Math.Min(Cross(id,from,2).VariationRaw,Cross(id,from,3).VariationRaw));

    // Longitudinal reading of a single actual bank; not a hydraulic
    // spill level, no permission to switch banks at a junction.
    public long AlongBankDelta(StrategicEdgeId id,StrategicCellId cell,int fromSample,int toSample)
    {
        var bank=Bank(id,cell);
        return checked(bank.At(toSample)-bank.At(fromSample));
    }
}
