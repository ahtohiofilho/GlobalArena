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
