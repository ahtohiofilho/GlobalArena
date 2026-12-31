using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Collections.Frozen;

namespace GlobalArena.World;

/// <summary>One opt-in prepared physical candidate for presentation and
/// downstream integration. The original prepared world is the immutable
/// donor and restoration target, never a substitute for final terrain.
/// This experimental digest is deliberately not RuntimeWorldBinding.</summary>
public sealed class SuefPreparedFaultWorld
{
    public const int FormatVersion=11;
    public const int ConservedLakeFormatVersion=13;
    public int PhysicalFormatVersion=>ConservedLakes is null?FormatVersion:ConservedLakeFormatVersion;
    public sealed record LakePreparation(SuefLakeFaceHypsometry.Comparison Balance,
        IReadOnlyList<SuefGeometricProductiveArea.AreaReading> ProductiveArea,
        SuefLakeWetFaceGeometry.Reading WetGeometry,SuefLakeRiverReview.Reading RiverReview,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face> CoastalFaces);
    public LakePreparation? ConservedLakes {get;}
    // Explicit opt-in experimental contract; no new default calibration.
    public sealed record AquaticCalibration(SuefRiverTransverseGeometry.Reference Dimensions,ulong CargoPerGaWidth);
    public AquaticCalibration? CalibratedAquatic {get;}
    public SuefRiverTransverseGeometry.Reading? RiverSections {get;}
    public SuefPreparedWorldGeography Donor {get;}
    public bool FaultsEnabled {get;}
    public int ReliefAmplitudePercent {get;}
    public int FaultAmplitudePercent {get;}
    public bool CompressHighRelief {get;}
    public SuefFaultBankRelief Relief {get;}
    public IReadOnlyList<SuefOutletIncision> GeologicalIncisions {get;}=Array.Empty<SuefOutletIncision>();
    public IReadOnlyList<SuefGeometricTerrain.TileReading> GeometricTerrain {get;}
    public IReadOnlyList<int> SlopeLossMicro {get;}
    public SuefGeometricWater.Reading WaterGeometry {get;}
    public IReadOnlyDictionary<int,SuefRiverHydraulicGeometry.Reading> RiverGeometry {get;}
    public SuefRecomposedFaultGeographyLab.Reading Geography {get;}
    public SuefTierRetentionFootprintLab.Result Retention {get;}
    public SuefTierRiverMaterializationLab.Result Rivers {get;}
    public IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> Soil {get;}
    public string Sha256Hex {get;}
    public StrategicTopology Topology=>Donor.Surface.Source.World.PhysicalTopology;
    public StrategicSphericalGeometry Geometry=>Donor.PhysicalGeometry;
    private readonly Lazy<SuefNaturalEnergyGeography> _naturalEnergy;
    public SuefNaturalEnergyGeography NaturalEnergy=>_naturalEnergy.Value;

