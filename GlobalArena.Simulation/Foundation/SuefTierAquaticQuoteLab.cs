using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached aquatic quote inventory. The old edge/endpoint
/// identity is retained only where the selected tier reach is unique.
/// Natural water continuity is not land transfer or vessel permission.</summary>
internal sealed class SuefTierAquaticQuoteLab
{
    internal sealed record Reach(StrategicEdgeId Edge,int From,int To,StrategicVertexId FromVertex,
        StrategicVertexId ToVertex,long Flow,long Head,FoundationRiverDirectionalRate Rate,ulong Capacity)
    {
        internal SuefRiverHydraulicGeometry.Reading? Geometry {get;init;}
        internal int ThermalAvailabilityMicro {get;init;}
        internal StrategicCellId? OwnBank {get;init;}
    }
    internal sealed record Bank(StrategicCellId Cell,StrategicEdgeId Edge,ulong Rate);
    internal IReadOnlyDictionary<StrategicEdgeId,Reach> Reaches {get;}
    internal IReadOnlyList<Bank> Banks {get;}
    internal IReadOnlyList<StrategicEdgeId> Unsupported {get;}
    internal IReadOnlySet<StrategicEdgeId> WaterBorders {get;}
    internal IReadOnlySet<StrategicEdgeId> DiscontinuousBorders {get;}
    private readonly StrategicTopology _topology;
    private readonly SuefRecomposedFaultGeographyLab.Reading _geography;
    private readonly IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> _soil;
    private readonly IReadOnlySet<StrategicCellId> _lakes;
    private readonly ulong _seaRate;

