using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit laboratory references, not new gameplay balance or a technology gate.
internal sealed record SuefPrimaryProductionReferences(ulong CropYieldMicro,
    ulong WoodYieldMicro,ulong StoneYieldMicro)
{
    // Opt-in: use local shared field range for agricultural and stone relief.
    internal bool SampledLocalRelief {get;init;}
}

// One projection from the actual SUEF surface and fine adjacency. Reuse the
// established crop/thermal/moisture/stone functions without a legacy world
// signature, a second terrain classification or per-worker geography build.
internal sealed class SuefPrimaryProduction
{
    private readonly SuefPreparedWorldGeography? _geography;
    private readonly AgriculturalGeographyProjection? _projection;
    private readonly IReadOnlyList<SuefTierPrimaryProductionLab.Tile>? _recomposed;
    private readonly Dictionary<CommodityId,int> _cropRowByItem;
    private readonly long _maxElevation;
    private readonly Dictionary<CommodityId,CropId> _cropByItem;
    internal SuefPrimaryProductionReferences References { get; }
    internal IReadOnlyDictionary<CropId,CommodityId> Crops { get; }
    internal CommodityId Wood { get; }
    internal CommodityId Stone { get; }
    internal RuntimeWorldBinding Binding { get; }
    internal SuefMineralProduction? Minerals { get; }

    internal SuefPrimaryProduction(SuefPreparedWorldGeography geography,
        SuefPrimaryProductionReferences references,IReadOnlyDictionary<CropId,CommodityId> crops,
        CommodityId wood,CommodityId stone,SuefMineralProduction? minerals=null)
        :this(RuntimeWorldBinding.FromSuef(geography),references,crops,wood,stone,minerals)
    {
        _geography=geography;
        var surface=geography.Surface;
        var world=surface.Source.World;
        _maxElevation=world.Tiles.Max(t=>t.ElevationRaw);
        var nodes=world.Tiles.Select(t=>new AgriculturalGeographicNode(
            checked((long)t.Id.FineStrategicCellId.Value),checked((int)t.ElevationRaw),
            checked((int)t.TemperatureRaw),checked((int)surface.EffectiveMoistureAt(t.Id.FineStrategicCellId)),
            surface.SurfaceAt(t.Id.FineStrategicCellId)==FoundationFineSurfaceKind.Land)).ToArray();
        var offsets=new int[nodes.Length+1];
        var neighbors=new List<int>();
        for(int i=0;i<nodes.Length;i++)
        {
            neighbors.AddRange(world.PhysicalTopology.Cells[i].AdjacentCellIds
                .Select(id=>checked((int)id.Value-1)).OrderBy(n=>n));
            offsets[i+1]=neighbors.Count;
        }
        var logical=new AgriculturalLogicalGeography(nodes,offsets,neighbors,
            extendedElevation:surface.Source.SharedRelief is not null);
        int[]? localRelief=null;
        if(references.SampledLocalRelief)
        {
            var field=surface.Source.SharedRelief??throw new ArgumentException("Sampled production requires shared physical relief.");
            if(field.Tiles.Count!=nodes.Length)throw new InvalidOperationException("Incomplete local relief field.");
            localRelief=field.Tiles.Select((t,i)=>
            {
                if(t.Id!=world.PhysicalTopology.Cells[i].Id||t.CenterRaw!=nodes[i].ElevationRaw)
                    throw new InvalidOperationException("Local relief is not bound to production geography.");
                // Sampled vertical range within the tile, not angular slope.
                return checked((int)Math.Min(AgriculturalSuitability.Scale,t.ReliefRaw));
            }).ToArray();
        }
        _projection=AgriculturalGeographyProjection.Build(logical,localRelief);
    }