    private SuefPreparedFaultWorld(SuefPreparedWorldGeography donor,bool enabled,AquaticCalibration? calibration,int reliefAmplitudePercent,int faultAmplitudePercent,bool compressHighRelief,bool reuseRadialCuts)
    {
        if(faultAmplitudePercent is not (100 or 200 or 300)||(!enabled&&faultAmplitudePercent!=100))
            throw new ArgumentOutOfRangeException(nameof(faultAmplitudePercent));
        if(reliefAmplitudePercent is not (100 or 150 or 200))throw new ArgumentOutOfRangeException(nameof(reliefAmplitudePercent));
        Donor=donor;FaultsEnabled=enabled;CalibratedAquatic=calibration;ReliefAmplitudePercent=reliefAmplitudePercent;FaultAmplitudePercent=faultAmplitudePercent;CompressHighRelief=compressHighRelief;
        _naturalEnergy=new(()=>SuefNaturalEnergyGeography.GenerateRecomposed(this));
        if(calibration is { } c&&(c.Dimensions.WidthMicro<=0||c.Dimensions.DepthMicro<=0||
            c.Dimensions.NavigationDepthMicro<=0||c.CargoPerGaWidth==0UL||c.CargoPerGaWidth==ulong.MaxValue))
            throw new ArgumentException("Require explicit finite positive aquatic calibration.",nameof(calibration));
        var surface=donor.Surface;var source=surface.Source;
        var shared=source.SharedRelief??throw new ArgumentException("Require prepared continuous relief.");
        bool history=source.World.Volcanism?.Field.UsesGeologicalHistory==true;
        if(compressHighRelief&&(!history||reliefAmplitudePercent!=100))
            throw new ArgumentException("High relief compression requires unamplified GeologicalHistory.");
        if(!history&&reliefAmplitudePercent!=100)
            throw new ArgumentException("Amplified relief requires the unincised GeologicalHistory donor.");
        long? sea=null;
        using(SuefPreparationProfiler.Measure("fault.relief"))
        {
            var projection=SuefRegionalFaultLab.Project(Topology,Geometry,shared,source.World.Seed,enabled,
                geologicalHistory:history,faultAmplitudePercent:faultAmplitudePercent);
            if(history)
            {
                if(shared.OutletIncisions is not null)
                    throw new InvalidOperationException("Chronological geology requires an unincised donor.");
                // Preserve the consolidated sampled sea datum. Amplify
                // both signs and actual banks before climate and routing.
                int rank=source.World.Tiles.Count(t=>t.ElevationRaw<=source.World.SeaLevelRaw)-1;
                sea=projection.CenterElevationRaw.OrderBy(h=>h).ElementAt(Math.Clamp(rank,0,Topology.Cells.Count-1));
            }
            Relief=SuefFaultBankRelief.FromProjection(Topology,shared,projection,reliefAmplitudePercent,sea??source.World.SeaLevelRaw,compressHighRelief);
        }
        using(SuefPreparationProfiler.Measure("fault.geography"))
        {
            var geography=SuefRecomposedFaultGeographyLab.Read(source,Geometry,Relief,surface.Loss.CoefficientRaw,enabled,sea);
            if(history)
            {
                GeologicalIncisions=SuefHydrographicMaturation.PlanBankAware(Topology,Geometry,Relief,geography,source.World.Seed);
                if(GeologicalIncisions.Count>0)
                {
                    Relief=Relief.ApplyIncisions(Geometry,GeologicalIncisions);
                    geography=SuefRecomposedFaultGeographyLab.Read(source,Geometry,Relief,surface.Loss.CoefficientRaw,enabled,sea);
                }
            }
            Geography=geography with {Ocean=geography.Ocean.ToFrozenSet()};
        }
        using(SuefPreparationProfiler.Measure("fault.retention"))
        Retention=SuefTierRetentionFootprintLab.Read(Topology,Relief,Geography,surface.GeometryProfile,surface.Loss.CoefficientRaw);
        using(SuefPreparationProfiler.Measure("fault.rivers"))
        Rivers=SuefTierRiverMaterializationLab.Read(Topology,Relief,Geography,Retention,
            surface.GameplayRiverCutoffRaw??throw new ArgumentException("Require explicit local river policy."),
            surface.GameplayTributaryCutoffRaw??throw new ArgumentException("Require explicit tributary policy."),
            surface.GameplayMouthCutoffRaw??throw new ArgumentException("Require explicit principal mouth policy."));
        using(SuefPreparationProfiler.Measure("fault.soil"))
        Soil=SuefTierEffectiveMoistureLab.Read(Topology,Relief,Geography,Retention);
        using(SuefPreparationProfiler.Measure("fault.terrain"))
        GeometricTerrain=SuefGeometricTerrain.Read(Topology,Geometry,Relief);
        using(SuefPreparationProfiler.Measure("fault.slope-loss"))
        SlopeLossMicro=SuefGeometricProductiveArea.Read(Topology,Geometry,Relief);
        using(SuefPreparationProfiler.Measure("fault.water"))
        WaterGeometry=SuefGeometricWater.ReadForAudit(Topology,Geometry,Relief,Geography,Retention,Soil,
            calibration?.Dimensions.NavigationDepthMicro,true,reuseRadialCuts);
        using(SuefPreparationProfiler.Measure("fault.river_hydraulic"))
        RiverGeometry=SuefRiverHydraulicGeometry.Read(Topology,Geometry,Geography,Rivers);
        if(calibration is not null)
        using(SuefPreparationProfiler.Measure("fault.river_sections"))
        RiverSections=SuefRiverTransverseGeometry.Read(this,calibration.Dimensions);
        using(SuefPreparationProfiler.Measure("fault.digest"))
        Sha256Hex=ComputeDigest();
    }

