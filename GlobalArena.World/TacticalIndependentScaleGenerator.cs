using System;
using System.Collections.Generic;
using System.Linq;

namespace GlobalArena.World;

/// <summary>Independent-scale experimental candidate; no canonical world changes.</summary>
public static class TacticalIndependentScaleGenerator
{
    // Independent RNG domains: changing one band cannot change the others' counts.
    public static (int Macro, int Medium, int Micro) GetCounts(ulong seed)
    {
        ulong macroState = seed ^ 0xB5AD4ECEDA1CE2A9UL;
        ulong mediumState = seed ^ 0x5D953A4BFCD9937BUL;
        ulong microState = seed ^ 0xC2B2AE3D27D4EB4FUL;
        return ((int)(Next(ref macroState) * 11.0),
            20 + (int)(Next(ref mediumState) * 181.0),
            400 + (int)(Next(ref microState) * 3601.0));
    }

    public static (double Macro, double Medium, double Micro) GetIntensity(ulong seed)
    {
        ulong a = seed ^ 0xA24BAED4963EE407UL;
        ulong b = seed ^ 0x9FB21C651E98DF25UL;
        ulong c = seed ^ 0xD6E8FEB86659FD93UL;
        return (0.70 + 0.60 * Next(ref a),
                0.70 + 0.60 * Next(ref b),
                0.70 + 0.60 * Next(ref c));
    }

    public static IReadOnlyList<long> Generate(StrategicSphericalGeometry geometry, ulong seed)
    {
        return GenerateWeighted(geometry, seed, 1.0, 1.0, 1.0);
    }

    public static IReadOnlyList<long> GenerateWeighted(StrategicSphericalGeometry geometry, ulong seed, double macroWeight, double mediumWeight, double microWeight)
        => GenerateCore(geometry, seed, macroWeight, mediumWeight, microWeight, false, false);

    internal static IReadOnlyList<long> GenerateForAudit(StrategicSphericalGeometry geometry, ulong seed, double macroWeight, double mediumWeight, double microWeight, bool smoothRange, bool broadMacro)
        => GenerateCore(geometry, seed, macroWeight, mediumWeight, microWeight, smoothRange, broadMacro);

