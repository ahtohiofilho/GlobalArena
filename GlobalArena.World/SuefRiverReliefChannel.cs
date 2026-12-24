namespace GlobalArena.World;

// Bounded local mesh refinement of an already calibrated transverse
// section. No new drainage solve, resource or terrain classification.
// The original fan remains the physical world/state authority.
public static class SuefRiverReliefChannel
{
    public readonly record struct Station(decimal FirstShoulder,decimal SecondShoulder,
        decimal FirstWater,decimal SecondWater,decimal WaterDropRaw,decimal BedDropRaw);
    public sealed record Profile(StrategicCellId First,StrategicCellId Second,
        IReadOnlyList<Station> Stations)
    {
        public decimal Shoulder(StrategicCellId cell,int index)=>cell==First?
            Stations[index].FirstShoulder:cell==Second?Stations[index].SecondShoulder:
            throw new ArgumentException("Foreign channel bank.");
        public decimal WaterFraction(StrategicCellId cell,int index)=>cell==First?
            Stations[index].FirstWater:cell==Second?Stations[index].SecondWater:
            throw new ArgumentException("Foreign channel bank.");
    }

    public static Station FromSample(SuefRiverTransverseGeometry.Sample sample)
    {
        if(!sample.WithinApproachSpan||sample.DepthMicro<=0||
            sample.FirstWidthMicro<=0||sample.SecondWidthMicro<=0)
            throw new ArgumentException("Require a calibrated section within both banks.");
        decimal a=(decimal)sample.FirstWidthMicro/sample.First.RunMicro;
        decimal b=(decimal)sample.SecondWidthMicro/sample.Second.RunMicro;
        decimal riseA=a*sample.First.RiseRaw,riseB=b*sample.Second.RiseRaw;
        // Both shoulders stay on the original fan. A downhill shoulder
        // lowers the common waterline instead of creating a floating strip
        // or raising the bank. Retain the calibrated depth below that line.
        decimal drop=Math.Max(0m,Math.Max(-riseA,-riseB));
        decimal bed=drop+sample.DepthMicro;
        // Group the shoulder clearance first. Since drop >= -riseA/B,
        // each clearance is nonnegative and an exactly level shoulder
        // returns exactly 1. Adding the rise to the already rounded
        // bed could otherwise produce a fraction slightly above one.
        decimal clearanceA=drop+riseA,clearanceB=drop+riseB;
        return new(a,b,sample.DepthMicro/(sample.DepthMicro+clearanceA),
            sample.DepthMicro/(sample.DepthMicro+clearanceB),drop,bed);
    }

    // One common water/bed level at a junction, and one radial shoulder
    // per incident cell. Mean of the existing adjacent samples, not a
    // new width law. All input comes from the disclosed local fan.
    public readonly record struct CornerBank(StrategicCellId Cell,decimal Shoulder,long RiseRaw);
    public readonly record struct BankStation(decimal Shoulder,decimal WaterFraction,decimal WaterDropRaw,decimal BedDropRaw);
    public static IReadOnlyDictionary<StrategicCellId,BankStation> Join(
        IReadOnlyList<CornerBank> banks,IReadOnlyList<decimal> depths)
    {
        if(banks.Count!=3||banks.Select(b=>b.Cell).Distinct().Count()!=3||
            banks.Any(b=>b.Shoulder<=0m||b.Shoulder>1m)||depths.Count<2||depths.Any(d=>d<=0m))
            throw new ArgumentException("Require three intact corner banks and connected positive sections.");
        decimal depth=depths.Average();
        decimal drop=Math.Max(0m,banks.Max(b=>-b.Shoulder*b.RiseRaw));
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId,BankStation>(
            banks.ToDictionary(b=>b.Cell,b=>new BankStation(b.Shoulder,
                depth/(depth+(drop+b.Shoulder*b.RiseRaw)),drop,drop+depth)));
    }

