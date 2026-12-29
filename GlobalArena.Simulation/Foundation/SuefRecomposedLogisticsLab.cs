using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached natural logistics and military effort from the same
/// recomposed surface and soil used by primary production. Unresolved
/// contacts are explicit integration blockers, not gameplay prohibitions.</summary>
internal static class SuefRecomposedLogisticsLab
{
    internal sealed record Quote(StrategicEdgeId Edge,ulong Rate,ulong Capital,ulong? GroundEffort,
        ulong Cargo,long RiverFlow,long ResistanceRaw,long WallRaw)
    {
        internal SuefGeometricCrossing.Reading? GroundGeometry {get;init;}
    }
    internal sealed record Result(IReadOnlyList<Quote> Quotes,IReadOnlyList<StrategicEdgeId> UnresolvedCoasts,
        IReadOnlyList<StrategicEdgeId> ParallelRivers,int SplitRiverEdges)
    {
        internal int RecessedShoreQuotes {get;init;}
        internal int RecoveredCoasts {get;init;}
    }

    internal static Result Read(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefTierRetentionFootprintLab.Result retention,
        SuefTierRiverMaterializationLab.Result rivers,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,
        SuefNaturalOpeningPolicy policy,long reference,StrategicSphericalGeometry? geometric=null)
    {
        if(reference<=0||soil.Count!=topology.Cells.Count||geography.Tiles.Count!=soil.Count||
            !policy.Operating.SampledCrossingRelief||!policy.Construction.SampledLandRelief||
            policy.GroundCapitalReferenceMoneyMicro==0UL)
            throw new ArgumentException("Require matching sampled physical inputs.");
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var river= rivers.Rivers.ToLookup(r=>r.Edge!.Value);
        var lake=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var level=retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var quotes=new List<Quote>();var unresolved=new List<StrategicEdgeId>();var parallel=new List<StrategicEdgeId>();
        int splitRiver=0,recessed=0,recovered=0;
        foreach(var e in topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            var ta=geography.Tiles[I(a)];var tb=geography.Tiles[I(b)];
            var ma=soil[I(a)];var mb=soil[I(b)];
            var sa=SuefTerrainClassifier.Surface(ma.Terrain);var sb=SuefTerrainClassifier.Surface(mb.Terrain);
            if(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land)
            {
                var reaches=river[e.Id].ToArray();
                if(reaches.Length>1){parallel.Add(e.Id);continue;}
                long flow=reaches.Length==0?0:reaches[0].Flow.Raw;
                if(flow>0&&relief.IsSplit(e.Id))splitRiver++;
                SuefGeometricCrossing.Reading? measured=geometric is null?null:
                    SuefGeometricCrossing.Ground(geometric,relief,a,b,e.Id,e.IncidentVertexIds[0],e.IncidentVertexIds[1],reference);
                SuefFaultQuadraticResistance.Reading r=measured.HasValue?default:
                    SuefFaultQuadraticResistance.Ground(relief.Bank(e.Id,a),relief.Bank(e.Id,b),
                        relief.Center(a),relief.Center(b),reference);
                var q=measured is { } crossing?
                    SuefFaultLogisticsQuoteLab.Ground(policy.Operating,policy.Construction,crossing,reference,
                        ta.TemperatureRaw,ma.EffectiveMoistureRaw,tb.TemperatureRaw,mb.EffectiveMoistureRaw,flow):
                    SuefFaultLogisticsQuoteLab.Ground(policy.Operating,policy.Construction,r,
                        ta.TemperatureRaw,ma.EffectiveMoistureRaw,tb.TemperatureRaw,mb.EffectiveMoistureRaw,flow);
                ulong channel=policy.FlowDependentCrossingEffort?
                    SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(policy.Operating.Transverse(flow),policy.Operating.LandBaseMicro):
                    flow>0?1_000_000UL:0UL;
                ulong effort=SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(q.NonChannelRate,policy.Operating.LandBaseMicro,
                    FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw),
                    FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw),channel);
                quotes.Add(new Quote(e.Id,q.Rate,policy.GroundCapitalReferenceMoneyMicro??q.CapitalReference,effort,policy.GroundCargo,flow,
                    measured?.ResistanceRaw(reference)??r.ResistanceRaw,measured?.WallRaw??r.WallRaw){GroundGeometry=measured});
            }
            else if((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater))
            {
                var dry=sa==FoundationFineSurfaceKind.Land?a:b;var wet=dry==a?b:a;
                var p=relief.Bank(e.Id,dry);var w=relief.Bank(e.Id,wet);
                var tile=geography.Tiles[I(dry)];var m=soil[I(dry)];
                SuefFaultQuadraticResistance.Reading? r;
                if(!relief.IsSplit(e.Id))
                {
                    // Exact existing ordinary coast approach contract.
                    int sample=Enumerable.Range(1,3).OrderBy(i=>Math.Abs(p.At(i)-relief.Center(dry))).First();
                    r=new(sample,Math.Abs(p.At(sample)-relief.Center(dry)),0,0);
                }
                else
                {
                    // Use actual receiving water datum, not ocean datum
                    // for a retained inland lake. Floor to whole raw units
                    // in the existing height-index representation.
                    long water=geography.Ocean.Contains(wet)?geography.SeaLevelRaw:
                        checked((long)Math.Floor(level[lake[wet].Basin]/2m));
                    if(relief.Center(wet)>water){unresolved.Add(e.Id);continue;}
                    bool hadDirect=SuefFaultQuadraticResistance.Coast(p,w,relief.Center(dry),water,reference).HasValue;
                    var shore=SuefFaultQuadraticResistance.CoastViaWaterFan(p,w,relief.Center(dry),
                        relief.Center(wet),water,reference);
                    r=shore.Crossing;
                    if(shore.WetApproachRaw>0)recessed++;
                    if(!hadDirect)recovered++;
                }
                if(!r.HasValue){unresolved.Add(e.Id);continue;}
                ulong rate=SuefFaultLogisticsQuoteLab.Coast(policy.Operating,r.Value,tile.TemperatureRaw,m.EffectiveMoistureRaw);
                quotes.Add(new(e.Id,rate,policy.Construction.CoastBaseCostMoneyMicro,null,policy.CoastCargo,
                    0,r.Value.ResistanceRaw,r.Value.WallRaw));
            }
        }
        return new(Array.AsReadOnly(quotes.ToArray()),Array.AsReadOnly(unresolved.ToArray()),
            Array.AsReadOnly(parallel.ToArray()),splitRiver){RecessedShoreQuotes=recessed,RecoveredCoasts=recovered};
    }
}
