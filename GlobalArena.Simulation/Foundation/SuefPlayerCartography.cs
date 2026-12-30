using System.Numerics;
using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Geometry identities are scoped by the map's explicit resolutions.
// A regional board references the SAME physical tile rows, never copies
// terrain or grants ownership. No renderer or camera dependency.
internal sealed record SuefMapVertex(StrategicVertexId Id,SphericalPoint3 Position)
{
    internal long? RelativeElevationRaw {get;init;}
}
// Presentation only: dry and wet sides of the approved historical
// agricultural moisture curve have different identities at equal yield.
internal enum SuefAgriculturalVisualBand { Desert,SemiArid,Fields,Forest }
internal readonly record struct SuefLandCoverReading(long MoistureRaw,int ForestMicro,int SnowMicro)
{
    internal const long OptimumMoistureRaw=650_000L;
    internal const long DesertYieldCeiling=400_000L;
    internal const long FieldsYieldFloor=900_000L;
    internal long AgriculturalReferenceMicro=>WorldGenerationV2AgriculturalProductivity.MoistureYield(MoistureRaw);
    internal SuefAgriculturalVisualBand VisualBand
    {
        get
        {
            long yield= AgriculturalReferenceMicro;
            if(yield>=FieldsYieldFloor)return SuefAgriculturalVisualBand.Fields;
            if(MoistureRaw>OptimumMoistureRaw)return SuefAgriculturalVisualBand.Forest;
            return yield<=DesertYieldCeiling?SuefAgriculturalVisualBand.Desert:SuefAgriculturalVisualBand.SemiArid;
        }
    }
    // Representative vegetation follows the same visual identity as the
    // ground. Snow suppresses visible trees; actual wood output is unchanged.
    internal int RepresentativeTrees
    {
        get
        {
            int count=VisualBand switch
            {
                SuefAgriculturalVisualBand.Desert=>0,
                SuefAgriculturalVisualBand.Forest=>3,
                _=>1
            };
            return checked((int)((count*(1_000_000L-SnowMicro)+500_000L)/1_000_000L));
        }
    }
    // Keep the original continuous wood-potential shading for special
    // retained wetlands; it is not the ordinary agricultural soil palette.
    internal int CanopyMicro=>checked((int)Math.Clamp(2L*(ForestMicro-500_000L),0L,
        FoundationLandClimateResponse.Scale));
    internal bool HasTreeSector(ulong tileId,int sector,int sectorCount)
    {
        if(sectorCount is not (5 or 6)||sector<0||sector>=sectorCount)
            throw new ArgumentOutOfRangeException(nameof(sector));
        // Rotate a stable even-first order to distribute trees around the
        // cell. Increasing visual density adds trees without moving old ones.
        int index=(sector+sectorCount-(int)(tileId%(ulong)sectorCount))%sectorCount;
        int rank=index%2==0?index/2:(sectorCount+1)/2+index/2;
        return rank<RepresentativeTrees;
    }
    internal static SuefLandCoverReading FromClimate(long moistureRaw,long temperatureRaw)=>new(moistureRaw,
        FoundationLandClimateResponse.ForestryFactorMicro(temperatureRaw,moistureRaw),
        FoundationLandClimateResponse.SnowCoverageMicro(temperatureRaw));
}
// Presentation-only altitude accent. Fixed global elevation-index
// references, not metres, terrain classification or per-seed quantiles.
internal static class SuefHighlandPresentation
{
    internal const long OnsetRaw=500_000L;
    internal const long FullRaw=1_800_000L;
    internal const float MaximumWeight=0.70f;

    internal static float TintWeight(long? elevationRaw)
    {
        long h=elevationRaw.GetValueOrDefault();
        if(h<=OnsetRaw)return 0f;
        if(h>=FullRaw)return MaximumWeight;
        float t=(h-OnsetRaw)/(float)(FullRaw-OnsetRaw);
        return MaximumWeight*t*t*(3f-2f*t);
    }
}
// Relative heights on the disclosed tile's own bank only. No hidden
// opposite bank or reference to the full prepared world.
internal sealed record SuefMapReliefBank(PhysicalTacticalEdgeId Edge,StrategicVertexId From,
    StrategicVertexId To,SuefFaultBankRelief.Profile RelativeHeight)
{
    // Own corner tier membership only, not hidden neighboring bank data.
    internal int? FromBasin {get;init;}
    internal int? ToBasin {get;init;}
}
internal sealed record SuefMapTile(SuefPlayerTile State,SphericalPoint3 Center,
    IReadOnlyList<StrategicVertexId> Boundary,IReadOnlyList<StrategicCellId> Regions)
{
    internal long? RelativeElevationRaw {get;init;}
    // Actual candidate water level, relative to sea. Null for land or legacy relief.
    internal double? RelativeWaterLevelRaw {get;init;}
    // Retained inland water is distinct from the ocean datum.
    internal int? RetainedBasin {get;init;}
    internal bool RetainedLake=>RetainedBasin.HasValue;
    internal SuefLandCoverReading? LandCover {get;init;}
    internal IReadOnlyList<SuefMapReliefBank> ReliefBanks {get;init;}=Array.Empty<SuefMapReliefBank>();
}
internal sealed record SuefMapRegion(StrategicCellId Id,SphericalPoint3 Center,
    IReadOnlyList<StrategicVertexId> Boundary,IReadOnlyList<PhysicalTacticalTileId> DisclosedTiles);
