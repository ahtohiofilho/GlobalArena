using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    [Export] public bool RecomposedCivilianPreview {get;set;}
    private bool _recomposedSmoke;
    private bool _provincialCivilian;
    private bool _continuousTerritorial;
    private bool _humanConditionInertia;
    private bool _referenceEconomy;
    private bool _civilianEnteredTactical;
    private long _civilianFocusRaw;

    private void SetCivilianFocusDatum(SuefMapTile tile)
    {
        long raw=_map.CalibratedRelief?tile.RelativeElevationRaw.GetValueOrDefault():0L;
        if(raw==_civilianFocusRaw)return;
        _civilianFocusRaw=raw;_projectedView=null;
    }
    private (CivilizationId Owner,PhysicalTacticalTileId Tile)[] _initialFounders=Array.Empty<(CivilizationId,PhysicalTacticalTileId)>();
    private ISuefCivilianPlayerSession _civilian=null!;
    private SuefRecomposedPlayerView _civilianView=null!;
    private SuefFounderStep? _civilianMove;
    private SuefTileConversionNomination? _civilianConversion;
    private ulong _civilianPurchase;
    private SuefRecomposedConstructionIntent? _civilianConstruction;
    private OptionButton _civilianBuildSites=null!;
    private LineEdit _civilianBuildAmount=null!;
    private Button _civilianBuild=null!;
    private IReadOnlyList<SuefRecomposedConstructionChoice> _civilianBuildChoices=Array.Empty<SuefRecomposedConstructionChoice>();
    private OptionButton _civilianProducts=null!;
    private Button _civilianConvert=null!,_civilianCancel=null!,_civilianReview=null!;
    private Control _civilianPanel=null!,_civilianInspector=null!;
    private Label _civilianDraftReadout=null!;
    private Label? _atlasPreparedCount;
    private Button _civilianInspectorToggle=null!;
    private IReadOnlyList<SuefTileConversionNomination> _civilianChoices=Array.Empty<SuefTileConversionNomination>();

    private void BeginRecomposedPreview()
    {
        _recomposedSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_RECOMPOSED_SMOKE")=="1";
        _civilianEnergyEnabled=System.Environment.GetEnvironmentVariable("GA_SUEF_RECOMPOSED_ENERGY")=="1";
        _provincialCivilian=System.Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_CIVILIAN")=="1";
        _workerContextEnabled=System.Environment.GetEnvironmentVariable("GA_SUEF_WORKER_CONTEXT")=="1";
        _continuousTerritorial=System.Environment.GetEnvironmentVariable("GA_SUEF_CONTINUOUS_TERRITORIAL")=="1";
        var humanProfile=System.Environment.GetEnvironmentVariable("GA_SUEF_HUMAN_CONDITION_INERTIA");
        if(humanProfile is not (null or "0" or "1"))throw new ArgumentException("Invalid human condition profile.");
        if(humanProfile=="1"&&!_continuousTerritorial)
            throw new ArgumentException("Human condition requires territorial D1.");
        // Official D1 law. Explicit zero is reserved for historical regression/replay recipes.
        _humanConditionInertia=_continuousTerritorial&&humanProfile!="0";
        var referenceProfile=System.Environment.GetEnvironmentVariable("GA_SUEF_ECON_REFERENCE");
        if(referenceProfile is not (null or "0" or "1"))throw new ArgumentException("Invalid economic reference profile.");
        _referenceEconomy=referenceProfile=="1";
        if(_referenceEconomy&&(!_provincialCivilian||!_workerContextEnabled||!_continuousTerritorial||!_humanConditionInertia||_civilianEnergyEnabled))
            throw new ArgumentException("Economic reference requires contextual civilian D1/H10.");
        if(_continuousTerritorial&&!_workerContextEnabled)
            throw new ArgumentException("Territorial experiment requires worker context.");
        if(_workerContextEnabled&&(!_provincialCivilian||_civilianEnergyEnabled))
            throw new ArgumentException("Worker context requires the provincial civilian profile without energy.");
        if(_provincialCivilian&&System.Environment.GetEnvironmentVariable("GA_SUEF_MANUAL_FOUNDER_REVIEW")=="1")
            throw new ArgumentException("Full founder review is unavailable in the provincial player session.");
        if(SceneFilePath!="res://Scenes/SuefRecomposedCivilian.tscn"||MilitaryPreview||ElectricalPreview||
            TerritorialPreview||ApplicationCandidate||_smoke||_nutritionSmoke||_morphologyVisualSmoke||
            _militaryVisualSmoke||_reliefPlayerSmoke||_territorialSmoke||_electricalSmoke)
            throw new InvalidOperationException("Select only the recomposed civilian scene.");
        // Diagnostic only: prove which assemblies the actual game loaded.
        // Debug output layout is retained for Godot; Optimize is the variable.
        bool benchmark=System.Environment.GetEnvironmentVariable("GA_SUEF_STARTUP_BENCH")=="1";
        if(benchmark)
        {
            static int JitDisabled(Type type)=>
                Attribute.GetCustomAttribute(type.Assembly,typeof(System.Diagnostics.DebuggableAttribute))
                    is System.Diagnostics.DebuggableAttribute {IsJITOptimizerDisabled:true}?1:0;
            GD.Print($"GA_STARTUP_PERF_BUILD morphology_disabled={JitDisabled(typeof(SuefPlanetMorphologyLab))} startup_disabled={JitDisabled(typeof(SuefExperimentalStartup))} viewer_disabled={JitDisabled(typeof(SuefLab))}");
        }
        // Reuse the existing world preparation profiler rather than
        // instrumenting or altering the canonical algorithms.
        using var worldgenProfile=benchmark?SuefPreparationProfiler.Begin():null;
        int gc0=benchmark?GC.CollectionCount(0):0;
        int gc1=benchmark?GC.CollectionCount(1):0;
        int gc2=benchmark?GC.CollectionCount(2):0;
        using var startupProfile=FoundationTurnProfiler.Begin(_provincialCivilian);
        long startupBefore=startupProfile is null?0:GC.GetAllocatedBytesForCurrentThread();
        long startupStart=startupProfile is null?0:System.Diagnostics.Stopwatch.GetTimestamp();
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var seed=ulong.Parse(System.Environment.GetEnvironmentVariable("GA_SUEF_MILITARY_SEED")??"104729",
            System.Globalization.CultureInfo.InvariantCulture);
        var modelText=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_MODEL")??"CurrentParent";
        if(!Enum.TryParse<SuefPlanetMorphologyLab.Model>(modelText,out var model)||model.ToString()!=modelText)
            throw new ArgumentException("Select a named morphology.");
        bool namingProduction=System.Environment.GetEnvironmentVariable("GA_SUEF_NAMING_G96")=="1";
        string? countText=System.Environment.GetEnvironmentVariable("GA_SUEF_MANUAL_CIVS");
        int civilizationCount=countText is null?7:int.Parse(countText,System.Globalization.CultureInfo.InvariantCulture);
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,namingProduction?96:48,civilizationCount,true,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,true,manualRoster:countText is not null)
            .WithCurrentMaritimeLaw();
        GD.Print($"GA_SUEF_MARITIME_LAW law={config.Rules.Cycle.AutonomyLaw} current=true");
        // Explicit G12 naming preview, without changing legacy world recipes.
        if(_provincialCivilian||namingProduction||System.Environment.GetEnvironmentVariable("GA_SUEF_NAMING_G12")=="1")
            config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)}};
        // The manual G96/G12 civilian game uses the approved intermediate
        // density. Historical scene/replay fixtures retain their recipes.
        if(namingProduction&&countText is not null)
            config=config with {World=config.World with {ModerateRiverDensity=true}};
        bool shoreline=System.Environment.GetEnvironmentVariable("GA_SUEF_CALIBRATED_SHORELINE")=="1";
        bool roughness=System.Environment.GetEnvironmentVariable("GA_SUEF_REGIONAL_ROUGHNESS")=="1";
        bool conservedLakes=System.Environment.GetEnvironmentVariable("GA_SUEF_CONSERVED_LAKES")=="1";
        if((shoreline||_provincialCivilian)&&System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_LAND") is { } landText)
        {
            int land=int.Parse(landText,System.Globalization.CultureInfo.InvariantCulture);
            if(land is <1 or >99)throw new ArgumentOutOfRangeException(nameof(land));
            config=config with {World=config.World with {LandTargetPercent=land}};
        }
        // Explicit laboratory scheduling policy; reuse the previous
        // 100k funding trial, not a new capital or productivity law.
        const int budget=12;
        var requests=config.Roster.Civilizations.Where(o=>o!=config.Human)
            .Select(o=>new SuefRecomposedDiscoveryRequest(o,2,0,0,SuefTileFinalistObjective.CashAndSurvivingCapital,
                budget,ProductiveInvestmentMoneyMicro:100_000UL,LogisticsInvestmentMoneyMicro:100_000UL,
                EnableConversion:true)).ToArray();
        SuefFounderOpeningStyle? founderStyle=null;
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_FOUNDER_STYLE") is { } founderText)
        {
            if(!Enum.TryParse<SuefFounderOpeningStyle>(founderText,out var parsed)||parsed.ToString()!=founderText||
                (parsed!=SuefFounderOpeningStyle.Seeded&&!SuefFounderOpeningCatalogue.Styles.Contains(parsed)))
                throw new ArgumentException("Select Seeded, Continental, Dispersed, Mixed or Maritime founder style.");
            founderStyle=parsed;
        }
        string? reliefProfile=System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PROFILE");
        if(reliefProfile is not null&&(!namingProduction||countText is null||!shoreline||!conservedLakes||roughness||
            model!=SuefPlanetMorphologyLab.Model.GeologicalHistory||_civilianEnergyEnabled||reliefProfile is not ("A" or "B" or "C" or "D" or "E")))
            throw new ArgumentException("Relief comparison requires named A/B/C/D/E, GeologicalHistory, G96/G12 and conserved shoreline.");
        bool compact=reliefProfile is "B" or "C" or "D";
        bool compressHighRelief=reliefProfile=="E";
        int faultAmplitude=reliefProfile switch {"C"=>200,"D"=>300,_=>100};
        // GeologicalHistory already carries its own volcanic field.
        // The legacy standalone volcanic option is incompatible with continuous geography.
        if(_provincialCivilian)
        {
            // Explicit hybrid-only startup. No native fallback, global founder
            // data or AI policy is handed to the provincial player surface.
            const long maximumWaterTargets=4096;
            _civilian=config.StartProvinceCivilian(model,true,100_000,maximumWaterTargets,
                calibratedShoreline:shoreline,regionalRoughness:roughness,conservedLakes:conservedLakes,
                founderStyle:founderStyle,electricalOperation:_civilianEnergyEnabled,
                compactMicroRelief:compact,faultAmplitudePercent:faultAmplitude,compressHighRelief:compressHighRelief,
                workerContext:_workerContextEnabled,continuousTerritorialExperiment:_continuousTerritorial,
                humanConditionInertia:_humanConditionInertia?new FoundationHumanConditionResponse.Inertia(1,10):null,referenceEconomy:_referenceEconomy);
            if(_civilian.Capabilities.CollectiveConversion||_civilian.Capabilities.GeographyReview||
                _civilian.Capabilities.AutonomousStrategicOrders)
                throw new InvalidOperationException("Unexpected provincial player capabilities.");
        }
        else
        {
        var host=config.StartRecomposedCivilian(model,true,100_000,new(requests,budget),calibratedShoreline:shoreline,
            regionalRoughness:roughness,conservedLakes:conservedLakes,founderStyle:founderStyle,electricalOperation:_civilianEnergyEnabled,
            compactMicroRelief:compact,faultAmplitudePercent:faultAmplitude,compressHighRelief:compressHighRelief);
        if(founderStyle is { } style)
        {
            var resolved=SuefFounderOpeningCatalogue.Resolve(style,seed);
            GD.Print($"GA_SUEF_FOUNDER_STYLE seed={seed} style={resolved} marine={(int)resolved} mandatory_wars={host.Current.State.Diplomacy.Relations.Count}");
        }
        if(shoreline&&(!host.Current.Close.Economic.Policy.ExperimentalShorelineMarket||
            !host.Current.Close.Economic.History.ShorelineResources))
            throw new InvalidOperationException("Calibrated shoreline preview requires accepted experimental market history.");
        // The first accepted close is produced without moves or growth orders.
        // Freeze these actual positions once, never show later hidden workers.
        _initialFounders=host.Current.State.Workers.Workers.OrderBy(x=>x.Owner.Value)
            .Select(x=>(x.Owner,x.TacticalTileId!.Value)).ToArray();
        if(_initialFounders.Length!=civilizationCount||
            _initialFounders.Select(x=>x.Owner).Distinct().Count()!=civilizationCount||
            _initialFounders.Select(x=>x.Tile).Distinct().Count()!=civilizationCount)
            throw new InvalidOperationException("Expected one distinct original founder per civilization.");
        GD.Print($"GA_SUEF_MANUAL_FOUNDERS count={_initialFounders.Length} style={founderStyle?.ToString()??"Legacy"}");
        _civilian=new SuefRecomposedPlayerSession(host);
        }
        long kernelMs=clock.ElapsedMilliseconds;
        if(config.World.ModerateRiverDensity)
        {
            long Scale(long value)=>SuefRetentionIntegratedCandidate.ScaleCutoff(value,23_042,
                checked((int)config.World.Physical.StrategicCellCount));
            GD.Print($"GA_SUEF_RIVER_DENSITY reference=6000000/12000000/24000000 local={Scale(6_000_000)} tributary={Scale(12_000_000)} principal={Scale(24_000_000)}");
        }
        GetWindow().Title=$"GLOBAL ARENA — {(shoreline?"Calibrated shoreline":"Recomputed civilian")} preview | {model} | {seed}"+(roughness?" | regional roughness":"")+(conservedLakes?" | CONSERVED LAKES":" | BASELINE LAKES");
        if(reliefProfile is not null)
        {
            GetWindow().Title+=$" | RELIEF {reliefProfile} | micro={(compact?"compact":"original")} | faults={faultAmplitude}%"+(compressHighRelief?" | HIGH RELIEF COMPRESSED":"");
            GD.Print($"GA_WORLDGEN21D_PROFILE profile={reliefProfile} seed={seed} physical=96 regional=12 global=100 compact={compact.ToString().ToLowerInvariant()} fault={faultAmplitude} compressed={compressHighRelief.ToString().ToLowerInvariant()} hash={_civilian.Read().OpeningHash}");
        }
        if(_provincialCivilian)GetWindow().Title+=" | PROVINCIAL HYBRID";
        if(_workerContextEnabled)GetWindow().Title+=" | WORKER CONTEXT EXPERIMENT";
        if(_continuousTerritorial)
        {
            if(!WorkerContextSession.ContinuousTerritorialEnabled)throw new InvalidOperationException("Territorial profile not bound.");
            GetWindow().Title+=" | TERRITORIAL D1";
            GD.Print("GA_TERRITORIAL19_READY density=1 experimental=true");
            if(WorkerContextSession.HumanConditionInertiaEnabled!=_humanConditionInertia)
                throw new InvalidOperationException("Human condition profile not bound.");
            if(_humanConditionInertia)
            {
                GetWindow().Title+=" | HUMAN H10";
                GD.Print("GA_SUSTAINABILITY02_READY inertia=1/10 official=true");
            }
        }
        if(_workerContextEnabled&&WorkerContextSession.RootMaintenanceEnabled!=_referenceEconomy)
            throw new InvalidOperationException("Economic reference profile not bound.");
        if(_referenceEconomy)
        {
            if(WorkerContextSession.WorkerBasketMicro!=999_900UL)
                throw new InvalidOperationException("Unexpected reference worker basket.");
            GetWindow().Title+=" | ECON REF (experimental)";
            GD.Print("GA_ECON_REFERENCE_READY worker_basket_micro=999900 root=true primitive=true experimental=true");
        }
        PrepareCivilianFlag(seed,config.Roster.Civilizations.Select(owner=>owner.Value).ToArray());
        ComposeRecomposedShell();
        _reliefMode=true;
        RefreshRecomposed();
        _status.Text=_provincialCivilian?
            "Provincial hybrid — E publishes. M map, V relief. Conversion, reveal and AI orders unavailable.":
            "Civilian preview — draft one action, E publishes. M map, V relief, F9 performance.";
        if(!_provincialCivilian&&(reliefProfile is not null||System.Environment.GetEnvironmentVariable("GA_SUEF_MANUAL_FOUNDER_REVIEW")=="1"))
        {
            ToggleRecomposedReview();
            if(!_geographyReview)throw new InvalidOperationException("Initial founder review failed.");
            if(!_atlas)ToggleMap();
        }
        _civilianEnteredTactical=!_atlas;
        GD.Print($"GA_SUEF_RECOMPOSED_READY seed={seed} model={model} revision={_state.Turn} kernel_ms={kernelMs} shell_ms={clock.ElapsedMilliseconds-kernelMs}");
        if(shoreline)GD.Print($"GA_SUEF_SHORELINE_READY seed={seed} model={model} land={config.World.LandTargetPercent} revision={_state.Turn} exact=true");
        if(conservedLakes)GD.Print($"GA_SUEF_CONSERVED_LAKES_READY seed={seed} model={model} revision={_state.Turn} kernel_ms={kernelMs}");
        if(roughness)GD.Print($"GA_SUEF_REGIONAL_ROUGHNESS_READY seed={seed} model={model} land={config.World.LandTargetPercent} revision={_state.Turn}");
        if(_provincialCivilian)GD.Print($"GA_PROVINCE_GODOT_READY revision={_state.Turn} physical={_map.Physical.M} regional={_map.Regional.M} hybrid=true");
        if(startupProfile is not null)LogProvinceProfile(startupProfile,"startup",_state.Turn,startupStart,startupBefore);
        if(worldgenProfile is not null)
        {
            // Observations only: process-wide resident memory and lifetime
            // peak, approximate managed bytes without a forced collection,
            // and collection counts during this startup, not pause times.
            using var process=System.Diagnostics.Process.GetCurrentProcess();
            GD.Print($"GA_STARTUP_PERF_MEMORY working_set={process.WorkingSet64} peak_working_set={process.PeakWorkingSet64} managed_estimate={GC.GetTotalMemory(false)} gc0={GC.CollectionCount(0)-gc0} gc1={GC.CollectionCount(1)-gc1} gc2={GC.CollectionCount(2)-gc2}");
            foreach(var sample in worldgenProfile.Read())
                GD.Print($"GA_STARTUP_PERF_WORLD phase={sample.Phase} calls={sample.Calls} us={sample.Microseconds} alloc={sample.ThreadAllocatedBytes}");
        }
        if(_recomposedSmoke)Callable.From(RunRecomposedSmoke).CallDeferred();
    }

    // Inclusive current-thread measurements, not additive. Output excluded
    // from the measured envelope, and never enters simulation decisions.
    private static void LogProvinceProfile(FoundationTurnProfiler.Session profile,string kind,ulong revision,long start,long before)
    {
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        long us=(long)System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        GD.Print($"GA_ECON_PERF_TOTAL kind={kind} revision={revision} us={us} alloc={bytes}");
        foreach(var sample in profile.Read())
            GD.Print($"GA_ECON_PERF_PHASE kind={kind} revision={revision} phase={sample.Phase} calls={sample.Calls} us={sample.ElapsedMicroseconds} alloc={sample.AllocatedBytes}");
    }

    private void ComposeRecomposedShell()
    {
        // The map owns the entire client area. HUD siblings overlay it;
        // opening or closing an inspector never changes map projection size.
        var root=new Control {Name="SuefGraphiteRoot",MouseFilter=MouseFilterEnum.Ignore};
        AddChild(root);root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _canvas=new Control{Name="SuefCanonicalMap",ClipContents=true,MouseFilter=MouseFilterEnum.Stop};
        root.AddChild(_canvas);_canvas.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _canvas.Draw+=DrawMap;_canvas.GuiInput+=OnMapGuiInput;
        _canvas.Resized+=RequestMapRedraw;_canvas.MouseExited+=ResetMapPointer;GetWindow().FocusExited+=ResetMapPointer;

        HBoxContainer HudGroup(bool right)
        {
            var hudSurface=new PanelContainer{MouseFilter=MouseFilterEnum.Stop};
            hudSurface.AddThemeStyleboxOverride("panel",_workerContextEnabled?
                GaAtlasMaterial.Surface(GaAtlasSurface.Instrument):GaVisualFoundation.HudObjectSurface());
            root.AddChild(hudSurface);
            hudSurface.SetAnchorsAndOffsetsPreset(right?LayoutPreset.TopRight:LayoutPreset.TopLeft);
            hudSurface.GrowHorizontal=right?GrowDirection.Begin:GrowDirection.End;
            hudSurface.OffsetLeft=hudSurface.OffsetRight=right?-8:8;
            hudSurface.OffsetTop=hudSurface.OffsetBottom=8;
            var group=new HBoxContainer();hudSurface.AddChild(group);return group;
        }
        var top=HudGroup(false);
        var actions=HudGroup(true);
        AttachCivilianFlag(top);
        var identity=new Label{Text=GaCivilizationVisualIdentity.EnglishNameFor(_civilian.Owner.Value)};
        GaVisualFoundation.StyleHudIdentity(identity);
        if(!_workerContextEnabled||_civilianFlagView is null)top.AddChild(identity);
        else
        {
            top.TooltipText=identity.Text;
            top.MouseFilter=MouseFilterEnum.Stop;
            identity.Free();
        }
        Label Metric(Container parent,string caption)
        {
            var col=new VBoxContainer();
            parent.AddChild(col);col.AddChild(new Label{Text=caption});
            var value=new Label();GaVisualFoundation.StyleHudMetric(value);col.AddChild(value);return value;
        }
        Button ActionButton(Container parent,string title,Action action)
        {
            var b=new Button{Text=title,FocusMode=FocusModeEnum.None};
            GaVisualFoundation.StyleHudAction(b);parent.AddChild(b);
            b.Pressed+=()=>Execute(action);return b;
        }
        if(_workerContextEnabled)
        {
            top.AddThemeConstantOverride("separation",10);
            actions.AddThemeConstantOverride("separation",4);
            _treasury=GaAtlasIconography.Metric(top,GaAtlasGlyph.Treasury,"Treasury");
            _population=GaAtlasIconography.Metric(top,GaAtlasGlyph.Population,"Population");
            _turn=GaAtlasIconography.Metric(actions,GaAtlasGlyph.Turn,"Current turn");
            var scale=new PanelContainer{MouseFilter=MouseFilterEnum.Stop,SizeFlagsVertical=SizeFlags.ShrinkCenter};
            scale.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Marker));
            actions.AddChild(scale);
            _atlasScaleIndicator=new Label{CustomMinimumSize=new Vector2(44,26),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                MouseFilter=MouseFilterEnum.Ignore};
            _atlasScaleIndicator.AddThemeColorOverride("font_color",GaAtlasMaterial.Brass);
            _atlasScaleIndicator.AddThemeFontSizeOverride("font_size",13);
            scale.AddChild(_atlasScaleIndicator);
            Button AtlasAction(GaAtlasGlyph glyph,string help,Action action)
            {
                var button=GaAtlasIconography.Action(glyph,help);
                actions.AddChild(button);button.Pressed+=()=>Execute(action);return button;
            }
            _mapMode=AtlasAction(GaAtlasGlyph.Globe,"Strategic map (M)",ToggleMap);
            _civilianInspectorToggle=GaAtlasIconography.Action(GaAtlasGlyph.Tools,"Tools (Tab)");
            _civilianInspectorToggle.ToggleMode=true;
            actions.AddChild(_civilianInspectorToggle);
            _civilianInspectorToggle.Pressed+=ToggleRecomposedInspector;
            // Fixed footprint: pending-order count does not move the
            // turn button, even when the count changes.
            _atlasPreparedCount=GaAtlasIconography.Metric(actions,GaAtlasGlyph.Orders,"Prepared orders");
            _atlasPreparedCount.CustomMinimumSize=new Vector2(36,24);
            _atlasPreparedCount.HorizontalAlignment=HorizontalAlignment.Center;
            _atlasPreparedCount.AddThemeFontSizeOverride("font_size",13);
            _advance=AtlasAction(GaAtlasGlyph.Advance,"End turn (E)",AdvanceRecomposed);
            GaAtlasMaterial.PaintButton(_advance,GaAtlasIconography.Ink(GaAtlasGlyph.Advance),primary:true);
            _workerContextOpen=AtlasAction(GaAtlasGlyph.Worker,"Selected worker (I)",OpenWorkerContext);
        }
        else
        {
            _treasury=Metric(top,"Treasury");_population=Metric(top,"Population");_turn=Metric(actions,"Turn");
            _mapMode=ActionButton(actions,"Map (M)",ToggleMap);
            _civilianInspectorToggle=new Button{Text="Tools (Tab)",FocusMode=FocusModeEnum.None};
            GaVisualFoundation.StyleHudAction(_civilianInspectorToggle);actions.AddChild(_civilianInspectorToggle);
            _civilianInspectorToggle.Pressed+=ToggleRecomposedInspector;
            _advance=ActionButton(actions,"End Turn (E)",AdvanceRecomposed);
        }

        // Transitional access to all existing controls. This is not the
        // final inspector design, nor a permanent reservation of map area.
        var surface=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop};
        surface.AddThemeStyleboxOverride("panel",_workerContextEnabled?
            GaAtlasMaterial.Surface(GaAtlasSurface.Window):GaVisualFoundation.HudObjectSurface());
        root.AddChild(surface);surface.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        surface.OffsetLeft=-344;surface.OffsetRight=-8;
        surface.OffsetTop=64;surface.OffsetBottom=-64;
        _civilianInspector=surface;
        var scroll=new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        surface.AddChild(scroll);
        var panel=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _civilianPanel=panel;scroll.AddChild(panel);
        var tools=new VBoxContainer();panel.AddChild(tools);
        _purchasePrice=Metric(tools,"Next worker");
        _buy=ActionButton(tools,"+ Worker",QueueRecomposedPurchase);
        ActionButton(tools,"Relief (V)",ToggleRelief);
        _civilianReview=new Button{Text="Reveal (F8)",FocusMode=FocusModeEnum.None};
        GaVisualFoundation.StyleHudAction(_civilianReview);tools.AddChild(_civilianReview);
        _civilianReview.Pressed+=ToggleRecomposedReview;
        _civilianReview.Visible=_civilian.Capabilities.GeographyReview;
        _civilianReview.Disabled=!_civilian.Capabilities.GeographyReview;
        if(_civilianEnergyEnabled)ActionButton(tools,"Energy (I)",OpenRecomposedEnergy);
        VBoxContainer Card(string title)
        {
            var frame=new PanelContainer();frame.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudObjectSurface());
            panel.AddChild(frame);var box=new VBoxContainer();frame.AddChild(box);
            var heading=new Label{Text=title};GaVisualFoundation.StyleHudSectionTitle(heading);box.AddChild(heading);return box;
        }
        var unit=Card("UNIT");
        _workers=new OptionButton();unit.AddChild(_workers);
        _workers.ItemSelected+=index=>{
            if(!_geographyReview&&index>=0&&index<_state.Workers.Count){_selected=_state.Workers[(int)index].Worker;_actorSelected=true;if(_workerContextEnabled)_selectedTile=_state.Workers[(int)index].Tile;FocusSelected();RefreshRecomposedSelection();if(_workerContextEnabled&&!_atlas)OpenWorkerContext();RequestMapRedraw();}
        };
        _unitReadout=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};unit.AddChild(_unitReadout);
        _move=ActionButton(unit,"Move help (G)",ArmRecomposedMove);
        _move.TooltipText="Right-click a known adjacent destination; G is optional.";
        _civilianProducts=new OptionButton();unit.AddChild(_civilianProducts);
        _civilianConvert=ActionButton(unit,"Queue conversion",()=>{
            int i=_civilianProducts.Selected;if(i>=0&&i<_civilianChoices.Count)QueueRecomposedConversion(_civilianChoices[i]);
        });
        _civilianProducts.Visible=_civilianConvert.Visible=_civilian.Capabilities.CollectiveConversion;
        var context=Card("CONTEXT / ORDERS");
        _civilianBuildSites=new OptionButton();context.AddChild(_civilianBuildSites);
        _civilianBuildAmount=new LineEdit{PlaceholderText="Investment (money)",Text="0.1"};context.AddChild(_civilianBuildAmount);
        _civilianBuildSites.ItemSelected+=_=>RefreshRecomposedBuildAmount();
        _civilianBuild=ActionButton(context,"Queue construction",QueueRecomposedConstruction);
        _terrainReadout=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};context.AddChild(_terrainReadout);
        _civilianCancel=ActionButton(context,"Cancel draft (X)",ClearRecomposedDraft);
        _planetReadout=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};
        panel.AddChild(_planetReadout);
        ComposeStrategicControls(panel);
        Label Feedback(float topOffset,float bottomOffset)
        {
            var label=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,MouseFilter=MouseFilterEnum.Ignore};
            label.AddThemeColorOverride("font_color",Colors.White);
            label.AddThemeColorOverride("font_outline_color",Colors.Black);
            label.AddThemeConstantOverride("outline_size",4);
            root.AddChild(label);label.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
            label.OffsetLeft=8;label.OffsetRight=-8;
            label.OffsetTop=topOffset;label.OffsetBottom=bottomOffset;
            return label;
        }
        _civilianDraftReadout=Feedback(-66,-38);
        _civilianDraftReadout.Visible=false;
        _status=Feedback(-38,-8);
        if(_civilianEnergyEnabled)ComposeRecomposedEnergy();
        if(_workerContextEnabled)
        {
            // Productive actions live in the contextual window; do not
            // present the old arbitrary monetary editor in this profile.
            _civilianBuildSites.Visible=_civilianBuildAmount.Visible=_civilianBuild.Visible=false;
            ComposeWorkerContext();
            var closeReport=GaAtlasIconography.Action(GaAtlasGlyph.Report,"Last accepted economic close");
            top.AddChild(closeReport);
            ComposeOwnClosePanel(root,closeReport);
            ComposePreparedOrderPanel(root);
            closeReport.Pressed+=()=>_preparedOrderPanel?.Hide();
            ComposeTerrainInformation(root);
            ComposeStrategicAtlasRail(root);
            ComposeProvinceCard(root);
        }
    }

    private void ToggleRecomposedInspector()
    {
        _civilianInspector.Visible=!_civilianInspector.Visible;
        if(_workerContextEnabled)
        {
            _civilianInspectorToggle.SetPressedNoSignal(_civilianInspector.Visible);
            _civilianInspectorToggle.TooltipText=_civilianInspector.Visible?"Hide tools (Tab)":"Tools (Tab)";
        }
        else _civilianInspectorToggle.Text=_civilianInspector.Visible?"Hide tools (Tab)":"Tools (Tab)";
        RefreshProvinceCard();
    }

    private void RefreshAtlasMapAction()
    {
        if(RecomposedCivilianPreview&&_workerContextEnabled)
        {
            _mapMode.Icon=GaAtlasIconography.Get(_atlas?GaAtlasGlyph.Tactical:GaAtlasGlyph.Globe);
            _mapMode.TooltipText=_atlas?"Tactical map (M)":"Strategic map (M)";
        }
        else _mapMode.Text=_atlas?"Tactical (M)":"Map (M)";
    }

    private bool HasRecomposedDraft=>_civilianMove.HasValue||_civilianConversion is not null||_civilianPurchase!=0||_civilianConstruction is not null||_civilianEnergyDraft is not null||_contextDrafts.Count!=0||_contextMoves.Count!=0;
    private void ClearRecomposedDraft()
    {
        CancelConstructionPlacement();
        CancelPrimaryProspecting();
        _civilianMove=null;_civilianConversion=null;_civilianPurchase=0;_civilianConstruction=null;_civilianEnergyDraft=null;_contextDrafts.Clear();_contextMoves.Clear();_moveArmed=false;
    }
    private void RequireEmptyRecomposedDraft()
    {
        if(HasRecomposedDraft)throw new InvalidOperationException("Publish or cancel the current draft first.");
    }
    private void ArmRecomposedMove()
    {
        CancelConstructionPlacement();
        if(!_workerContextEnabled)RequireEmptyRecomposedDraft();
        if(_atlas||!_actorSelected||_civilian.MoveChoices(_selected).Count==0)
            throw new InvalidOperationException("Select an owned stationary worker in tactical view.");
        _moveArmed=!_moveArmed;
    }
    private void QueueRecomposedMove(PhysicalTacticalTileId target)
    {
        if(!_workerContextEnabled)RequireEmptyRecomposedDraft();
        if(_geographyReview||_atlas||!_actorSelected)
            throw new InvalidOperationException("Select an owned worker in tactical view.");
        if(!_civilian.MoveChoices(_selected).Contains(target))throw new ArgumentException("Require a known adjacent crossing.");
        CancelPrimaryProspecting();
        var w=_state.Workers.Single(w=>w.Worker==_selected);
        var step=new SuefFounderStep(_state.Owner,w.Worker,w.Tile,target);
        if(_workerContextEnabled)
        {
            _contextDrafts.Remove(w.Worker);
            _contextMoves[w.Worker]=step;
        }
        else _civilianMove=step;
    }
    private void QueueRecomposedPurchase()
    {
        if(!_workerContextEnabled)RequireEmptyRecomposedDraft();
        if(_civilianPurchase!=0UL||!_civilianView.CanPurchaseWorker||
            (_workerContextEnabled&&ContextDraftMoney(null)+_civilianView.NextWorkerPriceMoneyMicro!.Value>
                _state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro))
            throw new InvalidOperationException("Purchase unavailable within the draft budget.");
        _civilianPurchase=1;_moveArmed=false;
    }
    private void QueueRecomposedConversion(SuefTileConversionNomination choice)
    {
        RequireEmptyRecomposedDraft();
        if(!_civilian.ConversionChoices(_selected).Contains(choice))throw new ArgumentException("Require a viable own-site conversion.");
        _civilianConversion=choice;_moveArmed=false;
    }
    private static string RecomputedBuildName(SuefRecomposedConstructionChoice site)
    {
        string label=site.Target is { } target?ProductiveName(target):
            $"{(site.Bank.HasValue?"River port":site.Coastal?"Maritime port":"Ground connection")} → {site.Neighbor!.Value.FineStrategicCellId.Value}";
        return site.ProjectId.HasValue?$"{label} | remaining work {site.RemainingWorkMicro/1_000_000.0:F3}":label;
    }
    private void RefreshRecomposedBuildAmount()
    {
        int i=_civilianBuildSites.Selected;
        _civilianBuildAmount.Editable=i>=0&&i<_civilianBuildChoices.Count&&!_civilianBuildChoices[i].ProjectId.HasValue;
        _civilianBuild.Disabled=HasRecomposedDraft||i<0||i>=_civilianBuildChoices.Count||
            (!_civilianBuildChoices[i].ProjectId.HasValue&&_state.CashScaled<GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
    }
    private void QueueRecomposedConstruction()
    {
        RequireEmptyRecomposedDraft();
        int i=_civilianBuildSites.Selected;
        if(i<0||i>=_civilianBuildChoices.Count)throw new InvalidOperationException("Select a local construction site.");
        var site=_civilianBuildChoices[i];
        ulong amount=0;
        if(!site.ProjectId.HasValue&&(!TryReadFundingMoney(_civilianBuildAmount.Text,out amount)||amount==0UL))
            throw new ArgumentException("Enter a positive amount with at most six decimal places.");
        var intent=new SuefRecomposedConstructionIntent(site,amount);
        _civilian.ValidateConstruction(_civilianView.OpeningHash,intent);
        _civilianConstruction=intent;_moveArmed=false;
    }
    private void AdvanceRecomposed()
    {
        CancelConstructionPlacement();
        CancelPrimaryProspecting();
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var moves=_civilianMove is { } m?new[]{m}:Array.Empty<SuefFounderStep>();
        var next=_workerContextEnabled?
            WorkerContextSession.SubmitWorkerContexts(_civilianView.OpeningHash,_contextDrafts.Values.OrderBy(c=>c.Worker.Value).ToArray(),
                _contextMoves.Values.OrderBy(s=>s.Worker.Value).ToArray(),_civilianPurchase):
            _civilianEnergyDraft is { } energy?
            _civilian.SubmitElectricalConstruction(_civilianView.OpeningHash,energy.Worker,energy.Choice,energy.Money):
            _civilianConstruction is { } construction?
            _civilian.SubmitConstruction(_civilianView.OpeningHash,construction):
            _civilian.Submit(_civilianView.OpeningHash,moves,purchases:_civilianPurchase,conversion:_civilianConversion);
        ClearRecomposedDraft();
        GD.Print($"GA_SUEF_RECOMPOSED_TURN revision={next.Snapshot.Turn} submit_ms={watch.ElapsedMilliseconds}");
    }
    private void RefreshRecomposed()
    {
        bool follow=!_navigationReady;
        if(_navigationReady&&_state is not null&&_map is not null)
        {
            var w=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
            var tile=w is null?null:_map.Tiles.FirstOrDefault(t=>t.State.Tile==w.Tile);
            follow=tile is not null&&_navigation.Center(NorthAxis).DistanceSquaredTo(V(tile.Center))<1e-10f;
        }
        _civilianView=_civilian.Read();
        _state=_civilianView.Snapshot with {PendingMoves=_workerContextEnabled?_contextMoves.Values.OrderBy(s=>s.Worker.Value).ToArray():
            _civilianMove is { } m?new[]{m}:Array.Empty<SuefFounderStep>()};
        SuefPlayerMap nextMap;
        using(FoundationTurnProfiler.Measure("viewer.refresh.map"))nextMap=_civilian.Map(RiverCutoff);
        if(!ReferenceEquals(nextMap,_map)){_reviewMap=null;_reviewProjectionIndex=null;}
        _map=nextMap;
        RefreshTerrainInformationContext();
        if(!_state.Workers.Any(w=>w.Worker==_selected))
        {_selected=_state.Workers[0].Worker;_actorSelected=true;follow=true;}
        if(follow)FocusSelected();
        if(_selectedTile.HasValue&&!_map.Tiles.Any(t=>t.State.Tile==_selectedTile.Value))_selectedTile=null;
        _workers.Clear();
        foreach(var w in _state.Workers)
        {
            _workers.AddItem(w.DisplayName??$"Worker {w.Worker.Value}");
            if(_actorSelected&&w.Worker==_selected)_workers.Select(_workers.ItemCount-1);
        }
        if(!_actorSelected)_workers.Select(-1);
        _treasury.Text=FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        if(_workerContextEnabled)
        {
            var cash=_state.CashScaled;
            _treasury.Text=CompactTreasuryReading(cash);
            ((Control)_treasury.GetParent()).TooltipText=$"Treasury: {MoneyReading(cash)}";
        }
        RefreshOwnClosePanel();
        _population.Text=_state.Workers.Count.ToString();_turn.Text=_state.Turn.ToString();
        _purchasePrice.Text=_civilianView.NextWorkerPriceMoneyMicro is { } p?FormatMicro(p):"Unavailable";
        _buy.Disabled=_workerContextEnabled?!CanQueueContextPurchase():HasRecomposedDraft||!_civilianView.CanPurchaseWorker;
        RefreshAtlasMapAction();
        _planetReadout.Text=$"Disclosed: {_map.Tiles.Count} tiles | {_map.Regions.Count} regions";
        RefreshStrategicControls();
        RefreshRecomposedSelection();
        if(_workerContextEnabled&&_workerContextDialog.Visible)
        {
            if(_atlas||_geographyReview||!_actorSelected)_workerContextDialog.Hide();
            else RefreshOpenWorkerContext();
        }
        RequestMapRedraw();
    }

    private void SyncRecomposedWorkerSelection()
    {
        int index=Enumerable.Range(0,_state.Workers.Count).Where(i=>_state.Workers[i].Worker==_selected)
            .DefaultIfEmpty(-1).First();
        _workers.Select(_actorSelected?index:-1);
    }
    // Display-only. Divide the magnitude so the fractional part is
    // never negative; apply the sign once and round symmetrically.
    private static string CompactTreasuryReading(System.Numerics.BigInteger cash)
    {
        var cents=GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*10_000;
        var magnitude=System.Numerics.BigInteger.Abs(cash);
        string sign=cash.Sign<0?"-":"";
        if(!magnitude.IsZero&&magnitude<cents)return sign+"<0.01";
        var hundredths=System.Numerics.BigInteger.DivRem(magnitude,cents,out var remainder);
        if(remainder*2>=cents)hundredths++;
        return sign+(hundredths/100).ToString(System.Globalization.CultureInfo.InvariantCulture)+"."+
            (hundredths%100).ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
    }

    private void RefreshRecomposedSelection()
    {
        using var phase=FoundationTurnProfiler.Measure("viewer.selection");
        var w=_actorSelected?_state.Workers.FirstOrDefault(w=>w.Worker==_selected):null;
        var workerTile=w is null?null:_state.Tiles.FirstOrDefault(t=>t.Tile==w.Tile);
        _unitReadout.Text=w is null?"Select a worker.":
            $"{w.Activity} | {ItemReading(w.Commodity)}\n"+
            (workerTile?.ProvinceName is { } province?$"{province}\n":"")+
            $"Tile {w.Tile.FineStrategicCellId.Value}";
        _civilianChoices=!_civilian.Capabilities.CollectiveConversion||w is null||HasRecomposedDraft?Array.Empty<SuefTileConversionNomination>():_civilian.ConversionChoices(w.Worker);
        _civilianProducts.Clear();
        foreach(var choice in _civilianChoices)_civilianProducts.AddItem($"{choice.Occupation} | {ItemReading(choice.Commodity)}");
        _civilianConvert.Disabled=_civilianChoices.Count==0;
        _move.Disabled=w is null||(!_workerContextEnabled&&HasRecomposedDraft)||_atlas||_civilian.MoveChoices(w.Worker).Count==0;
        _civilianCancel.Disabled=!HasRecomposedDraft&&!_moveArmed;
        if(_workerContextEnabled)
            _workerContextOpen.Disabled=w is null||_atlas;
        _civilianBuildChoices=_workerContextEnabled||w is null||HasRecomposedDraft?Array.Empty<SuefRecomposedConstructionChoice>():_civilian.ConstructionChoices(w.Worker);
        _civilianBuildSites.Clear();
        foreach(var site in _civilianBuildChoices)_civilianBuildSites.AddItem(RecomputedBuildName(site));
        RefreshRecomposedBuildAmount();
        var tile=_selectedTile is { } selected?_map.Tiles.FirstOrDefault(t=>t.State.Tile==selected):null;
        string draft=_workerContextEnabled?ContextDraftReading():
            _civilianEnergyDraft is { } energy?ElectricalChoiceName(energy.Choice):
            _civilianMove is { } m?$"Move to {m.Target.FineStrategicCellId.Value}":
            _civilianConversion is { } c?$"Convert to {ItemReading(c.Commodity)}":
            _civilianPurchase>0?"Purchase one worker":_civilianConstruction is { } b?
                $"{RecomputedBuildName(b.Site)} | {(b.Site.ProjectId.HasValue?"Assign work":FormatMicro(b.MoneyMicro))}":"None";
        if(_workerContextEnabled)RefreshPreparedOrderHud(draft);
        _civilianDraftReadout.Text=HasRecomposedDraft?$"Draft: {draft} | E publishes; X cancels.":
            _moveArmed?"Move armed | X cancels.":"";
        _civilianDraftReadout.Visible=HasRecomposedDraft||_moveArmed;
        _terrainReadout.Text=(tile is null?"":
            (tile.State.ProvinceName is { } name?$"{name}\n":"")+
            $"Tile {tile.State.Tile.FineStrategicCellId.Value} | {tile.State.Terrain}\n")+
            $"Pending: {draft}\nOwn active / funded projects: {_state.OwnGroundProjects.Count+_state.OwnProductiveProjects.Count}\nE publishes; X cancels.";
    }
    private void ToggleRecomposedReview()
    {
        if(!_civilian.Capabilities.GeographyReview)
        {
            _status.Text="Full geography review is unavailable in this session.";
            return;
        }
        // Build before changing mode, so failure cannot leave orders locked.
        if(!_geographyReview)
        {
            try{_reviewMap??=_civilian.ReviewGeography(RiverCutoff);}
            catch(Exception e){_status.Text=e.Message;GD.PushError("GA_SUEF_REVIEW_FAIL "+e);return;}
        }
        _geographyReview=!_geographyReview;
        _preparedOrderPanel?.Hide();
        _reviewHydroTile=null;_hoverTile=null;_dragging=false;_dragMoved=false;_moveArmed=false;
        _civilianReview.Text=_geographyReview?"Player view (F8)":"Reveal (F8)";
        _advance.Disabled=_workers.Disabled=_civilianProducts.Disabled=_civilianBuildSites.Disabled=_geographyReview;
        if(_geographyReview)
        {
            _buy.Disabled=_move.Disabled=_civilianConvert.Disabled=_civilianBuild.Disabled=_civilianCancel.Disabled=true;
            _civilianBuildAmount.Editable=false;
            _civilianDraftReadout.Visible=false;
        }
        else
        {
            _buy.Disabled=_workerContextEnabled?!CanQueueContextPurchase():HasRecomposedDraft||!_civilianView.CanPurchaseWorker;
            RefreshRecomposedSelection();
        }
        _strategicHover=null;_strategicSelected=null;
        RefreshReviewReadout();RefreshStrategicControls();RequestMapRedraw();
        _status.Text=_geographyReview?
            $"DEVELOPMENT REVIEW — {_initialFounders.Length} original founders (numbered); no orders. F8 restores player view; M, zoom and pan available.":
            "Player view restored. Accepted knowledge and queued orders unchanged.";
        GD.Print($"GA_SUEF_CIVILIAN_REVIEW enabled={_geographyReview} revision={_state.Turn} displayed={DisplayMap.Tiles.Count} disclosed={_map.Tiles.Count}");
    }

    private PanelContainer? _atlasStyleStudy;
    private void ToggleAtlasStyleStudy()
    {
        if(!_workerContextEnabled)return;
        if(_atlasStyleStudy?.Visible==true){_atlasStyleStudy.Hide();return;}
        if(_atlasStyleStudy is null)
        {
            _atlasStyleStudy=GaAtlasStyleStudy.Build(()=>_atlasStyleStudy!.Hide());
            ((Control)_canvas.GetParent()).AddChild(_atlasStyleStudy);
            _atlasStyleStudy.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        ResetMapPointer();
        _atlasStyleStudy.Show();
    }

    private void RecomposedKey(InputEvent @event)
    {
        if(_civilianEnergyEnabled&&_civilianEnergyDialog.Visible)return;
        if(@event is not InputEventKey{Pressed:true,Echo:false} key)return;
        if(_perfReplayActive){GetViewport().SetInputAsHandled();return;}
        // Study is deliberately isolated from game shortcuts. Its sample
        // actions cannot prepare orders or publish a turn.
        if(_atlasStyleStudy?.Visible==true)
        {
            if(key.Keycode is Key.F6 or Key.Escape)ToggleAtlasStyleStudy();
            GetViewport().SetInputAsHandled();return;
        }
        if(key.Keycode==Key.F6&&_workerContextEnabled)
        {
            ToggleAtlasStyleStudy();GetViewport().SetInputAsHandled();return;
        }
        if(_dragging&&JumpNavigationActive)ResetMapPointer();
        switch(key.Keycode)
        {
            case Key.E:Execute(AdvanceRecomposed);break;
            case Key.M:Execute(ToggleMap);break;
            case Key.G:Execute(ArmRecomposedMove);break;
            case Key.C:
                if(!_workerContextEnabled||key.CtrlPressed||key.AltPressed||key.MetaPressed||key.ShiftPressed)return;
                TryWorkerShortcut(SuefWorkerContextAction.Cultivate);break;
            case Key.F:
                if(!_workerContextEnabled||key.CtrlPressed||key.AltPressed||key.MetaPressed||key.ShiftPressed)return;
                TryWorkerShortcut(SuefWorkerContextAction.Produce);break;
            case Key.I:
                if(_workerContextEnabled)Execute(OpenWorkerContext);
                else if(_civilianEnergyEnabled)Execute(OpenRecomposedEnergy);
                break;
            case Key.X:Execute(ClearRecomposedDraft);break;
            case Key.Escape:
                if(PrimaryProspectingActive)
                {
                    CancelPrimaryProspecting();_status.Text="Prospecting closed; pending orders preserved.";
                    RequestMapRedraw();break;
                }
                if(ConstructionPlacementActive)
                {
                    CancelConstructionPlacement();_status.Text="Placement cancelled; pending orders preserved.";
                    RequestMapRedraw();break;
                }
                if(_preparedOrderPanel?.Visible==true)
                {
                    _preparedOrderPanel.Hide();break;
                }
                if(_ownClosePanel?.Visible==true)
                {
                    _ownClosePanel.Hide();break;
                }
                if(_provinceCard?.Visible==true)
                {
                    CloseProvinceCard();break;
                }
                Execute(()=>{
                    if(_workerContextEnabled)
                    {
                        _workerContextDialog.Hide();_moveArmed=false;_actorSelected=false;_selectedTile=null;
                    }
                    else if(HasRecomposedDraft||_moveArmed)ClearRecomposedDraft();
                    else {_actorSelected=false;_selectedTile=null;}
                });
                break;
            case Key.V:ToggleRelief();break;
            case Key.F7:ToggleReliefPerspective();break;
            case Key.B:ToggleReliefVegetation();break;
            case Key.P:
                if(IndependentStrategic)SetStrategicTheme((_strategicTheme+1)%4);
                else ToggleReliefPalette();
                break;
            case Key.Q:RotateView(15f);break;
            case Key.R:RotateView(-15f);break;
            case Key.N:SetViewBearing(0f);break;
            case Key.F8:CancelConstructionPlacement();CancelPrimaryProspecting();ToggleRecomposedReview();RefreshTerrainInformationContext();break;
            case Key.F9:TogglePerformanceProbe();break;
            case Key.F10:_=ReplayTacticalNavigation();break;
            case Key.F11:if(_geographyReview&&ReliefActive)ToggleJumpNavigation();break;
            case Key.Tab:ToggleRecomposedInspector();break;
            default:return;
        }
        GetViewport().SetInputAsHandled();
    }
    // Presentation only: stable diagnostic hues, not canonical civilization
    // colors. Labels remain legible if nearby hues or tiles coincide.
    private void DrawInitialFounders(IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles)
    {
        if(!RecomposedCivilianPreview||!_geographyReview)return;
        var font=ThemeDB.FallbackFont;
        foreach(var founder in _initialFounders)
        {
            if(!tiles.TryGetValue(founder.Tile,out var tile))continue;
            var pos=tile.Center;
            var color=Color.FromHsv((float)(((founder.Owner.Value-1UL)*0.618033988749895)%1.0),0.72f,0.98f);
            _canvas.DrawCircle(pos,10f,Colors.Black);
            _canvas.DrawCircle(pos,8f,color);
            _canvas.DrawArc(pos,9f,0,Mathf.Tau,24,Colors.White,1.5f,true);
            string label=founder.Owner.Value.ToString();
            var offset=new Vector2(11,-8);
            _canvas.DrawStringOutline(font,pos+offset,label,HorizontalAlignment.Left,-1,16,5,Colors.Black);
            _canvas.DrawString(font,pos+offset,label,HorizontalAlignment.Left,-1,16,Colors.White);
        }
    }

    // Focused real-scene input witness. Use the actual picking callback,
    // legal session choices and accepted publication, not a mock rule engine.
    private async System.Threading.Tasks.Task RunRecomposedDirectMoveSmoke()
    {
        if(_atlas||_geographyReview||!ReliefActive||_civilianInspector.Visible)
            throw new InvalidOperationException("Expected ordinary tactical player view with tools closed.");
        var opening=_civilianView.OpeningHash;
        ulong turn=_state.Turn;
        var worker=_state.Workers.Single();
        FocusSelected();
        var view=ReliefPresentation();
        var relief=_playerRelief!;
        relief.VerifyCivilianFigures(_state);
        if(relief.CivilianFigureCount!=1||!relief.HasCivilianFigure(worker.Tile))
            throw new InvalidOperationException("Expected one original worker billboard.");
        long updates=relief.CivilianFigureUpdates;
        long cropUpdates=relief.CropUpdates;
        ReliefPresentation();
        if(relief.CivilianFigureUpdates!=updates||relief.CropUpdates!=cropUpdates)
            throw new InvalidOperationException("Unchanged map rebuilt civilian or agricultural sprites.");
        relief.VerifyCropFigures(_state);
        if(worker.Activity!=PhysicalWorkerActivity.Producing||relief.CropTileCount!=0||
            _civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Legacy producing founder without capital must not create a plantation.");
        GD.Print("GA_SUEF_VISUAL_CROP_PASS uncapitalized_producer=true crop=false reuse=true authority=true");
        if(System.Environment.GetEnvironmentVariable("GA_SUEF_UNIT_CAPTURE") is { } capture)
        {
            System.IO.Directory.CreateDirectory(capture);
            RequestMapRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            var image=GetViewport().GetTexture().GetImage();
            if(image.IsEmpty()||image.SavePng(System.IO.Path.Combine(capture,"civilian-opening.png"))!=Error.Ok)
                throw new InvalidOperationException("Could not capture civilian opening.");
        }
        var legal=_civilian.MoveChoices(worker.Worker);
        var source=view.Tiles.Single(t=>t.Tile.State.Tile==worker.Tile);
        var target=view.Tiles.FirstOrDefault(t=>legal.Contains(t.Tile.State.Tile)&&
            Hit(t.Center)?.Tile.State.Tile==t.Tile.State.Tile);
        if(target is null||Hit(source.Center)?.Tile.State.Tile!=worker.Tile)
            throw new InvalidOperationException("Expected a pickable worker and legal disclosed adjacent destination.");
        var destination=target.Tile.State.Tile;
        void Click(Vector2 point,MouseButton button)
        {
            OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=button,Position=point});
            OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=button,Position=point});
        }
        void KeyPress(Key key)=>RecomposedKey(new InputEventKey{Pressed=true,Keycode=key});
        void RequireUnchanged()
        {
            if(_civilian.Read().OpeningHash!=opening||_state.Turn!=turn)
                throw new InvalidOperationException("Input modified accepted state before E.");
        }
        KeyPress(Key.Escape);
        if(_actorSelected||HasRecomposedDraft)throw new InvalidOperationException("Escape did not deselect.");
        var spritePoint=relief.CivilianFigurePoint(worker.Worker);
        if(relief.PickCivilianFigure(spritePoint)!=worker.Worker)
            throw new InvalidOperationException("Actual billboard center did not pick the worker.");
        Click(spritePoint,MouseButton.Left);
        if(!_actorSelected||_selected!=worker.Worker||_selectedTile!=worker.Tile||_moveArmed||HasRecomposedDraft)
            throw new InvalidOperationException("Direct sprite selection failed or drafted a command.");
        RequireUnchanged();
        GD.Print("GA_SUEF_VISUAL_SELECT_PASS sprite=true selected=true authority=true");
        var center=_navigation.Center(NorthAxis);
        Click(source.Center,MouseButton.Right);
        if(HasRecomposedDraft||_navigation.Center(NorthAxis)!=center)
            throw new InvalidOperationException("Invalid destination drafted an order or moved camera.");
        Click(target.Center,MouseButton.Right);
        if(_civilianMove is not { } draft||draft.Worker!=worker.Worker||draft.Target!=destination||
            _state.PendingMoves.Count!=1||!_civilianDraftReadout.Visible||_moveArmed||_civilianInspector.Visible)
            throw new InvalidOperationException("Direct right-click did not expose the correct unarmed draft.");
        RequireUnchanged();
        Click(target.Center,MouseButton.Right);
        if(_civilianMove!=draft||_state.PendingMoves.Count!=1)
            throw new InvalidOperationException("Repeated right-click replaced the single pending draft.");
        RequireUnchanged();
        KeyPress(Key.X);
        if(HasRecomposedDraft||_state.PendingMoves.Count!=0||_civilianDraftReadout.Visible||!_actorSelected)
            throw new InvalidOperationException("X did not cancel while preserving selection.");
        RequireUnchanged();
        KeyPress(Key.M);
        Click(_canvas.Size*.5f,MouseButton.Right);
        if(HasRecomposedDraft)throw new InvalidOperationException("Strategic right-click drafted movement.");
        RequireUnchanged();
        KeyPress(Key.M);
        FocusSelected();
        var restored=ReliefPresentation().Tiles.Single(t=>t.Tile.State.Tile==destination);
        Click(restored.Center,MouseButton.Right);
        if(_civilianMove is not { } next||next.Target!=destination)
            throw new InvalidOperationException("Requeue after strategic navigation failed.");
        RequireUnchanged();
        KeyPress(Key.E);
        var moved=_state.Workers.Single(w=>w.Worker==worker.Worker);
        if(_state.Turn!=turn+1||_civilian.Read().OpeningHash==opening||HasRecomposedDraft||
            (moved.Tile!=destination&&moved.TravelDestination!=destination))
            throw new InvalidOperationException("E did not publish the actual movement or journey.");
        ReliefPresentation();
        relief.VerifyCivilianFigures(_state);
        relief.VerifyCropFigures(_state);
        if(!relief.HasCivilianFigure(moved.Tile))
            throw new InvalidOperationException("Accepted worker position has no billboard.");
        GD.Print("GA_SUEF_VISUAL_UNIT01_PASS atlas=true resident=true depth=true reuse=true accepted=true");
        GD.Print("GA_SUEF_UX03_MOVE_PASS select=true direct=true invalid=true single=true cancel=true strategic=true publish=true");
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetTree().Quit();
    }

    // Real scene and input callbacks, with the already qualified small
    // hybrid startup recipe. Kernel tests cover the other typed batches.
    private async System.Threading.Tasks.Task RunProvinceCivilianSmoke()
    {
        if(_state.Turn!=1UL||_map.Turn!=_state.Turn||_map.Regional!=new GoldbergParameters(12,0)||
            _civilianReview.Visible||!_civilianReview.Disabled||_civilianProducts.Visible||
            _civilianConvert.Visible||!_civilianConvert.Disabled||_geographyReview||_atlas||
            _initialFounders.Length!=0||_map.GeographyReview||_map.FaultReview is not null)
            throw new InvalidOperationException("Provincial scope or unsupported controls are incorrect.");
        var opening=_civilianView.OpeningHash;var originalMap=_map;
        void KeyPress(Key key)=>RecomposedKey(new InputEventKey{Pressed=true,Keycode=key});
        KeyPress(Key.F8);
        if(_geographyReview||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Unsupported review modified accepted state.");
        KeyPress(Key.M);
        if(!_atlas||_civilian.Read().OpeningHash!=opening)throw new InvalidOperationException("Strategic navigation changed authority.");
        KeyPress(Key.M);
        if(_atlas||!ReferenceEquals(originalMap,_map))throw new InvalidOperationException("Tactical return rebuilt accepted map.");
        var worker=_state.Workers.Single();
        var choices=_civilian.MoveChoices(worker.Worker);
        if(choices.Count==0)throw new InvalidOperationException("Expected a legal movement draft.");
        Execute(()=>QueueRecomposedMove(choices[0]));
        if(!HasRecomposedDraft||_civilian.Read().OpeningHash!=opening||_state.PendingMoves.Count!=1)
            throw new InvalidOperationException("Draft changed accepted provincial opening.");
        KeyPress(Key.X);
        if(HasRecomposedDraft||_state.PendingMoves.Count!=0||_civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Cancel changed provincial authority.");
        KeyPress(Key.E);
        if(_state.Turn!=2UL||_map.Turn!=2UL||_civilian.Read().OpeningHash==opening||
            HasRecomposedDraft||ReferenceEquals(originalMap,_map))
            throw new InvalidOperationException("Actual provincial close did not reach UI.");
        var accepted=_civilian.Read().OpeningHash;
        var acceptedMap=_map;
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        if(_civilian.Read().OpeningHash!=accepted||!ReferenceEquals(_civilian.Map(RiverCutoff),acceptedMap))
            throw new InvalidOperationException("Rendering modified accepted provincial state.");
        GD.Print("GA_PROVINCE_GODOT_PASS scoped=true unsupported=true draft=true cancel=true map=true close=true");
        GetTree().Quit();
    }

    private async void RunRecomposedSmoke()
    {
        try
        {
            for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(_continuousTerritorial){await RunContinuousTerritorialSmoke();return;}
            if(_workerContextEnabled){await RunWorkerContextSmoke();return;}
            if(_provincialCivilian){await RunProvinceCivilianSmoke();return;}
            if(_civilianEnergyEnabled){await RunRecomposedEnergySmoke();return;}
            var initial=_civilianView.OpeningHash;ulong turn=_state.Turn;
            if(_planetReadout.GetParent()!=_civilianPanel||
                _civilianPanel.GetChildren().OfType<PanelContainer>().Count()!=2)
                throw new InvalidOperationException("Civilian shell must contain only unit/context cards and textual world readout.");
            GD.Print("GA_SUEF_NO_PLANET_INSET_PASS civilian=true cards=2");
            var viewportSize=_canvas.Size;
            if(_civilianInspector.Visible||_canvas.GetParent()!=_civilianInspector.GetParent()||
                _canvas.AnchorLeft!=0f||_canvas.AnchorTop!=0f||_canvas.AnchorRight!=1f||_canvas.AnchorBottom!=1f||
                viewportSize!=((Control)_canvas.GetParent()).Size)
                throw new InvalidOperationException("Map-first shell did not start with an unobstructed full-size canvas.");
            ToggleRecomposedInspector();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_civilianInspector.Visible||_canvas.Size!=viewportSize)
                throw new InvalidOperationException("Opening tools resized the map.");
            ToggleRecomposedInspector();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(_civilianInspector.Visible||_canvas.Size!=viewportSize||_civilian.Read().OpeningHash!=initial||_state.Turn!=turn)
                throw new InvalidOperationException("Closing tools changed viewport or accepted state.");
            GD.Print("GA_SUEF_UX02_SHELL_PASS full_rect=true optional_tools=true unchanged=true");
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_FRAMING_SMOKE")=="1")
            {
                if(!_atlas||!_geographyReview||!_map.CalibratedRelief||_map.Physical.M!=96)
                    throw new InvalidOperationException("Expected actual calibrated strategic founder opening.");
                var worker=_state.Workers.Single();
                var founder=_map.Tiles.Single(t=>t.State.Tile==worker.Tile);
                // The first tactical entrance must explicitly return to the
                // local founder, even after browsing the strategic globe.
                _navigation.SetCenter(-V(founder.Center),NorthAxis);
                ToggleMap();
                var frame=ReliefPresentation();
                var foot=frame.Tiles.Single(t=>t.Tile.State.Tile==worker.Tile).Center;
                if(_navigation.Center(NorthAxis).DistanceSquaredTo(V(founder.Center))>1e-10f||
                    foot.DistanceTo(_canvas.Size*.5f)>2f)
                    throw new InvalidOperationException($"Initial tactical founder missed screen center: foot={foot} canvas={_canvas.Size}.");
                ToggleRecomposedReview();
                frame=ReliefPresentation();
                foot=frame.Tiles.Single(t=>t.Tile.State.Tile==worker.Tile).Center;
                _playerRelief!.VerifyCivilianFigures(_state);
                _playerRelief.VerifyCropFigures(_state);
                if(foot.DistanceTo(_canvas.Size*.5f)>2f||_civilian.Read().OpeningHash!=initial||_state.Turn!=turn)
                    throw new InvalidOperationException("Player framing changed focus or accepted state.");
                if(System.Environment.GetEnvironmentVariable("GA_SUEF_FRAMING_CAPTURE") is { } capture)
                {
                    System.IO.Directory.CreateDirectory(capture);
                    RequestMapRedraw();
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    var image=GetViewport().GetTexture().GetImage();
                    if(image.IsEmpty()||image.SavePng(System.IO.Path.Combine(capture,"g96-founder-centered.png"))!=Error.Ok)
                        throw new InvalidOperationException("Unable to capture centered founder scene.");
                }
                GD.Print($"GA_SUEF_VISUAL_FRAMING_PASS g96=true first=true altitude=true scoped=true authority=true error_px={foot.DistanceTo(_canvas.Size*.5f):F3}");
                GetTree().Quit(0);return;
            }
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_UX_MOVE_SMOKE")=="1")
            {
                await RunRecomposedDirectMoveSmoke();
                return;
            }
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_MANUAL_FOUNDER_SMOKE")=="1")
            {
                int requested=int.Parse(System.Environment.GetEnvironmentVariable("GA_SUEF_MANUAL_CIVS")!);
                if(!_geographyReview||!_atlas||_initialFounders.Length!=requested||
                    _initialFounders.Any(f=>!DisplayMap.Tiles.Any(t=>t.State.Tile==f.Tile)))
                    throw new InvalidOperationException("Initial global founder review missing actual positions.");
                // Each founder must be projectable on the actual globe, not
                // only the currently visible hemisphere.
                var center=_navigation.Center(NorthAxis);
                foreach(var founder in _initialFounders)
                {
                    var tile=DisplayMap.Tiles.Single(t=>t.State.Tile==founder.Tile);
                    _navigation.SetCenter(V(tile.Center),NorthAxis);
                    if(!StrategicSource().Founders.TryGetValue(founder.Tile,out var position)||
                        !TryStrategicPoint(position,out _))
                        throw new InvalidOperationException("Founder not projectable.");
                }
                _navigation.SetCenter(center,NorthAxis);
                VerifyIndependentStrategic();
                if(DisplayMap.ScopedLakeReview is not { } hydrology||hydrology.Rivers.Count==0)
                    throw new InvalidOperationException("Expected exposed canonical rivers in full conserved-lake review.");
                var edges=DisplayMap.Rivers.Select(r=>r.Edge.FineStrategicEdgeId).ToHashSet();
                if(hydrology.Rivers.Any(r=>!edges.Contains(r.Edge)))
                    throw new InvalidOperationException("Rendered reach is outside the canonical river domain.");
                GD.Print($"GA_SUEF_RIVER_DENSITY_VIEW canonical={edges.Count} exposed={hydrology.Rivers.Count} scope=true");
                // Focused strategic qualification uses the same real scene,
                // source, full/player-scope witnesses and authority checks.
                // It does not enter the accumulated tactical benchmark.
                if(System.Environment.GetEnvironmentVariable("GA_SUEF_STRATEGIC_SMOKE")=="1")
                {
                    var strategicSource=StrategicSource();
                    var originalView=ProjectStrategic();
                    if(originalView.Rivers.Length==0)
                        throw new InvalidOperationException("Expected visible strategic river geometry.");
                    _navigation.SetCenter(-center,NorthAxis);
                    RequestMapRedraw();
                    var opposite=ProjectStrategic();
                    if(ReferenceEquals(originalView,opposite)||!ReferenceEquals(strategicSource,StrategicSource()))
                        throw new InvalidOperationException("Strategic camera did not reuse source and reproject.");
                    VerifyStrategicRivers(strategicSource,opposite);
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    _navigation.SetCenter(center,NorthAxis);
                    RequestMapRedraw();
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    VerifyIndependentStrategic();
                    ToggleRecomposedReview();
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    VerifyIndependentStrategic();
                    if(_geographyReview||_civilian.Read().OpeningHash!=initial||_state.Turn!=turn)
                        throw new InvalidOperationException("Strategic review altered accepted opening.");
                    GD.Print($"GA_CI_STRATEGIC_PASS count={requested} camera=true full=true scoped=true authority=true tactical_benchmark=false");
                    GD.Print($"GA_SUEF_MANUAL_FOUNDER_REVIEW_PASS count={requested} actual=true unchanged=true");
                    GetTree().Quit(0);return;
                }
                // Real G96 conserved-lakes tactical scene, not a synthetic
                // geometry benchmark. Force two rebuilds of the same source.
                ToggleMap();
                if(!ReliefActive)throw new InvalidOperationException("Expected tactical relief during PERF01 smoke.");
                EnsurePlayerRelief();
                _playerRelief!.VerifyIndexedRebuild(ReliefPresentation,()=>ReliefPresentationCore(false));
                _playerRelief.VerifyScopedBankIndex();
                if(System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PROFILE") is { } profile)
                {
                    var coverageFocus=_navigation.Center(NorthAxis);float originalZoom=_tacticalZoom;
                    // Deliberately inspect the highest actual disclosed tile,
                    // rather than assuming a founder sits in extreme relief.
                    var peak=DisplayMap.Tiles.Where(t=>t.State.Terrain is not (SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater)).MaxBy(t=>t.RelativeElevationRaw.GetValueOrDefault())!;
                    _navigation.SetCenter(V(peak.Center),NorthAxis);
                    VerifyReviewReliefProjection();
                    // Keep the prior independent fresh-build coverage gate.
                    _playerRelief.WindowReuseEnabled=false;
                    foreach(float zoom in new[]{StrategicMinZoom,1f,StrategicMaxZoom})
                    {
                        _tacticalZoom=zoom;
                        var frame=ReliefPresentation();
                        _playerRelief.VerifyFullReviewCoverage();
                        _playerRelief.VerifyIndexedPicking();
                        GD.Print(FormattableString.Invariant($"GA_WORLDGEN21E_COVERAGE profile={profile} peak={peak.State.Tile.FineStrategicCellId.Value} zoom={zoom:F2} tiles={frame.Tiles.Count} faces={_playerRelief.SubmittedFaces} trees={_playerRelief.SubmittedTreeInstances} rays=25"));
                    }
                    // Build a wide window once, then vary only the lens.
                    // Every reuse must retain actual physical ray coverage.
                    _tacticalZoom=StrategicMinZoom;ReliefPresentation();
                    _playerRelief.WindowReuseEnabled=true;
                    long builds=_playerRelief.MeshBuilds,reuses=_playerRelief.WindowReuses;
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    long bytes=GC.GetAllocatedBytesForCurrentThread();
                    foreach(float zoom in new[]{1f,StrategicMaxZoom,1f,StrategicMinZoom})
                    {
                        _tacticalZoom=zoom;ReliefPresentation();
                        _playerRelief.VerifyFullReviewCoverage();
                    }
                    if(_playerRelief.MeshBuilds!=builds||_playerRelief.WindowReuses!=reuses+4)
                        throw new InvalidOperationException("Bounded zoom round trip rebuilt resident geometry.");
                    GD.Print(FormattableString.Invariant($"GA_PERF03A_ZOOM profile={profile} builds=0 reuses=4 rays=100 elapsed_ms={timer.Elapsed.TotalMilliseconds:F2} allocated={GC.GetAllocatedBytesForCurrentThread()-bytes}"));
                    // Keep exhaustive parity work outside the PERF03A
                    // timing and allocation sample. Vegetation LOD is a
                    // presentation-only change on the same resident mesh.
                    _playerRelief.VerifyTreePresentation(StrategicMinZoom);
                    foreach(float zoom in new[]{1f,StrategicMaxZoom,1f,StrategicMinZoom})
                    {
                        _tacticalZoom=zoom;ReliefPresentation();
                        _playerRelief.VerifyIndexedPicking();
                        _playerRelief.VerifyTreePresentation(zoom);
                    }
                    if(_playerRelief.MeshBuilds!=builds||_playerRelief.WindowReuses!=reuses+8)
                        throw new InvalidOperationException("Picking parity round trip rebuilt resident geometry.");
                    _tacticalZoom=StrategicMaxZoom;ReliefPresentation();
                    var panAnchor=_navigation.Center(NorthAxis);
                    var panAxis=ViewNorth(_navigation).Cross(panAnchor).Normalized();
                    float savedBearing=_viewBearing;
                    long panBuilds=_playerRelief.MeshBuilds,panReuses=_playerRelief.WindowReuses;
                    for(int step=1;step<=4;step++)
                    {
                        float angle=step*.009f;
                        _navigation.SetCenter((panAnchor*Mathf.Cos(angle)+panAxis*Mathf.Sin(angle)).Normalized(),NorthAxis);
                        ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    }
                    _navigation.SetCenter(panAnchor,NorthAxis);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    SetViewBearing(savedBearing+15f);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    SetViewBearing(savedBearing);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    if(_playerRelief.MeshBuilds!=panBuilds||_playerRelief.WindowReuses!=panReuses+7)
                        throw new InvalidOperationException("Bounded pan and bearing rebuilt resident geometry.");
                    _navigation.SetCenter((panAnchor*Mathf.Cos(.08f)+panAxis*Mathf.Sin(.08f)).Normalized(),NorthAxis);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    if(_playerRelief.MeshBuilds!=panBuilds+1)
                        throw new InvalidOperationException("Distant pan failed to re-anchor.");
                    GD.Print($"GA_PERF03C_PAN profile={profile} builds=0 reuses=7 rays=200 reanchor=true");
                    // Force distinct mesh windows; verify the sector cache
                    // survives an intervening distant view and preserves
                    // the exact returning terrain geometry and materials.
                    _playerRelief.WindowReuseEnabled=false;
                    _navigation.SetCenter(panAnchor,NorthAxis);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    var sectorWitness=_playerRelief.CoastalGeometryWitness(true);
                    _navigation.SetCenter((panAnchor*Mathf.Cos(.8f)+panAxis*Mathf.Sin(.8f)).Normalized(),NorthAxis);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    long priorReturns=_playerRelief.SectorReturnHits,priorFans=_playerRelief.CanonicalFanHits;
                    _navigation.SetCenter(panAnchor,NorthAxis);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    long returnHits=_playerRelief.SectorReturnHits-priorReturns;
                    long fanHits=_playerRelief.CanonicalFanHits-priorFans;
                    if(fanHits<=0)throw new InvalidOperationException("Returning window did not reuse canonical fans.");
                    _playerRelief.VerifyCanonicalFaceProjection();
                    GD.Print($"GA_PERF03E2_FAN profile={profile} return_fans={fanHits} parity=true");
                    if(returnHits<=0||!_playerRelief.SectorCacheWithinBudget||
                        sectorWitness!=_playerRelief.CoastalGeometryWitness(true))
                        throw new InvalidOperationException("Sector revisit lost cached bank readings or changed terrain.");
                    _playerRelief.WindowReuseEnabled=true;
                    GD.Print($"GA_PERF03E1_SECTOR profile={profile} return_hits={returnHits} rays=75 parity=true bounded=true {_playerRelief.SectorCacheTelemetry}");

                    // Diagnose the proposed canonical normal field on
                    // overlapping inclined terrain before changing shaders.
                    _playerRelief.WindowReuseEnabled=false;
                    _playerRelief.AuditCanonicalNormals(false);
                    _navigation.SetCenter((panAnchor*Mathf.Cos(.009f)+panAxis*Mathf.Sin(.009f)).Normalized(),NorthAxis);
                    ReliefPresentation();_playerRelief.AuditCanonicalNormals(true);
                    // Start with a broad ocean window, then force a
                    // different projection anchor. Interior flat sectors
                    // must reuse actual ArrayMesh resources, not only inputs.
                    var ocean=DisplayMap.Tiles.Where(t=>t.State.Terrain==SuefTerrainKind.OpenWater)
                        .MinBy(t=>t.RelativeElevationRaw.GetValueOrDefault())!;
                    _playerRelief.WindowReuseEnabled=false;
                    _tacticalZoom=StrategicMinZoom;
                    _navigation.SetCenter(V(ocean.Center),NorthAxis);
                    _playerRelief.VerifyOpaqueOcean(ReliefPresentation);
                    _playerRelief.VerifyFlatGpuSubmission();
                    var oceanAnchor=_navigation.Center(NorthAxis);
                    var oceanAxis=ViewNorth(_navigation).Cross(oceanAnchor).Normalized();
                    long gpuHits=_playerRelief.FlatGpuHits,gpuBuilds=_playerRelief.MeshBuilds;
                    const float sectorPan=.009f;
                    _navigation.SetCenter((oceanAnchor*Mathf.Cos(sectorPan)+oceanAxis*Mathf.Sin(sectorPan)).Normalized(),NorthAxis);
                    ReliefPresentation();_playerRelief.VerifyFullReviewCoverage();
                    _playerRelief.VerifyFlatGpuSubmission();
                    _playerRelief.VerifyCanonicalFaceProjection();
                    long reusedGpu=_playerRelief.FlatGpuHits-gpuHits;
                    if(reusedGpu<=0||_playerRelief.MeshBuilds!=gpuBuilds+1)
                        throw new InvalidOperationException("Different projection anchor did not reuse flat GPU sectors.");
                    // Allow the compatibility renderer to consume the
                    // actual sector meshes before closing the smoke scene.
                    for(int frame=0;frame<3;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    _playerRelief.WindowReuseEnabled=true;
                    GD.Print($"GA_PERF03E3A_GPU profile={profile} reused={reusedGpu} rays=50 parity=true {_playerRelief.FlatGpuTelemetry}");
                    // Same three anchors and zoom for both submission
                    // paths. Warm each at the same start outside timing.
                    _playerRelief.WindowReuseEnabled=false;
                    var replayRelief=_playerRelief!;
                    (double Ms,long Bytes,long Uploaded,int[] Faces,string Hash) Replay(bool enabled)
                    {
                        replayRelief.FlatGpuSectorsEnabled=enabled;
                        _navigation.SetCenter(oceanAnchor,NorthAxis);ReliefPresentation();
                        var faces=new int[3];
                        long before=replayRelief.TerrainUploadedVertices;
                        long bytes=GC.GetAllocatedBytesForCurrentThread();
                        var timer=System.Diagnostics.Stopwatch.StartNew();
                        for(int i=0;i<faces.Length;i++)
                        {
                            float angle=(i+1)*.009f;
                            _navigation.SetCenter((oceanAnchor*Mathf.Cos(angle)+oceanAxis*Mathf.Sin(angle)).Normalized(),NorthAxis);
                            ReliefPresentation();faces[i]=replayRelief.SubmittedFaces;
                        }
                        timer.Stop();
                        long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
                        long uploaded=replayRelief.TerrainUploadedVertices-before;
                        return (timer.Elapsed.TotalMilliseconds,allocated,uploaded,faces,replayRelief.CoastalGeometryWitness(true));
                    }
                    var referenceReplay=Replay(false);
                    long scratchHitsBefore=_playerRelief.FlatGpuScratchHits;
                    var hybridReplay=Replay(true);
                    long scratchHits=_playerRelief.FlatGpuScratchHits-scratchHitsBefore;
                    if(scratchHits<=0||!_playerRelief.FlatGpuScratchBounded)
                        throw new InvalidOperationException("Sector grouping scratch failed bounded reuse.");
                    var auxiliaryFrame=ReliefPresentation();
                    _playerRelief.VerifyInfrastructureContract(DisplayMap,auxiliaryFrame);
                    _playerRelief.VerifyMilitary(DisplayMap,auxiliaryFrame);
                    GD.Print($"GA_PERF03E3C_SCRATCH profile={profile} reused={scratchHits} bounded=true assets=true {_playerRelief.AuxGeometryTelemetry} {_playerRelief.FlatGpuTelemetry}");
                    if(!referenceReplay.Faces.SequenceEqual(hybridReplay.Faces)||
                        referenceReplay.Hash!=hybridReplay.Hash||
                        hybridReplay.Uploaded>=referenceReplay.Uploaded)
                        throw new InvalidOperationException("Hybrid replay changed terrain or failed to reduce upload volume.");
                    _playerRelief.VerifyFullReviewCoverage();_playerRelief.VerifyFlatGpuSubmission();
                    GD.Print(FormattableString.Invariant($"GA_PERF03E3B_REPLAY profile={profile} builds=3 parity=true reference_ms={referenceReplay.Ms:F2} hybrid_ms={hybridReplay.Ms:F2} reference_bytes={referenceReplay.Bytes} hybrid_bytes={hybridReplay.Bytes} reference_vertices={referenceReplay.Uploaded} hybrid_vertices={hybridReplay.Uploaded}"));
                    _playerRelief.WindowReuseEnabled=true;
                    _navigation.SetCenter(coverageFocus,NorthAxis);_tacticalZoom=originalZoom;ReliefPresentation();
                    _playerRelief.VerifyResidentScreenProjection();
                    VerifyJumpNavigation();
                    if(System.Environment.GetEnvironmentVariable("GA_SUEF_MILITARY_SEED")=="555555555")
                        await ReplayTacticalNavigation();
                }
                ToggleMap();
                ToggleRecomposedReview();
                VerifyIndependentStrategic();
                GD.Print("GA_SUEF_STRATEGIC01_PASS g12=true fine_projection=false themes=true fog=true founders=true authority=true");
                GD.Print("GA_SUEF_STRATEGIC02_PASS accepted_sales=true same_geometry=true four_themes=true scope=true");
                if(_geographyReview||_civilian.Read().OpeningHash!=initial||_state.Turn!=turn)
                    throw new InvalidOperationException("Founder review altered accepted opening.");
                GD.Print($"GA_SUEF_MANUAL_FOUNDER_REVIEW_PASS count={requested} actual=true unchanged=true");
                GetTree().Quit(0);return;
            }
            if(_player is not null||_map.FaultReview is not null||_map.GeographyReview||
                _map.Tiles.Count==0||_map.Tiles.Any(t=>t.ReliefBanks.Count==0)||ReliefPresentation().Tiles.Count==0)
                throw new InvalidOperationException("Require actual scoped civilian scene.");
            for(int i=0;i<_state.Workers.Count;i++)
                if(string.IsNullOrWhiteSpace(_state.Workers[i].DisplayName)||
                    _workers.GetItemText(i)!=_state.Workers[i].DisplayName)
                    throw new InvalidOperationException("Scoped worker name was not presented.");
            if(_map.Regional==new GoldbergParameters(12,0))
            {
                var selectedWorker=_state.Workers.Single(w=>w.Worker==_selected);
                var namedTile=_state.Tiles.Single(t=>t.Tile==selectedWorker.Tile);
                if(string.IsNullOrWhiteSpace(namedTile.ProvinceName)||
                    !_unitReadout.Text.Contains(namedTile.ProvinceName))
                    throw new InvalidOperationException("Selected worker province name was not presented.");
                var previousSelection=_selectedTile;
                _selectedTile=namedTile.Tile;RefreshRecomposedSelection();
                if(!_terrainReadout.Text.Contains(namedTile.ProvinceName))
                    throw new InvalidOperationException("Selected terrain province name was not presented.");
                _selectedTile=previousSelection;RefreshRecomposedSelection();
                GD.Print("GA_SUEF_NAMING_G12_PASS scoped=true worker=true province=true");
            }
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_NAMING_SMOKE")=="1")
            {
                if(_map.Regional!=new GoldbergParameters(12,0)||_civilian.Read().OpeningHash!=initial||_state.Turn!=turn)
                    throw new InvalidOperationException("Naming smoke requires unchanged accepted G12 opening.");
                if(System.Environment.GetEnvironmentVariable("GA_SUEF_NAMING_G96")=="1")
                {
                    if(_map.Physical!=new GoldbergParameters(96,0))
                        throw new InvalidOperationException("Require actual G96 physical topology.");
                    // Both views must retain the selected identity and accepted
                    // hash. No review-mode revelation or turn publication.
                    var selected=_state.Workers.Single(w=>w.Worker==_selected);
                    string name=selected.DisplayName!;
                    var provinceName=_state.Tiles.Single(t=>t.Tile==selected.Tile).ProvinceName!;
                    ToggleMap();
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    ToggleMap();
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    if(_civilian.Read().OpeningHash!=initial||_state.Turn!=turn||
                        _state.Workers.Single(w=>w.Worker==selected.Worker).DisplayName!=name||
                        _state.Tiles.Single(t=>t.Tile==selected.Tile).ProvinceName!=provinceName||
                        _workers.GetItemText(_workers.Selected)!=name||
                        !_unitReadout.Text.Contains(provinceName))
                        throw new InvalidOperationException("G96 naming presentation changed during map-mode switch.");
                    GD.Print("GA_SUEF_NAMING_G96_PASS physical=96 regional=12 worker=true province=true modes=true unchanged=true");
                }
                GetTree().Quit(0);return;
            }
            var cameraFocus=_navigation.Center(NorthAxis);
            float cameraZoom=_tacticalZoom;
            if(!_playerRelief!.Perspective)throw new InvalidOperationException("Strategic perspective must be the civilian default.");
            _playerRelief.VerifyStrategicCamera();
            (float Far,float Near) CheckCameraFootprint()
            {
                var perimeter=ReadPlanetFootprint();
                var segments=ProjectPlanetFootprint(perimeter,Vector2.Zero,100f);
                if(perimeter.Length!=4*FootprintSamplesPerSide||segments.Length!=8*FootprintSamplesPerSide||
                    perimeter.Any(p=>!p.IsFinite()||Mathf.Abs(p.LengthSquared()-1f)>1e-4f))
                    throw new InvalidOperationException("Planet footprint lost its sampled spherical perimeter.");
                return(segments[0].DistanceTo(segments[2*FootprintSamplesPerSide]),
                    segments[4*FootprintSamplesPerSide].DistanceTo(segments[6*FootprintSamplesPerSide]));
            }
            var perspectiveFootprint=CheckCameraFootprint();
            if(perspectiveFootprint.Far<=perspectiveFootprint.Near)
                throw new InvalidOperationException("Perspective planet footprint must widen toward the far edge.");
            var cameraFaces=_playerRelief.SubmittedFaces;
            RecomposedKey(new InputEventKey{Keycode=Key.F7,Pressed=true});
            ReliefPresentation();_playerRelief.VerifyStrategicCamera();
            var orthoFootprint=CheckCameraFootprint();
            if(Mathf.Abs(orthoFootprint.Far-orthoFootprint.Near)>.01f)
                throw new InvalidOperationException("Orthographic footprint should have parallel equal-width edges.");
            if(_playerRelief.Perspective||_playerRelief.SubmittedFaces!=cameraFaces)
                throw new InvalidOperationException("Orthographic comparison changed terrain budget.");
            RecomposedKey(new InputEventKey{Keycode=Key.F7,Pressed=true});
            ReliefPresentation();
            var cameraProbe=_playerRelief.Probe();
            if(!_playerRelief.Perspective||_playerRelief.Pick(cameraProbe.Point)!=cameraProbe.Tile)
                throw new InvalidOperationException("Strategic perspective lost tile picking.");
            float widestFootprint=0f;
            foreach(var (limit,button) in new[]{(StrategicMinZoom,MouseButton.WheelDown),(StrategicMaxZoom,MouseButton.WheelUp)})
            {
                _tacticalZoom=limit;
                OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=button,Position=_canvas.Size*.5f});
                if(_tacticalZoom!=limit)throw new InvalidOperationException("Strategic tactical zoom escaped limits.");
                ReliefPresentation();_playerRelief.VerifyStrategicCamera();
                float width=CheckCameraFootprint().Far;
                if(limit==StrategicMinZoom)widestFootprint=width;
                else if(width>=widestFootprint)throw new InvalidOperationException("Planet footprint failed to respond to zoom.");
            }
            _tacticalZoom=cameraZoom;ReliefPresentation();
            if(_navigation.Center(NorthAxis)!=cameraFocus||_civilian.Read().OpeningHash!=initial)
                throw new InvalidOperationException("Strategic camera changed focus or accepted authority.");
            GD.Print("GA_SUEF_CAMERA_UX03_PASS footprint=true perspective=true orthographic=true zoom=true inset_removed=true authority=true");
            GD.Print($"GA_SUEF_CAMERA_UX01_PASS tilt={StrategicTiltDegrees:F0} fov={StrategicVerticalFovDegrees:F0} bounded_zoom=true footprint=true picking=true restore=true authority=true");
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_CONSERVED_LAKES")=="1")
            {
                if(_map.ScopedLakeReview is null)throw new InvalidOperationException("Conserved lake projection missing.");
                var known=_map.Tiles.Select(t=>t.State.Tile.FineStrategicCellId).ToHashSet();
                if(_map.ScopedLakeReview.Faces.Keys.Any(k=>!known.Contains(k.Cell))||
                    _map.ScopedLakeReview.Rivers.Any(r=>r.Continuation is { } m&&!known.Contains(m.Receiver)))
                    throw new InvalidOperationException("Conserved lake projection escaped disclosure.");
                var normalMap=_map;
                ToggleRecomposedReview();
                if(!DisplayMap.GeographyReview||DisplayMap.ScopedLakeReview is not { } payload||
                    payload.Faces.Count==0||!ReferenceEquals(_map,normalMap)||_civilian.Read().OpeningHash!=initial)
                    throw new InvalidOperationException("Conserved lake full review not isolated.");
                var rows=DisplayMap.Tiles.ToDictionary(t=>t.State.Tile.FineStrategicCellId);
                var witness=payload.Faces.Where(p=>p.Value.AreaMicro>0&&
                    SuefTerrainClassifier.Surface(rows[p.Key.Cell].State.Terrain)==FoundationFineSurfaceKind.Land)
                    .OrderByDescending(p=>p.Value.AreaMicro).First();
                var restoreFocus=_navigation.Center(NorthAxis);
                // Matched small navigation steps on the actual full-review
                // scene. Measure main-thread preparation, not GPU FPS.
                var equatorial=V(DisplayMap.Tiles.MinBy(t=>Mathf.Abs(V(t.Center).Dot(NorthAxis)))!.Center);
                var relief=_playerRelief!;
                const int steps=8;
                (long Builds,long Reuses,double Ms) NavigationSample(bool reuse)
                {
                    relief.WindowReuseEnabled=reuse;
                    _navigation.SetCenter(equatorial,NorthAxis);
                    relief.Invalidate();
                    ReliefPresentation();
                    long builds=relief.MeshBuilds,reuses=relief.WindowReuses;
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    for(int i=0;i<steps;i++)
                    {
                        _navigation.Move(NorthAxis,.001f,0f);
                        ReliefPresentation();
                    }
                    return(relief.MeshBuilds-builds,relief.WindowReuses-reuses,timer.Elapsed.TotalMilliseconds);
                }
                var baseline=NavigationSample(false);
                var resident=NavigationSample(true);
                if(baseline.Builds!=steps||resident.Builds!=0||resident.Reuses!=steps)
                    throw new InvalidOperationException("Bounded navigation did not reuse the resident mesh.");
                CheckCameraFootprint();
                var movedProbe=relief.Probe();
                if(relief.Pick(movedProbe.Point)!=movedProbe.Tile||!DisplayMap.Tiles.Any(t=>t.State.Tile==movedProbe.Tile))
                    throw new InvalidOperationException("Resident camera lost canonical tile picking.");
                long beforeJump=relief.MeshBuilds;
                _navigation.Move(NorthAxis,.1f,0f);
                ReliefPresentation();
                if(relief.MeshBuilds!=beforeJump+1||_civilian.Read().OpeningHash!=initial)
                    throw new InvalidOperationException("Resident window failed to re-anchor or changed authority.");
                GD.Print(FormattableString.Invariant($"GA_SUEF_CAMERA_UX02_PASS steps={steps} baseline_builds={baseline.Builds} reused_builds={resident.Builds} reuses={resident.Reuses} baseline_ms={baseline.Ms:F2} reused_ms={resident.Ms:F2} picking=true reanchor=true authority=true"));
                _navigation.SetCenter(V(rows[witness.Key.Cell].Center),NorthAxis);
                ReliefPresentation();
                _playerRelief!.VerifyCandidateLakeFace(witness.Key,witness.Value);
                var coast=payload.CoastalFaces.Where(k=>payload.Faces[k].AreaMicro>0)
                    .OrderByDescending(k=>payload.Faces[k].AreaMicro).ThenBy(k=>k.Cell.Value).First();
                _navigation.SetCenter(V(rows[coast.Cell].Center),NorthAxis);
                ReliefPresentation();
                _playerRelief.VerifyCandidateLakeFace(coast,payload.Faces[coast]);
                GD.Print($"GA_SUEF_COASTAL_FRINGE_PASS tile={coast.Cell.Value} edge={coast.Edge.Value} q={coast.Quarter} stage={payload.Faces[coast].RelativeLevelSumRaw} faces={payload.CoastalFaces.Count} authority=true");
                // Both formerly incised and formerly fallback reaches
                // must now submit the same water-band mesh. Channel is
                // retained in the physical payload, not a renderer choice.
                int ordinaryTriangles=0,fallbackTriangles=0,mouthTriangles=0;
                foreach(bool hadChannel in new[]{true,false})
                {
                    int count=0;
                    foreach(var r in payload.Rivers.Where(r=>r.SurfaceBanks.Count>0&&(r.Channel is not null)==hadChannel)
                        .OrderByDescending(r=>r.Continuation is not null).ThenByDescending(r=>r.FlowRaw))
                    {
                        _navigation.SetCenter(V(rows[r.Bank].Center),NorthAxis);
                        ReliefPresentation();
                        count=_playerRelief.VerifyPhysicalRiverSurface(r.Link);
                        if(_playerRelief.SubmittedCandidateRiverSegments!=0)
                            throw new InvalidOperationException("Calibrated rivers must not use screen strokes.");
                        mouthTriangles=Math.Max(mouthTriangles,_playerRelief.VerifySimpleRiverMouths());
                        if(count>0)break;
                    }
                    if(count==0)throw new InvalidOperationException("Missing unified river band on formerly distinct reach class.");
                    if(hadChannel)ordinaryTriangles=count;else fallbackTriangles=count;
                }
                if(mouthTriangles==0)
                {
                    foreach(var r in payload.Rivers.Where(r=>r.Continuation is not null&&r.SurfaceBanks.Count>0))
                    {
                        _navigation.SetCenter(V(rows[r.Bank].Center),NorthAxis);
                        ReliefPresentation();
                        mouthTriangles=_playerRelief.VerifySimpleRiverMouths();
                        if(mouthTriangles>0)break;
                    }
                }
                if(mouthTriangles==0)throw new InvalidOperationException("No finite-width mouth contact on the actual water plane.");
                GD.Print($"GA_SUEF_UNIFIED_RIVER_PASS ordinary_triangles={ordinaryTriangles} fallback_triangles={fallbackTriangles} mouth_triangles={mouthTriangles} screen_strokes=0 common_material=true finite_contact=true buried_overlap=true authority=true");
                _navigation.SetCenter(restoreFocus,NorthAxis);
                ToggleRecomposedReview();
                if(_geographyReview||!ReferenceEquals(_map,normalMap)||_civilian.Read().OpeningHash!=initial)
                    throw new InvalidOperationException("Conserved lake review changed authority.");
                var clock=System.Diagnostics.Stopwatch.StartNew();
                Execute(AdvanceRecomposed);
                if(_state.Turn!=turn+1UL||_civilian.Read().OpeningHash==initial||_map.ScopedLakeReview is null)
                    throw new InvalidOperationException("Conserved lake turn did not publish.");
                GD.Print($"GA_SUEF_CONSERVED_LAKES_PASS revision={_state.Turn} scoped=true mesh=true restored=true turn_ms={clock.ElapsedMilliseconds}");
                // Complete the queued post-turn redraw before retiring
                // the generated meshes. Do not shut Mono/GL down with a
                // pending redraw or deferred render resource release.
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                _canvas.Draw-=DrawMap;
                _playerRelief!.Suspend();
                _playerRelief.Invalidate();
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                GD.Print("GA_SUEF_CONSERVED_LAKES_RELEASED mesh=true");
                GetTree().Quit();
                return;
            }
            var focus=_navigation.Center(NorthAxis);
            RecomposedKey(new InputEventKey{Keycode=Key.M,Pressed=true});
            if(!_atlas||_civilian.Read().OpeningHash!=initial||_navigation.Center(NorthAxis)!=focus)
                throw new InvalidOperationException("Strategic switch altered authority.");
            RecomposedKey(new InputEventKey{Keycode=Key.M,Pressed=true});
            if(_atlas||_civilianChoices.Count==0)throw new InvalidOperationException("Missing actual conversion choice.");
            _civilianProducts.Select(0);var choice=_civilianChoices[0];
            _civilianConvert.EmitSignal(Button.SignalName.Pressed);
            if(_civilianConversion!=choice||_civilian.Read().OpeningHash!=initial)
                throw new InvalidOperationException("Draft must not publish.");
            var normal=_map;
            RecomposedKey(new InputEventKey{Keycode=Key.F8,Pressed=true});
            if(!_geographyReview||!DisplayMap.GeographyReview||!ReferenceEquals(_map,normal)||
                (ulong)DisplayMap.Tiles.Count!=DisplayMap.Physical.StrategicCellCount||
                !_advance.Disabled||!_workers.Disabled||_civilianConversion!=choice)
                throw new InvalidOperationException("Full review did not preserve the pending civilian order.");
            var local=ReliefPresentation();
            if(local.Tiles.Count==0||local.Tiles.Count>=DisplayMap.Tiles.Count)
                throw new InvalidOperationException("Full review lacks bounded tactical relief.");
            var reviewFocus=_navigation.Center(NorthAxis);
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_MILITARY_SEED") is null or "104729" &&
                System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_MODEL") is null or "CurrentParent" &&
                System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_LAND") is null or "35")
            {
                var ice=new StrategicCellId(20822);var land=new StrategicCellId(20823);
                var target=DisplayMap.Tiles.Single(t=>t.State.Tile.FineStrategicCellId==land);
                _navigation.SetCenter(V(target.Center),NorthAxis);
                ReliefPresentation();
                int fringeFaces=_playerRelief!.VerifyLakeFringeMesh(ice,land,new StrategicEdgeId(62741));
                _navigation.SetCenter(reviewFocus,NorthAxis);
                ReliefPresentation();
                GD.Print($"GA_SUEF_LAKE_FRINGE_PASS ice=20822 land=20823 faces={fringeFaces} stage=true outline=true");
            }
            RecomposedKey(new InputEventKey{Keycode=Key.E,Pressed=true});
            RecomposedKey(new InputEventKey{Keycode=Key.X,Pressed=true});
            RecomposedKey(new InputEventKey{Keycode=Key.M,Pressed=true});
            if(!_atlas||_civilian.Read().OpeningHash!=initial||_civilianConversion!=choice)
                throw new InvalidOperationException("Review admitted a gameplay order.");
            RecomposedKey(new InputEventKey{Keycode=Key.M,Pressed=true});
            RecomposedKey(new InputEventKey{Keycode=Key.F8,Pressed=true});
            if(_geographyReview||!ReferenceEquals(DisplayMap,normal)||_advance.Disabled||
                _civilian.Read().OpeningHash!=initial||_civilianConversion!=choice)
                throw new InvalidOperationException("Review did not restore civilian authority and draft.");
            GD.Print($"GA_SUEF_CIVILIAN_REVIEW_PASS full=true locked=true restored=true local={local.Tiles.Count}");
            RecomposedKey(new InputEventKey{Keycode=Key.X,Pressed=true});
            if(HasRecomposedDraft||_civilian.Read().OpeningHash!=initial)
                throw new InvalidOperationException("Cancel changed authority.");
            _civilianConvert.EmitSignal(Button.SignalName.Pressed);
            RecomposedKey(new InputEventKey{Keycode=Key.E,Pressed=true});
            if(_state.Turn!=turn+1||_state.Workers.Single().Commodity!=choice.Commodity||HasRecomposedDraft)
                throw new InvalidOperationException("Actual conversion failed.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=turn+2||_map.Turn!=_state.Turn||_civilian.Read().OpeningHash==initial)
                throw new InvalidOperationException("Actual next civilian close failed.");
            ReliefPresentation();
            GD.Print($"GA_SUEF_RECOMPOSED_PASS revision={_state.Turn} scoped=true draft=true cancel=true conversion=true close=true scale=true");
            // Exercise real UI drafting without borrowing or minting
            // cash. Native kernel tests cover roads and both port types.
            for(int i=0;i<12&&_state.CashScaled<GlobalArenaMoneyScale.FromMoneyMicro(100_000UL);i++)
                _advance.EmitSignal(Button.SignalName.Pressed);
            int siteIndex=Enumerable.Range(0,_civilianBuildChoices.Count).First(i=>
                _civilianBuildChoices[i].Target.HasValue&&!_civilianBuildChoices[i].ProjectId.HasValue);
            var site=_civilianBuildChoices[siteIndex];
            var opening=_civilianView.OpeningHash;
            var funds=_state.CashScaled;
            if(funds<GlobalArenaMoneyScale.FromMoneyMicro(100_000UL))
                throw new InvalidOperationException("No earned cash for construction witness.");
            _civilianBuildSites.Select(siteIndex);RefreshRecomposedBuildAmount();
            _civilianBuildAmount.Text="0.1";
            _civilianBuild.EmitSignal(Button.SignalName.Pressed);
            if(_civilianConstruction is null||_civilian.Read().OpeningHash!=opening||_state.CashScaled!=funds)
                throw new InvalidOperationException("Construction draft changed authority.");
            RecomposedKey(new InputEventKey{Keycode=Key.X,Pressed=true});
            if(HasRecomposedDraft||_civilian.Read().OpeningHash!=opening)
                throw new InvalidOperationException("Construction cancel changed authority.");
            siteIndex=Enumerable.Range(0,_civilianBuildChoices.Count).Single(i=>_civilianBuildChoices[i]==site);
            _civilianBuildSites.Select(siteIndex);RefreshRecomposedBuildAmount();
            _civilianBuild.EmitSignal(Button.SignalName.Pressed);
            var priorTurn=_state.Turn;
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=priorTurn+1||HasRecomposedDraft||
                !_state.OwnProductiveProjects.Any(p=>p.Target==site.Target&&p.IsActivated)||
                !_map.ProductiveAssets.Any(p=>p.Target==site.Target&&p.Phase==SuefInfrastructurePhase.Active))
                throw new InvalidOperationException("Actual player construction did not commission.");
            ReliefPresentation();
            if(!_playerRelief!.HasProductiveFigure(site.Target!.Value.Node,site.Target.Value.Activity))
                throw new InvalidOperationException("Commissioned player asset missing in relief.");
            GD.Print("GA_SUEF_RECOMPOSED_BUILD_PASS draft=true cancel=true commissioned=true rendered=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }
}