    internal SuefTierAquaticQuoteLab(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefTierRetentionFootprintLab.Result retention,
        SuefTierRiverMaterializationLab.Result rivers,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,
        SuefNaturalOpeningPolicy policy,SuefGeometricWater.Reading? geometric=null,
        IReadOnlyDictionary<int,SuefRiverHydraulicGeometry.Reading>? riverGeometry=null,
        bool allowVerifiedTierHydrology=false)
    {
        _topology=topology;_geography=geography;_soil=soil;_seaRate=policy.SeaRate;
        _lakes=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).Select(r=>r.Cell).ToHashSet();
        int I(ulong id)=>checked((int)id-1);
        var water=SuefTierOpenWaterContactLab.Read(topology,relief,geography,retention,soil);
        // Preserve ordinary abstract links. A discontinuous boundary
        // cannot provide direct still-water passage over a dry wall or
        // between unequal levels; land access remains separately quoted.
        DiscontinuousBorders=water.Where(w=>geometric is null?
            w.Split&&(!w.EqualDatum||!w.SharedWetContact):
            !geometric.Borders[w.Edge].DirectPassage).Select(w=>w.Edge).ToHashSet();
        WaterBorders=water.Where(w=>!DiscontinuousBorders.Contains(w.Edge)).Select(w=>w.Edge).ToHashSet();
        var reaches=new Dictionary<StrategicEdgeId,Reach>();var banks=new List<Bank>();var unsupported=new List<StrategicEdgeId>();
        foreach(var group in rivers.Rivers.GroupBy(r=>r.Edge!.Value))
        {
            var e=topology.Edges[I(group.Key.Value)];
            if(!e.IncidentCellIds.All(Land))continue;
            if(group.Count()!=1){unsupported.Add(e.Id);continue;}
            var selected=group.Single();
            StrategicCellId? ownBank=null;
            if(relief.IsSplit(e.Id))
            {
                if(!allowVerifiedTierHydrology||
                    (ownBank=SuefTierRiverMaterializationLab.VerifiedOwnBank(e,selected,geography.Graph)) is null)
                {unsupported.Add(e.Id);continue;}
            }
            var f=selected.Flow;
            var a=geography.Graph.Nodes[f.From];var b=geography.Graph.Nodes[f.To];
            long head=checked(geography.Drainage.EscapeLevels[f.From]-geography.Drainage.EscapeLevels[f.To]);
            if(head<0||!a.Vertex.IsValid||!b.Vertex.IsValid){unsupported.Add(e.Id);continue;}
            double temp=e.IncidentCellIds.Sum(c=>geography.Tiles[I(c.Value)].TemperatureRaw)/2.0;
            int availability=FoundationFineRiverThermalNavigation.AvailabilityMicro(temp,f.Raw);
            if(availability==0)continue;
            var measured=riverGeometry is null?(SuefRiverHydraulicGeometry.Reading?)null:riverGeometry[f.Link];
            // Head response uses the same law, now evaluated at the
            // gradient over one canonical GA length rather than assuming
            // every logical reach has the same physical length.
            long normalizedHead=measured?.UnitLengthHeadSumRaw??head;
            var rate=FoundationRiverDirectionalFreightPreview.Quote(policy.SeaRate,normalizedHead);
            ulong extra=FoundationRiverDirectionalFreightPreview.ProceduralExcess(f.Raw,normalizedHead,availability,policy.SeaRate);
            rate=new(checked(rate.DownstreamUnitCostMicro+extra),checked(rate.UpstreamUnitCostMicro+extra));
            reaches.Add(e.Id,new(e.Id,f.From,f.To,a.Vertex,b.Vertex,f.Raw,head,rate,
                FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(f.Raw,policy.RiverReferenceFlow,policy.RiverReferenceCargo))
                {Geometry=measured,ThermalAvailabilityMicro=availability,OwnBank=ownBank});
            foreach(var c in e.IncidentCellIds.Where(c=>ownBank is null||c==ownBank.Value))
            {
                var p=relief.Bank(e.Id,c);
                long approach=Enumerable.Range(1,3).Min(i=>Math.Abs(p.At(i)-relief.Center(c)));
                banks.Add(new(c,e.Id,policy.Operating.Access(geography.Tiles[I(c.Value)].TemperatureRaw,
                    soil[I(c.Value)].EffectiveMoistureRaw,approach)));
            }
        }
        Reaches=new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,Reach>(reaches);
        Banks=Array.AsReadOnly(banks.ToArray());Unsupported=Array.AsReadOnly(unsupported.ToArray());
    }

    internal ulong SeaRate=>_seaRate;
    private bool Land(StrategicCellId c)=>c.IsValid&&c.Value<=(ulong)_soil.Count&&
        SuefTerrainClassifier.Surface(_soil[checked((int)c.Value-1)].Terrain)==FoundationFineSurfaceKind.Land;
    private bool Open(StrategicCellId c)=>c.IsValid&&c.Value<=(ulong)_soil.Count&&
        SuefTerrainClassifier.Surface(_soil[checked((int)c.Value-1)].Terrain)==FoundationFineSurfaceKind.OpenWater;

    internal bool IsPotentialAccess(FoundationAquaticBankAccess access)
    {
        if(!Land(access.Land)||access.Water.Ordinal==0UL)return false;
        return access.Water.Kind switch
        {
            FoundationAquaticLocationKind.SeaTile=>Open(new(access.Water.Ordinal))&&
                _topology.Cells[checked((int)access.Land.Value-1)].AdjacentCellIds.Contains(new StrategicCellId(access.Water.Ordinal)),
            FoundationAquaticLocationKind.RiverEdge=>Reaches.TryGetValue(new(access.Water.Ordinal),out var reach)&&
                (reach.OwnBank is null||reach.OwnBank.Value==access.Land)&&
                _topology.Edges[checked((int)access.Water.Ordinal-1)].IncidentCellIds.Contains(access.Land),
            _=>false
        };
    }

    // The physical witness comes from actual hydraulic tier-node contact,
    // not just a shared spherical vertex. Translate to an existing half
    // reach only after continuity has been established.
    internal SuefAquaticJoinObservation? ObserveJoin(FoundationAquaticLocation a,FoundationAquaticLocation b)
    {
        if(a==b||a.Ordinal==0UL||b.Ordinal==0UL||
            !Enum.IsDefined(a.Kind)||!Enum.IsDefined(b.Kind))return null;
        bool aw=a.Kind==FoundationAquaticLocationKind.SeaTile,bw=b.Kind==FoundationAquaticLocationKind.SeaTile;
        if(aw&&bw)
        {
            var left=new StrategicCellId(a.Ordinal);var right=new StrategicCellId(b.Ordinal);
            if(!Open(left)||!Open(right))return null;
            var e=_topology.Cells[checked((int)left.Value-1)].IncidentEdgeIds.FirstOrDefault(id=>
                _topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Contains(right));
            if(!e.IsValid||!WaterBorders.Contains(e))return null;
            return new(null,new PhysicalTacticalEdgeId(_topology.Parameters,e),
                Array.Empty<FoundationRiverHalfReachKey>());
        }
        Reach? ar=aw?null:Reaches.GetValueOrDefault(new StrategicEdgeId(a.Ordinal));
        Reach? br=bw?null:Reaches.GetValueOrDefault(new StrategicEdgeId(b.Ordinal));
        if((!aw&&ar is null)||(!bw&&br is null))return null;
        int junction;
        if(ar is not null&&br is not null)
        {
            if(ar.From==br.From||ar.From==br.To)junction=ar.From;
            else if(ar.To==br.From||ar.To==br.To)junction=ar.To;
            else return null;
        }
        else
        {
            var r=ar??br!;var tile=new StrategicCellId(aw?a.Ordinal:b.Ordinal);
            if(!Open(tile))return null;
            var corners=_geography.Graph.CornerNodes!;
            if(corners.TryGetValue((r.ToVertex,tile),out int t)&&t==r.To)junction=r.To;
            else if(_lakes.Contains(tile)&&corners.TryGetValue((r.FromVertex,tile),out t)&&t==r.From)junction=r.From;
            else return null;
        }
        var vertex=_geography.Graph.Nodes[junction].Vertex;
        if(!vertex.IsValid)throw new InvalidOperationException("Missing physical river junction.");
        var halves=new[]{ar,br}.OfType<Reach>().OrderBy(r=>r.Edge.Value)
            .Select(r=>new FoundationRiverHalfReachKey(r.Edge,vertex)).ToArray();
        return new(vertex,null,Array.AsReadOnly(halves));
    }

    internal FoundationRiverDirectionalRate? Join(FoundationAquaticLocation a,FoundationAquaticLocation b)
    {
        var join=ObserveJoin(a,b);
        if(join is null)return null;
        ulong Half(FoundationAquaticLocation at,bool leaving)
        {
            if(at.Kind==FoundationAquaticLocationKind.SeaTile)return _seaRate;
            var r=Reaches[new StrategicEdgeId(at.Ordinal)];
            bool downstream=leaving?join.Junction==r.ToVertex:join.Junction==r.FromVertex;
            return downstream?r.Rate.DownstreamUnitCostMicro:r.Rate.UpstreamUnitCostMicro;
        }
        return new(checked(Half(a,true)+Half(b,false)),checked(Half(b,true)+Half(a,false)));
    }
}
