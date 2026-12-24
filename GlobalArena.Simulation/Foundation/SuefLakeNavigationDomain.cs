using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached capacity consumer, not a route graph or admission rule.
// Keep existing whole-edge resources only where their entire domain
// remains fluvial. Mixed edges require a separate composition contract.
internal static class SuefLakeNavigationDomain
{
    internal enum Status { RiverReference,WaterDomain,Uncalibrated,OutsideApproach,Frozen,UnresolvedWidth }
    internal sealed record RiverSpan(SuefLakeRiverRegimes.Span Span,Status State,long? WidthPico,ulong? ReferenceCargo);
    internal sealed record Reach(int Link,IReadOnlyList<RiverSpan> Spans,bool WholeEdgeCompatible,
        ulong? WholeEdgeReferenceCargo);
    internal sealed record LakeCut(SuefLakeWetFaceGeometry.Contact Contact,bool Open,
        bool NominalWaterPair,long? WidthPico,ulong? ReferenceCargo);
    internal sealed record Reading(IReadOnlyList<Reach> Reaches,IReadOnlyList<LakeCut> LakeCuts);

    internal static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate,
        SuefLakeRiverRegimes.Reading regimes,SuefLakeWetFaceGeometry.Reading geometry)
    {
        var calibration=world.CalibratedAquatic;
        var selected=candidate.Consumers.Rivers.Rivers.ToDictionary(r=>r.Flow.Link);
        var rows=new List<Reach>();
        foreach(var row in regimes.Reaches)
        {
            var edge=world.Topology.Edges[checked((int)selected[row.Link].Edge!.Value.Value-1)];
            double temperature=edge.IncidentCellIds.Sum(c=>world.Geography.Tiles[checked((int)c.Value-1)].TemperatureRaw)/2.0;
            int thermal=FoundationFineRiverThermalNavigation.AvailabilityMicro(temperature,row.RoutedFlowRaw);
            var spans=new List<RiverSpan>();
            foreach(var segment in row.Segments)
            {
                Status state;long? width=null;ulong? cargo=null;
                if(segment.Span.Regime!=SuefLakeRiverRegimes.Domain.River)state=Status.WaterDomain;
                else if(calibration is null||segment.Samples.Count==0)state=Status.Uncalibrated;
                else if(segment.Samples.Any(s=>!s.WithinApproachSpan))state=Status.OutsideApproach;
                else if(thermal==0)state=Status.Frozen;
                else if(segment.LimitingSample is not { } limiting||limiting.Section.EffectiveWidthPico is not >0L)
                    state=Status.UnresolvedWidth;
                else
                {
                    state=Status.RiverReference;width=limiting.Section.EffectiveWidthPico;
                    cargo=SuefAquaticWidthCapacity.ForPreciseSection(limiting.Section,calibration.CargoPerGaWidth);
                }
                spans.Add(new(segment.Span,state,width,cargo));
            }
            bool compatible=spans.Count==1&&spans[0].State==Status.RiverReference&&
                edge.IncidentCellIds.All(c=>SuefTerrainClassifier.Surface(candidate.Consumers.Soil[checked((int)c.Value-1)].Terrain)
                    ==FoundationFineSurfaceKind.Land);
            rows.Add(new(row.Link,spans.AsReadOnly(),compatible,compatible?spans[0].ReferenceCargo:null));
        }

        var cuts=new List<LakeCut>();
        bool OpenTile(StrategicCellId c)=>SuefTerrainClassifier.Surface(candidate.Consumers.Soil[checked((int)c.Value-1)].Terrain)
            ==FoundationFineSurfaceKind.OpenWater;
        foreach(var contact in geometry.Contacts)
        {
            var a=geometry.Faces[new(contact.First,contact.Edge,contact.Quarter)];
            var b=geometry.Faces[new(contact.Second,contact.Edge,contact.Quarter)];
            bool open=!a.Frozen&&!b.Frozen;
            long? width=open?contact.Cut.EffectiveWidthPico:null;
            ulong? cargo=open&&calibration is not null&&width is >0L?
                SuefAquaticWidthCapacity.ForPreciseSection(contact.Cut,calibration.CargoPerGaWidth):null;
            cuts.Add(new(contact,open,OpenTile(contact.First)&&OpenTile(contact.Second),width,cargo));
        }
        return new(rows.AsReadOnly(),cuts.AsReadOnly());
    }
}