    private static IReadOnlyList<long> GenerateCore(StrategicSphericalGeometry geometry, ulong seed, double macroWeight, double mediumWeight, double microWeight, bool smoothRange, bool broadMacro)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var evaluate=CreateSampler(macroWeight,mediumWeight,microWeight,seed,smoothRange,broadMacro);
        return Array.AsReadOnly(geometry.Cells.Select(c=>evaluate(c.Center)).ToArray());
    }

    // One immutable seeded field, evaluated at any spherical point. No
    // independent randomness or rescaling for cells, vertices or edges.
    internal static Func<SphericalPoint3,long> CreateSampler(double macroWeight,double mediumWeight,double microWeight,ulong seed,bool smoothRange,bool broadMacro)
    {
        var raw=CreateRawSampler(macroWeight,mediumWeight,microWeight,seed,broadMacro);
        return p=>
        {
            double combined=raw(p);
            double bounded=smoothRange?combined/Math.Sqrt(1.0+combined*combined):Math.Clamp(combined,-1.0,1.0);
            return (long)Math.Round(bounded*1_000_000.0,MidpointRounding.AwayFromZero);
        };
    }

    // Compact summit profiles: equal peak and support endpoint, zero
    // boundary slope. The pointed profile has nonzero radial slope at
    // the apex; the rounded profile retains the historical polynomial.
    public static double SummitKernel(double ratio,bool pointed)
    {
        if(ratio>=1d)return 0d;
        double t=1d-ratio*ratio;
        double smooth=t*t*(3d-2d*t);
        return pointed?(smooth+(1d-ratio)*t)*.5d:smooth;
    }

    // Exact audit reference: switch only the candidate lookup, never
    // the seed, kernel or floating-point accumulation order.
    public static Func<SphericalPoint3,double> CreateRawSamplerForAudit(ulong seed,bool indexed,bool broadMacro,bool includeMacro,bool diffuseDepressions,int microCountMultiplier,bool diverseSummits=false,bool geologicalHistory=false,bool compactMicroRelief=false)
        =>CreateRawSampler(1.5,2,3,seed,broadMacro,includeMacro,diffuseDepressions,microCountMultiplier,useSupportIndex:indexed,diverseSummits:diverseSummits,geologicalHistory:geologicalHistory,compactMicroRelief:compactMicroRelief);

    internal static Func<SphericalPoint3,double> CreateRawSampler(double macroWeight,double mediumWeight,double microWeight,ulong seed,bool broadMacro,bool includeMacro=true,bool diffuseDepressions=false,int microCountMultiplier=1,Func<SphericalPoint3,double>? fineRetention=null,bool useSupportIndex=true,Func<SphericalPoint3,double>? detailGain=null,bool diverseSummits=false,bool geologicalHistory=false,bool compactMicroRelief=false)
    {
        if(compactMicroRelief&&(!geologicalHistory||microCountMultiplier!=2))
            throw new ArgumentException("Compact micro relief requires the chronological dense micro band.");
        if (!double.IsFinite(macroWeight) || !double.IsFinite(mediumWeight) || !double.IsFinite(microWeight) || macroWeight <= 0 || mediumWeight <= 0 || microWeight <= 0) throw new ArgumentOutOfRangeException(nameof(macroWeight));
        if(microCountMultiplier is <1 or >2)throw new ArgumentOutOfRangeException(nameof(microCountMultiplier));
        var originalCounts = GetCounts(seed);
        var counts=(Macro:originalCounts.Macro,Medium:originalCounts.Medium,Micro:checked(originalCounts.Micro*microCountMultiplier));
        int baseMicro=counts.Micro;
        int extraStart=checked(counts.Macro+counts.Medium+baseMicro);
        var localGain=compactMicroRelief?SuefRegionalMaturityLab.CreateRoughnessGain(seed):null;
        var intensities = GetIntensity(seed);
        ulong state = seed ^ 0xD1B54A32D192ED03UL;
        var impulses = new List<(double X, double Y, double Z, double Radius, double CosRadius, double Amplitude, int Band, int Phase)>();
        var summitStyles=new List<(int Kind,SphericalPoint3 Across)>();
        var history=new List<(SuefGeologicalHistory.Era Era,SphericalPoint3 Across,double AspectSquared)>();
        ulong historyDomain=seed^0x5E3D23A1B70F9C61UL;
        ulong historyOrientation=seed^0xDE2517C09B68FA43UL;
        // Independent domain: changing summit shapes cannot move or
        // redraw the original uplift/subsidence impulses.
        ulong summitState=seed^0x8F4A7C159E3779B9UL;
        for (int band = 0; band < 3; band++)
        {
            int count = band == 0 ? counts.Macro : band == 1 ? counts.Medium : checked(baseMicro*(compactMicroRelief?2:1));
            for (int j = 0; j < count; j++)
            {
                double longitude = 2.0 * Math.PI * Next(ref state);
                double z = 2.0 * Next(ref state) - 1.0;
                double planar = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
                double radius = band == 0 ? 0.48 + 0.80 * Next(ref state)
                    : band == 1 ? 0.11 + 0.30 * Next(ref state) : 0.024 + 0.090 * Next(ref state);
                // Append new foci within the small end of the existing micro band.
                // Preserve all original RNG draws and the macro/medium geometry.
                if(band==2&&j>=originalCounts.Micro)radius=0.024+(radius-0.024)*0.5;
                // Append a compact sub-band, without changing any original
                // impulses, their order, or their normalization. Half the
                // support radius resolves local terrain at G96.
                if(band==2&&j>=baseMicro)radius*=0.5d;
                double weight = band == 0 ? 0.73 : band == 1 ? 0.24 : 0.105;
                double sign = Next(ref state) < (band == 0 ? 0.50 : 0.50) ? -1.0 : 1.0;
                var amplitude = weight * sign * (0.35 + 0.65 * Next(ref state));
                if(diffuseDepressions)(amplitude,radius)=SuefDepressionProfile.Distribute(amplitude,radius);
                if(geologicalHistory)
                {
                    var era=SuefGeologicalHistory.EraAt(historyDomain,impulses.Count);
                    (amplitude,radius)=SuefGeologicalHistory.Weather(amplitude,radius,era);
                    SphericalPoint3 across=default;double aspect=1d;
                    if(band>0&&amplitude>0&&era!=SuefGeologicalHistory.Era.Ancient)
                    {
                        double angle=2*Math.PI*Next(ref historyOrientation);
                        double ca=Math.Cos(angle),sa=Math.Sin(angle);
                        double cl=Math.Cos(longitude),sl=Math.Sin(longitude);
                        across=new(-sl*ca-z*cl*sa,cl*ca-z*sl*sa,planar*sa);
                        // Recent folds span a range from radial to 2:1.
                        // Intermediate folds have partially relaxed.
                        aspect=1d+Next(ref historyOrientation)/(1d+(int)era);
                    }
                    history.Add((era,across,aspect*aspect));
                }
                int phase = 0; // one-pass candidate only
                impulses.Add((planar * Math.Cos(longitude), planar * Math.Sin(longitude), z,
                    radius, Math.Cos(radius), amplitude, band, phase));
                if(diverseSummits)
                {
                    int kind=band>0&&amplitude>0?(int)(3*Next(ref summitState)):0;
                    SphericalPoint3 across=default;
                    if(kind==2)
                    {
                        double angle=2*Math.PI*Next(ref summitState);
                        double ca=Math.Cos(angle),sa=Math.Sin(angle);
                        double cl=Math.Cos(longitude),sl=Math.Sin(longitude);
                        across=new(-sl*ca-z*cl*sa,cl*ca-z*sl*sa,planar*sa);
                    }
                    summitStyles.Add((kind,across));
                }
            }
        }
        // Build immutable Z slabs once, in original impulse order.
        // For unit vectors with angular distance <= r, coordinate
        // difference <= chord <= r. The original dot test has ample
        // numerical margin with 2r and one additional slab per side
        // (minimum generated radius 0.024). Broad exponential tails
        // have no compact support and must remain in every slab.
        int slabs=compactMicroRelief?128:64;
        int Slab(double z)=>Math.Clamp((int)((z+1.0)*(slabs/2.0)),0,slabs-1);
        var all=impulses.ToArray();
        var styles=summitStyles.ToArray();
        var aged=history.ToArray();
        int[] full=Enumerable.Range(0,all.Length).ToArray();
        int[][]? index=null;
        if(useSupportIndex)
        {
            var bins=Enumerable.Range(0,slabs).Select(_=>new List<int>()).ToArray();
            for(int i=0;i<all.Length;i++)
            {
                var impulse=all[i];
                if(!includeMacro&&impulse.Band==0)continue;
                int lo=0,hi=slabs-1;
                if(!(broadMacro&&impulse.Band==0))
                {
                    lo=Math.Max(0,Slab(impulse.Z-2*impulse.Radius)-1);
                    hi=Math.Min(slabs-1,Slab(impulse.Z+2*impulse.Radius)+1);
                }
                for(int bin=lo;bin<=hi;bin++)bins[bin].Add(i);
            }
            index=bins.Select(b=>b.ToArray()).ToArray();
        }
        return p =>
        {
            if(!p.IsValid)throw new ArgumentException("Elevation sample requires a unit sphere point.",nameof(p));
            double first = -0.08, second = 0.0;
            double retention=fineRetention?.Invoke(p)??1;
            double roughness=detailGain?.Invoke(p)??1;
            // Only added micro features receive the bounded regional
            // gain; its square root avoids the full 4x envelope contrast.
            double local=localGain is null?1d:Math.Sqrt(localGain(p));
            foreach (int i in index is null?full:index[Slab(p.Z)])
            {
                var impulse=all[i];
                if(!includeMacro&&impulse.Band==0)continue;
                double dot = Math.Clamp(p.X * impulse.X + p.Y * impulse.Y + p.Z * impulse.Z, -1.0, 1.0);
                double kernel;
                if (broadMacro && impulse.Band == 0)
                {
                    // A smooth spherical tail from each existing macro focus.
                    // No fourth band or per-tile noise. Same mapping at all resolutions.
                    kernel = Math.Exp(2.0 * (dot - 1.0) / (1.0 - impulse.CosRadius));
                }
                else
                {
                    if (dot <= impulse.CosRadius) continue;
                    double ratio = Math.Acos(dot) / impulse.Radius;
                    if(geologicalHistory)
                    {
                        var age=aged[i];
                        if(age.AspectSquared>1d)
                        {
                            double tangent=1d-dot*dot;
                            if(tangent>0d)
                            {
                                double across=p.X*age.Across.X+p.Y*age.Across.Y+p.Z*age.Across.Z;
                                ratio*=Math.Sqrt(1d+(age.AspectSquared-1d)*Math.Clamp(across*across/tangent,0d,1d));
                            }
                        }
                        kernel=SuefGeologicalHistory.Kernel(ratio,age.Era,impulse.Amplitude>0d);
                    }
                    else if(diverseSummits&&styles[i].Kind!=0)
                    {
                        var style=styles[i];
                        if(style.Kind==2)
                        {
                            // Contract the cross-ridge axis inside the
                            // original support: the existing spatial
                            // index remains conservative. Aspect 2:1.
                            double tangent=1d-dot*dot;
                            if(tangent>0d)
                            {
                                double across=p.X*style.Across.X+p.Y*style.Across.Y+p.Z*style.Across.Z;
                                ratio*=Math.Sqrt(1d+3d*Math.Clamp(across*across/tangent,0d,1d));
                            }
                        }
                        kernel=SummitKernel(ratio,true);
                    }
                    else
                    {
                        double t = Math.Clamp(1.0 - ratio * ratio, 0.0, 1.0);
                        kernel = t * t * (3.0 - 2.0 * t);
                    }
                }
                int total = impulse.Band == 0 ? counts.Macro : impulse.Band == 1 ? counts.Medium : counts.Micro;
                double norm = Math.Sqrt((impulse.Band == 0 ? 10.0 : impulse.Band == 1 ? 100.0 : 1000.0) / Math.Max(1, total));
                double intensity = impulse.Band == 0 ? intensities.Macro : impulse.Band == 1 ? intensities.Medium : intensities.Micro;
                double weightMultiplier = impulse.Band == 0 ? macroWeight : impulse.Band == 1 ? mediumWeight : microWeight;
                double contribution = weightMultiplier * norm * intensity * impulse.Amplitude * kernel;
                if(impulse.Band==2&&retention!=1)contribution*=retention;
                if(impulse.Band>0&&roughness!=1)contribution*=roughness;
                if(compactMicroRelief&&i>=extraStart)contribution*=local;
                if (impulse.Phase == 0) first += contribution; else second += contribution;
            }
            return first;
        };
    }

    private static double Next(ref ulong state)
    {
        unchecked
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong x = state;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (x >> 11) * (1.0 / 9007199254740992.0);
        }
    }
}