    // Explicit, versioned alternate preparation. The immutable accepted
    // planet is reused, not regenerated; never iterate the new balance
    // as if it were a chronologically advancing flood simulation.
    public SuefPreparedFaultWorld PrepareConservedLakes()
    {
        if(ConservedLakes is not null)throw new InvalidOperationException("Already prepared conserved lakes.");
        return new(this);
    }

    private SuefPreparedFaultWorld(SuefPreparedFaultWorld prior)
    {
        Donor=prior.Donor;FaultsEnabled=prior.FaultsEnabled;CalibratedAquatic=prior.CalibratedAquatic;ReliefAmplitudePercent=prior.ReliefAmplitudePercent;FaultAmplitudePercent=prior.FaultAmplitudePercent;CompressHighRelief=prior.CompressHighRelief;
        _naturalEnergy=new(()=>SuefNaturalEnergyGeography.GenerateRecomposed(this));
        Relief=prior.Relief;Geography=prior.Geography;GeometricTerrain=prior.GeometricTerrain;
        GeologicalIncisions=prior.GeologicalIncisions;
        SlopeLossMicro=prior.SlopeLossMicro;
        SuefLakeFaceHypsometry.Comparison balance;
        using(SuefPreparationProfiler.Measure("fault.lake_equilibrium"))
            balance=SuefLakeFaceHypsometry.Compare(prior,expandWetlands:true);
        Retention=balance.Consumers.Retention;Rivers=balance.Consumers.Rivers;Soil=balance.Consumers.Soil;
        using(SuefPreparationProfiler.Measure("fault.lake_consumers"))
        {
            // The current soil classification has already been assigned.
            // Traverse only sea-connected fringe; do not solve water again.
            var coastal=SuefCoastalConsistencyAudit.ProjectLand(this);
            var areas=SuefGeometricProductiveArea.ReadCandidateArea(prior,balance,coastal);
            var wet=SuefLakeWetFaceGeometry.Read(prior,balance);
            var hydraulic=SuefLakeHydraulicReplay.Read(prior,balance);
            var review=SuefLakeRiverReview.Read(prior,balance,hydraulic,coastal);
            WaterGeometry=SuefGeometricWater.ReadCandidateNominal(prior,balance,wet);
            RiverGeometry=hydraulic.Rivers;RiverSections=hydraulic.Sections;
            ConservedLakes=new(balance,areas,wet,review,coastal);
        }
        using(SuefPreparationProfiler.Measure("fault.digest"))
            Sha256Hex=ComputeDigest();
    }

    public static SuefPreparedFaultWorld Prepare(SuefPreparedWorldGeography donor,bool enabled,AquaticCalibration? calibration=null,int reliefAmplitudePercent=100,int faultAmplitudePercent=100,bool compressHighRelief=false)
    {
        ArgumentNullException.ThrowIfNull(donor);
        return new(donor,enabled,calibration,reliefAmplitudePercent,faultAmplitudePercent,compressHighRelief,true);
    }

    // Same accepted physical recipe, with only STARTUP-PERF-04 radial
    // reuse disabled. Diagnostic reference, not a selectable game policy.
    public static SuefPreparedFaultWorld PrepareRadialReferenceForAudit(SuefPreparedWorldGeography donor,
        bool enabled,AquaticCalibration? calibration=null)
    {
        ArgumentNullException.ThrowIfNull(donor);
        return new(donor,enabled,calibration,100,100,false,false);
    }