// Only a resolved continuation on disclosed receiving terrain. No
// world reference, hidden bank, hydraulic tier or authority in this row.
internal sealed record SuefMapMouth(StrategicCellId Water,decimal ShoreFraction);
internal sealed record SuefMapRiver(PhysicalTacticalEdgeId Edge,StrategicVertexId From,
    StrategicVertexId To,long FlowRaw,SuefRetentionEdgeRole Role)
{
    internal StrategicCellId? Bank {get;init;}
    internal SuefMapMouth? Mouth {get;init;}
}
internal enum SuefInfrastructurePhase { Draft, Funded, Active }
internal sealed record SuefMapProductiveAsset(FoundationProductiveTarget Target,SuefInfrastructurePhase Phase)
{
    internal int? InstalledLevel {get;init;}
}
internal sealed record SuefMapEdgeAsset(PhysicalTacticalEdgeId Edge,StrategicCellId? RiverBank,
    PhysicalTacticalTileId A,PhysicalTacticalTileId B,StrategicVertexId From,StrategicVertexId To,
    PhysicalTacticalTileId? PortLand,SuefInfrastructurePhase Phase);
internal sealed record SuefMapIndustrialAsset(PhysicalTacticalTileId Node,SuefIndustrialFamily Family,SuefInfrastructurePhase Phase)
{
    // Classify within the simulation projection; the Godot assembly must
    // not depend on the internal Runtime family catalogue helper.
    internal bool IsMilitary=>SuefIndustrialFamilies.IsMilitary(Family);
}
internal sealed record SuefMapGeneratorAsset(PhysicalTacticalTileId Node,FoundationGeneratorFamily Family,PhysicalTacticalEdgeId? HydroEdge,SuefInfrastructurePhase Phase);
internal sealed record SuefMapElectricalLine(PhysicalTacticalEdgeId Edge,PhysicalTacticalTileId A,PhysicalTacticalTileId B,
    StrategicVertexId From,StrategicVertexId To,SuefInfrastructurePhase Phase);
// Actual accepted seller traversals, aggregated by undirected physical link.
// The cargo unit is the bound common transport conversion, not raw goods.
internal sealed record SuefMapTradePoint(FoundationMixedLocation Location,
    PhysicalTacticalTileId? Tile,StrategicVertexId? From,StrategicVertexId? To);
internal sealed record SuefMapTradeSegment(SuefMapTradePoint A,SuefMapTradePoint B,
    FoundationMixedFreightLinkKind Kind,BigInteger CargoMicro);
// Pure canonical mesh geometry; no terrain, elevations, visibility or economy.
internal sealed record SuefNeutralAtlasGeometry(StrategicTopology Topology,StrategicSphericalGeometry Geometry);
internal sealed record SuefPlayerMap(ulong Turn,GoldbergParameters Physical,
    GoldbergParameters Regional,IReadOnlyList<SuefMapTile> Tiles,
    IReadOnlyList<SuefMapVertex> PhysicalVertices,IReadOnlyList<SuefMapRegion> Regions,
    IReadOnlyList<SuefMapVertex> RegionalVertices,IReadOnlyList<SuefMapRiver> Rivers)
{
    internal SuefNeutralAtlasGeometry? NeutralGeometry {get;init;}
    internal bool GeographyReview {get;init;}
    // Explicit locked morphology review only, never present in a player map.
    internal SuefPreparedFaultWorld? FaultReview {get;init;}
    // Locked, detached morphology review only. Never included in player
    // cartography or used to disclose a remote retained water source.
    internal SuefLakeMeshReview? LakeMeshReview {get;init;}
    internal SuefScopedLakeReview? ScopedLakeReview {get;init;}
    internal bool CalibratedRelief {get;init;}
    internal bool UsesConnectedOcean {get;init;}
    internal IReadOnlyList<SuefMapProductiveAsset> ProductiveAssets { get; init; }=Array.Empty<SuefMapProductiveAsset>();
    internal IReadOnlyList<SuefMapEdgeAsset> EdgeAssets { get; init; }=Array.Empty<SuefMapEdgeAsset>();
    internal IReadOnlyList<SuefMapIndustrialAsset> IndustrialAssets {get;init;}=Array.Empty<SuefMapIndustrialAsset>();
    internal IReadOnlyList<SuefMapGeneratorAsset> Generators {get;init;}=Array.Empty<SuefMapGeneratorAsset>();
    internal IReadOnlyList<SuefMapElectricalLine> ElectricalLines {get;init;}=Array.Empty<SuefMapElectricalLine>();
    internal IReadOnlyList<SuefMapMilitaryUnit> MilitaryUnits {get;init;}=Array.Empty<SuefMapMilitaryUnit>();
    internal IReadOnlyList<SuefMapTradeSegment> TradeSegments { get; init; }=Array.Empty<SuefMapTradeSegment>();
}