    // The reviewed prepared projection is the sole source of natural
    // crops, wood and stone. Do not reconstruct the donor field or rerun
    // agriculture for each worker or turn.
    internal static SuefPrimaryProduction FromPreparedFault(SuefPreparedFaultConsumers consumers,
        SuefMineralProduction? minerals=null)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        return new(consumers,minerals);
    }

    private SuefPrimaryProduction(SuefPreparedFaultConsumers consumers,SuefMineralProduction? minerals)
        :this(RuntimeWorldBinding.FromRecomposedSuef(consumers.World),consumers.ProductionReferences,
            CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U)),
            new CommodityId(1U),new CommodityId(2U),minerals)
    {
        _recomposed=consumers.Production;
        if(_recomposed.Count!=consumers.World.Topology.Cells.Count)
            throw new InvalidOperationException("Incomplete recomposed primary projection.");
    }

    private SuefPrimaryProduction(RuntimeWorldBinding binding,SuefPrimaryProductionReferences references,
        IReadOnlyDictionary<CropId,CommodityId> crops,CommodityId wood,CommodityId stone,SuefMineralProduction? minerals)
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(crops);
        if(references.CropYieldMicro==0UL || references.WoodYieldMicro==0UL ||
            references.StoneYieldMicro==0UL || !wood.IsValid || !stone.IsValid || wood==stone ||
            crops.Count!=CropCatalog.Count || CropCatalog.All.Any(c=>!crops.TryGetValue(c.Id,out var id)||!id.IsValid) ||
            crops.Values.Distinct().Count()!=CropCatalog.Count || crops.Values.Contains(wood)||crops.Values.Contains(stone))
            throw new ArgumentException("Explicit distinct primary resource mapping and positive yields required.");
        Binding=binding;
        if(minerals is not null && (minerals.Binding!=Binding || crops.Values.Append(wood).Append(stone)
            .Any(item=>FoundationMineralCommodityCatalog.TryGetMineral(item,out _))))
            throw new ArgumentException("Mineral production requires the same geography and distinct canonical items.");
        Minerals=minerals;
        References=references; Wood=wood; Stone=stone;
        Crops=new System.Collections.ObjectModel.ReadOnlyDictionary<CropId,CommodityId>(
            new Dictionary<CropId,CommodityId>(crops));
        _cropByItem=Crops.ToDictionary(p=>p.Value,p=>p.Key);
        _cropRowByItem=CropCatalog.All.Select((c,i)=>(Item:Crops[c.Id],Index:i))
            .ToDictionary(p=>p.Item,p=>p.Index);
    }

    internal void Require(WorldState state,FoundationActivityCommodityDemandPolicy demand)
    {
        if(state.WorldBinding!=Binding || state.SuefExploration is null ||
            Crops.Values.Append(Wood).Append(Stone).Any(item=>!demand.Commodities.Contains(item)) ||
            (Minerals is not null && FoundationMineralCommodityCatalog.Commodities.Any(item=>!demand.Commodities.Contains(item))))
            throw new InvalidOperationException("SUEF primary production requires its exact world and complete primary demand.");
        if(state.ProductiveInfrastructure.IsInitialized && !state.ProductiveInfrastructure.References.SequenceEqual(
            CapitalReferences().OrderBy(r=>r.Activity).ThenBy(r=>r.Mineral)))
            throw new InvalidOperationException("SUEF productive references differ from configured policy.");
    }

    internal IReadOnlyList<FoundationProductiveReference> CapitalReferences()
    {
        // Existing technical catalog only, not a new price or yield rule.
        if(Wood.Value!=1U || Stone.Value!=2U || Crops.Values.Select(c=>c.Value).OrderBy(v=>v)
            .SequenceEqual(Enumerable.Range(3,6).Select(v=>(uint)v))==false)
            throw new InvalidOperationException("Productive capital requires canonical primary commodity identities.");
        return Array.AsReadOnly(FoundationTechnicalProductionCatalog.ProductiveReferences()
            .Where(r=>Minerals is not null || !r.Mineral.HasValue).ToArray());
    }

    internal bool SupportsTarget(FoundationProductiveTarget target)
    {
        if(!target.IsValid) return false;
        return target.Activity switch
        {
            FoundationProductiveActivity.Agriculture=>Crops.Values.Any(c=>Quote(target.Node,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput>0UL),
            FoundationProductiveActivity.Forestry=>Quote(target.Node,PhysicalWorkerOccupation.Forestry,Wood).WholeTurnOutput>0UL,
            FoundationProductiveActivity.Mining when target.Mineral is { } mineral=>Minerals is not null &&
                Minerals.Terrestrial(target.Node,mineral).AreaPico>0L,
            FoundationProductiveActivity.Mining=>Quote(target.Node,PhysicalWorkerOccupation.Mining,Stone).WholeTurnOutput>0UL,
            _=>false
        };
    }

    // Opening capital only. Keep the existing neutral primary baseline for
    // crops/wood/stone; mineral primitive efficiency is applied exactly once
    // to the geographic reference by the established technical response.
    internal (CommodityId Commodity,ulong WholeTurnOutput) QuoteWithCapital(WorldState opening,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId commodity)
        => QuoteWithCapitalCore(opening,owner,node,occupation,commodity,null);

    internal (CommodityId Commodity,ulong WholeTurnOutput) AuditQuoteWithCapital(WorldState opening,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId commodity,
        SuefSurvivingCapitalLedger detached)
    {
        ArgumentNullException.ThrowIfNull(detached);
        return QuoteWithCapitalCore(opening,owner,node,occupation,commodity,detached);
    }

    private (CommodityId Commodity,ulong WholeTurnOutput) QuoteWithCapitalCore(WorldState opening,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId commodity,
        SuefSurvivingCapitalLedger? detached)
    {
        var natural=Quote(node,occupation,commodity);
        if(!opening.ProductiveInfrastructure.IsInitialized || opening.WorldBinding!=Binding) return natural;
        var activity=occupation switch
        {
            PhysicalWorkerOccupation.Agriculture=>FoundationProductiveActivity.Agriculture,
            PhysicalWorkerOccupation.Forestry=>FoundationProductiveActivity.Forestry,
            PhysicalWorkerOccupation.Mining=>FoundationProductiveActivity.Mining,
            _=>throw new ArgumentException("Invalid productive activity.")
        };
        FoundationMineralId? mineral=Minerals is not null && FoundationMineralCommodityCatalog.TryGetMineral(commodity,out var m)?m:null;
        var capital=opening.ProductiveInfrastructure.Read(new(node,activity,mineral));
        if(capital.ReservedOwner!=owner) return natural;
        ulong surviving=SuefCapitalRead.Productive(opening,capital,detached);
        if(surviving==0UL) return natural;
        if(mineral is { } ore) return Minerals!.Quote(node,ore,surviving);
        return (commodity,FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural.WholeTurnOutput,
            surviving,capital.ReferenceMoneyMicro));
    }

    // Existing primitive natural quote and typed, owner-reserved surviving
    // opening asset. No pending capital, prior multiplier or weighted pressure.
    internal (ulong Natural,ulong Surviving,ulong Reference) TileProductivityInputs(WorldState opening,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId item)
    {
        if(opening.WorldBinding!=Binding)throw new ArgumentException("Foreign productive opening.");
        var target=FoundationTerritorialProductionPolicy.Target(node,occupation,item);
        ulong natural=Quote(node,occupation,item).WholeTurnOutput;
        ulong reference=FoundationTechnicalProductionCatalog.For(item).ReferenceCapitalMoneyMicro;
        ulong surviving=0;
        if(opening.ProductiveInfrastructure.IsInitialized)
        {
            var asset=opening.ProductiveInfrastructure.Read(target);
            reference=asset.ReferenceMoneyMicro;
            if(asset.ReservedOwner==owner)surviving=SuefCapitalRead.Productive(opening,asset);
        }
        return (natural,surviving,reference);
    }

    // Detached calendar projection only. Same geographic quote and surviving
    // opening asset as the legacy SUEF path; primitive mineral efficiency
    // enters the combined law once, before the separate duration/H step.
    internal (CommodityId Commodity,ulong WholeTurnOutput) QuoteTerritorial(WorldState opening,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId item,
        FoundationTerritorialProjection projection,FoundationTerritorialProductionLoads loads,
        SuefProductiveFundingOrder? commissionedAddition=null)
    {
        projection.Require(node);
        if(opening.WorldBinding!=Binding)
            throw new ArgumentException("Require matching SUEF productive opening.");
        var load=loads.Read(owner,node,occupation,item);
        // An undeployed ledger is primitive production, not an invalid
        // territory. The positive catalog reference is inert at zero capital.
        ulong surviving=0UL;
        ulong reference=FoundationTechnicalProductionCatalog.For(item).ReferenceCapitalMoneyMicro;
        if(opening.ProductiveInfrastructure.IsInitialized)
        {
            var asset=opening.ProductiveInfrastructure.Read(load.Target);
            reference=asset.ReferenceMoneyMicro;
            if(asset.ReservedOwner==owner)surviving=SuefCapitalRead.Productive(opening,asset);
        }
        if(commissionedAddition is { } addition && addition.Investor==owner && addition.Target==load.Target)
            surviving=checked(surviving+addition.MoneyMicro);
        ulong geographic;
        uint primitive=FoundationInfrastructureCapitalResponse.PrimitiveEfficiencyScale;
        if(load.Target.Mineral is { } mineral)
        {
            if(Minerals is null)throw new ArgumentException("Mineral production is not enabled.");
            geographic=Minerals.GeographicOutput(node,mineral);
            primitive=FoundationTechnicalProductionCatalog.For(item).PrimitiveEfficiencyMicro;
        }
        else geographic=Quote(node,occupation,item).WholeTurnOutput;
        ulong output=FoundationTerritorialProductionResponse.Project(geographic,surviving,reference,
            primitive,load.AssetEffortMicro,load.PressureNumerator,projection.CapacityMicro,load.ExposureMicro);
        return (item,projection.IndustrialEffects?.Apply(opening.Treasury,owner,node,item,output)??output);
    }

    internal (CommodityId Commodity,ulong WholeTurnOutput) Quote(PhysicalTacticalTileId node,
        PhysicalWorkerOccupation occupation,CommodityId commodity)
    {
        var parameters=Binding.SuefPhysicalParameters!.Value;
        if(!node.IsValid || node.FineGoldbergParameters!=parameters ||
            node.FineStrategicCellId.Value>parameters.StrategicCellCount)
            throw new ArgumentException("Foreign primary production node.");
        if(occupation==PhysicalWorkerOccupation.Mining && Minerals is not null &&
            FoundationMineralCommodityCatalog.TryGetMineral(commodity,out var mineral))
            return Minerals.Quote(node,mineral);
        if(occupation==PhysicalWorkerOccupation.Agriculture && !_cropByItem.ContainsKey(commodity) ||
            occupation==PhysicalWorkerOccupation.Forestry && commodity!=Wood ||
            occupation==PhysicalWorkerOccupation.Mining && commodity!=Stone ||
            occupation is not (PhysicalWorkerOccupation.Agriculture or PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining))
            throw new ArgumentException("Occupation and primary commodity must match the explicit mapping.");
        int i=checked((int)node.FineStrategicCellId.Value-1);
        if(_recomposed is { } rows)
        {
            var row=rows[i];
            return (commodity,occupation switch
            {
                PhysicalWorkerOccupation.Agriculture=>row.Crops[_cropRowByItem[commodity]],
                PhysicalWorkerOccupation.Forestry=>row.Wood,
                PhysicalWorkerOccupation.Mining=>row.Stone,
                _=>throw new InvalidOperationException("Unsupported primary occupation.")
            });
        }
        var geography=_geography??throw new InvalidOperationException("Missing native primary geography.");
        var world=geography.Surface.Source.World;
        if(geography.Surface.SurfaceAt(node.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)
            return (commodity,0UL);
        var tile=world.Tiles[i];
        if(occupation==PhysicalWorkerOccupation.Agriculture)
        {
            var score=_projection!.GetSuitability(i,_cropByItem[commodity]);
            ulong natural=checked((ulong)((UInt128)References.CropYieldMicro*(uint)score/AgriculturalSuitability.Scale));
            return (commodity,FoundationLandClimateResponse.LimitAgriculturalOutput(natural,tile.TemperatureRaw));
        }
        if(occupation==PhysicalWorkerOccupation.Forestry)
            return (commodity,FoundationLandClimateResponse.LimitForestryOutput(
                References.WoodYieldMicro,tile.TemperatureRaw,geography.Surface.EffectiveMoistureAt(node.FineStrategicCellId)));
        long span=_maxElevation-world.SeaLevelRaw;
        int altitude=span<=0L?0:checked((int)(Math.Max(0L,tile.ElevationRaw-world.SeaLevelRaw)*FoundationLandClimateResponse.Scale/span));
        return (commodity,FoundationLandClimateResponse.LimitStoneOutput(
            References.StoneYieldMicro,altitude,_projection!.GetSlope(i),tile.TemperatureRaw));
    }
}