    public FoundationFineSurfaceKind SurfaceAt(StrategicCellId id)
        =>SuefTerrainClassifier.Surface(Soil[checked((int)id.Value-1)].Terrain);
    public long EffectiveMoistureAt(StrategicCellId id)=>Soil[checked((int)id.Value-1)].EffectiveMoistureRaw;

    public SuefGeometricTerrain.TileReading GeometricTile(StrategicCellId id)
        =>GeometricTerrain[checked((int)id.Value-1)];

    private string ComputeDigest()
    {
        using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void U(ulong v){Span<byte> b=stackalloc byte[8];BinaryPrimitives.WriteUInt64BigEndian(b,v);h.AppendData(b);}
        void S(long v)=>U(unchecked((ulong)v));
        U(0x47414641554C5431UL); // GAFAULT1, experimental domain
        // Bind the geometric recipe and fixed length reference, not
        // floating point diagnostic summaries. The actual integer slope-loss
        // fractions are signed below, alongside the existing inputs.
        S(PhysicalFormatVersion);S(480);S(11);S(SuefGeometricTerrain.HeightRawPerUnit);S(SuefGeometricProductiveArea.CoordinateScale);h.AppendData(Convert.FromHexString(Donor.PhysicalIdentity.Sha256Hex));
        U(FaultsEnabled?1UL:0UL);S(Geography.SeaLevelRaw);
        if(ReliefAmplitudePercent!=100){U(0x52454C4945464131UL);S(ReliefAmplitudePercent);} // RELIEFA1
        if(FaultAmplitudePercent!=100){U(0x4641554C54413131UL);S(FaultAmplitudePercent);} // FAULTA11
        if(CompressHighRelief){U(0x4849474852454C31UL);S(SuefHighReliefCompression.OnsetRaw);S(SuefHighReliefCompression.ScaleRaw);} // HIGHREL1
        if(Donor.Surface.Source.World.Volcanism?.Field.UsesGeologicalHistory==true)
        {
            U(0x47454F434F4E5331UL); // GEOCONS1
            S(GeologicalIncisions.Count);
            foreach(var cut in GeologicalIncisions)
            {
                U(cut.Basin.Value);U(cut.System.Value);U(cut.Edge.Value);
                S(cut.MaturityMicro);S(cut.OutletFlowRaw);S(cut.CrestRaw);S(cut.BaseRaw);S(cut.DepthRaw);
            }
        }
        U(CalibratedAquatic is null?0UL:1UL);
        if(CalibratedAquatic is { } cal)
        {S(cal.Dimensions.WidthMicro);S(cal.Dimensions.DepthMicro);S(cal.Dimensions.NavigationDepthMicro);U(cal.CargoPerGaWidth);}
        S(Soil.Count);
        for(int i=0;i<Soil.Count;i++)
        {
            var t=Geography.Tiles[i];var s=Soil[i];
            U(t.Cell.Value);S(SlopeLossMicro[i]);S(t.ElevationRaw);S(t.MoistureRaw);S(t.TemperatureRaw);S(t.LiquidRunoffRaw);
            U((ulong)t.Surface);U(Geography.Ocean.Contains(t.Cell)?1UL:0UL);
            U((ulong)s.Terrain);S(s.EffectiveMoistureRaw);S(s.LocalReliefRaw);S(s.IncidentFlowRaw);S(s.RetentionInfluenceRaw);
        }
        S(Topology.Edges.Count);
        foreach(var e in Topology.Edges)
        {
            U(e.Id.Value);
            foreach(var c in e.IncidentCellIds)
            {U(c.Value);var p=Relief.Bank(e.Id,c);for(int i=0;i<5;i++)S(p.At(i));}
        }
        // Bind the actual fixed-point aquatic cuts, including frozen
        // geometry. No route permission or cargo policy is implied.
        void Section(SuefGeometricWater.Section s)
        {S(s.WidthMicro);S(s.MaximumDepthSumRaw);S(s.AreaMicro);
            if(CalibratedAquatic is not null)S(s.EffectiveWidthPico??throw new InvalidOperationException("Uncalibrated precise cut."));}
        S(WaterGeometry.Tiles.Count);
        foreach(var t in WaterGeometry.Tiles.Values.OrderBy(t=>t.Cell.Value))
        {
            U(t.Cell.Value);S(t.LevelSumRaw);U(t.Open?1UL:0UL);S(t.Faces.Count);
            foreach(var f in t.Faces){S(f.Index);U(f.Edge.Value);S(f.Quarter);Section(f.Outer);}
            S(t.Seams.Count);foreach(var s in t.Seams){S(s.First);S(s.Second);Section(s.Cut);}
        }
        S(WaterGeometry.Borders.Count);
        foreach(var b in WaterGeometry.Borders.Values.OrderBy(b=>b.Edge.Value))
        {
            U(b.Edge.Value);U(b.First.Value);U(b.Second.Value);U(b.EqualDatum?1UL:0UL);
            U(b.BothOpen?1UL:0UL);S(b.FullWidthMicro);foreach(var s in b.Quarters)Section(s);
        }
        var g=Geography.Graph;S(g.Nodes.Count);
        foreach(var n in g.Nodes){S(n.Index);U(n.Vertex.Value);S(n.FloorSumRaw);U(n.Coast?1UL:0UL);
            S(g.Sources[n.Index]);S(Geography.Drainage.EscapeLevels[n.Index]);}
        S(g.Links.Count);
        foreach(var l in g.Links){S(l.A);S(l.B);S(l.SillSumRaw);U(l.Edge?.Value??0);U(l.Bank?.Value??0);U(l.SeaContact?1UL:0UL);}
        var corners=g.CornerNodes!;S(corners.Count);
        foreach(var p in corners.OrderBy(p=>p.Key.Vertex.Value).ThenBy(p=>p.Key.Cell.Value))
        {U(p.Key.Vertex.Value);U(p.Key.Cell.Value);S(p.Value);}
        S(Geography.Basins.Basins.Count);
        foreach(var b in Geography.Basins.Basins.OrderBy(b=>b.Id))
        {S(b.Id);S(b.LevelSumRaw);S(b.OutletLink);S(b.OutletFrom);S(b.OutletTo);S(b.Nodes.Count);foreach(int n in b.Nodes.OrderBy(n=>n))S(n);}
        S(Retention.Retained.Count);
        foreach(var r in Retention.Retained.OrderBy(r=>r.Cell.Value))
        {U(r.Cell.Value);S(r.Basin);S(r.CoveredCorners);S(r.ConnectedCorners);S(r.TotalCorners);S(r.DepthSumRaw);U((ulong)r.Terrain);}
        var balance=Retention.Balance;S(balance.InputRaw);S(balance.LossRaw);S(balance.CoastalRaw);
        S(balance.Basins.Count);
        foreach(var b in balance.Basins.OrderBy(b=>b.Basin))
        {S(b.Basin);var v=b.Balance;S(v.LevelSumRaw);S(v.SupplyRaw);S(v.LossRaw);S(v.OutletRaw);S(v.AreaMicro);S(v.StorageSumRaw);S(v.PotentialLossRaw);}
        S(balance.Flows.Count);
        foreach(var f in balance.Flows.OrderBy(f=>f.Link)){S(f.Link);S(f.From);S(f.To);S(f.Raw);}
        void Reaches(IReadOnlyList<SuefTierRiverMaterializationLab.Reach> rows)
        {
            S(rows.Count);
            foreach(var r in rows.OrderBy(r=>r.Flow.Link))
            {S(r.Flow.Link);U(r.Edge?.Value??0);U((ulong)r.Role);}
        }
        Reaches(Rivers.Rivers);Reaches(Rivers.VerticalWitnesses);
        S(RiverGeometry.Count);
        foreach(var r in RiverGeometry.Values.OrderBy(r=>r.Link))
        {
            S(r.Link);U(r.Edge.Value);S(r.LengthMicro);S(r.FlowRaw);S(r.HeadSumRaw);
            S(r.UnitLengthHeadSumRaw);S(r.WidthIndexMicro);
        }
        if(RiverSections is { } sections)
        {
            S(sections.Reaches.Count);
            foreach(var r in sections.Reaches.Values.OrderBy(r=>r.Link))
            {
                S(r.Link);U(r.Edge.Value);S(r.FlowRaw);S(r.Samples.Count);
                foreach(var sample in r.Samples)
                {
                    S(sample.Index);S(sample.First.RunMicro);S(sample.First.RiseRaw);S(sample.Second.RunMicro);S(sample.Second.RiseRaw);
                    S(sample.FirstWidthMicro);S(sample.SecondWidthMicro);S(sample.DepthMicro);Section(sample.Section);
                }
            }
            S(sections.UnsupportedLinks.Count);foreach(int link in sections.UnsupportedLinks)S(link);
        }
        S(Rivers.Mouths.Count);
        foreach(var p in Rivers.Mouths.OrderBy(p=>p.Key))
        {S(p.Key);S(p.Value.Link);S(p.Value.TerminalRaw);S(p.Value.BranchRaw);U(p.Value.Lake?1UL:0UL);}
        if(ConservedLakes is { } lakes)
        {
            // Bind the conserved ownership/stage and area budgets. Polygon
            // coordinates and regime partitions are deterministic derived
            // views of these signed inputs and the versioned physical recipe.
            var modeled=lakes.Balance.Connectivity.Select(b=>b.Basin).OrderBy(b=>b).ToArray();
            S(modeled.Length);foreach(int basin in modeled)S(basin);
            var wet=lakes.Balance.Support.WetFaces;
            S(wet.Count);
            foreach(var p in wet.OrderBy(p=>p.Key.Cell.Value).ThenBy(p=>p.Key.Edge.Value).ThenBy(p=>p.Key.Quarter))
            {
                U(p.Key.Cell.Value);U(p.Key.Edge.Value);S(p.Key.Quarter);
                S(p.Value.Basin);S(p.Value.LevelSumRaw);S(p.Value.AreaMicro);S(p.Value.StorageSumRaw);
                var f=lakes.WetGeometry.Faces[p.Key];U(f.Frozen?1UL:0UL);
                Section(f.Outer);Section(f.RadialStart);Section(f.RadialEnd);
            }
            S(lakes.WetGeometry.Contacts.Count);
            foreach(var c in lakes.WetGeometry.Contacts.OrderBy(c=>c.Edge.Value).ThenBy(c=>c.Quarter).ThenBy(c=>c.First.Value))
            {U(c.Edge.Value);S(c.Quarter);U(c.First.Value);U(c.Second.Value);Section(c.Cut);}
            S(lakes.CoastalFaces.Count);
            foreach(var p in lakes.CoastalFaces.OrderBy(p=>p.Key.Cell.Value).ThenBy(p=>p.Key.Edge.Value).ThenBy(p=>p.Key.Quarter))
            {
                U(p.Key.Cell.Value);U(p.Key.Edge.Value);S(p.Key.Quarter);
                var f=p.Value;S(f.RelativeLevelSumRaw);S(f.AreaMicro);U(f.Frozen?1UL:0UL);
                Section(f.Outer);Section(f.RadialStart);Section(f.RadialEnd);
            }
            S(lakes.ProductiveArea.Count);
            foreach(var a in lakes.ProductiveArea)
            {S(a.WetMicro);S(a.DryMicro);S(a.CultivableMicro);S(a.DrySlopeLossMicro);}
        }
        return Convert.ToHexString(h.GetHashAndReset()).ToLowerInvariant();
    }
}