/// <summary>Trusted projection helper, called only with the bound player's
/// accepted snapshot. Never a state writer or an arbitrary terrain query.
/// Region outlines are pure geometry, not observations of hidden terrain.</summary>
internal sealed class SuefPlayerCartography
{
    private readonly SuefPreparedWorldGeography _geography;
    private readonly SuefNeutralAtlasGeometry _neutralGeometry;
    private readonly Dictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> _membership;
    private readonly Dictionary<StrategicEdgeId,SuefIntegratedRiverReading> _rivers;
    private readonly SuefPreparedFaultWorld? _recomposed;
    private readonly Dictionary<StrategicEdgeId,SuefMapRiver> _recomposedRivers=new();
    private readonly Dictionary<StrategicEdgeId,SuefRiverMouthApproach.Terminal> _mouths=new();
    private readonly Dictionary<StrategicCellId,double> _retainedWaterLevels;
    private readonly Dictionary<StrategicCellId,int> _retainedBasins=new();
    private readonly Dictionary<int,int> _cornerBasins=new();
    private readonly SuefScopedLakeReview.Index? _conservedLakeIndex;

    private long? CenterElevation(StrategicCellId id)
    {
        if(_recomposed is { } actual)return actual.Relief.Center(id)-actual.Geography.SeaLevelRaw;
        var source=_geography.Surface.Source;
        return source.SharedRelief is { } field?field.Tiles[checked((int)id.Value-1)].CenterRaw-source.World.SeaLevelRaw:null;
    }
    private SuefLandCoverReading? LandCover(StrategicCellId id)
    {
        if(_recomposed is { } actual)
            return actual.SurfaceAt(id)==FoundationFineSurfaceKind.Land?
                SuefLandCoverReading.FromClimate(actual.EffectiveMoistureAt(id),
                    actual.Geography.Tiles[checked((int)id.Value-1)].TemperatureRaw):null;
        var source=_geography.Surface.Source;
        if(source.SharedRelief is null||_geography.Surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land)return null;
        var tile=source.World.Tiles[checked((int)id.Value-1)];
        return SuefLandCoverReading.FromClimate(_geography.Surface.EffectiveMoistureAt(id),tile.TemperatureRaw);
    }
    private double? WaterLevel(StrategicCellId id)
    {
        if(_recomposed is { } actual)
            return actual.Geography.Ocean.Contains(id)?0d:_retainedWaterLevels.TryGetValue(id,out double stage)?stage:null;
        if(_geography.Surface.Source.SharedRelief is null)return null;
        if(_retainedWaterLevels.TryGetValue(id,out double level))return level;
        return SuefRetentionTopologyAudit.IsLake(_geography.Surface.TerrainAt(id))?0.0:null;
    }
    private SuefMapVertex PhysicalVertex(StrategicVertexId id)
    {
        if(_recomposed is not null)return new(id,_geography.PhysicalGeometry.GetVertex(id).Position);
        var source=_geography.Surface.Source;
        return new(id,_geography.PhysicalGeometry.GetVertex(id).Position){RelativeElevationRaw=
            source.SharedRelief is { } field?field.VertexElevationRaw[checked((int)id.Value-1)]-source.World.SeaLevelRaw:null};
    }

    internal SuefPlayerCartography(SuefPreparedWorldGeography geography):this(geography,null){}
    internal SuefPlayerCartography(SuefPreparedFaultWorld world):this(world.Donor,world){}

