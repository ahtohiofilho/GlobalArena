namespace GlobalArena.World;

/// <summary>Detached comparison to the October 14 strategic preview.
/// The historical raw radial field is recovered, not a historical save recipe.
/// All fine-scale consumers sample a common continuous spherical field.</summary>
public static class SuefHistoricalTerrainAudit
{
    public enum Mode { Current, HistoricalRadial, HistoricalWithDetail, DiffuseDepressions, DenseMicroRelief, DenseMicroReliefTighterRivers, DenseMicroReliefMountains, DenseMicroReliefHighMountains, DenseMicroReliefMountainRidges, DenseMicroReliefVolcanic, DenseMicroReliefCalibrated, DenseMicroReliefEquilibrium, DenseMicroReliefMatured, DenseMicroReliefEffectiveMoisture, DenseMicroReliefConnectedOcean, DenseMicroReliefSparseRivers }

    public static SuefEdgeDrainageCandidate Generate(StrategicTopology topology,ulong seed,Mode mode,int landTargetPercent=35,
        SuefRetentionProjectionProfile? maturationRetention=null,long? maturationLossRaw=null,bool reuseMaturationSamples=true,
        SuefPlanetMorphologyLab.Model? morphology=null,bool broadRegionalMaturity=false,bool reuseControlMoisture=true,bool regionalRoughness=false,bool compactMicroRelief=false,bool reuseDatumCenters=true)
    {
        ArgumentNullException.ThrowIfNull(topology);
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        if(morphology.HasValue&&mode is not (Mode.DenseMicroReliefConnectedOcean or Mode.DenseMicroReliefSparseRivers))
            throw new ArgumentException("Morphology comparison requires the complete connected-ocean physical pipeline.");
        if((broadRegionalMaturity||regionalRoughness)&&!morphology.HasValue)
            throw new ArgumentException("Regional relief is an explicit morphology audit only.");
        if(broadRegionalMaturity&&regionalRoughness)
            throw new ArgumentException("Compare regional relief mechanisms independently.");
        if(compactMicroRelief&&(morphology!=SuefPlanetMorphologyLab.Model.GeologicalHistory||broadRegionalMaturity||regionalRoughness))
            throw new ArgumentException("Compare compact chronological micro relief independently.");
        T Phase<T>(string name,Func<T> action)
        {
            using var timing=SuefPreparationProfiler.Measure(name);
            return action();
        }
        // Only the opt-in comparison uses the relaxed continuous parent.
        // Ordinary CurrentParent still follows the historical arithmetic.
        Func<SphericalPoint3,double>? alternative=null;
        if(morphology is { } model)
        {
            if(compactMicroRelief)alternative=SuefPlanetMorphologyLab.CreateSampler(seed,model,null,compactMicroRelief:true);
            else if(regionalRoughness)alternative=SuefRegionalMaturityLab.CreateRoughnessSampler(seed,model);
            else if(broadRegionalMaturity)alternative=SuefRegionalMaturityLab.CreateSampler(seed,model);
            else if(model!=SuefPlanetMorphologyLab.Model.CurrentParent)
                alternative=SuefPlanetMorphologyLab.CreateSampler(seed,model);
        }
        // Sparse rivers changes only the gameplay selection in SuefNewGame.
        if(mode==Mode.DenseMicroReliefSparseRivers)mode=Mode.DenseMicroReliefConnectedOcean;
        // Both variants start from the same dense procedural field.
        bool ridges=mode==Mode.DenseMicroReliefMountainRidges;
        bool connectedOcean=mode==Mode.DenseMicroReliefConnectedOcean;
        bool matured=mode is Mode.DenseMicroReliefMatured or Mode.DenseMicroReliefEffectiveMoisture or Mode.DenseMicroReliefConnectedOcean;
        bool calibrated=mode is Mode.DenseMicroReliefCalibrated or Mode.DenseMicroReliefEquilibrium or Mode.DenseMicroReliefMatured or Mode.DenseMicroReliefEffectiveMoisture or Mode.DenseMicroReliefConnectedOcean;
        if(matured&&(!maturationRetention.HasValue||!maturationLossRaw.HasValue))
            throw new ArgumentException("Maturation requires the actual retention profile and loss coefficient.");
        bool volcanic=mode==Mode.DenseMicroReliefVolcanic||calibrated;
        bool highMountains=mode==Mode.DenseMicroReliefHighMountains||ridges||volcanic;
        bool mountains=mode==Mode.DenseMicroReliefMountains||highMountains;
        if(mode==Mode.DenseMicroReliefTighterRivers||mountains)mode=Mode.DenseMicroRelief;
        // The historical control supplies seed moisture only for these
        // morphology experiments. Its old V2 percentile contract is
        // deliberately unchanged; the actual requested sea percentile
        // is applied to the new sampled field below, not to this donor.
        if(morphology.HasValue&&landTargetPercent is (<20 or >55))
            throw new ArgumentOutOfRangeException(nameof(landTargetPercent));
        int controlTarget=morphology.HasValue?35:landTargetPercent;
        // Preserve V2's original control percentile contract even when
        // only the independently seeded moisture field is required.
        if(controlTarget<25||controlTarget>45||controlTarget%5!=0)
            throw new ArgumentOutOfRangeException(nameof(landTargetPercent));
        if(mode==Mode.Current)
        {
            var current=Phase("terrain.control",()=>SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,
                controlTarget,smoothRange:true,broadMacro:true));
            return SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(current,
                FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true);
        }
        var geometry=Phase("terrain.spherical_geometry",()=>StrategicSphericalGeometryGenerator.Generate(topology));
        var moisture=Phase("terrain.control",()=>reuseControlMoisture?
            ExperimentalRandomMoisturePatchGenerator.Generate(geometry,seed):
            SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,controlTarget,smoothRange:true,broadMacro:true)
                .Tiles.Select(t=>t.MoistureRaw).ToArray());
        bool diffuse=mode is Mode.DiffuseDepressions or Mode.DenseMicroRelief;
        var radial=TacticalRadialElevationGenerator.CreateRadialSampler(seed,diffuseDepressions:diffuse);
        var elongated=ridges?TacticalRadialElevationGenerator.CreateRadialSampler(seed,diffuseDepressions:diffuse,elongatedUplift:true):null;
        var detail=TacticalIndependentScaleGenerator.CreateRawSampler(1.5,2,3,seed,true,includeMacro:false,diffuseDepressions:diffuse,
            microCountMultiplier:mode==Mode.DenseMicroRelief?2:1);
        long Sample(SphericalPoint3 p)
        {
            // Use the actual historical 36 broad foci as the parent field.
            // The hybrid adds only the existing medium/micro components,
            // removing their background offset, before one smooth mapping.
            double raw;
            if(alternative is not null)raw=alternative(p);
            else
            {
                raw=radial(p);
                if(mode is Mode.HistoricalWithDetail or Mode.DiffuseDepressions or Mode.DenseMicroRelief)raw+=detail(p)+0.08;
            }
            return (long)Math.Round(raw/Math.Sqrt(1+raw*raw)*1_000_000.0,MidpointRounding.AwayFromZero);
        }
        // Keep the previous modes on their original one-pass sampling path.
        var baselineField=mountains?null:SuefPhysicalReliefProjection.Sample(topology,geometry,Sample);
        // The calibrated path observes the same cell centers at both
        // sea datums and again in the final fan. Keep the exact sampled
        // raw integers by cell order; sort a separate percentile array.
        // Restrict the reuse to the volcanic/calibrated path.
        bool reuse=reuseDatumCenters&&calibrated&&volcanic&&baselineField is null;
        long[]? backgroundCenters=null;
        var sorted=Phase("terrain.background_datum",()=>
        {
            if(reuse)backgroundCenters=geometry.Cells.Select(c=>Sample(c.Center)).ToArray();
            IEnumerable<long> rows=backgroundCenters is not null?backgroundCenters:
                baselineField is null?geometry.Cells.Select(c=>Sample(c.Center)):baselineField.Tiles.Select(t=>t.CenterRaw);
            return rows.OrderBy(h=>h).ToArray();
        });
        long sea=sorted[Math.Clamp((int)Math.Floor(sorted.Length*(100.0-landTargetPercent)/100.0),0,sorted.Length-1)];
        long PhysicalSample(SphericalPoint3 p)
        {
            long original=Sample(p);
            long amplified=AmplifyMountainHeight(original,sea,highMountains);
            if(elongated is null||original-sea<=300_000)return amplified;
            return ReshapeMountainHeight(original,amplified,sea,elongated(p)-radial(p));
        }
        // Compose the existing volcanic field after background mountain
        // amplification, before the final sea percentile and hydrology.
        // Do not amplify volcanic cones again or clip the shared surface.
        var geology=volcanic?FoundationPlanetaryVolcanism.Generate(seed,
            geologicalHistory:morphology==SuefPlanetMorphologyLab.Model.GeologicalHistory):null;
        var volcanicSample=geology?.CreateSampler();
        var projection=Phase("terrain.volcanic_projection",()=>geology?.Project(geometry));
        // PhysicalSample closes over the original sea reference; keep that
        // reference fixed even when the composed sea percentile changes.
        long backgroundSea=sea;
        long ComposedSample(SphericalPoint3 p)
        {
            if(volcanicSample is null)return PhysicalSample(p);
            var v=volcanicSample(p);
            return checked(AmplifyMountainHeight(Sample(p),backgroundSea,true)+v.UpliftRaw-v.DepressionRaw);
        }
        // The already observed 1.8x land-height presentation is a
        // calibration candidate, not a runtime rendering multiplier.
        // Determine the original composed sea datum before transforming.
        long[]? composedCenters=null;
        if(calibrated)
        {
            var composed=Phase("terrain.composed_datum",()=>
            {
                if(reuse&&volcanicSample is not null)
                {
                    composedCenters=new long[geometry.Cells.Count];
                    for(int i=0;i<composedCenters.Length;i++)
                    {
                        var v=volcanicSample(geometry.Cells[i].Center);
                        composedCenters[i]=checked(AmplifyMountainHeight(backgroundCenters![i],backgroundSea,true)+v.UpliftRaw-v.DepressionRaw);
                    }
                    return composedCenters.OrderBy(h=>h).ToArray();
                }
                return geometry.Cells.Select(c=>ComposedSample(c.Center)).OrderBy(h=>h).ToArray();
            });
            sea=composed[Math.Clamp((int)Math.Floor(composed.Length*(100.0-landTargetPercent)/100.0),0,composed.Length-1)];
        }
        long FinalSample(SphericalPoint3 p)
        {
            long h=ComposedSample(p);
            return calibrated?CalibrateLandHeight(h,sea):h;
        }
        var field=baselineField??Phase("terrain.final_sampling",()=>
        {
            if(composedCenters is not null)
                for(int i=0;i<composedCenters.Length;i++)composedCenters[i]=CalibrateLandHeight(composedCenters[i],sea);
            return SuefPhysicalReliefProjection.Sample(topology,geometry,FinalSample,sampledCenters:composedCenters);
        });
        if(volcanic&&!calibrated)
        {
            var composed=field.Tiles.Select(t=>t.CenterRaw).OrderBy(h=>h).ToArray();
            sea=composed[Math.Clamp((int)Math.Floor(composed.Length*(100.0-landTargetPercent)/100.0),0,composed.Length-1)];
        }
        var heights=field.Tiles.Select(t=>t.CenterRaw).ToArray();
        var world=SuefFineTerrainCandidate.RecomposeForAudit(topology,seed,geometry,heights,moisture,sea,extendedElevation:mountains,volcanism:projection,calibratedRelief:calibrated);
        // Chronological geology keeps this donor as the pre-incision
        // continuous field. The bank-aware preparation owns the final
        // datum and maturation, after all fault displacements.
        if(morphology==SuefPlanetMorphologyLab.Model.GeologicalHistory&&connectedOcean)
            return SuefEdgeDrainageCandidate.GenerateWithSharedReliefForAudit(world.WithConnectedOcean(),field,
                FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true,preferDownhill:false);
        var initial=SuefEdgeDrainageCandidate.GenerateWithSharedReliefForAudit(world,field,
            FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true,preferDownhill:false);
        if(!matured)return initial;
        var equilibrium=Phase("terrain.equilibrium",()=>SuefLakeEquilibrium.Generate(initial,maturationRetention!.Value,maturationLossRaw!.Value));
        var cuts=Phase("terrain.maturation_plan",()=>SuefHydrographicMaturation.Plan(initial,equilibrium,geometry));
        var eroded=Phase("terrain.maturation_apply",()=>reuseMaturationSamples?field.ApplyIncisions(topology,geometry,cuts):
            SuefPhysicalReliefProjection.Sample(topology,geometry,
                SuefHydrographicMaturation.CreateSampler(topology,geometry,FinalSample,cuts),cuts));
        var erodedWorld=SuefFineTerrainCandidate.RecomposeForAudit(topology,seed,geometry,
            eroded.Tiles.Select(t=>t.CenterRaw).ToArray(),moisture,sea,extendedElevation:true,
            volcanism:projection,calibratedRelief:true);
        if(connectedOcean)erodedWorld=erodedWorld.WithConnectedOcean();
        return SuefEdgeDrainageCandidate.GenerateWithSharedReliefForAudit(erodedWorld,eroded,
            FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true,preferDownhill:false);
    }

    // Exact rational 9/5 scale, rounded to the nearest raw height.
    // Preserve the sea datum and submerged terrain; no double visual gain.
    public static long CalibrateLandHeight(long heightRaw,long seaLevelRaw)
    {
        if(heightRaw<=seaLevelRaw)return heightRaw;
        return checked(seaLevelRaw+(long)(((Int128)(heightRaw-seaLevelRaw)*9+2)/5));
    }

    // The scale is an elevation index, not metres. Preserve bathymetry and the
    // original coastline; let the existing physical consumers see the amplified field.
    public static long AmplifyMountainHeight(long heightRaw,long seaLevelRaw,bool highMountains=false)
    {
        if(heightRaw<=seaLevelRaw)return heightRaw;
        double h=(double)heightRaw-seaLevelRaw;
        const double reference=1_000_000.0;
        double x=h/reference;
        // Higher-order comparison concentrates additional gain in the upper terrain.
        double gain=highMountains?5.0*x*x*x:1.5*x*x;
        return checked(seaLevelRaw+(long)Math.Round(h*(1.0+gain),MidpointRounding.AwayFromZero));
    }

    // The original relief controls the smooth highland gate. No coastline,
    // lowland or bathymetry change; reshape existing uplift, not local noise.
    public static long ReshapeMountainHeight(long original,long amplified,long sea,double upliftDifference)
    {
        if(original-sea<=300_000)return amplified;
        double t=Math.Clamp((original-sea-300_000)/300_000.0,0.0,1.0);
        double gate=t*t*(3-2*t);
        double contrast=upliftDifference/Math.Sqrt(0.15*0.15+upliftDifference*upliftDifference);
        return checked(sea+(long)Math.Round((amplified-sea)*(1.0+0.30*gate*contrast),MidpointRounding.AwayFromZero));
    }

    // Exact legacy strategic presentation, with the original zero sea
    // threshold and hard clipping, kept separate from matched fine audit.
    public static IReadOnlyList<long> HistoricalStrategicHeights(StrategicTopology topology,ulong seed)
        =>TacticalRadialElevationGenerator.Generate(StrategicSphericalGeometryGenerator.Generate(topology),seed);
}
