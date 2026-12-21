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

    private SuefFaultBankRelief(StrategicTopology topology,SuefPhysicalReliefProjection shared)
    { _topology=topology;_shared=shared; }

    public int ChangedCenterCount=>_centers.Count;
    public int CommonOverrideCount=>_commonOverrides.Count;
    public int SplitEdgeCount=>_secondBanks.Count;
    public IEnumerable<StrategicEdgeId> SplitEdges=>_secondBanks.Keys.OrderBy(id=>id.Value);

    private static int I(ulong id)=>checked((int)id-1);
    private Profile Original(StrategicEdgeId id)
    {
        var edge=_topology.Edges[I(id.Value)];
        var row=_shared.Boundaries[I(id.Value)];
        return new(_shared.VertexElevationRaw[I(edge.IncidentVertexIds[0].Value)],
            row.Quarter.HeightRaw,row.Midpoint.HeightRaw,row.ThreeQuarter.HeightRaw,
            _shared.VertexElevationRaw[I(edge.IncidentVertexIds[1].Value)]);
    }

    // Compress the existing dense experimental projection losslessly.
    // The dense intermediate is temporary; a later generator can build
    // this representation directly without allocating duplicate banks.
    public static SuefFaultBankRelief FromProjection(StrategicTopology topology,
        SuefPhysicalReliefProjection shared,SuefRegionalFaultLab projection)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(projection);
        if(shared.Tiles.Count!=topology.Cells.Count||shared.Boundaries.Count!=topology.Edges.Count||
            shared.VertexElevationRaw.Count!=topology.Vertices.Count||
            projection.CenterElevationRaw.Count!=topology.Cells.Count||
            projection.Boundaries.Count!=topology.Edges.Count)
            throw new ArgumentException("Require complete matching topology and relief.");
        var result=new SuefFaultBankRelief(topology,shared);
        for(int i=0;i<topology.Cells.Count;i++)
        {
            var id=topology.Cells[i].Id;
            if(shared.Tiles[i].Id!=id)throw new ArgumentException("Mismatched center identity.");
            if(projection.CenterElevationRaw[i]!=shared.Tiles[i].CenterRaw)
                result._centers.Add(id,projection.CenterElevationRaw[i]);
        }
        static Profile Read(SuefRegionalFaultLab.Bank bank)=>new(bank.StartRaw,bank.QuarterRaw,
            bank.MidpointRaw,bank.ThreeQuarterRaw,bank.EndRaw);
        for(int i=0;i<topology.Edges.Count;i++)
        {
            var edge=topology.Edges[i];var row=projection.Boundaries[i];var original=shared.Boundaries[i];
            if(row.Edge!=edge.Id||original.Id!=edge.Id||row.First.Cell!=edge.IncidentCellIds[0]||
                row.Second.Cell!=edge.IncidentCellIds[1]||original.First!=row.First.Cell||original.Second!=row.Second.Cell||
                row.First.CenterRaw!=result.Center(row.First.Cell)||row.Second.CenterRaw!=result.Center(row.Second.Cell))
                throw new ArgumentException("Mismatched bank identity.");
            var first=Read(row.First);var second=Read(row.Second);
            if(first!=result.Original(edge.Id))result._commonOverrides.Add(edge.Id,first);
            if(second!=first)result._secondBanks.Add(edge.Id,second);
        }
        return result;
    }

    public long Center(StrategicCellId cell)=>_centers.TryGetValue(cell,out long value)?
        value:_shared.Tiles[I(cell.Value)].CenterRaw;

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