    private SuefPlayerCartography(SuefPreparedWorldGeography geography,SuefPreparedFaultWorld? recomposed)
    {
        _recomposed=recomposed;
        _geography=geography??throw new ArgumentNullException(nameof(geography));
        _neutralGeometry=new(geography.Surface.Source.World.PhysicalTopology,geography.PhysicalGeometry);
        _membership=geography.Boards.SelectMany(b=>b.Value.Select(tile=>(Tile:tile,Region:b.Key)))
            .GroupBy(x=>x.Tile).ToDictionary(g=>g.Key,g=>
                (IReadOnlyList<StrategicCellId>)Array.AsReadOnly(g.Select(x=>x.Region)
                    .OrderBy(r=>r.Value).ToArray()));
        if(recomposed is not null)
        {
            if(recomposed.ConservedLakes is not null)_conservedLakeIndex=new(recomposed);
            var levels=recomposed.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
            _retainedWaterLevels=recomposed.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain))
                .ToDictionary(r=>r.Cell,r=>levels[r.Basin]/2d-recomposed.Geography.SeaLevelRaw);
            foreach(var row in recomposed.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)))
                _retainedBasins.Add(row.Cell,row.Basin);
            foreach(var basin in recomposed.Geography.Basins.Basins)
                foreach(int node in basin.Nodes)_cornerBasins.Add(node,basin.Id);
            _rivers=new();
            _recomposedRivers=recomposed.Rivers.Rivers
                .Where(r=>_conservedLakeIndex is null||_conservedLakeIndex.HasExposed(r.Edge!.Value)).ToDictionary(r=>r.Edge!.Value,r=>
                new SuefMapRiver(new(recomposed.Topology.Parameters,r.Edge!.Value),
                    recomposed.Geography.Graph.Nodes[r.Flow.From].Vertex,
                    recomposed.Geography.Graph.Nodes[r.Flow.To].Vertex,r.Flow.Raw,r.Role)
                    {Bank=recomposed.Geography.Graph.Links[r.Flow.Link].Bank});
            if(_conservedLakeIndex is null)
                _mouths=SuefRiverMouthApproach.ReadTerminals(recomposed).Contacts
                    .Where(t=>t.Approach.RequiresContinuation).ToDictionary(t=>t.Edge);
            return;
        }
        var world=geography.Surface.Source.World;
        _retainedWaterLevels=geography.Surface.Geometry.Geometry
            .Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .ToDictionary(g=>g.Previous.Tile.FineStrategicCellId,g=>
                world.Tiles[checked((int)g.Previous.Tile.FineStrategicCellId.Value-1)].ElevationRaw
                -world.SeaLevelRaw+g.Previous.CandidateDepthSumRaw/2.0);
        _rivers=geography.Surface.GameplayRivers
            .ToDictionary(e=>e.Residual.Edge);
    }

    internal IReadOnlyList<SuefMapTradeSegment> ReadTradeSegments(CivilizationId owner,
        IReadOnlySet<StrategicCellId> disclosed,SuefFirstEconomicPublication? close)
        =>ReadTradeSegmentsCore(owner,disclosed,close?.Economic);

    private IReadOnlyList<SuefMapTradeSegment> ReadTradeSegmentsCore(CivilizationId owner,
        IReadOnlySet<StrategicCellId> disclosed,SuefEconomicCycle? close)
    {
        if(close is null) return Array.Empty<SuefMapTradeSegment>();
        IEnumerable<SuefTradeLoad> Loads()
        {
            foreach(var sale in close.Result.Market.Sales.Where(s=>s.Seller==owner&&s.GoodsMicro>0UL))
            {
                var cargo=close.Policy.Cargo.CargoMicro(sale.Commodity,sale.GoodsMicro);
                if(cargo==0UL)continue;
                foreach(var link in sale.Route.Links)
                    yield return new(SuefTradeTraversal.Canonical(link.A,link.B,link.Kind),cargo);
            }
        }
        return ProjectTradeLoads(disclosed,Loads());
    }

    private IReadOnlyList<SuefMapTradeSegment> ProjectTradeLoads(IReadOnlySet<StrategicCellId> disclosed,
        IEnumerable<SuefTradeLoad> contributions)
    {
        var topology=_geography.Surface.Source.World.PhysicalTopology;
        var fine=_geography.PhysicalGeometry;
        var points=new Dictionary<FoundationMixedLocation,SuefMapTradePoint?>();
        SuefMapTradePoint? Point(FoundationMixedLocation location)
        {
            if(points.TryGetValue(location,out var prior)) return prior;
            SuefMapTradePoint? point=null;
            if(location.Kind==FoundationMixedLocationKind.RiverEdge)
            {
                var ends=topology.Edges[checked((int)location.Ordinal-1)].IncidentCellIds;
                if(ends.All(disclosed.Contains))
                {
                    var shared=fine.GetCell(ends[0]).BoundaryVertexIds.Intersect(fine.GetCell(ends[1]).BoundaryVertexIds)
                        .OrderBy(v=>v.Value).ToArray();
                    if(shared.Length!=2) throw new InvalidOperationException("Trade river requires canonical shared edge.");
                    point=new(location,null,shared[0],shared[1]);
                }
            }
            else if(location.Kind is FoundationMixedLocationKind.GroundTile or FoundationMixedLocationKind.SeaTile)
            {
                var id=new StrategicCellId(location.Ordinal);
                if(disclosed.Contains(id)) point=new(location,new PhysicalTacticalTileId(topology.Parameters,id),null,null);
            }
            else throw new InvalidOperationException("Unsupported trade location.");
            points.Add(location,point);
            return point;
        }
        var loads=new Dictionary<(FoundationMixedLocation A,FoundationMixedLocation B,FoundationMixedFreightLinkKind Kind),BigInteger>();
        foreach(var row in contributions)
        {
            var link=row.Traversal;
            if(row.CargoMicro==0UL||Point(link.A) is null||Point(link.B) is null)continue;
            var key=(link.A,link.B,link.Kind);
            loads[key]=loads.GetValueOrDefault(key)+row.CargoMicro;
        }
        return Array.AsReadOnly(loads.OrderBy(p=>p.Key.A.Kind).ThenBy(p=>p.Key.A.Ordinal)
            .ThenBy(p=>p.Key.B.Kind).ThenBy(p=>p.Key.B.Ordinal).ThenBy(p=>p.Key.Kind)
            .Select(p=>new SuefMapTradeSegment(points[p.Key.A]!,points[p.Key.B]!,p.Key.Kind,p.Value)).ToArray());
    }

    // Explicit diagnostic geography, never a player observation. Cache the
    // immutable full-world geometry; keep only already disclosed player
    // assets and mineral assessments. No world state or knowledge mutation.
    private SuefPlayerMap? _reviewGeometry;
    private long _reviewCutoff;
    internal SuefPlayerMap ReviewGeography(SuefPlayerMap player,long riverCutoffRaw)
    {
        if(_recomposed is not null)throw new InvalidOperationException("Full review is separate from the player projection.");
        return BuildReview(player,riverCutoffRaw);
    }

    // Explicit diagnostic projection from the same accepted world. Never
    // feed the full map into the player's knowledge or order validation.
    internal SuefPlayerMap ReviewRecomposedGeography(SuefRecomposedFirstPublication accepted,
        CivilizationId owner,long riverCutoffRaw)
        =>BuildReview(ProjectRecomposed(accepted,owner,riverCutoffRaw),riverCutoffRaw);

    private SuefPlayerMap BuildReview(SuefPlayerMap player,long riverCutoffRaw)
    {
        riverCutoffRaw=_geography.Surface.ResolveRiverCutoff(riverCutoffRaw);
        var topology=_geography.Surface.Source.World.PhysicalTopology;
        if(player.Physical!=topology.Parameters||player.Regional!=_geography.RegionalTopology.Parameters||player.GeographyReview)
            throw new ArgumentException("Require normal player projection.",nameof(player));
        if(_reviewGeometry is null||_reviewCutoff!=riverCutoffRaw)
        {
            var fine=_geography.PhysicalGeometry;var coarse=_geography.RegionalGeometry;
            var tiles=topology.Cells.Select(c=>{
                var id=new PhysicalTacticalTileId(topology.Parameters,c.Id);
                var cell=fine.GetCell(c.Id);
                // These rows are not known/visible to the player. Render
                // the explicit review flag without fog; never fake scouting.
                var state=new SuefPlayerTile(id,_recomposed is { } actual?
                    actual.Soil[checked((int)c.Id.Value-1)].Terrain:_geography.Surface.TerrainAt(c.Id),false,false,false);
                return new SuefMapTile(state,cell.Center,cell.BoundaryVertexIds,_membership[c.Id]){RelativeElevationRaw=CenterElevation(c.Id),RelativeWaterLevelRaw=WaterLevel(c.Id),RetainedBasin=_retainedBasins.TryGetValue(c.Id,out int basin)?basin:null,LandCover=LandCover(c.Id),ReliefBanks=Banks(c.Id)};
            }).ToArray();
            var regions=_geography.RegionalTopology.Cells.Select(r=>{
                var cell=coarse.GetCell(r.Id);
                return new SuefMapRegion(r.Id,cell.Center,cell.BoundaryVertexIds,
                    Array.AsReadOnly(_geography.Boards[r.Id].Select(id=>new PhysicalTacticalTileId(topology.Parameters,id)).ToArray()));
            }).ToArray();
            var topologyIds=topology.Cells.Select(c=>c.Id).ToHashSet();
            var rivers=_recomposed is not null?
                _recomposedRivers.Values.Where(r=>r.FlowRaw>=riverCutoffRaw)
                    .OrderBy(r=>r.Edge.FineStrategicEdgeId.Value)
                    .Select(r=>ProjectMouth(r,topologyIds)).ToArray():
                _rivers.Values.Where(r=>r.Residual.FlowRaw>=riverCutoffRaw)
                .OrderBy(r=>r.Residual.Edge.Value).Select(r=>new SuefMapRiver(new(topology.Parameters,r.Residual.Edge),
                    r.Residual.From,r.Residual.To,r.Residual.FlowRaw,r.Role)).ToArray();
            _reviewGeometry=new(0UL,topology.Parameters,_geography.RegionalTopology.Parameters,
                Array.AsReadOnly(tiles),Array.AsReadOnly(topology.Vertices.Select(v=>PhysicalVertex(v.Id)).ToArray()),
                Array.AsReadOnly(regions),Array.AsReadOnly(_geography.RegionalTopology.Vertices.Select(v=>new SuefMapVertex(v.Id,coarse.GetVertex(v.Id).Position)).ToArray()),
                Array.AsReadOnly(rivers)){GeographyReview=true,
                    ScopedLakeReview=_conservedLakeIndex?.Project(topologyIds,riverCutoffRaw)};
            _reviewCutoff=riverCutoffRaw;
        }
        var known=player.Tiles.ToDictionary(t=>t.State.Tile);
        return player with {
            GeographyReview=true,
            Tiles=Array.AsReadOnly(_reviewGeometry.Tiles.Select(t=>known.GetValueOrDefault(t.State.Tile,t)).ToArray()),
            PhysicalVertices=_reviewGeometry.PhysicalVertices,Regions=_reviewGeometry.Regions,
            RegionalVertices=_reviewGeometry.RegionalVertices,Rivers=_reviewGeometry.Rivers,
            ScopedLakeReview=_reviewGeometry.ScopedLakeReview
        };
    }

    internal SuefPlayerMap Project(SuefPlayerSnapshot snapshot,long riverCutoffRaw,SuefFirstEconomicPublication? close=null)
        =>ProjectCore(snapshot,riverCutoffRaw,close?.Economic);

    internal SuefPlayerMap ProjectRecomposed(SuefRecomposedFirstPublication accepted,
        CivilizationId owner,long riverCutoffRaw)
    {
        if(_recomposed is null||accepted.State.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(_recomposed))
            throw new ArgumentException("Require accepted matching recomposed geography.");
        return ProjectCore(accepted.ReadPlayer(owner).Snapshot,riverCutoffRaw,accepted.Close.Economic);
    }

    // Only the accepted seller's retained physical traversal loads.
    // No new route search, bilateral sale reconstruction or hidden bank.
    internal SuefPlayerMap ProjectProvincial(SuefProvinceStationaryPublication accepted,
        CivilizationId owner,long riverCutoffRaw)
    {
        if(_recomposed is null||accepted.State.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(_recomposed))
            throw new ArgumentException("Require accepted matching provincial geography.");
        var snapshot=accepted.ReadPlayer(owner).Snapshot;
        var disclosed=snapshot.Tiles.Select(t=>t.Tile.FineStrategicCellId).ToHashSet();
        return ProjectCore(snapshot,riverCutoffRaw,null,accepted.ReadProductiveLevel) with
            {TradeSegments=ProjectTradeLoads(disclosed,accepted.ReadPlayerTradeLoads(owner))};
    }

    private IReadOnlyList<SuefMapReliefBank> Banks(StrategicCellId id)
    {
        if(_recomposed is not { } actual)return Array.Empty<SuefMapReliefBank>();
        long sea=actual.Geography.SeaLevelRaw;
        return Array.AsReadOnly(actual.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value)
            .Select(eid=>{
                var edge=actual.Topology.Edges[checked((int)eid.Value-1)];
                var p=actual.Relief.Bank(eid,id);
                int? Basin(StrategicVertexId v)=>actual.Geography.Graph.CornerNodes!.TryGetValue((v,id),out int node)&&
                    _cornerBasins.TryGetValue(node,out int basin)?basin:null;
                return new SuefMapReliefBank(new(actual.Topology.Parameters,eid),edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],
                    new(p.At(0)-sea,p.At(1)-sea,p.At(2)-sea,p.At(3)-sea,p.At(4)-sea))
                    {FromBasin=Basin(edge.IncidentVertexIds[0]),ToBasin=Basin(edge.IncidentVertexIds[1])};
            }).ToArray());
    }

    // Trusted projection boundary: all three participating tiles must
    // already be disclosed. Never emit an unresolved/hidden recipient.
    internal SuefMapRiver ProjectMouth(SuefMapRiver river,IReadOnlySet<StrategicCellId> disclosed)
    {
        if(_conservedLakeIndex is not null)
            return river with {Mouth=_conservedLakeIndex.Mouth(river.Edge.FineStrategicEdgeId,disclosed)};
        if(_recomposed is null||!_mouths.TryGetValue(river.Edge.FineStrategicEdgeId,out var terminal))
            return river with {Mouth=null};
        var edge=_recomposed.Topology.Edges[checked((int)terminal.Edge.Value-1)];
        if(river.From!=_recomposedRivers[terminal.Edge].From||river.To!=terminal.Vertex||
            !edge.IncidentCellIds.All(disclosed.Contains)||!disclosed.Contains(terminal.Water))
            return river with {Mouth=null};
        return river with {Mouth=new(terminal.Water,terminal.Approach.ShoreFraction!.Value)};
    }

    private SuefPlayerMap ProjectCore(SuefPlayerSnapshot snapshot,long riverCutoffRaw,SuefEconomicCycle? close,
        Func<FoundationProductiveTarget,int?>? readLevel=null)
    {
        riverCutoffRaw=_geography.Surface.ResolveRiverCutoff(riverCutoffRaw);
        var topology=_geography.Surface.Source.World.PhysicalTopology;
        var fine=_geography.PhysicalGeometry;
        var coarse=_geography.RegionalGeometry;
        var disclosed=snapshot.Tiles.Select(t=>t.Tile.FineStrategicCellId).ToHashSet();
        var tiles=snapshot.Tiles.Select(t=>{
            var id=t.Tile.FineStrategicCellId;
            var cell=fine.GetCell(id);
            return new SuefMapTile(t,cell.Center,cell.BoundaryVertexIds,_membership[id]){RelativeElevationRaw=CenterElevation(id),RelativeWaterLevelRaw=WaterLevel(id),RetainedBasin=_retainedBasins.TryGetValue(id,out int basin)?basin:null,LandCover=LandCover(id),ReliefBanks=Banks(id)};
        }).ToArray();
        var regions=tiles.SelectMany(t=>t.Regions.Select(r=>(Region:r,Tile:t.State.Tile)))
            .GroupBy(x=>x.Region).OrderBy(g=>g.Key.Value).Select(g=>{
                var cell=coarse.GetCell(g.Key);
                return new SuefMapRegion(g.Key,cell.Center,cell.BoundaryVertexIds,
                    Array.AsReadOnly(g.Select(x=>x.Tile).OrderBy(t=>t.FineStrategicCellId.Value).ToArray()));
            }).ToArray();
        // A conservative first-view rule: both incident tiles must be
        // disclosed. Do not leak an unseen bank, river flow or terrain.
        // Iterate only disclosed incident edges rather than the globe.
        var incident=disclosed.SelectMany(id=>topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds)
            .Distinct().OrderBy(id=>id.Value)
            .Where(id=>topology.Edges[checked((int)id.Value-1)].IncidentCellIds.All(disclosed.Contains));
        var rivers=_recomposed is not null?incident.Where(id=>_recomposedRivers.TryGetValue(id,out var row)&&row.FlowRaw>=riverCutoffRaw)
            .Select(id=>ProjectMouth(_recomposedRivers[id],disclosed)).ToArray():incident
            .Distinct().OrderBy(id=>id.Value)
            .Where(id=>_rivers.TryGetValue(id,out var row) && row.Residual.FlowRaw>=riverCutoffRaw &&
                topology.Edges[checked((int)id.Value-1)].IncidentCellIds.All(disclosed.Contains))
            .Select(id=>{
                var row=_rivers[id];
                return new SuefMapRiver(new PhysicalTacticalEdgeId(topology.Parameters,id),
                    row.Residual.From,row.Residual.To,row.Residual.FlowRaw,row.Role);
            }).ToArray();
        // A completed project is historical title, not a surviving service.
        // Zero stock removes only the active glyph; funded and draft phases
        // remain visible. The owner-scoped stock is already aggregated.
        var surviving=snapshot.OwnCapital.Where(p=>p.Asset.Owner==snapshot.Owner && p.SurvivingMoneyMicro>0UL)
            .Select(p=>p.Asset).ToHashSet();
        var productive=snapshot.OwnProductiveProjects.Where(p=>p.Investor==snapshot.Owner &&
            (!p.IsActivated || surviving.Contains(new(p.Investor,p.Target,null,null))))
            .Select(p=>new SuefMapProductiveAsset(p.Target,p.IsActivated?SuefInfrastructurePhase.Active:SuefInfrastructurePhase.Funded))
            .Concat(snapshot.PendingProductiveFunding.Where(p=>p.Investor==snapshot.Owner)
                .Select(p=>new SuefMapProductiveAsset(p.Target,SuefInfrastructurePhase.Draft)))
            .Where(p=>disclosed.Contains(p.Target.Node.FineStrategicCellId)).Distinct()
            .Select(p=>p.Phase==SuefInfrastructurePhase.Active&&readLevel?.Invoke(p.Target) is int level?
                p with {InstalledLevel=level}:p)
            .OrderBy(p=>p.Target.Node.FineStrategicCellId.Value).ThenBy(p=>p.Target.Activity)
            .ThenBy(p=>p.Target.Mineral).ThenBy(p=>p.Phase).ToArray();
        var edgeKeys=snapshot.OwnGroundProjects.Where(p=>p.Investor==snapshot.Owner &&
            (!p.IsActivated || surviving.Contains(new(p.Investor,null,p.Edge,p.SuefRiverBank))))
            .Select(p=>(p.Edge,Bank:p.SuefRiverBank,Phase:p.IsActivated?SuefInfrastructurePhase.Active:SuefInfrastructurePhase.Funded))
            .Concat(snapshot.PendingGroundFunding.Where(p=>p.Investor==snapshot.Owner)
                .Select(p=>(p.Edge,Bank:p.RiverBank,Phase:SuefInfrastructurePhase.Draft)))
            .Distinct().OrderBy(p=>p.Edge.FineStrategicEdgeId.Value).ThenBy(p=>p.Bank?.Value).ThenBy(p=>p.Phase);
        var assets=new List<SuefMapEdgeAsset>();
        foreach(var key in edgeKeys)
        {
            if(key.Edge.FineGoldbergParameters!=topology.Parameters || !key.Edge.IsValid) continue;
            var ends=topology.Edges[checked((int)key.Edge.FineStrategicEdgeId.Value-1)].IncidentCellIds;
            if(!ends.All(disclosed.Contains)) continue;
            var shared=fine.GetCell(ends[0]).BoundaryVertexIds.Intersect(fine.GetCell(ends[1]).BoundaryVertexIds)
                .OrderBy(v=>v.Value).ToArray();
            if(shared.Length!=2) throw new InvalidOperationException("Infrastructure requires the canonical shared edge.");
            var a=new PhysicalTacticalTileId(topology.Parameters,ends[0]);
            var b=new PhysicalTacticalTileId(topology.Parameters,ends[1]);
            PhysicalTacticalTileId? port=null;
            if(key.Bank is { } bank) port=new PhysicalTacticalTileId(topology.Parameters,bank);
            else if((_recomposed?.SurfaceAt(ends[0])??_geography.Surface.SurfaceAt(ends[0]))==FoundationFineSurfaceKind.OpenWater) port=b;
            else if((_recomposed?.SurfaceAt(ends[1])??_geography.Surface.SurfaceAt(ends[1]))==FoundationFineSurfaceKind.OpenWater) port=a;
            assets.Add(new(key.Edge,key.Bank,a,b,shared[0],shared[1],port,key.Phase));
        }
        bool KnownEdge(PhysicalTacticalEdgeId e)=>e.FineGoldbergParameters==topology.Parameters&&e.IsValid&&
            e.FineStrategicEdgeId.Value<=(ulong)topology.Edges.Count&&
            topology.Edges[checked((int)e.FineStrategicEdgeId.Value-1)].IncidentCellIds.All(disclosed.Contains);
        var industry=snapshot.OwnIndustrialProjects.Where(p=>disclosed.Contains(p.Node.FineStrategicCellId)&&
            (!p.Activated||p.SurvivingMoneyMicro>0UL))
            .Select(p=>new SuefMapIndustrialAsset(p.Node,p.Family,p.Activated?SuefInfrastructurePhase.Active:SuefInfrastructurePhase.Funded))
            .Distinct().OrderBy(p=>p.Node.FineStrategicCellId.Value).ThenBy(p=>p.Family).ThenBy(p=>p.Phase).ToArray();
        var generators=snapshot.OwnElectricalProjects.Where(p=>p.GeneratorId>0UL&&p.Node.HasValue)
            .Select(p=>new SuefMapGeneratorAsset(p.Node!.Value,(FoundationGeneratorFamily)p.Family,p.Edge,
                p.Activated?SuefInfrastructurePhase.Active:SuefInfrastructurePhase.Funded))
            .Concat(snapshot.PendingElectricalFunding.Where(p=>p.Owner==snapshot.Owner&&p.Node.HasValue&&p.Family.HasValue)
                .Select(p=>new SuefMapGeneratorAsset(p.Node!.Value,p.Family!.Value,p.Edge,SuefInfrastructurePhase.Draft)))
            .Where(p=>disclosed.Contains(p.Node.FineStrategicCellId)&&(!p.HydroEdge.HasValue||KnownEdge(p.HydroEdge.Value)))
            .Distinct().OrderBy(p=>p.Node.FineStrategicCellId.Value).ThenBy(p=>p.Family).ThenBy(p=>p.HydroEdge?.FineStrategicEdgeId.Value).ThenBy(p=>p.Phase).ToArray();
        var lines=snapshot.OwnElectricalProjects.Where(p=>p.GeneratorId==0UL&&p.Edge.HasValue)
            .Select(p=>(Edge:p.Edge!.Value,Phase:p.Activated?SuefInfrastructurePhase.Active:SuefInfrastructurePhase.Funded))
            .Concat(snapshot.PendingElectricalFunding.Where(p=>p.Owner==snapshot.Owner&&!p.Node.HasValue&&p.Edge.HasValue)
                .Select(p=>(Edge:p.Edge!.Value,Phase:SuefInfrastructurePhase.Draft)))
            .Distinct().Where(p=>KnownEdge(p.Edge)).OrderBy(p=>p.Edge.FineStrategicEdgeId.Value).ThenBy(p=>p.Phase)
            .Select(p=>{
                var ends=topology.Edges[checked((int)p.Edge.FineStrategicEdgeId.Value-1)].IncidentCellIds;
                var shared=fine.GetCell(ends[0]).BoundaryVertexIds.Intersect(fine.GetCell(ends[1]).BoundaryVertexIds).OrderBy(v=>v.Value).ToArray();
                if(shared.Length!=2)throw new InvalidOperationException("Electrical line must have canonical shared edge.");
                return new SuefMapElectricalLine(p.Edge,new(topology.Parameters,ends[0]),new(topology.Parameters,ends[1]),shared[0],shared[1],p.Phase);
            }).ToArray();
        static IReadOnlyList<SuefMapVertex> Vertices(StrategicSphericalGeometry geometry,
            IEnumerable<StrategicVertexId> ids)=>Array.AsReadOnly(ids.Distinct().OrderBy(id=>id.Value)
                .Select(id=>new SuefMapVertex(id,geometry.GetVertex(id).Position)).ToArray());
        return new(snapshot.Turn,topology.Parameters,_geography.RegionalTopology.Parameters,
            Array.AsReadOnly(tiles),Array.AsReadOnly(tiles.SelectMany(t=>t.Boundary).Distinct().OrderBy(id=>id.Value).Select(PhysicalVertex).ToArray()),
            Array.AsReadOnly(regions),Vertices(coarse,regions.SelectMany(r=>r.Boundary)),
            Array.AsReadOnly(rivers)) {NeutralGeometry=_neutralGeometry,ScopedLakeReview=_conservedLakeIndex?.Project(disclosed,riverCutoffRaw),CalibratedRelief=_recomposed is not null||_geography.Surface.Source.World.CalibratedRelief,UsesConnectedOcean=_recomposed is not null||_geography.Surface.Source.World.UsesConnectedOcean,ProductiveAssets=Array.AsReadOnly(productive),EdgeAssets=assets.AsReadOnly(),
                IndustrialAssets=Array.AsReadOnly(industry),Generators=Array.AsReadOnly(generators),ElectricalLines=Array.AsReadOnly(lines),
                MilitaryUnits=SuefMilitaryFigures.Project(snapshot.Owner,snapshot.OwnMilitaryFigures,snapshot.DetectedMilitaryUnits,
                    snapshot.Tiles.Select(t=>t.Tile).ToHashSet(),rivers.Select(r=>r.Edge).ToHashSet()),
                TradeSegments=ReadTradeSegmentsCore(snapshot.Owner,disclosed,close)};
    }
}