    // Local shore join, independent of the direction of flow. The
    // receiving radial ray crosses the existing water plane; extend
    // the short cap by the adjacent channel radius, not a fixed distance.
    // Preserve the water plane and the calibrated dry-bank shoulders.
    public static IReadOnlyDictionary<StrategicCellId,BankStation> JoinShore(
        IReadOnlyList<CornerBank> dry,CornerBank body,long cornerRaw,decimal levelRaw,decimal depth)
    {
        if(dry.Count!=2||dry.Select(b=>b.Cell).Append(body.Cell).Distinct().Count()!=3||
            dry.Any(b=>b.Shoulder<=0m||b.Shoulder>1m)||body.Shoulder<=0m||body.Shoulder>1m||
            depth<=0m||cornerRaw+(decimal)body.RiseRaw>=levelRaw)
            throw new ArgumentException("Require two dry banks and a wet radial center.");
        // The nominal land/water vertex is not necessarily the shore.
        // Do not lower its waterline to a distant body plane: that
        // would squeeze the dry-bank width before contact with water.
        // Apply the ordinary junction clearance; the receiving-side
        // approach will meet the actual water plane at the physical shore.
        decimal drop=Math.Max(0m,dry.Max(b=>-b.Shoulder*b.RiseRaw));
        var rows=new Dictionary<StrategicCellId,BankStation>();
        foreach(var b in dry)
        {
            decimal clearance=drop+b.Shoulder*b.RiseRaw;
            rows.Add(b.Cell,new(b.Shoulder,depth/(depth+clearance),drop,drop+depth));
        }
        decimal shore=cornerRaw>levelRaw?(cornerRaw-levelRaw)/-(decimal)body.RiseRaw:0m;
        decimal widthBody=Math.Min(1m,shore+body.Shoulder);
        // The wet lip can be submerged. The renderer keeps that lip
        // at its terrain height and clips the new surface against the
        // original wet half-plane, so it never paints a second lake.
        decimal room=drop+widthBody*body.RiseRaw;
        rows.Add(body.Cell,new(widthBody,room<=0m?1m:depth/(depth+room),drop,drop+depth));
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId,BankStation>(rows);
    }

    // Barycentric coordinates in a receiving fan quarter: origin O,
    // radial center C, and outer quarter endpoint E. Preserve lateral
    // offset from the approach cap P towards the physical shoreline,
    // constrained only by the existing triangle. If necessary, follow
    // P-C instead. No new width or shore threshold.
    public readonly record struct ShoreCrossing(double Radial,double Lateral);
    public static ShoreCrossing ApproachCrossing(double corner,double center,double outer,double level,double cap)
    {
        if(!(corner>level&&center<level&&cap>0d&&cap<=1d))
            throw new ArgumentException("Require a dry corner, wet center and positive quarter cap.");
        double p=corner+(outer-corner)*cap;
        if(p<=level)return new(0d,cap); // cap already reaches the wet side
        double s=(p-level)/(corner-center);
        if(s+cap<=1d)return new(s,cap);
        s=(p-level)/(p-center);
        return new(s,cap*(1d-s));
    }

    // A cap tapers over the actual calibrated shoulder radius, bounded
    // by the existing end quarter. Shared by inland and shore corners.
    public static double CapFraction(double radius,double edgeRun)
    {
        if(!double.IsFinite(radius)||!double.IsFinite(edgeRun)||radius<=0d||edgeRun<=0d)
            throw new ArgumentException("Require positive finite shoulder radius and edge run.");
        return Math.Min(.25d,radius/edgeRun);
    }

    internal static Profile? Read(StrategicEdge edge,SuefRiverTransverseGeometry.Reach section)
    {
        if(edge.IncidentCellIds.Count!=2||!section.WithinApproachSpan||
            section.Samples.Count!=3||!section.Samples.Select(s=>s.Index).SequenceEqual(new[]{1,2,3}))
            return null;
        // Return to the original shared corner at both ends. This avoids
        // changing other fan sectors or inventing a separate junction mesh.
        var stations=new Station[5];
        foreach(var sample in section.Samples)stations[sample.Index]=FromSample(sample);
        return new(edge.IncidentCellIds[0],edge.IncidentCellIds[1],Array.AsReadOnly(stations));
    }
}
