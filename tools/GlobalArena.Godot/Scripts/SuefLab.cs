using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

/// <summary>Explicit experimental scene; never initializes Main or the
/// legacy host. Only the trusted bootstrap touches full composition.
/// Renderer consumes the player projection and submits native intentions.</summary>
public partial class SuefLab : Control
{
    private SuefPlayerSession _player=null!;
    private SuefPlayerSnapshot _state=null!;
    private SuefPlayerMap _map=null!;
    private PhysicalWorkerId _selected;
    private Label _status=null!,_treasury=null!,_population=null!,_turn=null!,_purchasePrice=null!;
    private Label _unitReadout=null!,_terrainReadout=null!,_planetReadout=null!;
    private Control _canvas=null!;
    private GaOperationalColumnLayout _column=null!;
    private PanelContainer _unitCard=null!,_contextCard=null!;
    private Button _cancelMove=null!,_unitDetails=null!,_terrainDetails=null!;
    private MenuButton _productionMenu=null!;
    private IReadOnlyList<SuefPlayerProductionChoice> _productionChoices=Array.Empty<SuefPlayerProductionChoice>();
    private AcceptDialog _inspector=null!,_investmentDialog=null!,_groundDialog=null!;
    private AcceptDialog _electricalDialog=null!;
    private Button _electricalOpen=null!,_electricalQueue=null!,_electricalCancel=null!;
    private OptionButton _electricalTarget=null!;
    private LineEdit _electricalAmount=null!;
    private Label _electricalReadout=null!;
    private IReadOnlyList<SuefPlayerElectricalChoice> _electricalChoices=Array.Empty<SuefPlayerElectricalChoice>();
    private Button _groundOpen=null!,_groundFund=null!,_groundCancel=null!,_groundAssign=null!,_groundCancelWork=null!;
    private OptionButton _groundEdge=null!;
    private LineEdit _groundAmount=null!;
    private Label _groundReadout=null!;
    private Control _groundPreview=null!;
    private IReadOnlyList<SuefPlayerGroundChoice> _groundChoices=Array.Empty<SuefPlayerGroundChoice>();
    private Button _investment=null!,_fund=null!,_cancelFunding=null!,_cancelAllFunding=null!;
    private OptionButton _fundActivity=null!,_workTarget=null!;
    private Button _queueWork=null!,_cancelWork=null!;
    private IReadOnlyList<FoundationProductiveTarget> _workChoices=Array.Empty<FoundationProductiveTarget>();
    private LineEdit _fundAmount=null!;
    private OptionButton _provinceExpansionMode=null!;
    private LineEdit _provinceExpansionLimit=null!,_provinceExpansionReserve=null!;
    private Label _provinceExpansionReadout=null!;
    private Button _applyProvinceExpansion=null!;
    private Label _investmentReadout=null!;
    private IReadOnlyList<FoundationProductiveTarget> _fundChoices=Array.Empty<FoundationProductiveTarget>();
    private TextureRect _unitPortrait=null!,_terrainPortrait=null!;
    private bool _actorSelected=true;
    private OptionButton _workers=null!;
    private Button _buy=null!,_remove=null!,_cancelPurchases=null!,_orders=null!,_advance=null!;
    private AcceptDialog _ordersDialog=null!,_economyDialog=null!;
    private Label _ordersReadout=null!;
    private Button _economy=null!,_menu=null!,_exitLab=null!;
    private AcceptDialog _sessionMenu=null!;
    private ConfirmationDialog _exitConfirm=null!,_loadConfirm=null!;
    private Button _saveGame=null!,_loadGame=null!,_continueGame=null!;
    private string? _savePathOverride;
    private bool HasSaveControls=>!MilitaryPreview&&(ApplicationCandidate || TerritorialPreview);
    private string SavePath=>_savePathOverride??ProjectSettings.GlobalizePath(
        ElectricalPreview?"user://saves/electrical.gasuef":TerritorialPreview?"user://saves/territorial.gasuef":"user://saves/game.gasuef");
    private bool _returningToMenu;
    private Label _economySummary=null!;
    private GridContainer _economyMetrics=null!;
    private TabContainer _economyTabs=null!;
    private VBoxContainer _economyTable=null!,_maintenanceTable=null!;
    private Control _economyChart=null!;
    private SuefPlayerEconomicReport? _report;
    // Serialized by the explicit application candidate scene, never by Main.
    [Export] public bool ApplicationCandidate { get; set; }
    [Export] public bool TerritorialPreview { get; set; }
    [Export] public bool ElectricalPreview { get; set; }
    [Export] public bool MilitaryPreview { get; set; }
    private bool _militaryVisualSmoke;
    private bool _morphologyReviewOnly,_morphologyVisualSmoke;
    private string _morphologyReviewLabel="";
    private bool _smoke,_nutritionSmoke,_territorialSmoke,_electricalSmoke,_naturalElectricalSmoke,_reliefPlayerSmoke;
    private bool _reliefMode;
    private PlayerRelief? _playerRelief;
    private bool ReliefActive=>_reliefMode&&!_atlas;
    // Candidate session owns its immutable save recipe and trusted state.
    private SuefCandidateGame? _candidateGame;
    private Control _newGameSetup=null!;
    private LineEdit _newGameSeed=null!;
    private OptionButton _newGameResolution=null!;
    private SpinBox _newGameCivilizations=null!;
    private CheckBox _newGameVolcanism=null!;
    private Label _newGameError=null!;
    private Button _newGameStart=null!;
    // Same north-up controller used by GlobePreview/TacticalContextPreview.
    private readonly CanonicalNorthUpNavigation _navigation=new();
    private static readonly Vector3 NorthAxis=Vector3.Back;
    private bool _navigationReady,_atlas,_dragging,_dragMoved,_moveArmed;
    private Vector2 _pressPosition;
    // Cheap navigation experiment: the displayed tactical map stays at
    // its committed center until the operator releases a drag.
    private bool _jumpNavigation=true;
    private bool JumpNavigationActive=>_jumpNavigation&&RecomposedCivilianPreview&&
        _geographyReview&&ReliefActive&&DisplayMap.CalibratedRelief&&DisplayMap.ScopedLakeReview is not null;
    private void ToggleJumpNavigation()
    {
        ResetMapPointer();
        _jumpNavigation=!_jumpNavigation;
        _status.Text=_jumpNavigation?"Tactical review: drag and release to jump (F11).":
            "Tactical review: continuous drag (F11).";
    }
    private float _tacticalZoom=1f,_atlasZoom=1f;
    private PhysicalTacticalTileId? _hoverTile,_selectedTile;
    private Button _mapMode=null!,_move=null!;
    private const long RiverCutoff=1_000_000L;

    public override void _Ready()
    {
        _smoke=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_SMOKE")=="1";
        _nutritionSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_NUTRITION_SMOKE")=="1";
        try
        {
            _militaryVisualSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_MILITARY_VISUAL_SMOKE")=="1";
            _morphologyVisualSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_VISUAL_SMOKE")=="1";
            _reliefPlayerSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PLAYER_SMOKE")=="1";
            if(_reliefPlayerSmoke&&(!(ApplicationCandidate||TerritorialPreview)||_smoke||_nutritionSmoke))throw new InvalidOperationException("Relief smoke requires candidate setup.");
            _territorialSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_TERRITORIAL_SMOKE")=="1";
            _electricalSmoke=System.Environment.GetEnvironmentVariable("GA_SUEF_ELECTRICAL_SMOKE")=="1";
            _naturalElectricalSmoke=_electricalSmoke && System.Environment.GetEnvironmentVariable("GA_SUEF_NATURAL_ELECTRICAL_SMOKE")=="1";
            if(_reliefPlayerSmoke&&(_territorialSmoke||_electricalSmoke))throw new InvalidOperationException("Select one graphical smoke.");
            if(ElectricalPreview&&!TerritorialPreview || _electricalSmoke&&(!ElectricalPreview||_territorialSmoke||_smoke||_nutritionSmoke))
                throw new InvalidOperationException("Select compatible electrical preview.");
            if(_smoke && _nutritionSmoke || _territorialSmoke && (_smoke || _nutritionSmoke || !TerritorialPreview) ||
                TerritorialPreview && (ApplicationCandidate || _smoke || _nutritionSmoke))
                throw new InvalidOperationException("Select one compatible SUEF preview or smoke mode.");
            Theme=GaVisualFoundation.BuildTheme();
            if(RecomposedCivilianPreview &&
                System.Environment.GetEnvironmentVariable("GA_SUEF_RECOMPOSED_SMOKE")=="1")
            {
                GaCivilizationVisualIdentity.ExerciseSiteColorContract();
                GD.Print("GA_CIV_FLAG01_PALETTE_PASS owners=7 inks=9");
            }
            if(RecomposedCivilianPreview){BeginRecomposedPreview();return;}
            if(MilitaryPreview)
            {
                if(SceneFilePath!="res://Scenes/SuefMilitaryPreview.tscn"||_smoke||_nutritionSmoke||_territorialSmoke||_electricalSmoke||_reliefPlayerSmoke)
                    throw new InvalidOperationException("Military visual preview requires its isolated scene.");
                bool continuous=System.Environment.GetEnvironmentVariable("GA_SUEF_CONTINUOUS_GEOGRAPHY")=="1";
                var seedText=System.Environment.GetEnvironmentVariable("GA_SUEF_MILITARY_SEED");
                ulong seed=seedText is null?20261013UL:ulong.Parse(seedText,System.Globalization.CultureInfo.InvariantCulture);
                var comparison=System.Environment.GetEnvironmentVariable("GA_SUEF_GEOGRAPHY_COMPARISON") switch
                {
                    null or "" => (SuefHistoricalTerrainAudit.Mode?)null,
                    "Current" => SuefHistoricalTerrainAudit.Mode.Current,
                    "HistoricalWithDetail" => SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail,
                    "DiffuseDepressions" => SuefHistoricalTerrainAudit.Mode.DiffuseDepressions,
                    "DenseMicroRelief" => SuefHistoricalTerrainAudit.Mode.DenseMicroRelief,
                    "DenseMicroReliefTighterRivers" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefTighterRivers,
                    "DenseMicroReliefMountains" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountains,
                    "DenseMicroReliefHighMountains" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains,
                    "DenseMicroReliefMountainRidges" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountainRidges,
                    "DenseMicroReliefVolcanic" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic,
                    "DenseMicroReliefCalibrated" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated,
                    "DenseMicroReliefEquilibrium" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium,
                    "DenseMicroReliefMatured" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured,
                    "DenseMicroReliefEffectiveMoisture" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture,
                    "DenseMicroReliefConnectedOcean" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean,
                    "DenseMicroReliefSparseRivers" => SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,
                    _ => throw new InvalidOperationException("Unknown geography comparison.")
                };
                var startupClock=System.Diagnostics.Stopwatch.StartNew();
                bool differentiatedCargo=System.Environment.GetEnvironmentVariable("GA_SUEF_DIFFERENTIATED_CARGO")=="1";
                var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuous,comparison,differentiatedCargo)
                    .WithCurrentMaritimeLaw();
                GD.Print($"GA_SUEF_MARITIME_LAW law={config.Rules.Cycle.AutonomyLaw} current=true");
                var morphologyText=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_MODEL");
                string maturity=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_MATURITY")??"off";
                if(maturity is not ("off" or "broad")||maturity=="broad"&&string.IsNullOrEmpty(morphologyText))
                    throw new InvalidOperationException("Regional maturity requires an explicit morphology review and off/broad mode.");
                if(!string.IsNullOrEmpty(morphologyText))
                {
                    if(_militaryVisualSmoke||!continuous||comparison!=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers||
                        !Enum.TryParse<SuefPlanetMorphologyLab.Model>(morphologyText,out var model)||model.ToString()!=morphologyText)
                        throw new InvalidOperationException("Morphology review requires a named model and the complete continuous sparse-river pipeline.");
                    string datum=System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_LAND")??"35";
                    int land=datum=="varied"?SuefPlanetMorphologyLab.VariedLandPercent(seed):
                        int.Parse(datum,System.Globalization.CultureInfo.InvariantCulture);
                    var options=config.World with {LandTargetPercent=land};
                    var prepared=SuefNewGame.PrepareMorphologyAudit(options,model,broadRegionalMaturity:maturity=="broad");
                    var game=SuefNewGame.StartPrepared(prepared,config.Rules,config.Roster,config.Human,config.Ai);
                    _morphologyReviewOnly=true;
                    _morphologyReviewLabel=$"{model} | seed {seed} | land target {land}% ({datum}) | maturity {maturity}";
                    GetWindow().Title="GA WORLDGEN — "+_morphologyReviewLabel;
                    BeginSession(game.Player);
                    ToggleGeographyReview();
                    Execute(ToggleMap);
                    GD.Print($"GA_SUEF_MORPHOLOGY_READY model={model} seed={seed} target={land} maturity={maturity} hash={prepared.PhysicalIdentity.Sha256Hex} tiles={DisplayMap.Tiles.Count} kernel_and_shell_ms={startupClock.ElapsedMilliseconds}");
                    if(System.Environment.GetEnvironmentVariable("GA_SUEF_MORPHOLOGY_FAULTS")=="1")
                    {
                        PrepareFaultReview(prepared,config.Rules);
                        if(_morphologyVisualSmoke)Callable.From(RunFaultReviewSmoke).CallDeferred();
                    }
                    else if(_morphologyVisualSmoke)Callable.From(RunMorphologyVisualSmoke).CallDeferred();
                    return;
                }
                if(_morphologyVisualSmoke)throw new InvalidOperationException("Morphology smoke requires explicit model.");
                var startupGame=config.Start();
                long kernelMs=startupClock.ElapsedMilliseconds;
                BeginSession(startupGame.Player);
                GD.Print($"GA_SUEF_STARTUP seed={seed} comparison={comparison} kernel_ms={kernelMs} shell_ms={startupClock.ElapsedMilliseconds-kernelMs}");
                GD.Print($"GA_SUEF_GEOGRAPHY_PREVIEW seed={seed} continuous={continuous} comparison={comparison?.ToString()??"None"} differentiated_cargo={differentiatedCargo} in_memory=true");
                _status.Text=(comparison?.ToString()??(continuous?"Continuous geography preview":"Military preview"))+" — in-memory session. V: relief. Military: plan orders; E: publish.";
                return;
            }
            if(_militaryVisualSmoke||_morphologyVisualSmoke)throw new InvalidOperationException("Military/morphology smoke requires military preview.");
            if(TerritorialPreview)
            {
                if(SceneFilePath!=(ElectricalPreview?"res://Scenes/SuefElectricalPreview.tscn":"res://Scenes/SuefTerritorialPreview.tscn"))
                    throw new InvalidOperationException("Territorial preview requires its dedicated scene.");
                // CI must never touch either real player slot.
                if(_territorialSmoke||_reliefPlayerSmoke)
                    _savePathOverride=System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                        "ga-suef-territorial-"+Guid.NewGuid().ToString("N"),"territorial.gasuef");
                if(_electricalSmoke)
                    _savePathOverride=System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                        "ga-suef-electrical-"+Guid.NewGuid().ToString("N"),"electrical.gasuef");
                ComposeNewGameSetup();
                if(_electricalSmoke)
                {
                    _newGameCivilizations.Value=2;
                    _newGameVolcanism.ButtonPressed=_naturalElectricalSmoke;
                    Callable.From(ExerciseTerritorialSetup).CallDeferred();
                }
                else if(_territorialSmoke)Callable.From(ExerciseTerritorialSetup).CallDeferred();
                else if(_reliefPlayerSmoke)Callable.From(ExerciseReliefSetup).CallDeferred();
            }
            else if(ApplicationCandidate)
            {
                if(_smoke) throw new InvalidOperationException("Candidate setup is incompatible with the tiny-price GUI fixture.");
                // Never touch the player's local slot during a smoke.
                if(_nutritionSmoke||_reliefPlayerSmoke)
                    _savePathOverride=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ga-suef-j4e-"+Guid.NewGuid().ToString("N"),"game.gasuef");
                if(GetTree().CurrentScene is not null && GetTree().CurrentScene.SceneFilePath!="res://Scenes/SuefCandidate.tscn")
                    throw new InvalidOperationException("Application candidate requires its dedicated scene.");
                ComposeNewGameSetup();
                if(_nutritionSmoke) Callable.From(ExerciseNewGameSetup).CallDeferred();
                else if(_reliefPlayerSmoke)Callable.From(ExerciseReliefSetup).CallDeferred();
            }
            else BeginSession(CreatePlayer(_smoke));
        }
        catch(Exception e) { Fail(e); }
    }

    private void ComposeNewGameSetup()
    {
        var center=new CenterContainer();
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _newGameSetup=center;
        var panel=new PanelContainer {CustomMinimumSize=new Vector2(460,0)};
        center.AddChild(panel);
        panel.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(GaGraphiteTokens.Panel,GaGraphiteTokens.Border,4,16,1));
        var body=new VBoxContainer();
        body.AddThemeConstantOverride("separation",10);
        panel.AddChild(body);
        var title=new Label {Text=ElectricalPreview?"GLOBAL ARENA — Electrical preview":TerritorialPreview?"GLOBAL ARENA — Territorial preview":"GLOBAL ARENA — New SUEF game"};
        title.AddThemeFontSizeOverride("font_size",24);
        body.AddChild(title);
        body.AddChild(new Label {Text=ElectricalPreview?"Territorial economy + electrical construction. Provisional references; separate local save slot.":TerritorialPreview
            ?"Territorial economy + AI. Experimental; separate local save slot."
            :"Experimental economic profile. Balance is provisional.",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        body.AddChild(new Label {Text="World seed (unsigned whole number)"});
        _newGameSeed=new LineEdit {Text="20261013",MaxLength=20};
        body.AddChild(_newGameSeed);
        body.AddChild(new Label {Text="World resolution (physical / regional)"});
        _newGameResolution=new OptionButton();
        _newGameResolution.AddItem("G48 / G8 — reference",48);
        _newGameResolution.AddItem("G96 / G16 — higher workload",96);
        _newGameResolution.Select(0);
        body.AddChild(_newGameResolution);
        body.AddChild(new Label {Text="Civilizations (including player)"});
        _newGameCivilizations=new SpinBox {MinValue=2,MaxValue=7,Step=1,Value=7};
        body.AddChild(_newGameCivilizations);
        if(ElectricalPreview)
        {
            _newGameVolcanism=new CheckBox {Text="Volcanic geography + natural generation (experimental)",ButtonPressed=false};
            body.AddChild(_newGameVolcanism);
        }
        _newGameError=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
        body.AddChild(_newGameError);
        _newGameStart=new Button {Text="Start new game"};
        body.AddChild(_newGameStart);
        _newGameStart.Pressed+=StartConfiguredGame;
        _continueGame=new Button {Text="Continue saved game",Disabled=!System.IO.File.Exists(SavePath)};
        body.AddChild(_continueGame);
        _continueGame.Pressed+=ContinueSavedGame;
        var other=new Button {Text=TerritorialPreview?"Return to current candidate setup":"Open territorial economy preview"};
        body.AddChild(other);
        other.Pressed+=()=>{
            var result=GetTree().ChangeSceneToFile(TerritorialPreview
                ?"res://Scenes/SuefCandidate.tscn":"res://Scenes/SuefTerritorialPreview.tscn");
            if(result!=Error.Ok)_newGameError.Text=$"Unable to open: {result}";
        };
        if(ElectricalPreview)
        {
            var military=new Button {Text="Open military visual preview (no save)"};body.AddChild(military);
            military.Pressed+=()=>{var result=GetTree().ChangeSceneToFile("res://Scenes/SuefMilitaryPreview.tscn");if(result!=Error.Ok)_newGameError.Text=$"Unable to open: {result}";};
        }
        if(TerritorialPreview)
        {
            var energy=new Button {Text=ElectricalPreview?"Open territorial economy preview":"Open electrical preview"};
            body.AddChild(energy);
            energy.Pressed+=()=>{
                var result=GetTree().ChangeSceneToFile(ElectricalPreview?"res://Scenes/SuefTerritorialPreview.tscn":"res://Scenes/SuefElectricalPreview.tscn");
                if(result!=Error.Ok)_newGameError.Text=$"Unable to open: {result}";
            };
        }
        var back=new Button {Text="Open legacy mode (new session)"};
        body.AddChild(back);
        back.Pressed+=()=>{
            var result=GetTree().ChangeSceneToFile("res://Scenes/Main.tscn");
            if(result!=Error.Ok) _newGameError.Text=$"Unable to return: {result}";
        };
    }

    private void StartConfiguredGame()
    {
        if(_newGameStart.Disabled) return;
        if(!ulong.TryParse(_newGameSeed.Text,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out var seed))
        {
            _newGameError.Text="Enter a valid unsigned 64-bit world seed.";
            return;
        }
        _newGameStart.Disabled=true;
        SuefPlayerSession player;
        try
        {
            int physical=_newGameResolution.GetSelectedId();
            var recipe=new SuefCandidateRecipe(seed,physical,(int)_newGameCivilizations.Value,
                ElectricalPreview?(_newGameVolcanism.ButtonPressed?SuefCandidateSaveFile.NaturalGenerationRecipeVersion:SuefCandidateSaveFile.ElectricalRecipeVersion):
                TerritorialPreview?SuefCandidateSaveFile.TerritorialArrivalRecipeVersion:SuefCandidateSaveFile.RecipeVersion);
            GD.Print($"GA_SUEF_RECJ3_CONFIG seed={seed} physical={physical} regional={physical/6} civilizations={recipe.Civilizations}");
            if(TerritorialPreview)
            {
                _candidateGame=SuefCandidateGame.Start(recipe);
                player=_candidateGame.Game.Player;
                GD.Print($"GA_SUEF_TERRITORIAL_ENTRY seed={seed} physical={physical} owners={recipe.Civilizations} save=true");
            }
            else
            {
                _candidateGame=SuefCandidateGame.Start(recipe);
                player=_candidateGame.Game.Player;
                if(seed==20261013UL && physical==48 && recipe.Civilizations==7)
                    GD.Print("GA_SUEF_RECD10_CONFIG seed=20261013 crop_reference_micro=1562500 minerals=true sustainability=true experimental=true");
            }
        }
        catch(Exception e)
        {
            _newGameError.Text=e.Message;
            _newGameStart.Disabled=false;
            if(_nutritionSmoke || _territorialSmoke || _electricalSmoke || _reliefPlayerSmoke) Fail(e);
            return;
        }
        _newGameSetup.Hide();
        _newGameSetup.QueueFree();
        try { BeginSession(player); }
        catch(Exception e) { Fail(e); }
    }

    // Reject a file copied from the other profile before installing it.
    private SuefCandidateGame ReadLocalSlot()
    {
        var loaded=SuefCandidateGame.Load(SavePath);
        if(SuefCandidateSaveFile.IsTerritorialRecipe(loaded.Recipe.Version)!=TerritorialPreview ||
            SuefCandidateSaveFile.IsElectricalRecipe(loaded.Recipe.Version)!=ElectricalPreview)
            throw new System.IO.InvalidDataException("Save belongs to a different game profile.");
        return loaded;
    }

    private void ContinueSavedGame()
    {
        if(_continueGame.Disabled || _newGameStart.Disabled) return;
        _continueGame.Disabled=true;
        _newGameStart.Disabled=true;
        SuefCandidateGame loaded;
        try { loaded=ReadLocalSlot(); }
        catch(Exception e)
        {
            _newGameError.Text="Load failed: "+e.Message;
            _newGameStart.Disabled=false;
            _continueGame.Disabled=!System.IO.File.Exists(SavePath);
            return;
        }
        _candidateGame=loaded;
        _newGameSetup.Hide();
        _newGameSetup.QueueFree();
        try
        {
            BeginSession(loaded.Game.Player);
            _status.Text=$"Loaded saved game at turn {_state.Turn}.";
        }
        catch(Exception e) { Fail(e); }
    }

    private async void ExerciseNewGameSetup()
    {
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_continueGame.Disabled)
                throw new InvalidOperationException("Empty isolated save slot must not enable Continue.");
            if(GetTree().CurrentScene!=this || SceneFilePath!="res://Scenes/SuefCandidate.tscn" ||
                ProjectSettings.GetSetting("application/run/main_scene").AsString()!=SceneFilePath)
                throw new InvalidOperationException("Candidate is not the configured application entry.");
            GD.Print("GA_SUEF_RECJ5A_ENTRY_PASS default_scene=true candidate=true setup=true");
            _newGameSeed.Text="invalid";
            _newGameStart.EmitSignal(Button.SignalName.Pressed);
            if(_player is not null || _newGameStart.Disabled || string.IsNullOrEmpty(_newGameError.Text))
                throw new InvalidOperationException("Invalid seed did not preserve the setup without a world.");
            _newGameSeed.Text="20261013";
            if(_newGameResolution.GetSelectedId()!=48 || _newGameCivilizations.Value!=7)
                throw new InvalidOperationException("Candidate setup defaults changed.");
            GD.Print("GA_SUEF_RECJ3_SETUP_PASS invalid_seed=true defaults=true native_start=true");
            _newGameStart.EmitSignal(Button.SignalName.Pressed);
        }
        catch(Exception e) { Fail(e); }
    }

    private void BeginSession(SuefPlayerSession player)
    {
        _player=player;
        if(ApplicationCandidate) GD.Print("GA_SUEF_RECJ2_ENTRY explicit_scene=true candidate=true");
        ComposeShell();
        Refresh();
        if(TerritorialPreview)
            _status.Text="Territorial economy preview — separate local save. End turn to publish orders.";
        else if(CalibrationCandidate && !_nutritionSmoke)
            _status.Text="Experimental economic calibration candidate. End turn to publish orders.";
        GD.Print($"GA_SUEF_LAB_READY turn={_state.Turn} workers={_state.Workers.Count} tiles={_map.Tiles.Count}");
        if(_militaryVisualSmoke)Callable.From(RunMilitaryVisualSmoke).CallDeferred();
        else if(_reliefPlayerSmoke)Callable.From(RunReliefPlayerSmoke).CallDeferred();
        else if(_electricalSmoke) Callable.From(RunElectricalSmoke).CallDeferred();
        else if(_territorialSmoke) Callable.From(RunTerritorialSmoke).CallDeferred();
        else if(_nutritionSmoke) Callable.From(RunNutritionSmoke).CallDeferred();
        else if(_smoke) Callable.From(RunSmoke).CallDeferred();
    }

    private async void ExerciseTerritorialSetup()
    {
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_continueGame.Disabled || !_continueGame.Visible || _player is not null)
                throw new InvalidOperationException("Territorial setup empty slot state is incorrect.");
            _newGameStart.EmitSignal(Button.SignalName.Pressed);
        }
        catch(Exception e){Fail(e);}
    }

    private async void RunElectricalSmoke()
    {
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            uint recipe=_naturalElectricalSmoke?SuefCandidateSaveFile.NaturalGenerationRecipeVersion:SuefCandidateSaveFile.ElectricalRecipeVersion;
            if(!_player.ElectricalEnabled || _state.Turn!=0UL || _candidateGame?.Recipe.Version!=recipe || _player.NaturalGenerationEnabled!=_naturalElectricalSmoke)
                throw new InvalidOperationException("Incorrect electrical preview entry.");
            _selected=_state.Workers[0].Worker;_actorSelected=true;RefreshSelection();
            for(int i=0;i<12 && !_player.ElectricalChoices(_selected).Any(c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);i++)
            {
                ulong turn=_state.Turn+1UL;
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=turn)throw new InvalidOperationException("Electrical preview turn failed.");
            }
            _investment.EmitSignal(Button.SignalName.Pressed);
            _electricalOpen.EmitSignal(Button.SignalName.Pressed);
            int solar=Array.FindIndex(_electricalChoices.ToArray(),c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
            if(solar<0 || !_electricalDialog.Visible)throw new InvalidOperationException("No available solar construction.");
            if(!_electricalReadout.Text.Contains("Natural resource indices") || !_electricalReadout.Text.Contains("Hydro:") ||
                !_electricalReadout.Text.Contains(_naturalElectricalSmoke?"Natural indices limit commissioned output":"not mapped (historical world)"))
                throw new InvalidOperationException("Owner-scoped natural energy preview not visible.");
            ulong opening=_state.Turn;
            var site=_player.ElectricalSite(_selected)??throw new InvalidOperationException("Missing local resource index.");
            // A one-micro funding order has nameplate 10 micro; ensure the
            // natural-site derate is visible without adding fixture cash.
            ulong funding=1UL;
            if(_naturalElectricalSmoke)
            {
                if(site.Natural.SolarMicro<=0)throw new InvalidOperationException("Selected solar site has no potential.");
                funding=(1_000_000UL+10UL*(uint)site.Natural.SolarMicro-1UL)/(10UL*(uint)site.Natural.SolarMicro);
            }
            ulong rated=funding*10UL;
            ulong expectedAvailable=_naturalElectricalSmoke?rated*(uint)site.Natural.SolarMicro/1_000_000UL:rated;
            string? capture=System.Environment.GetEnvironmentVariable("GA_SUEF_ELECTRICAL_CAPTURE_DIR");
            async System.Threading.Tasks.Task Capture(string name)
            {
                if(string.IsNullOrWhiteSpace(capture))return;
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                System.IO.Directory.CreateDirectory(capture);
                if(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture,name))!=Error.Ok)
                    throw new InvalidOperationException("Electrical capture failed.");
            }
            _electricalTarget.Select(solar);UpdateElectricalButtons();
            _electricalAmount.Text=(funding/1_000_000m).ToString("0.000000",System.Globalization.CultureInfo.InvariantCulture);
            await Capture("investment.png");
            _electricalQueue.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=opening || _state.PendingElectricalFunding.Count!=1 || _state.PendingElectricalWork.Count!=1 ||
                !_unitReadout.Text.Contains("electrical") || _state.OwnElectricalProjects.Count!=0)
                throw new InvalidOperationException("Electrical queue must not publish a turn or debit.");
            _electricalDialog.Hide();
            _menu.EmitSignal(Button.SignalName.Pressed);_saveGame.EmitSignal(Button.SignalName.Pressed);
            if(!System.IO.File.Exists(SavePath))throw new InvalidOperationException("Electrical save failed.");
            _menu.EmitSignal(Button.SignalName.Pressed);_loadGame.EmitSignal(Button.SignalName.Pressed);
            _loadConfirm.GetOkButton().EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=opening || _state.PendingElectricalFunding.Count!=1 || _state.PendingElectricalWork.Count!=1 ||
                !_status.Text.StartsWith("Loaded saved game"))throw new InvalidOperationException("Electrical draft restoration failed.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=opening+1UL || !_state.OwnElectricalProjects.Single().Activated ||
                _state.PendingElectricalWork.Count!=0 || _player.ElectricalReading()?.Injected!=System.Numerics.BigInteger.Zero)
                throw new InvalidOperationException("Electrical construction publication or activation boundary failed.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=opening+2UL || _player.ElectricalReading() is not { } reading ||
                reading.Injected<=0 || reading.Received<=0 || reading.Available!=expectedAvailable)
                throw new InvalidOperationException("Commissioned electrical plant did not serve demand.");
            _economy.EmitSignal(Button.SignalName.Pressed);
            if(!_economyDialog.Visible || !HasEconomicMetric("Electrical generation") ||
                _report?.Commodities.All(c=>c.Item!=FoundationElectricityCommodity.Item)!=false)
                throw new InvalidOperationException("Electrical economic report unavailable.");
            await Capture("economy.png");
            GD.Print($"GA_SUEF_ELECTRICAL_NATURAL profile={recipe} factor={site.Natural.SolarMicro} rated={rated} available={expectedAvailable}");
            GD.Print("GA_SUEF_ELECTRICAL_PASS draft=true replay=true commissioned=true economy=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }

    private async void RunTerritorialSmoke()
    {
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var original=_candidateGame??throw new InvalidOperationException("Missing territorial game.");
            var game=original.Game;
            var session=game.Session;
            if(session.CurrentProvider.TerritorialProduction is null || session.Current.Revision!=0UL ||
                session.Current.Workers.Workers.Count!=7 || _player.CaptureContinuation().ExpansionRoster?.Requests.Count!=6)
                throw new InvalidOperationException("Preview is not the real integrated territorial startup.");
            // Real display capture is optional and never requested in the
            // headless smoke. Use the existing viewport and actual widgets.
            string? captureDir=System.Environment.GetEnvironmentVariable("GA_SUEF_TERRITORIAL_CAPTURE_DIR");
            async System.Threading.Tasks.Task Capture(string name)
            {
                if(string.IsNullOrWhiteSpace(captureDir))return;
                for(int frame=0;frame<3;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                var image=GetViewport().GetTexture().GetImage();
                if(image is null || image.IsEmpty())throw new InvalidOperationException("Empty territorial visual capture.");
                System.IO.Directory.CreateDirectory(captureDir);
                var path=System.IO.Path.Combine(captureDir,name+".png");
                if(image.SavePng(path)!=Error.Ok)throw new InvalidOperationException("Could not write "+path);
                GD.Print($"GA_SUEF_TERRITORIAL_FRAME stage={name} width={image.GetWidth()} height={image.GetHeight()}");
            }
            for(int frame=0;frame<3;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var unitRect=_column.Unit.GetGlobalRect();
            var contextRect=_column.Context.GetGlobalRect();
            if(unitRect.Size.Y<GaOperationalColumnLayout.SelectionHeight ||
                contextRect.Size.Y<GaOperationalColumnLayout.SelectionHeight ||
                _column.Planet.IsVisibleInTree() ||
                _canvas.GetGlobalRect().End.X>unitRect.Position.X+1f)
                throw new InvalidOperationException("Territorial map and stable column overlap.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.Escape});
            for(int frame=0;frame<2;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            _column.Unit.AssertNeutralSelectionShell();
            _column.Context.AssertNeutralSelectionShell();
            if(_column.Unit.GetGlobalRect()!=unitRect || _column.Context.GetGlobalRect()!=contextRect ||
                _column.Planet.IsVisibleInTree())
                throw new InvalidOperationException("Territorial selection changed fixed layout.");
            await Capture("01_tactical");
            bool atlas=_atlas;
            _mapMode.EmitSignal(Button.SignalName.Pressed);
            if(_atlas==atlas || _state.Turn!=0UL)throw new InvalidOperationException("Map mode changed native turn.");
            await Capture("02_strategic");
            _mapMode.EmitSignal(Button.SignalName.Pressed);
            if(_atlas!=atlas)throw new InvalidOperationException("Map mode did not restore.");
            for(int i=1;i<=6;i++)
            {
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=(ulong)i || session.Current.Revision!=(ulong)i || session.Accepted.Count!=i)
                    throw new InvalidOperationException("End Turn did not publish exactly one native close.");
            }
            var workers=session.Current.Workers.Workers;
            if(workers.Count<=7 || workers.Count(w=>w.Owner==_player.Owner)!=1)
                throw new InvalidOperationException("Expected actual AI founder growth, not human automation.");
            await Capture("03_turn6");
            _economy.EmitSignal(Button.SignalName.Pressed);
            if(!_economyDialog.Visible || _report?.History.Count!=6 || _state.Turn!=6UL ||
                session.Current.Revision!=6UL || _saveGame is null || _loadGame is null)
                throw new InvalidOperationException("Economic report or preview save boundary failed.");
            await Capture("04_economy");
            _economyDialog.Hide();
            while(_buy.Disabled && _state.Turn<16UL)
            {
                var nextTurn=_state.Turn+1UL;
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=nextTurn)throw new InvalidOperationException("Native turn failed before purchase.");
            }
            if(_buy.Disabled)throw new InvalidOperationException("Expected an affordable human purchase in the ordinary founder game.");
            var oldWorkers=_state.Workers.Select(w=>w.Worker).ToHashSet();
            var birthTurn=_state.Turn+1UL;
            _buy.EmitSignal(Button.SignalName.Pressed);
            _advance.EmitSignal(Button.SignalName.Pressed);
            var newborn=_state.Workers.Single(w=>!oldWorkers.Contains(w.Worker));
            if(_state.Turn!=birthTurn || newborn.Activity!=PhysicalWorkerActivity.Producing)
                throw new InvalidOperationException("Human newborn lacks next-cycle occupation.");
            _selected=newborn.Worker;_actorSelected=true;RefreshSelection();
            if(_unitReadout.Text!=ItemReading(newborn.Commodity))
                throw new InvalidOperationException("Widget did not show newborn next activity.");
            await Capture("05_newborn");
            GD.Print($"GA_SUEF_TERRITORIAL_NEWBORN_PASS turn={birthTurn} item={newborn.Commodity.Value} next_cycle=true");
            // Close the remaining investment acceptance gap with actual
            // UI callbacks and native publication, not a synthetic ledger.
            foreach(var (input,expected) in new[]{("0.01",10_000UL),("0,01",10_000UL),("1",1_000_000UL),
                ("0.000001",1UL),("18446744073709.551615",ulong.MaxValue)})
                if(!TryReadFundingMoney(input,out var parsed) || parsed!=expected)
                    throw new InvalidOperationException("Funding money conversion failed: "+input);
            foreach(var input in new[]{"","0","-1","1e-2","0.0000001","1,234.56","18446744073709.551616"})
                if(TryReadFundingMoney(input,out _))
                    throw new InvalidOperationException("Invalid funding amount accepted: "+input);
            _investment.EmitSignal(Button.SignalName.Pressed);
            int targetIndex=_fundChoices.ToList().FindIndex(t=>t.Activity==FoundationProductiveActivity.Agriculture);
            if(!_investmentDialog.Visible || targetIndex<0 || _fund.Disabled)
                throw new InvalidOperationException("Territorial agriculture investment unavailable.");
            _fundActivity.Select(targetIndex);
            var target=_fundChoices[targetIndex];
            var cashBefore=_state.CashScaled;
            _fundAmount.Text="0,01";
            _fund.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveFunding.Count!=1 ||
                _state.PendingProductiveFunding[0].MoneyMicro!=10_000UL ||
                _state.CashScaled!=cashBefore)
                throw new InvalidOperationException("Territorial draft funding conversion or reservation failed.");
            int workIndex=_workChoices.ToList().IndexOf(target);
            if(workIndex<0)throw new InvalidOperationException("Territorial funded draft has no available work.");
            _workTarget.Select(workIndex);
            _queueWork.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveWork.Count!=1 ||
                _unitReadout.Text!=$"Build: {ProductiveName(target)} (pending)")
                throw new InvalidOperationException("Next-cycle construction assignment missing.");
            await Capture("06_investment");
            _investmentDialog.Hide();
            // Save the actual pending funding and labor. Advance the live
            // branch, then restore the slot through native menu callbacks.
            var savedIntent=_player.CaptureContinuation();
            _menu.EmitSignal(Button.SignalName.Pressed);
            if(!_sessionMenu.Visible || !_loadGame.Disabled)
                throw new InvalidOperationException("Territorial empty local slot menu state is invalid.");
            _saveGame.EmitSignal(Button.SignalName.Pressed);
            if(_sessionMenu.Visible || !System.IO.File.Exists(SavePath) || !_status.Text.StartsWith("Saved game"))
                throw new InvalidOperationException("Territorial save callback failed.");
            var saveBytes=System.IO.File.ReadAllBytes(SavePath);
            var buildTurn=_state.Turn+1UL;
            _advance.EmitSignal(Button.SignalName.Pressed);
            var accepted=session.LatestAccepted!;
            var project=_state.OwnProductiveProjects.Single(p=>p.Target==target);
            var report=_player.EconomicReport().History[^1];
            if(_state.Turn!=buildTurn || session.Current.Revision!=buildTurn ||
                accepted.Witness.ProductiveFunding.Count(o=>o.Investor==_player.Owner && o.Target==target && o.MoneyMicro==10_000UL)!=1 ||
                !accepted.Witness.ProductiveConstruction.Any(o=>o.Worker==newborn.Worker) ||
                project.FundedMoneyMicro!=10_000UL || project.CompletedWorkMicro==0UL ||
                report.InfrastructureDebitScaled!=GlobalArenaMoneyScale.FromMoneyMicro(10_000UL) ||
                _state.PendingProductiveWork.Count!=0 || _state.PendingProductiveFunding.Count!=0)
                throw new InvalidOperationException("Territorial construction was not natively financed and worked.");
            await Capture("07_construction");
            GD.Print($"GA_SUEF_TERRITORIAL_BUILD_PASS turn={buildTurn} funding_micro=10000 work={project.CompletedWorkMicro}/{project.RequiredWorkMicro} activated={project.IsActivated} decimal=true");
            _menu.EmitSignal(Button.SignalName.Pressed);
            if(_loadGame.Disabled)throw new InvalidOperationException("Territorial slot not enabled.");
            _loadGame.EmitSignal(Button.SignalName.Pressed);
            if(!_loadConfirm.Visible || _sessionMenu.Visible)
                throw new InvalidOperationException("Territorial load confirmation missing.");
            _loadConfirm.GetCancelButton().EmitSignal(Button.SignalName.Pressed);
            for(int frame=0;frame<2;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_sessionMenu.Visible || !ReferenceEquals(_candidateGame,original) || _state.Turn!=buildTurn)
                throw new InvalidOperationException("Canceled territorial load changed live game.");
            _loadGame.EmitSignal(Button.SignalName.Pressed);
            _loadConfirm.GetOkButton().EmitSignal(Button.SignalName.Pressed);
            for(int frame=0;frame<2;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var loaded=_candidateGame??throw new InvalidOperationException("Territorial load missing.");
            if(ReferenceEquals(loaded,original) || loaded.Recipe!=original.Recipe ||
                _state.Turn!=buildTurn-1UL || _turn.Text!=(buildTurn-1UL).ToString() ||
                !_status.Text.StartsWith("Loaded saved game") || _state.PendingProductiveFunding.Count!=1 ||
                _state.PendingProductiveWork.Count!=1 ||
                _player.CaptureContinuation().OpeningHash!=savedIntent.OpeningHash ||
                !_player.CaptureContinuation().ProductiveFunding.SequenceEqual(savedIntent.ProductiveFunding) ||
                !_player.CaptureContinuation().ProductiveWork.SequenceEqual(savedIntent.ProductiveWork))
                throw new InvalidOperationException("Territorial load did not restore HUD and pending native orders.");
            await Capture("08_restored");
            var damaged=saveBytes.ToArray();damaged[^1]^=1;
            System.IO.File.WriteAllBytes(SavePath,damaged);
            _menu.EmitSignal(Button.SignalName.Pressed);
            _loadGame.EmitSignal(Button.SignalName.Pressed);
            _loadConfirm.GetOkButton().EmitSignal(Button.SignalName.Pressed);
            if(!ReferenceEquals(_candidateGame,loaded) || !_status.Text.StartsWith("Load failed:") ||
                _player.CaptureContinuation().OpeningHash!=savedIntent.OpeningHash ||
                _state.PendingProductiveWork.Count!=1)
                throw new InvalidOperationException("Rejected territorial load did not preserve live game.");
            System.IO.File.WriteAllBytes(SavePath,saveBytes);
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=buildTurn || loaded.Game.Session.LatestAccepted?.Hash!=accepted.Hash)
                throw new InvalidOperationException("Restored construction close differs from original.");
            GD.Print($"GA_SUEF_TERRITORIAL_SAVE_PASS saved_turn={buildTurn-1UL} resumed_turn={buildTurn} pending=true hash=true cancel=true corrupt_preserved=true isolated=true");
            // Verify explicit player permission through the actual controls.
            _selected=newborn.Worker;_actorSelected=true;RefreshSelection();
            _investment.EmitSignal(Button.SignalName.Pressed);
            var policyOpening=_player.CaptureContinuation().OpeningHash;
            _provinceExpansionMode.Select((int)SuefProvincialExpansionMode.WithInvestments);
            _provinceExpansionLimit.Text="0,2";_provinceExpansionReserve.Text="0.1";
            _applyProvinceExpansion.EmitSignal(Button.SignalName.Pressed);
            var fundedPolicy=_player.ReadHumanProvinceExpansion(_selected);
            if(fundedPolicy.Mode!=SuefProvincialExpansionMode.WithInvestments ||
                fundedPolicy.Limit!=200_000UL || fundedPolicy.Reserve!=100_000UL ||
                _player.CaptureContinuation().OpeningHash!=policyOpening || _state.Turn!=buildTurn)
                throw new InvalidOperationException("Province funding permission changed state or was not applied.");
            await Capture("09_province_policy");
            _provinceExpansionMode.Select((int)SuefProvincialExpansionMode.Bare);
            _applyProvinceExpansion.EmitSignal(Button.SignalName.Pressed);
            var barePolicy=_player.ReadHumanProvinceExpansion(_selected);
            if(barePolicy.Mode!=SuefProvincialExpansionMode.Bare || barePolicy.Limit!=0UL)
                throw new InvalidOperationException("Bare province policy did not revoke new funding.");
            _provinceExpansionMode.Select((int)SuefProvincialExpansionMode.Manual);
            _applyProvinceExpansion.EmitSignal(Button.SignalName.Pressed);
            if(_player.ReadHumanProvinceExpansion(_selected).Mode!=SuefProvincialExpansionMode.Manual)
                throw new InvalidOperationException("Manual province policy was not restored.");
            _investmentDialog.Hide();
            GD.Print("GA_SUEF_TERRITORIAL_PROVINCE_PASS manual=true bare=true funded=true no_turn=true");
            GD.Print("GA_SUEF_TERRITORIAL_LAYOUT_PASS fixed_slots=true neutral=true no_overlap=true");
            GD.Print($"GA_SUEF_TERRITORIAL_PASS turn=6 workers={workers.Count} native=true map=true report=true save=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
        finally
        {
            if(_savePathOverride is not null)
            {
                var folder=System.IO.Path.GetDirectoryName(_savePathOverride)!;
                if(System.IO.Directory.Exists(folder))System.IO.Directory.Delete(folder,recursive:true);
            }
        }
    }

    // Reuse the production theme, native stable slot layout and icons.
    // The old Main's command callbacks and legacy host are not mounted.
    private void ComposeShell()
    {
        var root=new VBoxContainer { Name="SuefGraphiteRoot" };
        root.AddThemeConstantOverride("separation",6);
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var top=new PanelContainer { Name="GANextGraphiteTopBar", CustomMinimumSize=new Vector2(0,44),
            MouseFilter=MouseFilterEnum.Stop };
        top.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(GaGraphiteTokens.Panel,GaGraphiteTokens.Border,3,4,1));
        GaHudEffects.AttachSurface(top,GaHudPlane.Object);
        root.AddChild(top);
        var row=new HBoxContainer();
        row.AddThemeConstantOverride("separation",10);
        top.AddChild(row);
        row.AddChild(new ColorRect { Color=GaCivilizationVisualIdentity.ColorFor(_player.Owner.Value),
            CustomMinimumSize=new Vector2(60,36),SizeFlagsVertical=SizeFlags.ShrinkCenter,
            MouseFilter=MouseFilterEnum.Ignore });
        var identity=new Label {Text=GaCivilizationVisualIdentity.EnglishNameFor(_player.Owner.Value)};
        GaVisualFoundation.StyleHudIdentity(identity);
        row.AddChild(identity);
        Label Metric(string title,int width)
        {
            var slot=new HBoxContainer {CustomMinimumSize=new Vector2(width,0),
                SizeFlagsVertical=SizeFlags.ShrinkCenter,MouseFilter=MouseFilterEnum.Ignore};
            slot.AddChild(new ColorRect {Color=GaGraphiteTokens.Border,CustomMinimumSize=new Vector2(1,28),
                SizeFlagsVertical=SizeFlags.ShrinkCenter,MouseFilter=MouseFilterEnum.Ignore});
            var body=new VBoxContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill,
                MouseFilter=MouseFilterEnum.Ignore};
            body.AddThemeConstantOverride("separation",0);
            slot.AddChild(body); row.AddChild(slot);
            var caption=new Label {Text=title};
            GaVisualFoundation.StyleHudSectionTitle(caption); body.AddChild(caption);
            var value=new Label();
            value.AddThemeFontSizeOverride("font_size",18);
            body.AddChild(value);
            return value;
        }
        _treasury=Metric("Treasury",125); _population=Metric("Population",76);
        _turn=Metric("Turn",60); _purchasePrice=Metric("Next worker",126);
        row.AddChild(new Control { SizeFlagsHorizontal=SizeFlags.ExpandFill,MouseFilter=MouseFilterEnum.Ignore });
        Button Add(Container parent,string title,Action action,string? icon=null)
        {
            var b=new Button { Text=title,FocusMode=FocusModeEnum.None };
            GaVisualFoundation.StyleHudAction(b);
            if(icon is not null) GaHudWidgets.IconButton(b,icon,title,30f);
            parent.AddChild(b); b.Pressed+=()=>Execute(action);
            return b;
        }
        _buy=Add(row,"+ Worker",()=>{ if(!_player.TryBuyWorker()) throw new InvalidOperationException("Purchase unavailable."); });
        _orders=Add(row,"Orders",OpenOrders);
        _ordersDialog=new AcceptDialog {Title="Pending orders",Exclusive=true};
        AddChild(_ordersDialog);
        // Long order lists must scroll rather than grow the modal window.
        var orderScroll=new ScrollContainer {CustomMinimumSize=new Vector2(560,300),
            HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        _ordersDialog.AddChild(orderScroll);
        _ordersReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal=SizeFlags.ExpandFill};
        orderScroll.AddChild(_ordersReadout);
        _remove=_ordersDialog.AddButton("Remove one purchase",true,"remove_purchase");
        _cancelPurchases=_ordersDialog.AddButton("Cancel purchases",true,"cancel_purchases");
        _cancelAllFunding=_ordersDialog.AddButton("Cancel productive drafts",true,"cancel_funding");
        if(ElectricalPreview)_ordersDialog.AddButton("Cancel electrical draft",true,"cancel_electrical");
        if(MilitaryPreview)_ordersDialog.AddButton("Cancel military draft",true,"cancel_military");
        _ordersDialog.CustomAction+=action=>{
            if(action.ToString()=="remove_purchase") Execute(()=>_player.RemoveWorkerPurchase());
            else if(action.ToString()=="cancel_purchases") Execute(_player.CancelPurchases);
            else if(action.ToString()=="cancel_funding") Execute(_player.CancelAllProductiveFunding);
            else if(action.ToString()=="cancel_electrical") Execute(_player.CancelElectricalConstruction);
            else if(action.ToString()=="cancel_military") Execute(CancelMilitaryDraft);
        };
        _economy=Add(row,"Economy",OpenEconomy);
        ComposeEconomyDialog();
        _mapMode=Add(row,"Map (M)",ToggleMap);
        _mapMode.TooltipText="M: tactical / strategic. V: experimental tactical relief / flat. F7: aerial perspective comparison. B: vegetation. H: relief height. P: compare palettes. F8: full geography (military preview only).";
        Add(row,"Panels (Tab)",TogglePanels);
        _advance=Add(row,"End Turn (E)",AdvanceInteractive);
        if(MilitaryPreview){_militaryOpen=Add(row,"Military",OpenMilitaryOrders);ComposeMilitaryOrders();}
        _menu=Add(row,"Menu",OpenSessionMenu);
        ComposeSessionMenu();

        var bodyRow=new HBoxContainer {SizeFlagsVertical=SizeFlags.ExpandFill};
        root.AddChild(bodyRow);
        _canvas=new Control {Name="SuefCanonicalMap",SizeFlagsHorizontal=SizeFlags.ExpandFill,
            SizeFlagsVertical=SizeFlags.ExpandFill,ClipContents=true,MouseFilter=MouseFilterEnum.Stop};
        bodyRow.AddChild(_canvas);
        _canvas.Draw+=DrawMap;
        _canvas.GuiInput+=OnMapGuiInput;
        GetWindow().FocusExited+=ResetMapPointer;
        _canvas.Resized+=RequestMapRedraw;
        _canvas.MouseExited+=ResetMapPointer;

        _column=new GaOperationalColumnLayout {CustomMinimumSize=new Vector2(304,0),
            SizeFlagsHorizontal=SizeFlags.Fill};
        bodyRow.AddChild(_column);
        _column.Unit.AddNeutralActions("move","cancel","details");
        _column.Context.AddNeutralActions("terrain","connection");

        (PanelContainer Card,VBoxContainer Body,HBoxContainer Header) Card(string name,string heading)
        {
            var frame=new PanelContainer {Name=name,MouseFilter=MouseFilterEnum.Stop};
            frame.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudObjectSurface());
            var body=new VBoxContainer();
            body.AddThemeConstantOverride("separation",2);
            frame.AddChild(body);
            var title=new Label {Text=heading}; GaVisualFoundation.StyleHudSectionTitle(title);
            var header=new HBoxContainer(); body.AddChild(header);
            title.SizeFlagsHorizontal=SizeFlags.ExpandFill; header.AddChild(title);
            return (frame,body,header);
        }
        _inspector=new AcceptDialog {Title="Details", Exclusive=true};
        AddChild(_inspector);
        Button Details(HBoxContainer header,string description,Action show)
        {
            var button=new Button {FocusMode=FocusModeEnum.None};
            GaVisualFoundation.StyleHudAction(button);
            GaHudWidgets.IconButton(button,"details",description,24f);
            header.AddChild(button); button.Pressed+=show;
            return button;
        }
        var unit=Card("GANextUnitSlot","UNIT");
        _unitCard=unit.Card;
        _unitDetails=Details(unit.Header,"Worker details",()=>OpenInspector(true));
        _investment=Add(unit.Header,"Invest",OpenInvestment);
        _investment.TooltipText="Productive investment and edge logistics";
        ComposeInvestmentDialog();
        ComposeGroundDialog();
        _productionMenu=new MenuButton {Text="Production",FocusMode=FocusModeEnum.None};
        GaVisualFoundation.StyleHudAction(_productionMenu);
        unit.Header.AddChild(_productionMenu);
        _productionMenu.GetPopup().IdPressed+=id=>Execute(()=>{
            if(id==0) _player.CancelProduction(_selected);
            else if(id>0 && id<=_productionChoices.Count)
            {
                var choice=_productionChoices[(int)id-1];
                _player.QueueProduction(_selected,choice.Occupation,choice.Commodity);
                _moveArmed=false;
            }
        });
        var unitRow=new HBoxContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill};
        unit.Body.AddChild(unitRow);
        _unitPortrait=Portrait(); _unitPortrait.CustomMinimumSize=new Vector2(56,56); unitRow.AddChild(_unitPortrait);
        var unitInfo=new VBoxContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill};
        unitRow.AddChild(unitInfo);
        _workers=new OptionButton {FocusMode=FocusModeEnum.None,FitToLongestItem=false,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        unitInfo.AddChild(_workers);
        _workers.ItemSelected+=index=>{
            if(index>=0 && index<_state.Workers.Count)
            {
                _selected=_state.Workers[(int)index].Worker; _actorSelected=true;
                FocusSelected(); Refresh();
            }
        };
        _unitReadout=new Label {TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis}; GaVisualFoundation.StyleHudMetric(_unitReadout);
        unitInfo.AddChild(_unitReadout);
        var actions=new VBoxContainer {Alignment=BoxContainer.AlignmentMode.Center};
        unitRow.AddChild(actions);
        _move=Add(actions,"Move (G)",ArmMove,"move");
        _cancelMove=Add(actions,"Cancel move (X)",CancelSelectedMove,"cancel");

        var context=Card("GANextTerrainSlot","TERRAIN / CONTEXT");
        _contextCard=context.Card;
        _terrainDetails=Details(context.Header,"Terrain details",()=>OpenInspector(false));
        var terrainRow=new HBoxContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill};
        context.Body.AddChild(terrainRow);
        _terrainPortrait=Portrait(); terrainRow.AddChild(_terrainPortrait);
        _terrainReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal=SizeFlags.ExpandFill};
        GaVisualFoundation.StyleHudIdentity(_terrainReadout); terrainRow.AddChild(_terrainReadout);

        // No secondary globe: the main strategic map already provides it.
        _column.Planet.Hide();
        _planetReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
        GaVisualFoundation.StyleHudMetric(_planetReadout);
        _column.AddChild(_planetReadout);

        var footer=new PanelContainer {MouseFilter=MouseFilterEnum.Stop};
        footer.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudOperationalCardSurface());
        root.AddChild(footer);
        _status=new Label {Text="SUEF QA | Drag / wheel: navigate. G then right-click: move."};
        GaVisualFoundation.StyleHudFeedback(_status);
        var feedback=new HBoxContainer();
        footer.AddChild(feedback);
        _status.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        feedback.AddChild(_status);
        if(MilitaryPreview)
        {
            _lakeReviewButton=new Button {Text="Lake hydrology",Visible=false,FocusMode=FocusModeEnum.None};
            GaVisualFoundation.StyleHudAction(_lakeReviewButton);
            _lakeReviewButton.Pressed+=OpenHydrologyAudit;
            feedback.AddChild(_lakeReviewButton);
            _lakeOverlayButton=new Button {Text="Compare lake",Visible=false,FocusMode=FocusModeEnum.None};
            GaVisualFoundation.StyleHudAction(_lakeOverlayButton);
            _lakeOverlayButton.Pressed+=ToggleLakeExpansion;
            feedback.AddChild(_lakeOverlayButton);
        }
    }

    private static TextureRect Portrait()=>new()
    {
        CustomMinimumSize=new Vector2(72,72),
        ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter=MouseFilterEnum.Ignore
    };

    // Keep the native dialog footer outside the scrollable content. The
    // scroll viewport, rather than the longest project list, determines size.
    private static VBoxContainer ComposeConstructionBody(AcceptDialog dialog)
    {
        var scroll=new ScrollContainer {Name="ConstructionScroll",
            SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill,
            FollowFocus=true};
        dialog.AddChild(scroll);
        var body=new VBoxContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill};
        scroll.AddChild(body);
        return body;
    }

    // Open at a bounded upper size so wrapped text can settle at the actual
    // available width, then trim unused height once. Do not resize on every
    // order edit or selection: longer content continues to scroll.
    private async void OpenConstructionDialog(AcceptDialog dialog,int maximumHeight)
    {
        var scroll=dialog.GetNode<ScrollContainer>("ConstructionScroll");
        scroll.ScrollVertical=0;
        scroll.ScrollHorizontal=0;
        dialog.PopupCenteredClamped(new Vector2I(680,maximumHeight),0.90f);
        var body=(VBoxContainer)scroll.GetChild(0);
        for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(!dialog.Visible) return;
        var previous=dialog.Size;
        float chrome=Math.Max(0f,previous.Y-scroll.Size.Y);
        // Keep a modest inset below the last control. A minimum size from
        // the native footer/title still takes precedence.
        int height=(int)Math.Ceiling(body.GetCombinedMinimumSize().Y+chrome+16f);
        height=Math.Clamp(height,1,previous.Y);
        if(height>=previous.Y) return;
        dialog.Size=new Vector2I(previous.X,height);
        var actual=dialog.Size;
        dialog.Position+=new Vector2I(0,(previous.Y-actual.Y)/2);
    }

    private void ComposeInvestmentDialog()
    {
        _investmentDialog=new AcceptDialog {Title="Productive investment",Exclusive=true};
        AddChild(_investmentDialog);
        var body=ComposeConstructionBody(_investmentDialog);
        _investmentReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
        body.AddChild(_investmentReadout);
        _fundActivity=new OptionButton {FitToLongestItem=false};
        body.AddChild(_fundActivity);
        _fundAmount=new LineEdit {PlaceholderText="Amount (e.g. 0.01)"};
        body.AddChild(_fundAmount);
        _groundOpen=new Button {Text="Edge logistics"};
        body.AddChild(_groundOpen);
        _groundOpen.Pressed+=()=>{_investmentDialog.Hide(); OpenGround();};
        if(ElectricalPreview)
        {
            _electricalOpen=new Button {Text="Electricity"};
            body.AddChild(_electricalOpen);
            _electricalOpen.Pressed+=()=>{_investmentDialog.Hide(); OpenElectrical();};
            ComposeElectricalDialog();
        }
        body.AddChild(new Label {Text="Construction this turn"});
        _workTarget=new OptionButton {FitToLongestItem=false};
        body.AddChild(_workTarget);
        var workActions=new HBoxContainer();
        body.AddChild(workActions);
        _queueWork=new Button {Text="Assign worker"};
        _cancelWork=new Button {Text="Cancel assignment"};
        workActions.AddChild(_queueWork); workActions.AddChild(_cancelWork);
        _queueWork.Pressed+=()=>{
            int index=_workTarget.Selected;
            if(index<0 || index>=_workChoices.Count) return;
            var target=_workChoices[index];
            Execute(()=>{_player.QueueProductiveWork(_selected,target); _moveArmed=false;});
            RefreshInvestment();
        };
        _cancelWork.Pressed+=()=>{
            Execute(()=>_player.CancelProductiveWork(_selected));
            RefreshInvestment();
        };
        if(TerritorialPreview)
        {
            body.AddChild(new HSeparator());
            _provinceExpansionReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
            body.AddChild(_provinceExpansionReadout);
            _provinceExpansionMode=new OptionButton {FitToLongestItem=false};
            _provinceExpansionMode.AddItem("Manual expansion",(int)SuefProvincialExpansionMode.Manual);
            _provinceExpansionMode.AddItem("Auto expansion — no new funding",(int)SuefProvincialExpansionMode.Bare);
            _provinceExpansionMode.AddItem("Auto expansion — permit funding",(int)SuefProvincialExpansionMode.WithInvestments);
            body.AddChild(_provinceExpansionMode);
            _provinceExpansionLimit=new LineEdit {PlaceholderText="Combined funding per review (e.g. 0.2)"};
            _provinceExpansionReserve=new LineEdit {PlaceholderText="Minimum treasury reserve (blank = 0)"};
            body.AddChild(_provinceExpansionLimit);body.AddChild(_provinceExpansionReserve);
            _provinceExpansionMode.ItemSelected+=_=>RefreshProvinceFundingFields();
            _applyProvinceExpansion=new Button {Text="Apply province policy"};
            body.AddChild(_applyProvinceExpansion);
            _applyProvinceExpansion.Pressed+=()=>{
                try
                {
                    var mode=(SuefProvincialExpansionMode)_provinceExpansionMode.GetSelectedId();
                    ulong limit=0UL,reserve=0UL;
                    if(mode==SuefProvincialExpansionMode.WithInvestments &&
                        (!TryReadFundingMoney(_provinceExpansionLimit.Text,out limit) || limit<2UL ||
                         (!string.IsNullOrWhiteSpace(_provinceExpansionReserve.Text) &&
                          _provinceExpansionReserve.Text.Trim()!="0" &&
                          !TryReadFundingMoney(_provinceExpansionReserve.Text,out reserve))))
                        throw new ArgumentException("Enter a combined limit of at least 0.000002 and an optional positive reserve.");
                    _player.SetHumanProvinceExpansion(_selected,mode,limit,reserve);
                    RefreshProvinceExpansion();
                    _status.Text="Province expansion policy updated. No turn or funding submitted.";
                }
                catch(Exception e){_provinceExpansionReadout.Text=e.Message;}
            };
        }
        _fund=_investmentDialog.AddButton("Queue investment",true,"fund");
        _cancelFunding=_investmentDialog.AddButton("Cancel selected draft",true,"cancel");
        _investmentDialog.CustomAction+=action=>{
            if(_fundActivity.Selected<0 || _fundActivity.Selected>=_fundChoices.Count) return;
            var target=_fundChoices[_fundActivity.Selected];
            if(action.ToString()=="fund")
            {
                if(!TryReadFundingMoney(_fundAmount.Text,out var amount))
                { _investmentReadout.Text="Enter a positive amount with up to six decimal places (e.g. 0.01)."; return; }
                Execute(()=>_player.QueueProductiveFunding(_selected,target,amount));
            }
            else if(action.ToString()=="cancel") Execute(()=>_player.CancelProductiveFunding(_selected,target));
            RefreshInvestment();
        };
    }

    private static string ElectricalChoiceName(SuefPlayerElectricalChoice choice)
        =>choice.Node.HasValue && choice.Edge is { } hydro
            ?(choice.NewFunding?"New hydro plant":"Continue hydro plant")+$" | river edge {hydro.FineStrategicEdgeId.Value}"
            :choice.Edge is { } edge
            ?(choice.NewFunding?"New transmission line":"Continue transmission line")+$" | edge {edge.FineStrategicEdgeId.Value}"
            :choice.NewFunding?$"New {choice.Family} plant":$"Continue {choice.Family} plant #{choice.GeneratorId}";

    private void ComposeElectricalDialog()
    {
        _electricalDialog=new AcceptDialog {Title="Electrical infrastructure",Exclusive=true};
        AddChild(_electricalDialog);
        var body=ComposeConstructionBody(_electricalDialog);
        _electricalReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
        body.AddChild(_electricalReadout);
        _electricalTarget=new OptionButton {FitToLongestItem=false};body.AddChild(_electricalTarget);
        _electricalAmount=new LineEdit {PlaceholderText="Funding (money, e.g. 0.01)"};body.AddChild(_electricalAmount);
        _electricalQueue=new Button {Text="Queue construction for selected worker"};body.AddChild(_electricalQueue);
        _electricalCancel=new Button {Text="Cancel electrical draft"};body.AddChild(_electricalCancel);
        body.AddChild(new Label {Text="One electrical construction draft at a time. End Turn finances and performs work. New capacity is available next turn. Technical references are provisional.",
            AutowrapMode=TextServer.AutowrapMode.WordSmart});
        _electricalTarget.ItemSelected+=_=>UpdateElectricalButtons();
        _electricalQueue.Pressed+=()=>{
            Execute(()=>{
                if(_electricalTarget.Selected<0||_electricalTarget.Selected>=_electricalChoices.Count)
                    throw new InvalidOperationException("Select an electrical project.");
                var choice=_electricalChoices[_electricalTarget.Selected];
                ulong amount=0UL;
                if(choice.NewFunding && !TryReadFundingMoney(_electricalAmount.Text,out amount))
                    throw new ArgumentException("Enter positive funding with up to six decimal places.");
                _player.QueueElectricalConstruction(_selected,choice,amount);_moveArmed=false;
            });
            RefreshElectrical();
        };
        _electricalCancel.Pressed+=()=>{Execute(_player.CancelElectricalConstruction);RefreshElectrical();};
    }

    private void OpenElectrical()
    {
        _electricalAmount.Text="";
        RefreshElectrical();
        OpenConstructionDialog(_electricalDialog,620);
    }

    private void RefreshElectrical()
    {
        _electricalChoices=_actorSelected?_player.ElectricalChoices(_selected):Array.Empty<SuefPlayerElectricalChoice>();
        _electricalTarget.Clear();
        foreach(var choice in _electricalChoices)_electricalTarget.AddItem(ElectricalChoiceName(choice));
        if(_electricalChoices.Count!=0)_electricalTarget.Select(0);
        var rows=_state.OwnElectricalProjects.Select(p=>
            (p.GeneratorId==0UL && p.Edge is { } edge?$"Line {edge.FineStrategicEdgeId.Value}":$"{(FoundationGeneratorFamily)p.Family} #{p.GeneratorId} @ {p.Node!.Value.FineStrategicCellId.Value}")+
            $" | {FormatMicro(p.FundedMoneyMicro)} | {(p.Activated?"Commissioned":$"Work {p.CompletedWorkMicro}/{p.RequiredWorkMicro}")}");
        _electricalReadout.Text=$"Available after ordinary drafts: {MoneyReading(_player.Growth.RemainingCashScaled)}\n"+
            (_player.ElectricalBlocked?"Finish the carried expansion commitment before electrical work.\n":"")+
            ElectricalSiteText()+$"Own electrical projects: {_state.OwnElectricalProjects.Count}\n"+string.Join("\n",rows)+
            (_state.PendingElectricalWork.Count==0?"":"\nElectrical construction queued for End Turn.");
        UpdateElectricalButtons();
    }

    private string ElectricalSiteText()
    {
        if(!_actorSelected || _player.ElectricalSite(_selected) is not { } site)return "";
        string Percent(int micro)=>(micro/10_000).ToString()+"%";
        var n=site.Natural;
        string geothermal=n.GeothermalMicro is { } heat?Percent(heat):"not mapped (historical world)";
        string hydro=site.KnownRivers.Count==0?"No suitable known river":
            string.Join(", ",site.KnownRivers.Select(r=>$"edge {r.Edge.Value}: {Percent(r.PotentialMicro)}"));
        return $"Natural resource indices (preview only)\nSolar {Percent(n.SolarMicro)} | Wind {Percent(n.WindMicro)} | Geothermal {geothermal}\n"+
            $"Hydro: {hydro}\n"+(_player.NaturalGenerationEnabled?"Natural indices limit commissioned output.\n\n":"These indices do not change generation in this historical profile.\n\n");
    }

    private void UpdateElectricalButtons()
    {
        var index=_electricalTarget.Selected;
        bool available=index>=0 && index<_electricalChoices.Count;
        _electricalQueue.Disabled=!available;
        _electricalAmount.Editable=available&&_electricalChoices[index].NewFunding;
        _electricalCancel.Disabled=_state.PendingElectricalWork.Count==0;
    }

    private void ComposeGroundDialog()
    {
        _groundDialog=new AcceptDialog {Title="Edge logistics",Exclusive=true};
        AddChild(_groundDialog);
        var body=ComposeConstructionBody(_groundDialog);
        _groundReadout=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
        body.AddChild(_groundReadout);
        _groundEdge=new OptionButton {FitToLongestItem=false}; body.AddChild(_groundEdge);
        body.AddChild(new Label {Text="Selected connection — gold boundary; red dots: own workers",
            AutowrapMode=TextServer.AutowrapMode.WordSmart});
        _groundPreview=new Control {CustomMinimumSize=new Vector2(0,190),
            MouseFilter=MouseFilterEnum.Ignore};
        body.AddChild(_groundPreview);
        _groundPreview.Draw+=DrawGroundPreview;
        _groundPreview.Resized+=()=>_groundPreview.QueueRedraw();
        _groundDialog.VisibilityChanged+=()=>{_canvas.QueueRedraw(); _groundPreview.QueueRedraw();};
        _groundAmount=new LineEdit {PlaceholderText="Amount (e.g. 0.01)"}; body.AddChild(_groundAmount);
        Button ActionButton(string caption,Action action)
        {
            var button=new Button {Text=caption}; body.AddChild(button);
            button.Pressed+=()=>{Execute(action); RefreshGround();};
            return button;
        }
        SuefPlayerGroundChoice Choice()=>_groundChoices[_groundEdge.Selected];
        _groundFund=ActionButton("Queue funding",()=>{
            if(!TryReadFundingMoney(_groundAmount.Text,out var amount))
                throw new ArgumentException("Enter a positive amount with up to six decimal places (e.g. 0.01).");
            _player.QueueGroundFunding(_selected,Choice().Edge,amount,Choice().RiverBank);
        });
        _groundCancel=ActionButton("Cancel funding draft",()=>_player.CancelGroundFunding(Choice().Edge,Choice().RiverBank));
        _groundAssign=ActionButton("Assign worker",()=>{_player.QueueGroundWork(_selected,Choice().Edge,Choice().RiverBank); _moveArmed=false;});
        _groundCancelWork=ActionButton("Cancel assignment",()=>_player.CancelGroundWork(_selected));
        _groundEdge.ItemSelected+=_=>UpdateGroundButtons();
    }

    private void OpenGround()
    {
        _groundAmount.Text="";
        RefreshGround();
        OpenConstructionDialog(_groundDialog,700);
    }

    private void RefreshGround()
    {
        var prior=_groundEdge.Selected>=0 && _groundEdge.Selected<_groundChoices.Count?
            _groundChoices[_groundEdge.Selected]:null;
        _groundChoices=_actorSelected?_player.GroundChoices(_selected):Array.Empty<SuefPlayerGroundChoice>();
        _groundEdge.Clear();
        for(int i=0;i<_groundChoices.Count;i++)
        {
            var choice=_groundChoices[i];
            var kind=choice.RiverBank.HasValue?$"River port (bank {choice.RiverBank.Value.Value})":choice.IsCoastal?"Port":"Ground";
            var occupied=_state.Workers.Any(w=>w.Tile==choice.Neighbor)?" | own workers":"";
            _groundEdge.AddItem($"{kind} | to tile {choice.Neighbor.FineStrategicCellId.Value} | edge {choice.Edge.FineStrategicEdgeId.Value}{occupied}",i);
            if(prior?.Edge==choice.Edge && prior.RiverBank==choice.RiverBank) _groundEdge.Select(i);
        }
        if(_groundEdge.Selected<0 && _groundChoices.Count>0) _groundEdge.Select(0);
        UpdateGroundButtons();
    }

    private SuefPlayerGroundChoice? SelectedGroundChoice() =>
        _groundEdge.Selected>=0 && _groundEdge.Selected<_groundChoices.Count?
            _groundChoices[_groundEdge.Selected]:null;

    private void UpdateGroundButtons()
    {
        var choice=SelectedGroundChoice();
        _groundPreview.QueueRedraw();
        _canvas.QueueRedraw();
        var draft=choice is null?null:_state.PendingGroundFunding.FirstOrDefault(o=>o.Edge==choice.Edge && o.RiverBank==choice.RiverBank);
        _groundFund.Disabled=choice is null || !choice.CanFund || _state.CashScaled.Sign<=0;
        _groundCancel.Disabled=draft is null;
        _groundAssign.Disabled=choice is null || !choice.CanWork;
        _groundCancelWork.Disabled=!_state.PendingGroundWork.Any(o=>o.Worker==_selected);
        var projects=choice is null?Array.Empty<FoundationConstructionProject>():
            _state.OwnGroundProjects.Where(p=>p.Edge==choice.Edge && p.SuefRiverBank==choice.RiverBank).ToArray();
        var stock=choice is null?null:_state.OwnCapital.SingleOrDefault(p=>p.Edge==choice.Edge && p.RiverBank==choice.RiverBank);
        _groundReadout.Text="Known ground, maritime and navigable river-bank connections.\n"+
            (choice?.RiverBank is { } bank?$"River port on bank {bank.Value}.\n":"")+
            (choice?.IsCoastal==true?"Maritime port (land-sea edge).\n":"")+
            (draft is null?"":$"Draft funding: {FormatMicro(draft.MoneyMicro)}\n")+
            (stock is null?"":$"Surviving capital: {FormatMicro(stock.SurvivingMoneyMicro)} / {FormatMicro(stock.CommissionedMoneyMicro)} commissioned\n")+
            string.Join("\n",projects.Select(p=>$"Project funding {FormatMicro(p.FundedMoneyMicro)} | work {p.CompletedWorkMicro}/{p.RequiredWorkMicro}"+(p.IsActivated?" (completed)":" (funded)")))+
            "\nFunding debits at End Turn; assigned work activates completed capital.";
    }

    private void OpenInvestment()
    {
        if(!_actorSelected) return;
        _fundAmount.Text="";
        RefreshInvestment();
        OpenConstructionDialog(_investmentDialog,560);
    }

    private static string ProductiveName(FoundationProductiveTarget target)=>target.Mineral is { } mineral?mineral.ToString():
        target.Activity==FoundationProductiveActivity.Mining?"Stone":target.Activity.ToString();

    private void RefreshProvinceFundingFields()
    {
        bool funded=_provinceExpansionMode.GetSelectedId()==(int)SuefProvincialExpansionMode.WithInvestments;
        _provinceExpansionLimit.Editable=funded;_provinceExpansionReserve.Editable=funded;
    }

    private void RefreshProvinceExpansion()
    {
        if(!TerritorialPreview)return;
        var policy=_player.ReadHumanProvinceExpansion(_selected);
        _provinceExpansionReadout.Text=$"Province {policy.Province.Value} | {policy.Mode}\n"+
            "Automatic local expansion only; strategic expansion stays manual. Funding limit repeats per review, split between road and production. Manual pauses funded work.";
        _provinceExpansionMode.Select((int)policy.Mode);
        _provinceExpansionLimit.Text=policy.Limit==0UL?"":FormatMicro(policy.Limit);
        _provinceExpansionReserve.Text=policy.Reserve==0UL?"":FormatMicro(policy.Reserve);
        RefreshProvinceFundingFields();
    }

    private void RefreshInvestment()
    {
        var previous=_fundActivity.Selected>=0 && _fundActivity.Selected<_fundChoices.Count?
            (FoundationProductiveTarget?)_fundChoices[_fundActivity.Selected]:null;
        _fundChoices=_actorSelected?_player.ProductiveFundingChoices(_selected):Array.Empty<FoundationProductiveTarget>();
        _fundActivity.Clear();
        for(int i=0;i<_fundChoices.Count;i++)
        {
            _fundActivity.AddItem(ProductiveName(_fundChoices[i]),i);
            if(previous==_fundChoices[i]) _fundActivity.Select(i);
        }
        if(_fundActivity.Selected<0 && _fundChoices.Count>0) _fundActivity.Select(0);
        _fund.Disabled=_fundChoices.Count==0 || _state.CashScaled.Sign<=0;
        _cancelFunding.Disabled=_fundChoices.Count==0;
        var worker=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        if(worker is null) return;
        RefreshProvinceExpansion();
        _workChoices=_actorSelected?_player.ProductiveWorkChoices(_selected):Array.Empty<FoundationProductiveTarget>();
        var assigned=_state.PendingProductiveWork.FirstOrDefault(o=>o.Worker==_selected);
        _workTarget.Clear();
        for(int i=0;i<_workChoices.Count;i++)
        {
            var choice=_workChoices[i];
            _workTarget.AddItem(ProductiveName(choice)+(choice==assigned?.Target?" (assigned)":""),i);
            if(choice==assigned?.Target) _workTarget.Select(i);
        }
        if(_workTarget.Selected<0 && _workChoices.Count>0) _workTarget.Select(0);
        _queueWork.Disabled=_workChoices.Count==0;
        _cancelWork.Disabled=assigned is null;
        var drafts=_state.PendingProductiveFunding.Where(o=>o.Target.Node==worker.Tile)
            .Select(o=>$"{ProductiveName(o.Target)}: {FormatMicro(o.MoneyMicro)} pending");
        var projects=_state.OwnProductiveProjects.Where(p=>p.Target.Node==worker.Tile)
            .Select(p=>$"{ProductiveName(p.Target)}: project funding {FormatMicro(p.FundedMoneyMicro)} | work {p.CompletedWorkMicro}/{p.RequiredWorkMicro}"+(p.IsActivated?" (completed)":" (funded)"));
        var stocks=_state.OwnCapital.Where(p=>p.Target?.Node==worker.Tile)
            .Select(p=>$"{ProductiveName(p.Target!.Value)}: surviving capital {FormatMicro(p.SurvivingMoneyMicro)} / {FormatMicro(p.CommissionedMoneyMicro)} commissioned");
        _investmentReadout.Text=$"Tile {worker.Tile.FineStrategicCellId.Value}\n"+
            string.Join("\n",stocks.Concat(drafts).Concat(projects))+
            "\nFunding debits at End Turn. No output benefit until work is complete.\n"+
            "Work applies this turn only. Canceling a funding draft also cancels its assignments.";
    }

    private void ComposeSessionMenu()
    {
        _sessionMenu=new AcceptDialog {Title=HasSaveControls?"Global Arena — Session":"Global Arena — SUEF laboratory",Exclusive=true,OkButtonText="Resume"};
        AddChild(_sessionMenu);
        if(HasSaveControls)
        {
            _saveGame=_sessionMenu.AddButton("Save (replace slot)",true,"save_game");
            _loadGame=_sessionMenu.AddButton("Load saved game",true,"load_game");
            _loadConfirm=new ConfirmationDialog {Title="Load saved game",Exclusive=true,OkButtonText="Load",CancelButtonText="Cancel"};
            AddChild(_loadConfirm);
            _loadConfirm.DialogText="Replace the current session with the saved game? Unsaved turns and pending orders will be lost.";
            _loadConfirm.Confirmed+=LoadSavedGame;
            _loadConfirm.Canceled+=ReturnToSessionMenu;
        }
        _exitLab=_sessionMenu.AddButton(HasSaveControls?"Exit game":"Exit laboratory",true,"exit_lab");
        _sessionMenu.CustomAction+=action=>{
            switch(action.ToString())
            {
                case "save_game": SaveCurrentGame(); break;
                case "load_game":
                    if(_loadGame.Disabled) return;
                    _sessionMenu.Hide();
                    _loadConfirm.PopupCentered(new Vector2I(460,180));
                    break;
                case "exit_lab":
                    _sessionMenu.Hide();
                    _exitConfirm.DialogText=HasSaveControls
                        ?"Exit the game? Unsaved turns and pending orders will be lost. The existing save slot is unchanged."
                        :"Exit the laboratory? This session is in memory only. Accepted turns and pending orders will be lost. No save has been created.";
                    _exitConfirm.PopupCentered(new Vector2I(460,180));
                    break;
            }
        };
        _exitConfirm=new ConfirmationDialog {Title="Confirm exit",Exclusive=true,OkButtonText="Exit",CancelButtonText="Cancel"};
        AddChild(_exitConfirm);
        _exitConfirm.Confirmed+=()=>GetTree().Quit();
        _exitConfirm.Canceled+=ReturnToSessionMenu;
    }

    private void ReturnToSessionMenu()
    {
        // Release the exclusive child before opening another modal.
        if(_returningToMenu) return;
        _returningToMenu=true;
        Callable.From(()=>{
            OpenSessionMenu();
            _returningToMenu=false;
        }).CallDeferred();
    }

    private void SaveCurrentGame()
    {
        try
        {
            var game=_candidateGame??throw new InvalidOperationException("No candidate game to save.");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SavePath)!);
            game.Save(SavePath);
            _sessionMenu.Hide();
            _status.Text=$"Saved game at turn {_state.Turn}, including pending orders.";
        }
        catch(Exception e)
        {
            _sessionMenu.DialogText+="\nSave failed: "+e.Message;
            _status.Text="Save failed: "+e.Message;
        }
    }

    private void LoadSavedGame()
    {
        SuefCandidateGame loaded;
        try { loaded=ReadLocalSlot(); }
        catch(Exception e)
        {
            _status.Text="Load failed: "+e.Message;
            return;
        }
        var previous=_candidateGame!;
        try
        {
            InstallLoadedGame(loaded);
            _status.Text=$"Loaded saved game at turn {_state.Turn}, including pending orders.";
        }
        catch(Exception e)
        {
            // Do not keep a replacement that failed presentation binding.
            InstallLoadedGame(previous);
            _status.Text="Load failed: "+e.Message;
        }
    }

    private void InstallLoadedGame(SuefCandidateGame game)
    {
        _candidateGame=game;
        _player=game.Game.Player;
        // UI-only state is deliberately reset, not carried across worlds.
        _navigationReady=false; _viewBearing=0f; _atlas=false; _dragging=false; _dragMoved=false; _moveArmed=false;
        _playerRelief?.Invalidate();_geographyReview=false;_reviewMap=null;_reviewProjectionIndex=null;ClearLakeExpansion();
        _tacticalZoom=1f; _atlasZoom=1f;
        _hoverTile=null; _selectedTile=null; _selected=default; _actorSelected=false; _report=null;
        Refresh();
    }

    private void OpenSessionMenu()
    {
        if(HasSaveControls) _loadGame.Disabled=!System.IO.File.Exists(SavePath);
        _sessionMenu.DialogText=$"Turn {_state.Turn} | Population {_state.Workers.Count}\n"+
            "Session controls\n\n"+
            "E — End Turn\nM — Tactical / strategic map\nV — Experimental relief / flat tactical view\nB — Toggle relief vegetation\nTab — Toggle side panels\n"+
            "G — Arm movement\nX — Cancel selected movement\nEsc — Clear map selection\n\n"+
            "Economy: accepted turn analysis. Orders: pending actions.\n"+
            "Resume preserves the current session and every draft.\n"+
            (HasSaveControls
                ?(TerritorialPreview?"Save / load: one separate territorial slot. Saving replaces it and includes pending orders.":"Save / load: one local slot. Saving replaces it and includes pending orders.")
                :"Save / load and new-game configuration are not available in this laboratory menu.");
        _sessionMenu.PopupCentered(new Vector2I(HasSaveControls?600:460,320));
    }

    private void ComposeEconomyDialog()
    {
        _economyDialog=new AcceptDialog {Title="Economic analysis — accepted turns",Exclusive=true};
        AddChild(_economyDialog);
        _economyTabs=new TabContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill,
            SizeFlagsVertical=SizeFlags.ExpandFill};
        _economyDialog.AddChild(_economyTabs);
        VBoxContainer Page(string title)
        {
            var scroll=new ScrollContainer {Name=title,FollowFocus=true,
                SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
            _economyTabs.AddChild(scroll);
            var body=new VBoxContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill};
            scroll.AddChild(body);
            return body;
        }
        var overview=Page("Overview");
        overview.AddThemeConstantOverride("separation",6);
        _economySummary=new Label {AutowrapMode=TextServer.AutowrapMode.WordSmart};
        _economySummary.AddThemeFontSizeOverride("font_size",18);
        overview.AddChild(_economySummary);
        _economyMetrics=new GridContainer {Columns=2,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        _economyMetrics.AddThemeConstantOverride("h_separation",16);
        _economyMetrics.AddThemeConstantOverride("v_separation",4);
        overview.AddChild(_economyMetrics);
        overview.AddChild(new Label {Text="Money values: up to six decimals, truncated toward zero; chart labels may be compact.",
            AutowrapMode=TextServer.AutowrapMode.WordSmart});
        overview.AddChild(new Label {Text="Treasury history (last 30 accepted turns) — money by turn"});
        _economyChart=new Control {CustomMinimumSize=new Vector2(0,230),MouseFilter=MouseFilterEnum.Ignore};
        overview.AddChild(_economyChart);
        _economyChart.Draw+=DrawEconomicHistory;
        _economyChart.Resized+=()=>_economyChart.QueueRedraw();
        _economyTable=Page("Commodity flows");
        _maintenanceTable=Page("Maintenance");
    }

    private void DrawEconomicHistory()
    {
        var size=_economyChart.Size;
        _economyChart.DrawRect(new Rect2(Vector2.Zero,size),GaGraphiteTokens.Recess);
        var rows=_report?.History.TakeLast(30).ToArray();
        var font=_economyChart.GetThemeDefaultFont();
        const int fontSize=13;
        var ink=GaGraphiteTokens.SecondaryText;
        void Text(Vector2 position,string value)=>_economyChart.DrawString(font,position,value,
            HorizontalAlignment.Left,-1,fontSize,ink);
        if(rows is null || rows.Length==0)
        {
            Text(new Vector2(12,24),"No accepted turns yet.");
            return;
        }
        var minimum=System.Numerics.BigInteger.Min(System.Numerics.BigInteger.Zero,rows.Min(r=>r.CashScaled));
        var maximum=System.Numerics.BigInteger.Max(System.Numerics.BigInteger.Zero,rows.Max(r=>r.CashScaled));
        if(maximum==minimum) maximum=minimum+GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*1_000_000;
        var range=maximum-minimum;
        var ticks=new[]{maximum,minimum+range/2,minimum}.Distinct().ToArray();
        var labels=ticks.Select(ChartMoneyReading).ToArray();
        float left=labels.Max(v=>font.GetStringSize(v,HorizontalAlignment.Left,-1,fontSize).X)+16;
        float right=size.X-16,top=16,bottom=size.Y-34;
        if(right-left<40 || bottom-top<30) return;
        float Y(System.Numerics.BigInteger cash)=>bottom-(bottom-top)*(float)((cash-minimum)*1000000/range)/1000000f;
        for(int i=0;i<ticks.Length;i++)
        {
            float y=Y(ticks[i]);
            _economyChart.DrawLine(new Vector2(left,y),new Vector2(right,y),GaGraphiteTokens.Border,1f);
            Text(new Vector2(6,y+4),labels[i]);
        }
        if(minimum.Sign<0 && maximum.Sign>0)
            _economyChart.DrawLine(new Vector2(left,Y(0)),new Vector2(right,Y(0)),ink,1f);
        var points=rows.Select((r,i)=>new Vector2(left+(right-left)*(rows.Length==1?0.5f:(float)i/(rows.Length-1)),
            Y(r.CashScaled))).ToArray();
        if(points.Length>1) _economyChart.DrawPolyline(points,new Color("#a9cadc"),2f,true);
        _economyChart.DrawCircle(points[^1],3f,new Color("#a9cadc"));
        var first=$"T{rows[0].Turn}";
        var last=$"T{rows[^1].Turn}";
        if(rows.Length==1) Text(new Vector2(points[0].X-font.GetStringSize(first,HorizontalAlignment.Left,-1,fontSize).X/2,bottom+20),first);
        else
        {
            Text(new Vector2(left,bottom+20),first);
            Text(new Vector2(right-font.GetStringSize(last,HorizontalAlignment.Left,-1,fontSize).X,bottom+20),last);
        }
    }

    // Report presentation only: retain every available micro digit and mark
    // sub-micro accounting remainders rather than displaying a false zero.
    private static string ReportMicro(System.Numerics.BigInteger micro)
    {
        var whole=System.Numerics.BigInteger.DivRem(System.Numerics.BigInteger.Abs(micro),1_000_000,out var fraction);
        var grouped=whole.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);
        return (micro.Sign<0?"-":"")+grouped+
            (fraction.IsZero?"":"."+fraction.ToString("D6",System.Globalization.CultureInfo.InvariantCulture).TrimEnd('0'));
    }

    private static string MoneyReading(System.Numerics.BigInteger scaled)
    {
        var micro=System.Numerics.BigInteger.DivRem(scaled,GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,out var remainder);
        if(micro.IsZero && !remainder.IsZero) return scaled.Sign<0?"-<0.000001":"<0.000001";
        return ReportMicro(micro);
    }

    private static string ChartMoneyReading(System.Numerics.BigInteger scaled)
    {
        var micro=System.Numerics.BigInteger.Abs(scaled)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var digits=micro.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(digits.Length<=12) return MoneyReading(scaled);
        return (scaled.Sign<0?"-":"")+digits[0]+"."+digits.Substring(1,2)+"e"+(digits.Length-7);
    }
    private static string ItemReading(CommodityId item)
        =>item==FoundationElectricityCommodity.Item?"Electricity":FoundationMineralCommodityCatalog.TryGetMineral(item,out var mineral)?mineral.ToString():
            item.Value==1U?"Wood":item.Value==2U?"Stone":
            GlobalArena.Foundation.Agriculture.CropCatalog.All.First(c=>(uint)c.Id+2U==item.Value).Id.ToString();

    private void OpenEconomy()
    {
        _report=_player.EconomicReport();
        var latest=_report.History.LastOrDefault();
        _economySummary.Text=latest is null?"No accepted economic turn yet. End Turn to publish the first results.":
            $"Turn {latest.Turn} | Population {latest.Population}"+
            (latest.CashScaled.Sign<=0?"\nNew spending unavailable: insufficient cash.":"");
        foreach(var child in _economyMetrics.GetChildren()) { _economyMetrics.RemoveChild(child); child.QueueFree(); }
        void Metric(string label,string value,string tooltip)
        {
            var panel=new PanelContainer {SizeFlagsHorizontal=SizeFlags.ExpandFill};
            panel.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudFlat(GaGraphiteTokens.Recess,GaGraphiteTokens.Border,3,6,1));
            _economyMetrics.AddChild(panel);
            var row=new HBoxContainer();
            row.AddThemeConstantOverride("separation",8);
            panel.AddChild(row);
            var name=new Label {Text=label,SizeFlagsHorizontal=SizeFlags.ExpandFill,
                AutowrapMode=TextServer.AutowrapMode.WordSmart};
            name.AddThemeColorOverride("font_color",GaGraphiteTokens.SecondaryText);
            row.AddChild(name);
            row.AddChild(new Label {Text=value,TooltipText=tooltip,HorizontalAlignment=HorizontalAlignment.Right});
        }
        void MoneyMetric(string label,System.Numerics.BigInteger scaled)
            =>Metric(label,MoneyReading(scaled),$"Exact accounting scale: {scaled}");
        void CapitalMetric(string label,System.Numerics.BigInteger micro)
            =>Metric(label,ReportMicro(micro),$"Exact money micro: {micro}");
        if(latest is not null)
        {
            MoneyMetric("Treasury",latest.CashScaled);
            MoneyMetric("Operating result (booked)",latest.OperatingResultScaled);
            MoneyMetric("Seller net",latest.SellerNetScaled);
            MoneyMetric("Maintenance debit",latest.MaintenanceDebitScaled);
            MoneyMetric("Tax",latest.RevenueTaxScaled);
            MoneyMetric("Tolls",latest.TollIncomeScaled);
            MoneyMetric("Infrastructure debits",latest.InfrastructureDebitScaled);
            MoneyMetric("Worker purchase debits",latest.GrowthDebitScaled);
            CapitalMetric("Surviving capital",latest.SurvivingCapitalMicro);
            CapitalMetric("Commissioned",latest.CommissionedCapitalMicro);
            CapitalMetric("Turn loss",latest.CapitalLossMicro);
            if(_player.ElectricalReading() is { } electricity)
            {
                Metric("Electrical available",ReportMicro(electricity.Available),"Opening commissioned capacity");
                Metric("Electrical generation",ReportMicro(electricity.Injected),"Actual energy injected");
                Metric("Own plant delivery",ReportMicro(electricity.DeliveredByOwnPlants),"Delivered from own generation");
                Metric("Own plant losses",ReportMicro(electricity.OwnPlantLoss),"Transmission losses on own sales");
                Metric("Electrical demand",ReportMicro(electricity.Demand),"Demand from actual producing duration");
                Metric("Electrical received",ReportMicro(electricity.Received),"Own received energy");
                Metric("Electrical unmet",ReportMicro(electricity.Unmet),"Own unmet electrical demand");
            }
            if(latest.ObservedMaintenanceBurdenScaled is { } burden && !latest.MaintenanceSettled)
                MoneyMetric("Observed maintenance (not booked)",burden);
        }
        foreach(var table in new[]{_economyTable,_maintenanceTable})
            foreach(var child in table.GetChildren()) { table.RemoveChild(child); child.QueueFree(); }
        GridContainer Table(VBoxContainer page,int columns)
        {
            var grid=new GridContainer {Columns=columns,SizeFlagsHorizontal=SizeFlags.ExpandFill};
            page.AddChild(grid);
            return grid;
        }
        void Row(GridContainer grid,params string[] columns)
        {
            bool header=grid.GetChildCount()==0;
            for(int i=0;i<columns.Length;i++)
            {
                var cell=new Label {Text=columns[i],CustomMinimumSize=new Vector2(i==0?115:92,0),
                    HorizontalAlignment=i==0?HorizontalAlignment.Left:HorizontalAlignment.Right,
                    SizeFlagsHorizontal=SizeFlags.ExpandFill,TooltipText=columns[i]};
                if(header) cell.AddThemeColorOverride("font_color",GaGraphiteTokens.SecondaryText);
                grid.AddChild(cell);
            }
        }
        void Note(VBoxContainer page,string text)=>page.AddChild(new Label {Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart});
        Note(_economyTable,"Latest close — own commodity flows in goods; seller net in money (up to six decimals, truncated toward zero).");
        if(latest is null) Note(_economyTable,"No accepted economic turn yet.");
        else
        {
            var flows=Table(_economyTable,7);
            Row(flows,"Item","Produced","Demand","Domestic","Exports","Imports","Seller net");
            foreach(var r in _report.Commodities)
                Row(flows,ItemReading(r.Item),ReportMicro(r.ProducedMicro),ReportMicro(r.DemandMicro),
                    ReportMicro(r.DomesticSoldMicro),ReportMicro(r.ExportedMicro),ReportMicro(r.ImportedMicro),MoneyReading(r.SellerNetScaled));
        }
        Note(_maintenanceTable,"Realized maintenance — own receipts and unmet need (goods). — means unavailable, not zero.");
        if(_report.Commodities.Any(r=>r.ReceivedMicro.HasValue))
        {
            var maintenance=Table(_maintenanceTable,5);
            Row(maintenance,"Item","Received","Consumed","Unmet","Excess");
            foreach(var r in _report.Commodities)
                Row(maintenance,ItemReading(r.Item),
                    r.ReceivedMicro.HasValue?ReportMicro(r.ReceivedMicro.Value):"—",
                    r.MaintainedMicro.HasValue?ReportMicro(r.MaintainedMicro.Value):"—",
                    r.UnmetMicro.HasValue?ReportMicro(r.UnmetMicro.Value):"—",
                    r.ExcessMicro.HasValue?ReportMicro(r.ExcessMicro.Value):"—");
        }
        else Note(_maintenanceTable,"No realized maintenance data in the latest accepted report.");
        _economyTabs.CurrentTab=0;
        _economyChart.QueueRedraw();
        // Prefer showing the entire normal report, including chart axis labels.
        // Keep the native OK footer and bounded scroll fallback for small screens.
        foreach(var page in _economyTabs.GetChildren().OfType<ScrollContainer>())
        {
            page.ScrollVertical=0;
            page.ScrollHorizontal=0;
        }
        _economyDialog.PopupCenteredClamped(new Vector2I(900,700),0.94f);
    }

    private bool HasEconomicMetric(string label)
        =>_economyMetrics.GetChildren().OfType<PanelContainer>()
            .Any(p=>p.GetChild(0) is HBoxContainer row &&
                row.GetChild(0) is Label name && name.Text==label);

    private void OpenOrders()
    {
        RefreshOrders();
        _ordersDialog.PopupCentered(new Vector2I(600,360));
    }

    private void RefreshOrders()
    {
        var growth=_player.Growth;
        var total=(System.Numerics.BigInteger)growth.PendingQuantity+_state.PendingMoves.Count+
            _state.PendingProduction.Count+_state.PendingProductiveFunding.Count+_state.PendingProductiveWork.Count+
            _state.PendingGroundFunding.Count+_state.PendingGroundWork.Count+_state.PendingElectricalFunding.Count+_state.PendingElectricalWork.Count+(_militaryDraft is null?0:1);
        _orders.Text=$"Orders ({total})";
        _orders.TooltipText=$"Purchases {growth.PendingQuantity} | Moves {_state.PendingMoves.Count} | Production {_state.PendingProduction.Count}\n"+
            $"Productive funding {_state.PendingProductiveFunding.Count} | Work {_state.PendingProductiveWork.Count}\n"+
            $"Edge funding {_state.PendingGroundFunding.Count} | Work {_state.PendingGroundWork.Count}"+
            (ElectricalPreview?$" | Electrical work {_state.PendingElectricalWork.Count}":"");
        _remove.Disabled=!growth.CanRemoveOne;
        _cancelPurchases.Disabled=!growth.CanRemoveOne;
        _cancelAllFunding.Disabled=_state.PendingProductiveFunding.Count==0;
        var moves=_state.PendingMoves.Count==0?"None":string.Join("\n",_state.PendingMoves.Select(m=>
            $"Worker {m.Worker.Value}: {m.Origin.FineStrategicCellId.Value} → {m.Target.FineStrategicCellId.Value}"));
        _ordersReadout.Text=$"Worker purchases: {growth.PendingQuantity}\n"+
            $"Quoted purchase cost: {FormatMicro(growth.PendingMoneyMicro)}\n"+
            $"Lifetime purchases (committed): {growth.LifetimePurchases}\n"+
            $"Movement orders: {_state.PendingMoves.Count}\n{moves}\n\n"+
            $"Production orders: {_state.PendingProduction.Count}\n"+
            string.Join("\n",_state.PendingProduction.Select(o=>$"Worker {o.Worker.Value}: {o.Occupation} | {ItemReading(o.Commodity)}"))+"\n"+
            $"Investment orders: {_state.PendingProductiveFunding.Count}\n"+
            string.Join("\n",_state.PendingProductiveFunding.Select(o=>$"{ProductiveName(o.Target)} @ {o.Target.Node.FineStrategicCellId.Value}: {FormatMicro(o.MoneyMicro)}"))+"\n"+
            $"Construction assignments: {_state.PendingProductiveWork.Count}\n"+
            string.Join("\n",_state.PendingProductiveWork.Select(o=>$"Worker {o.Worker.Value}: {ProductiveName(o.Target)} @ {o.Target.Node.FineStrategicCellId.Value}"))+"\n"+
            $"Edge funding: {_state.PendingGroundFunding.Count} | Edge work: {_state.PendingGroundWork.Count}\n"+
            string.Join("\n",_state.PendingGroundFunding.Select(o=>$"{EdgeOrderName(o.Edge,o.RiverBank)}: {FormatMicro(o.MoneyMicro)}"))+"\n"+
            string.Join("\n",_state.PendingGroundWork.Select(o=>$"Worker {o.Worker.Value}: {EdgeOrderName(o.Edge,o.RiverBank)}"))+"\n"+
            (ElectricalPreview?$"Electrical funding: {_state.PendingElectricalFunding.Count} | Electrical work: {_state.PendingElectricalWork.Count}\n"+
                string.Join("\n",_state.PendingElectricalWork.Select(w=>$"Worker {w.Worker.Value}: electrical construction"))+"\n":"")+
            (MilitaryPreview?"Military draft: "+(_militaryDraft?.Description??"None")+"\n":"")+
            "All orders remain drafts until End Turn.\n"+
            "Cancel a movement using the selected worker's cancel action.";
    }

    private static string EdgeOrderName(PhysicalTacticalEdgeId edge,StrategicCellId? bank)=>
        bank is { } b?$"River port | edge {edge.FineStrategicEdgeId.Value} | bank {b.Value}":
            $"Ground/coastal | edge {edge.FineStrategicEdgeId.Value}";

    private void CancelSelectedMove()
    {
        _player.CancelMove(_selected);
        _moveArmed=false;
    }

    private void TogglePanels()
    {
        _column.Visible=!_column.Visible;
        _hoverTile=null;
        _dragging=false;
        RequestMapRedraw();
    }

    private void RequestDragRedraw()=>_canvas.QueueRedraw();

    private void RequestMapRedraw()
    {
        if(!ReliefActive)_playerRelief?.Suspend();
        _canvas?.QueueRedraw();
    }

    // Presentation units only. Accept either decimal separator, never
    // grouping, exponent notation, rounding or fractional micro-units.
    private static bool TryReadFundingMoney(string text,out ulong amount)
    {
        amount=0UL;
        var parts=text.Trim().Replace(',','.').Split('.');
        if(parts.Length>2 || parts[0].Length==0 ||
            parts.Any(p=>p.Length==0 || p.Any(c=>c<'0' || c>'9')) ||
            (parts.Length==2 && parts[1].Length>6))
            return false;
        if(!ulong.TryParse(parts[0],out ulong whole))return false;
        ulong fraction=parts.Length==2?ulong.Parse(parts[1].PadRight(6,'0')):0UL;
        if(whole>(ulong.MaxValue-fraction)/1_000_000UL)return false;
        amount=whole*1_000_000UL+fraction;
        return amount>0UL;
    }

    private static string FormatMicro(System.Numerics.BigInteger micro)
    {
        var whole=System.Numerics.BigInteger.DivRem(System.Numerics.BigInteger.Abs(micro),1_000_000,out var fraction);
        return (micro.Sign<0?"-":"")+(fraction.IsZero?whole.ToString():whole+"."+fraction.ToString("D6").TrimEnd('0'));
    }

    // Operational preview is based on accepted draft intentions, not a
    // speculative economic close. The committed worker row remains intact.
    private static string CommittedWorkerActivity(SuefPlayerWorker worker)
        =>worker.Activity==PhysicalWorkerActivity.Producing?ItemReading(worker.Commodity):
            worker.Activity==PhysicalWorkerActivity.Other?"Idle":worker.Activity.ToString();

    private string PlannedWorkerActivity(SuefPlayerWorker worker)
    {
        var id=worker.Worker;
        foreach(var move in _state.PendingMoves)
            if(move.Worker==id) return $"Move → {move.Target.FineStrategicCellId.Value} (pending)";
        if(worker.TravelDestination is { } destination)
            return $"Moving → {destination.FineStrategicCellId.Value}";
        var production=_state.PendingProduction.FirstOrDefault(o=>o.Worker==id);
        if(production is not null) return $"{ItemReading(production.Commodity)} (pending)";
        var productive=_state.PendingProductiveWork.FirstOrDefault(o=>o.Worker==id);
        if(productive is not null) return $"Build: {ProductiveName(productive.Target)} (pending)";
        var ground=_state.PendingGroundWork.FirstOrDefault(o=>o.Worker==id);
        if(ground is not null) return $"Build: edge {ground.Edge.FineStrategicEdgeId.Value} (pending)";
        if(_state.PendingElectricalWork.Any(o=>o.Worker==id))return "Build: electrical (pending)";
        return CommittedWorkerActivity(worker);
    }

    private void RefreshSelection()
    {
        if(RecomposedCivilianPreview){RefreshRecomposedSelection();return;}
        var worker=_actorSelected?_state.Workers.FirstOrDefault(w=>w.Worker==_selected):null;
        _column.Unit.Present(worker is null?null:_unitCard);
        _unitDetails.Disabled=worker is null;
        _investment.Disabled=worker is null;
        var pendingProduction=worker is null?null:_state.PendingProduction.FirstOrDefault(o=>o.Worker==worker.Worker);
        _productionChoices=worker is null?Array.Empty<SuefPlayerProductionChoice>():_player.ProductionChoices(worker.Worker);
        var menu=_productionMenu.GetPopup();
        menu.Clear();
        menu.AddItem("Cancel production change",0);
        menu.SetItemDisabled(0,pendingProduction is null);
        for(int i=0;i<_productionChoices.Count;i++)
        {
            var option=_productionChoices[i];
            menu.AddItem(option.Name+(pendingProduction?.Commodity==option.Commodity?" (pending)":""),i+1);
        }
        _productionMenu.Disabled=worker is null || (_productionChoices.Count==0 && pendingProduction is null);
        _productionMenu.Text=pendingProduction is null?"Production":"Production *";
        _unitPortrait.Texture=worker is null?null:GaEntityArt.WorkerFor(_state.Owner.Value);
        _unitReadout.Text=worker is null?"":PlannedWorkerActivity(worker);
        _unitReadout.TooltipText=worker is null?"":$"Next planned activity: {_unitReadout.Text}\n"+
            $"Committed activity: {CommittedWorkerActivity(worker)} | {worker.Occupation} | Tile {worker.Tile.FineStrategicCellId.Value}";
        _move.Disabled=_atlas || worker is null || worker.TravelDestination.HasValue || pendingProduction is not null ||
            _state.PendingProductiveWork.Any(o=>o.Worker==_selected) || _state.PendingGroundWork.Any(o=>o.Worker==_selected) ||
            _state.PendingElectricalWork.Any(o=>o.Worker==_selected);
        _move.TooltipText=(_moveArmed?"Move armed: right-click a known adjacent tile":"Move (G)")+
            (_candidateGame?.Recipe.Version is SuefCandidateSaveFile.TerritorialArrivalRecipeVersion or SuefCandidateSaveFile.ElectricalRecipeVersion or SuefCandidateSaveFile.VolcanicRecipeVersion or SuefCandidateSaveFile.NaturalGenerationRecipeVersion
                ?" — destination occupation selected automatically on arrival.":"");
        _cancelMove.Disabled=worker is null || !_state.PendingMoves.Any(m=>m.Worker==_selected);
        var tile=_selectedTile.HasValue?_state.Tiles.FirstOrDefault(t=>t.Tile==_selectedTile.Value):null;
        _column.Context.Present(tile is null?null:_contextCard);
        _terrainDetails.Disabled=tile is null;
        _terrainPortrait.Texture=tile is null?null:GaSuefTerrainArt.Read(tile.Terrain);
        _terrainPortrait.TooltipText=tile is null?"":tile.Terrain.ToString();
        _terrainReadout.Text=tile is null?"":$"{tile.Terrain} | Tile {tile.Tile.FineStrategicCellId.Value}\n"+
            (tile.UnitVisible?"Unit visibility":tile.CommercialVisible?"Commercial visibility":"Previously explored");
        RefreshReviewReadout();
        if(MilitaryPreview)RefreshMilitaryButton();
    }

    // Inspect only the last owner-scoped projection. No commands, full-world
    // lookup, hidden neighbors or reconstructed economic values.
    private static string MineralReadout(SuefPlayerTile tile)
        =>tile.LocalMinerals is null?"Local mineral assessment: unavailable":
            tile.LocalMinerals.Count==0?"Local mineral assessment: no supported occurrence":
            "Local mineral assessment:\n"+string.Join("\n",tile.LocalMinerals.Select(m=>
                $"{m.Mineral}: {(m.ExtractionViable?"extraction viable":"no viable output at current capital")}"));

    private void OpenInspector(bool unit)
    {
        if(unit)
        {
            var worker=_actorSelected?_state.Workers.FirstOrDefault(w=>w.Worker==_selected):null;
            if(worker is null) return;
            var pending=_state.PendingMoves.Where(m=>m.Worker==worker.Worker).ToArray();
            _inspector.Title="Worker details";
            _inspector.DialogText=$"Worker: {worker.Worker.Value}\nActivity: {worker.Activity}\nOccupation: {worker.Occupation}\nCurrent tile: {worker.Tile.FineStrategicCellId.Value}\n"+
                $"Travel destination: {(worker.TravelDestination.HasValue?worker.TravelDestination.Value.FineStrategicCellId.Value.ToString():"None")}\n"+
                $"Pending movement: {(pending.Length==0?"None":string.Join(", ",pending.Select(m=>m.Target.FineStrategicCellId.Value)))}\n"+
                $"Next planned activity: {PlannedWorkerActivity(worker)}";
        }
        else
        {
            var tile=_selectedTile.HasValue?_map.Tiles.FirstOrDefault(t=>t.State.Tile==_selectedTile.Value):null;
            if(tile is null) return;
            var state=tile.State;
            var boundary=tile.Boundary.ToHashSet();
            int neighbors=_map.Tiles.Count(t=>t.State.Tile!=state.Tile && t.Boundary.Count(boundary.Contains)==2);
            int rivers=_map.Rivers.Count(r=>boundary.Contains(r.From)&&boundary.Contains(r.To));
            int workers=_state.Workers.Count(w=>w.Tile==state.Tile);
            _inspector.Title="Terrain details";
            _inspector.DialogText=$"Tile: {state.Tile.FineStrategicCellId.Value}\nTerrain: {state.Terrain}\n"+
                (tile.LandCover is { } cover?$"Agricultural landscape: {cover.VisualBand}\nMoisture-based yield reference: {cover.AgriculturalReferenceMicro/10_000.0:F1}% (not crop-specific output)\n":"")+
                $"Unit visibility: {(state.UnitVisible?"Yes":"No")}\nCommercial visibility: {(state.CommercialVisible?"Yes":"No")}\n"+
                $"Known adjacent tiles: {neighbors}\nDisclosed river edges: {rivers}\nOwn workers present: {workers}\n"+
                MineralReadout(state)+"\n"+
                "Own infrastructure (Draft / Funded / Active):\n"+
                string.Join("\n",_map.ProductiveAssets.Where(a=>a.Target.Node==state.Tile)
                    .Select(a=>$"{ProductiveName(a.Target)}: {a.Phase}"))+"\n"+
                string.Join("\n",_map.EdgeAssets.Where(a=>a.PortLand.HasValue?a.PortLand==state.Tile:a.A==state.Tile||a.B==state.Tile)
                    .Select(a=>$"{(a.RiverBank.HasValue?"River port":a.PortLand.HasValue?"Maritime port":"Ground")} {a.Edge.FineStrategicEdgeId.Value}: {a.Phase}"))+"\n"+
                "Counts reflect the disclosed player map, not the full world.";
        }
        _inspector.PopupCentered(new Vector2I(420,260));
    }

    // Camera geometry retained solely for explicit smoke/audit assertions.
    // No normal frame requests or draws this perimeter.
    private const int FootprintSamplesPerSide=8;
    private static IEnumerable<Vector2> FootprintViewportSamples(Vector2 size)
    {
        var corners=new[]{Vector2.Zero,new Vector2(size.X,0),size,new Vector2(0,size.Y)};
        for(int edge=0;edge<4;edge++)
            for(int i=0;i<FootprintSamplesPerSide;i++)
                yield return corners[edge].Lerp(corners[(edge+1)%4],(float)i/FootprintSamplesPerSide);
    }
    private static Vector3 FootprintSpherePoint(Vector3 normal,Vector3 up,Vector2 offset)
    {
        // Inverse of the existing orthographic globe projection. At an
        // extreme viewport aspect, clamp samples to the front hemisphere.
        if(offset.LengthSquared()>1f)offset=offset.Normalized();
        var right=up.Cross(normal).Normalized();
        return (normal*Mathf.Sqrt(Mathf.Max(0f,1f-offset.LengthSquared()))+
            right*offset.X-up*offset.Y).Normalized();
    }
    private Vector3[] ReadPlanetFootprint()
    {
        // M already displays the strategic hemisphere, not a tactical
        // camera window. Keep its existing center marker instead.
        if(_atlas)return Array.Empty<Vector3>();
        if(ReliefActive)
        {
            ReliefPresentation(); // same cached frame as the main draw
            return _playerRelief!.PlanetGroundFootprint();
        }
        var size=_canvas.Size;
        var center=_navigation.Center(NorthAxis);var north=ViewNorth(_navigation);
        return FootprintViewportSamples(size).Select(p=>
            FootprintSpherePoint(center,north,(p-size*.5f)/ProjectionScale())).ToArray();
    }
    private Vector2[] ProjectPlanetFootprint(Vector3[] perimeter,Vector2 origin,float scale)
    {
        var center=_navigation.Center(NorthAxis);var north=ViewNorth(_navigation);
        var right=north.Cross(center).Normalized();
        var segments=new List<Vector2>(perimeter.Length*2);
        for(int i=0;i<perimeter.Length;i++)
        {
            var a=perimeter[i];var b=perimeter[(i+1)%perimeter.Length];
            // Clip crossing segments to the visible globe hemisphere.
            float da=a.Dot(center),db=b.Dot(center);
            if(da<0f&&db<0f)continue;
            if(da<0f||db<0f)
            {
                var cut=a.Lerp(b,da/(da-db)).Normalized();
                if(da<0f)a=cut;else b=cut;
            }
            Vector2 Point(Vector3 p)=>origin+new Vector2(p.Dot(right),-p.Dot(north))*scale;
            segments.Add(Point(a));segments.Add(Point(b));
        }
        return segments.ToArray();
    }

    private bool CalibrationCandidate => ApplicationCandidate ||
        System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_CANDIDATE")=="1";

    private SuefPlayerSession CreatePlayer(bool smoke)
    {
        bool candidate=CalibrationCandidate;
        if(smoke && candidate)
            throw new InvalidOperationException("Calibration candidate is incompatible with the tiny-price GUI fixture.");
        bool minerals=!smoke && (candidate || System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_MINERALS")=="1");
        bool sustainability=!smoke && (candidate || System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_SUSTAINABILITY")=="1");
        if(sustainability && !minerals)
            throw new InvalidOperationException("Experimental sustainability requires GA_SUEF_LAB_MINERALS=1.");
        bool cropSensitivity=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_CROP_SURPLUS")=="1";
        if(cropSensitivity && (!sustainability ||
            System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_BASELINE")!="1" ||
            System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_NUTRITION_SMOKE")!="1"))
            throw new InvalidOperationException("Crop sensitivity is restricted to the integrated calibration diagnostic.");
        // D1 first-close production 1.043192 at reference 1.25 vs
        // demand 1.25. A 25% reference increase crosses the observed
        // threshold in this seed. Explicit playable candidate, never the
        // default; historical D2 diagnostic remains separately selectable.
        if(candidate) GD.Print("GA_SUEF_RECD10_CONFIG seed=20261013 crop_reference_micro=1562500 minerals=true sustainability=true experimental=true");
        if(cropSensitivity) GD.Print("GA_SUEF_RECD2_CONFIG seed=20261013 crop_reference_micro=1562500 previous_reference_micro=1250000 food_demand_micro=1250000 diagnostic_only=true");
        var profile=new SuefExperimentalStartProfile(smoke,minerals,sustainability,candidate || cropSensitivity);
        return SuefExperimentalStartup.Laboratory(profile).Start().Player;
    }

    private void Execute(Action action)
    {
        if(_geographyReview && action!= (Action)ToggleMap && action!=(Action)TogglePanels)
        { _status.Text="GEOGRAPHY REVIEW — F8 returns to gameplay.";return; }
        if(_geographyReview){action();RefreshReviewReadout();return;}
        // Profile the accepted E callback, including refresh outside submit_ms.
        using var profile=FoundationTurnProfiler.Begin(RecomposedCivilianPreview&&_provincialCivilian&&action==(Action)AdvanceRecomposed);
        long before=profile is null?0:GC.GetAllocatedBytesForCurrentThread();
        long start=profile is null?0:System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            using(FoundationTurnProfiler.Measure("viewer.action"))action();
            using(FoundationTurnProfiler.Measure("viewer.refresh"))Refresh();
            _status.Text=_moveArmed?"Move armed: right-click an adjacent known land tile.":"Accepted input. End turn to publish pending orders.";
            if(profile is not null)LogProvinceProfile(profile,"turn",_state.Turn,start,before);
        }
        catch(Exception e)
        {
            _status.Text=e.Message;
            // Legacy civilian smoke deliberately issues invalid clicks and
            // duplicate drafts, then verifies that nothing was changed.
            // Keep its historical rejection contract; expose unexpected
            // callbacks in the new positive-only worker-context smoke.
            if(_smoke || _nutritionSmoke || _territorialSmoke || _electricalSmoke ||
                (_recomposedSmoke&&_workerContextEnabled))
                GD.PushError("GA_SUEF_LAB_FAIL "+e);
        }
    }

    private void Refresh()
    {
        if(RecomposedCivilianPreview){RefreshRecomposed();return;}
        // Follow a worker only while the camera was centered on that worker.
        // Manual navigation persists across accepted turns and mode changes.
        bool follow=!_navigationReady;
        if(_navigationReady && _map is not null && _state is not null)
        {
            var prior=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
            var tile=prior is null?null:_map.Tiles.FirstOrDefault(t=>t.State.Tile==prior.Tile);
            follow=tile is not null && _navigation.Center(NorthAxis).DistanceSquaredTo(V(tile.Center))<1e-10f;
        }
        _state=_player.Snapshot(); _map=_player.Map(RiverCutoff);_reviewMap=null;_reviewProjectionIndex=null;
        if(!_state.Workers.Any(w=>w.Worker==_selected))
        { _selected=_state.Workers[0].Worker; _actorSelected=false; follow=true; }
        if(follow) FocusSelected();
        if(_selectedTile.HasValue && !_map.Tiles.Any(t=>t.State.Tile==_selectedTile.Value)) _selectedTile=null;
        _workers.Clear();
        for(int i=0;i<_state.Workers.Count;i++)
        {
            var w=_state.Workers[i];
            _workers.AddItem(w.DisplayName??$"Worker {w.Worker.Value}");
            if(w.Worker==_selected) _workers.Select(i);
        }
        var growth=_player.Growth;
        var price=growth.NextPrice.ExactMoneyMicro?.ToString() ??
            $"{growth.NextPrice.InitialMoneyMicro} x 2^{growth.NextPrice.Exponent}";
        _treasury.Text=FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        _treasury.TooltipText=$"Exact accounting scale: {_state.CashScaled}";
        _population.Text=_state.Workers.Count.ToString();
        _turn.Text=_state.Turn.ToString();
        _purchasePrice.Text=growth.NextPrice.ExactMoneyMicro is { } exact?FormatMicro(exact):price;
        _purchasePrice.TooltipText=$"Pending {growth.PendingQuantity} | Next price {price} money micro";
        _buy.Disabled=!growth.CanAddOne;
        RefreshOrders();
        _mapMode.Text=_atlas?"Tactical (M)":"Map (M)";
        RefreshSelection();
        RequestMapRedraw();
    }

    private static Vector3 V(SphericalPoint3 p)=>new((float)p.X,(float)p.Y,(float)p.Z);
    private void FocusSelected()
    {
        var worker=_state.Workers.Single(w=>w.Worker==_selected);
        var tile=_map.Tiles.Single(t=>t.State.Tile==worker.Tile);
        _navigation.SetCenter(V(tile.Center),NorthAxis);
        if(RecomposedCivilianPreview)SetCivilianFocusDatum(tile);
        _navigationReady=true;
    }

    private void ToggleMap()
    {
        _preparedOrderPanel?.Hide();
        CancelConstructionPlacement();
        CancelPrimaryProspecting();
        _atlas=!_atlas;
        RefreshTerrainInformationContext();
        if(RecomposedCivilianPreview&&!_atlas&&!_civilianEnteredTactical)
        {
            _civilianEnteredTactical=true;
            FocusSelected();
        } _moveArmed=false; _militaryMoveArmed=false; _dragging=false; _hoverTile=null;
        _strategicHover=null;
        RefreshStrategicControls();
        RefreshAtlasMapAction();
        // No reanchor or change of selected worker; both modes use the
        // exact same geographical center and meridian.
        RequestMapRedraw();
    }

    private void ArmMove()
    {
        if(_geographyReview || _atlas || !_actorSelected || _state.PendingElectricalWork.Any(o=>o.Worker==_selected) || _state.PendingGroundWork.Any(o=>o.Worker==_selected) || _state.PendingProductiveWork.Any(o=>o.Worker==_selected) || _state.PendingProduction.Any(o=>o.Worker==_selected) || _state.Workers.Single(w=>w.Worker==_selected).TravelDestination.HasValue) return;
        _moveArmed=!_moveArmed;
    }

    // Same canonical sphere in both modes. Only the scale/region overlay
    // changes. No legacy generated geography or region-based tile copies.
    private sealed record ViewTile(SuefMapTile Tile,Vector2 Center,Vector2[] Polygon);
    private sealed record LocalView(IReadOnlyList<ViewTile> Tiles,
        Dictionary<StrategicVertexId,Vector2> Vertices,IReadOnlyList<Vector2[]> Regions,
        Vector2 Origin,float Scale);
    // Share the immutable flat projection between draw, relief and hit tests.
    private SuefPlayerMap? _projectedMap;
    private LocalView? _projectedView;
    private (Vector2 Size,Vector3 Center,Vector3 North,float Scale,bool Atlas) _projectionKey;

    private float ProjectionScale()
    {
        var size=_canvas.Size;
        var extent=Math.Max(20f,Math.Min(size.X,size.Y));
        return _atlas?extent*0.45f*_atlasZoom:extent*_map.Physical.M*0.15f*_tacticalZoom;
    }

    private LocalView Project()
    {
        using var perf=_perf.Measure(PerfPhase.Projection);
        if(IndependentStrategic)
            throw new InvalidOperationException("Independent strategic mode must not project fine tiles.");
        var source=DisplayMap;
        var key=(_canvas.Size,_navigation.Center(NorthAxis),ViewNorth(_navigation),ProjectionScale(),_atlas);
        if(ReferenceEquals(source,_projectedMap)&&key==_projectionKey&&_projectedView is not null)return _projectedView;
        using var build=_perf.Measure(PerfPhase.ProjectionBuild);
        _projectedView=ProjectAt(key.Item1*0.5f,key.Item4,_atlas,source:source,tacticalSize:key.Item1);
        _projectedMap=source;_projectionKey=key;
        return _projectedView;
    }

    private LocalView ProjectAt(Vector2 origin,float scale,bool atlas,CanonicalNorthUpNavigation? navigation=null,
        IReadOnlySet<PhysicalTacticalTileId>? subset=null,SuefPlayerMap? source=null,Vector2? tacticalSize=null,bool includeRegions=true)
    {
        source??=_map;
        var projection=navigation??_navigation;
        var normal=projection.Center(NorthAxis);
        var up=ViewNorth(projection);
        var right=up.Cross(normal).Normalized();
        Vector2 Point(SphericalPoint3 p)
        { var v=V(p); return origin+new Vector2(v.Dot(right),-v.Dot(up))*scale; }
        bool Front(SphericalPoint3 p)=>V(p).Dot(normal)>0f;
        // Keep all ordinary and strategic projections unchanged. Only the
        // explicit full-geography tactical view uses the bounded index.
        var index=source.GeographyReview&&!atlas&&subset is null&&tacticalSize.HasValue?ReviewIndex(source):null;
        var candidates=index is null?source.Tiles.Where(t=>subset is null||subset.Contains(t.State.Tile)).ToArray():
            index.Candidates(normal,tacticalSize!.Value,scale,_civilianFocusRaw).ToArray();
        var needed=subset is null&&index is null?null:candidates.SelectMany(t=>t.Boundary).ToHashSet();
        var vertexRows=index is null?source.PhysicalVertices.AsEnumerable():needed!.Select(id=>index.Vertices[id]);
        var vertices=vertexRows.Where(v=>(needed is null||needed.Contains(v.Id))&&Front(v.Position)).ToDictionary(v=>v.Id,v=>Point(v.Position));
        var tiles=candidates.Where(t=>Front(t.Center)&&t.Boundary.All(vertices.ContainsKey))
            .Select(t=>new ViewTile(t,Point(t.Center),t.Boundary.Select(id=>vertices[id]).ToArray())).ToArray();
        var regions=Array.Empty<Vector2[]>();
        if(atlas&&includeRegions)
        {
            var regionalVertices=source.RegionalVertices.Where(v=>Front(v.Position)).ToDictionary(v=>v.Id,v=>Point(v.Position));
            regions=source.Regions.Where(r=>Front(r.Center)&&r.Boundary.All(regionalVertices.ContainsKey))
                .Select(r=>r.Boundary.Select(id=>regionalVertices[id]).ToArray()).ToArray();
        }
        return new(tiles,vertices,regions,origin,scale);
    }

    private bool RecenterAt(Vector2 position)
    {
        if(IndependentStrategic)return RecenterStrategic(position);
        var view=Project();
        if(ReliefActive)
        {
            var hit=Hit(position);
            if(hit is null)return false;
            _navigation.SetCenter(V(hit.Tile.Center),NorthAxis);
            if(RecomposedCivilianPreview)SetCivilianFocusDatum(hit.Tile);
            return true;
        }
        var p=(position-view.Origin)/view.Scale;
        if(p.LengthSquared()>=1f) return false;
        var normal=_navigation.Center(NorthAxis);
        var up=ViewNorth(_navigation);
        var right=up.Cross(normal).Normalized();
        _navigation.SetCenter((normal*Mathf.Sqrt(1f-p.LengthSquared())+right*p.X-up*p.Y).Normalized(),NorthAxis);
        return true;
    }

    private static Color Terrain(SuefTerrainKind kind)=>new(kind switch
    {
        SuefTerrainKind.AridPlain=>"#d5b476", SuefTerrainKind.GrasslandPlain=>"#b6cf83",
        SuefTerrainKind.ForestPlain=>"#4a9563", SuefTerrainKind.FrozenPlain=>"#e0e9dd",
        SuefTerrainKind.AridHill=>"#b78a48", SuefTerrainKind.GrasslandHill=>"#8c9e5a",
        SuefTerrainKind.ForestHill=>"#286042", SuefTerrainKind.FrozenHill=>"#bfcac8",
        SuefTerrainKind.AridHighland=>"#9d714e", SuefTerrainKind.VegetatedHighland=>"#6e7950",
        SuefTerrainKind.FrozenHighland=>"#9fadb5", SuefTerrainKind.RockyMountain=>"#71696a",
        SuefTerrainKind.FrozenMountain=>"#f4f4fa", SuefTerrainKind.Wetland=>"#638d82",
        SuefTerrainKind.OpenWater=>"#487ca7", SuefTerrainKind.FrozenWater=>"#badfeb",
        _=>"#899199"
    });

    private static Color TileColor(SuefPlayerTile tile)
        =>!tile.UnitVisible && !tile.CommercialVisible?Terrain(tile.Terrain).Darkened(0.45f):Terrain(tile.Terrain);

    // Presentation-only geometry from the player's disclosed polygons.
    // A shared boundary has exactly two vertices; never guess an edge from
    // screen distance, change camera focus, or reveal unknown geography.
    private bool TryGroundBoundary(LocalView view,SuefPlayerGroundChoice choice,
        out Vector2 from,out Vector2 to)
    {
        from=to=Vector2.Zero;
        var actor=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        if(actor is null) return false;
        var a=view.Tiles.FirstOrDefault(t=>t.Tile.State.Tile==actor.Tile);
        var b=view.Tiles.FirstOrDefault(t=>t.Tile.State.Tile==choice.Neighbor);
        if(a is null || b is null) return false;
        var common=a.Tile.Boundary.Intersect(b.Tile.Boundary).ToArray();
        if(common.Length!=2 || !view.Vertices.TryGetValue(common[0],out from) ||
            !view.Vertices.TryGetValue(common[1],out to)) return false;
        return true;
    }

    private LocalView? GroundPreviewView()
    {
        var actor=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        if(actor is null || !_actorSelected) return null;
        var origin=_map.Tiles.FirstOrDefault(t=>t.State.Tile==actor.Tile);
        if(origin is null) return null;
        var subset=_groundChoices.Select(c=>c.Neighbor).Append(actor.Tile).ToHashSet();
        var navigation=new CanonicalNorthUpNavigation();
        navigation.SetCenter(V(origin.Center),NorthAxis);
        return ProjectAt(Vector2.Zero,1f,false,navigation,subset);
    }

    private void DrawGroundPreview()
    {
        var size=_groundPreview.Size;
        _groundPreview.DrawRect(new Rect2(Vector2.Zero,size),GaGraphiteTokens.Recess);
        if(_map is null || _state is null || GroundPreviewView() is not { } view || view.Tiles.Count==0) return;
        var points=view.Tiles.SelectMany(t=>t.Polygon).ToArray();
        var min=new Vector2(points.Min(p=>p.X),points.Min(p=>p.Y));
        var max=new Vector2(points.Max(p=>p.X),points.Max(p=>p.Y));
        var span=max-min;
        if(span.X<=0 || span.Y<=0 || size.X<=24 || size.Y<=24) return;
        float scale=Math.Min((size.X-24)/span.X,(size.Y-24)/span.Y);
        Vector2 Fit(Vector2 p)=>size*0.5f+(p-(min+max)*0.5f)*scale;
        var choice=SelectedGroundChoice();
        var gold=new Color("#f4d58a");
        foreach(var tile in view.Tiles)
        {
            var poly=tile.Polygon.Select(Fit).ToArray();
            _groundPreview.DrawColoredPolygon(poly,TileColor(tile.Tile.State));
            _groundPreview.DrawPolyline(poly.Append(poly[0]).ToArray(),
                tile.Tile.State.Tile==choice?.Neighbor?gold:new Color("#243743"),2f,true);
        }
        foreach(var river in _map.Rivers)
            if(view.Vertices.TryGetValue(river.From,out var a)&&view.Vertices.TryGetValue(river.To,out var b))
                _groundPreview.DrawLine(Fit(a),Fit(b),new Color("#53c5ef"),1.5f,true);
        if(choice is not null && TryGroundBoundary(view,choice,out var from,out var to))
        {
            _groundPreview.DrawLine(Fit(from),Fit(to),new Color("#26323a"),7f,true);
            _groundPreview.DrawLine(Fit(from),Fit(to),gold,4f,true);
            if(choice.RiverBank.HasValue || choice.IsCoastal)
            {
                var actor=_state.Workers.Single(w=>w.Worker==_selected);
                var bank=view.Tiles.Single(t=>t.Tile.State.Tile==actor.Tile);
                _groundPreview.DrawCircle(Fit(((from+to)*0.5f).Lerp(bank.Center,0.32f)),4f,gold);
            }
        }
        foreach(var tile in view.Tiles.Where(t=>_state.Workers.Any(w=>w.Tile==t.Tile.State.Tile)))
        {
            _groundPreview.DrawCircle(Fit(tile.Center),5f,GaCivilizationVisualIdentity.ColorFor(_state.Owner.Value));
            if(_state.Workers.Any(w=>w.Worker==_selected && w.Tile==tile.Tile.State.Tile))
                _groundPreview.DrawArc(Fit(tile.Center),8f,0,Mathf.Tau,24,Colors.White,1.5f,true);
        }
    }

    // Visual-only underlay; never changes hit testing or disclosure.
    private bool AtlasUnknownCanvasActive=>_workerContextEnabled&&!_atlas&&!_geographyReview;
    private void DrawMap()
    {
        using var perf=_perf.Measure(PerfPhase.MapDraw);
        _terrainMarkerDraws=0;_terrainTintDraws=0;
        // The physical strategic TextureRect draws behind the canvas.
        // The tactical player atlas receives a neutral underlay, while
        // diagnostic and other profiles retain their original background.
        if(_map is null||_state is null||_state.Workers.Count==0)
        {
            HideStrategicPhysical();
            _canvas.DrawRect(new Rect2(Vector2.Zero,_canvas.Size),GaGraphiteTokens.Base);
            return;
        }
        if(!IndependentStrategic||_strategicTheme!=0)
        {
            HideStrategicPhysical();
            var bounds=new Rect2(Vector2.Zero,_canvas.Size);
            if(AtlasUnknownCanvasActive)
                _canvas.DrawTextureRect(GaAtlasMaterial.UnknownCanvas(),bounds,false);
            else _canvas.DrawRect(bounds,GaGraphiteTokens.Base);
        }
        if(IndependentStrategic){if(_workerContextEnabled)_workerContextDialog.Hide();DrawStrategicMap();return;}
        var view=ReliefActive?ReliefPresentation():Project();
        if(_workerContextEnabled&&_workerContextDialog.Visible)
        {
            var worker=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
            var tile=worker is null?null:view.Tiles.FirstOrDefault(t=>t.Tile.State.Tile==worker.Tile);
            PositionWorkerContext(tile?.Center);
        }
        using var submit=_perf.Measure(PerfPhase.MapSubmit);
        if(ReliefActive && _playerRelief is { } relief)
            _canvas.DrawTextureRect(relief.Texture,new Rect2(Vector2.Zero,_canvas.Size),false);
        if(_atlas) _canvas.DrawCircle(view.Origin,view.Scale,GaGraphiteTokens.Recess);
        var batch=_geographyReview&&!ReliefActive?Batch(view,_canvas.Size,!_atlas):null;
        if(batch is not null){batch.DrawFill(_canvas);batch.DrawEdges(_canvas);}
        foreach(var tile in batch is null?view.Tiles:batch.VisibleTiles)
        {
            if(batch is null&&!ReliefActive)_canvas.DrawColoredPolygon(tile.Polygon,DisplayTileColor(tile.Tile));
            if(!_atlas)
            {
                if(!ReliefActive)DrawTerrainGlyphs(tile);
                DrawMineralOccurrence(tile);
            }
            DrawLakeExpansion(tile);
            DrawTerrainLens(tile);
            bool selected=tile.Tile.State.Tile==_selectedTile,hover=tile.Tile.State.Tile==_hoverTile;
            bool placement=ConstructionPlacementActive&&!_atlas&&_placementTargets.ContainsKey(tile.Tile.State.Tile);
            if((batch is null&&!_atlas&&!ReliefActive)||selected||hover||placement)
            {
                var outline=tile.Polygon.Append(tile.Polygon[0]).ToArray();
                if(batch is null&&!_atlas&&!ReliefActive)_canvas.DrawPolyline(outline,new Color("#243743"),1.5f,true);
                if(selected)_canvas.DrawPolyline(outline,GaGraphiteTokens.Attention,2f,true);
                if(hover)_canvas.DrawPolyline(outline,Colors.White,2f,true);
                if(placement)_canvas.DrawPolyline(outline,new Color("#73ed99"),3f,true);
            }
        }
        var rivers=_geographyReview&&!_atlas?ReviewIndex(DisplayMap).RiversFor(view.Vertices):DisplayMap.Rivers;
        bool bankRivers=ReliefActive&&(DisplayMap.FaultReview is not null||DisplayMap.Tiles.Any(t=>t.ReliefBanks.Count!=0));
        if(_geographyReview||bankRivers)
        {
            var segments=bankRivers?_playerRelief!.FaultRiverLines:RiverLines(rivers,view);
            // Candidate strokes are already in the relief texture with
            // terrain depth testing; never paint them again above water.
            if(segments.Length>0&&(!bankRivers||!_playerRelief!.UsesDepthTestedRivers))
                _canvas.DrawMultiline(segments,new Color("#53c5ef"),2.5f,true);
        }
        else foreach(var river in rivers)
            if(view.Vertices.TryGetValue(river.From,out var from)&&view.Vertices.TryGetValue(river.To,out var to))
                _canvas.DrawLine(from,to,new Color("#53c5ef"),2.5f,true);
        foreach(var region in view.Regions)
            _canvas.DrawPolyline(region.Append(region[0]).ToArray(),GaGraphiteTokens.SecondaryText,1f,true);
        if(DisplayMap.FaultReview is not null){DrawViewCompass();return;} // no donor session assets on candidate geography
        var byTile=view.Tiles.ToDictionary(t=>t.Tile.State.Tile);
        // Separate overlay pass: no later neighbour outline can cover
        // the shared green boundary with an ordinary gold boundary.
        DrawPrimaryProspectOutlines(byTile);
        DrawTradeRoutes(view,byTile);
        if(!_atlas) DrawInfrastructure(view,byTile);
        if(!_atlas && _groundDialog?.Visible==true && SelectedGroundChoice() is { } choice &&
            TryGroundBoundary(view,choice,out var groundFrom,out var groundTo))
        {
            _canvas.DrawLine(groundFrom,groundTo,new Color("#26323a"),8f,true);
            _canvas.DrawLine(groundFrom,groundTo,new Color("#f4d58a"),5f,true);
        }
        foreach(var group in _state.Workers.GroupBy(w=>w.Tile))
            if(byTile.TryGetValue(group.Key,out var tile))
            {
                bool figure=RecomposedCivilianPreview&&ReliefActive&&!_geographyReview&&
                    _playerRelief?.HasCivilianFigure(group.Key)==true;
                var color=GaCivilizationVisualIdentity.ColorFor(_state.Owner.Value);
                if(figure)
                {
                    // The visible sprite replaces the former owner disc.
                    int count=group.Count();
                    if(count>1)
                    {
                        var at=tile.Center+new Vector2(9,5);
                        _canvas.DrawStringOutline(ThemeDB.FallbackFont,at,count.ToString(),HorizontalAlignment.Left,-1,12,4,Colors.Black);
                        _canvas.DrawString(ThemeDB.FallbackFont,at,count.ToString(),HorizontalAlignment.Left,-1,12,Colors.White);
                    }
                }
                else _canvas.DrawCircle(tile.Center,GaCartographicStyle.SiteDiameter(group.Count())+(_atlas?0f:2f),color);
                if(ShowEconomicIndicators)
                {
                    DrawWorkerMark(tile.Center+new Vector2(-32,0),GroupWorkerMark(group));
                }
                if(_actorSelected && group.Any(w=>w.Worker==_selected))
                    _canvas.DrawArc(tile.Center,12f,0,Mathf.Tau,32,Colors.White,2f,true);
            }
        if(RecomposedCivilianPreview&&_geographyReview)DrawInitialFounders(byTile);
        if(!ReliefActive&&!RecomposedCivilianPreview)DrawMilitaryTokens(view,byTile);
        if(MilitaryPreview)DrawMilitarySelection(view,byTile);
        foreach(var move in _state.PendingMoves)
            if(byTile.TryGetValue(move.Origin,out var a)&&byTile.TryGetValue(move.Target,out var b))
                _canvas.DrawLine(a.Center,b.Center,Colors.White,3f,true);
        DrawViewCompass();
    }

    // Tactics only; no marker changes selection, hit tests, or geography.
    // Shape distinguishes phase in addition to color, and bank markers
    // sit inside their own land polygon, not on the opposite shore.
    private static Color AssetColor(SuefInfrastructurePhase phase)=>new(phase switch
    {
        SuefInfrastructurePhase.Draft=>"#f4d58a",
        SuefInfrastructurePhase.Funded=>"#eea34b",
        _=>"#f4f1e8"
    });

    private void AssetMarker(Vector2 point,float radius,SuefInfrastructurePhase phase)
    {
        var color=AssetColor(phase);
        _canvas.DrawCircle(point,radius+1.5f,new Color("#26323a"));
        if(phase==SuefInfrastructurePhase.Active) _canvas.DrawCircle(point,radius,color);
        else
        {
            _canvas.DrawArc(point,radius,0,Mathf.Tau,20,color,1.8f,true);
            if(phase==SuefInfrastructurePhase.Funded)
                _canvas.DrawLine(point-new Vector2(radius*0.65f,0),point+new Vector2(radius*0.65f,0),color,1.8f,true);
        }
    }

    // Draw only expanded, accepted traversals, never a straight chord
    // between distant trading cities. River nodes are shared-edge midpoints.
    private void DrawTradeRoutes(LocalView view,IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles)
    {
        Vector2? Position(SuefMapTradePoint point)
        {
            if(point.Tile is { } tile && tiles.TryGetValue(tile,out var row)) return row.Center;
            if(point.From is { } from && point.To is { } to &&
                view.Vertices.TryGetValue(from,out var a)&&view.Vertices.TryGetValue(to,out var b))
                return (a+b)*0.5f;
            return null;
        }
        foreach(var segment in _map.TradeSegments)
        {
            if(Position(segment.A) is not { } a || Position(segment.B) is not { } b) continue;
            // Presentation only; logarithmic orders of magnitude of common
            // cargo. Fixed palette distinct from cyan rivers/white roads.
            float width=(float)Math.Clamp(2.5+Math.Log10((double)segment.CargoMicro/1_000_000d),1.5,8);
            if(_atlas) width=Math.Max(1f,width*0.65f);
            _canvas.DrawLine(a,b,new Color("#26323a"),width+2f,true);
            _canvas.DrawLine(a,b,new Color("#75d89b"),width,true);
        }
    }

    private void DrawInfrastructure(LocalView view,IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles)
    {
        foreach(var group in _map.EdgeAssets.GroupBy(a=>(a.Edge,a.RiverBank)))
        {
            var asset=group.First();
            if(!tiles.TryGetValue(asset.A,out var a) || !tiles.TryGetValue(asset.B,out var b) ||
                !view.Vertices.TryGetValue(asset.From,out var from) || !view.Vertices.TryGetValue(asset.To,out var to)) continue;
            var middle=(from+to)*0.5f;
            float size=Math.Min(5f,from.DistanceTo(to)*0.11f);
            if(size<2.5f) continue;
            var axis=(to-from).Normalized();
            var phases=group.Select(x=>x.Phase).Distinct().OrderBy(x=>x).ToArray();
            if(asset.PortLand is { } bank && tiles.TryGetValue(bank,out var land))
            {
                var site=middle.Lerp(land.Center,0.32f);
                for(int i=0;i<phases.Length;i++)
                    AssetMarker(site+axis*(i-(phases.Length-1)*0.5f)*size*2.8f,size,phases[i]);
            }
            else
            {
                var start=middle.Lerp(a.Center,0.55f); var end=middle.Lerp(b.Center,0.55f);
                if(phases.Contains(SuefInfrastructurePhase.Active) &&
                    (!ReliefActive||_playerRelief?.HasConnectionFigure(asset.Edge,asset.RiverBank)!=true))
                {
                    _canvas.DrawLine(start,end,new Color("#26323a"),5f,true);
                    _canvas.DrawLine(start,end,AssetColor(SuefInfrastructurePhase.Active),2.5f,true);
                }
                for(int i=0;i<phases.Length;i++)
                    AssetMarker(middle+axis*(i-(phases.Length-1)*0.5f)*size*2.8f,size,phases[i]);
            }
        }
        foreach(var group in _map.IndustrialAssets.Select(a=>(a.Node,a.Phase,Kind:0))
            .Concat(_map.Generators.Select(a=>(a.Node,a.Phase,Kind:1))).GroupBy(a=>(a.Node,a.Kind)))
        {
            if(!tiles.TryGetValue(group.Key.Node,out var tile))continue;
            float radius=tile.Polygon.Min(v=>v.DistanceTo(tile.Center));
            float size=Math.Min(5f,radius*0.09f);if(size<2.5f)continue;
            var phases=group.Select(a=>a.Phase).Distinct().OrderBy(p=>p).ToArray();
            for(int i=0;i<phases.Length;i++)
                AssetMarker(tile.Center+new Vector2((group.Key.Kind==0?-1:1)*radius*0.44f,(i-(phases.Length-1)*0.5f)*size*2.8f),size,phases[i]);
        }
        foreach(var line in _map.ElectricalLines)
            if(view.Vertices.TryGetValue(line.From,out var l)&&view.Vertices.TryGetValue(line.To,out var r))
                AssetMarker((l+r)*0.5f,3f,line.Phase);
        foreach(var group in _map.ProductiveAssets.GroupBy(a=>a.Target.Node))
        {
            if(!tiles.TryGetValue(group.Key,out var tile)) continue;
            float radius=tile.Polygon.Min(v=>v.DistanceTo(tile.Center));
            float size=Math.Min(5f,radius*0.09f);
            if(size<2.5f) continue;
            // Replace the active dot with the installed tier at close range.
            // Funded and draft upgrades retain their distinct phase markers.
            if(ShowEconomicIndicators&&group.FirstOrDefault(a=>a.InstalledLevel.HasValue)?.InstalledLevel is int level)
            {
                var at=tile.Center+new Vector2(0,Math.Max(24f,radius*.42f));
                DrawEconomicIndicator(at,level switch {1=>"L1",2=>"L2",3=>"L3",4=>"L4",_=>$"L{level}"},
                    new Color("#ffe09c"));
                if(group.Count()>1)
                    foreach(var asset in group)
                        if(asset.Phase!=SuefInfrastructurePhase.Active)
                            AssetMarker(at+new Vector2(18,-4),size,asset.Phase);
                continue;
            }
            var phases=group.Select(p=>p.Phase).Distinct().OrderBy(p=>p).ToArray();
            for(int i=0;i<phases.Length;i++)
                AssetMarker(tile.Center+new Vector2((i-(phases.Length-1)*0.5f)*size*2.8f,radius*0.42f),size,phases[i]);
        }
    }

    // A small diamond indicates locally assessed occurrence, not a
    // discovery ledger or a deposit grade. Keep the terrain glyph intact.
    private void DrawMineralOccurrence(ViewTile tile)
    {
        if(tile.Tile.State.LocalMinerals is not {Count:>0} minerals) return;
        float radius=float.MaxValue;
        for(int i=0;i<tile.Polygon.Length;i++)
        {
            var a=tile.Polygon[i]; var b=tile.Polygon[(i+1)%tile.Polygon.Length];
            var edge=b-a;
            if(edge.LengthSquared()<1e-8f) return;
            radius=Math.Min(radius,Math.Abs(edge.Cross(tile.Center-a))/edge.Length());
        }
        float size=Math.Min(5f,radius*0.12f);
        if(size<2.5f) return;
        var center=tile.Center+new Vector2(radius*0.48f,-radius*0.34f);
        var diamond=new[]{center+new Vector2(0,-size),center+new Vector2(size,0),
            center+new Vector2(0,size),center+new Vector2(-size,0)};
        _canvas.DrawColoredPolygon(diamond,new Color("#26323a"));
        if(minerals.Any(m=>m.ExtractionViable))
            _canvas.DrawColoredPolygon(diamond.Select(v=>center+(v-center)*0.68f).ToArray(),new Color("#a9cadc"));
        _canvas.DrawPolyline(diamond.Append(diamond[0]).ToArray(),new Color("#a9cadc"),1.5f,true);
    }

    private void DrawTerrainGlyphs(ViewTile tile)
    {
        var glyphs=GaSuefTerrainArt.Glyphs(tile.Tile.State.Terrain);
        if(glyphs.Count==0) return;
        // Use the inscribed radius, not global zoom, so every glyph stays
        // inside the actual projected pentagon/hexagon and clear of edges.
        float radius=float.MaxValue;
        for(int i=0;i<tile.Polygon.Length;i++)
        {
            var a=tile.Polygon[i]; var b=tile.Polygon[(i+1)%tile.Polygon.Length];
            var edge=b-a;
            if(edge.LengthSquared()<1e-8f) return;
            radius=Math.Min(radius,Math.Abs(edge.Cross(tile.Center-a))/edge.Length());
        }
        bool inhabited=_state.Workers.Any(w=>w.Tile==tile.Tile.State.Tile);
        float size=Math.Min(30f,radius*(inhabited?0.45f:0.82f));
        if(size<10f) return;
        var center=tile.Center+(inhabited?new Vector2(0,-radius*0.58f):Vector2.Zero);
        var tint=new Color(0.08f,0.13f,0.12f,
            _geographyReview||tile.Tile.State.UnitVisible||tile.Tile.State.CommercialVisible?0.88f:0.50f);
        for(int i=0;i<glyphs.Count;i++)
        {
            float x=(i-(glyphs.Count-1)*0.5f)*size*0.84f;
            _canvas.DrawTextureRect(GaHudWidgets.Icon(glyphs[i]),
                new Rect2(center+new Vector2(x,0)-Vector2.One*size*0.5f,
                    Vector2.One*size),false,tint);
        }
    }

    private ViewTile? Hit(Vector2 position)
    {
        using var perf=_perf.Measure(PerfPhase.Hit);
        if(!ReliefActive)return Project().Tiles.FirstOrDefault(t=>Geometry2D.IsPointInPolygon(position,t.Polygon));
        var view=ReliefPresentation();
        var hit=_playerRelief!.Pick(position);
        return hit.HasValue?view.Tiles.FirstOrDefault(t=>t.Tile.State.Tile==hit.Value):null;
    }

    private void ResetMapPointer()
    {
        ClearTerrainHover();
        _dragging=false; _dragMoved=false; _hoverTile=null;_strategicHover=null;
        _canvas.MouseDefaultCursorShape=Control.CursorShape.Arrow;
        RequestMapRedraw();
    }

    // Only the canvas receives local-coordinate GUI input. Do not also
    // override the scene root's _GuiInput (bubbled events use its coordinates).
    private void OnMapGuiInput(InputEvent @event)
    {
        using var perf=_perf.Measure(PerfPhase.Input);
        if(_perfReplayActive){_canvas.AcceptEvent();return;}
        if(_map is null || !_navigationReady) return;
        if(@event is InputEventMouseMotion motion)
        {
            // Repair a missing release on the very next motion; hover never
            // pans when the physical left-button mask is clear.
            if(_dragging && (motion.ButtonMask&MouseButtonMask.Left)==0)
                ResetMapPointer();
            if(_dragging)
            {
                var delta=motion.Relative;
                if(!_dragMoved && motion.Position.DistanceTo(_pressPosition)>6f)
                {
                    _dragMoved=true;
                    // Preserve the initial accumulated displacement rather
                    // than losing the first six pixels of a civilian drag.
                    if(RecomposedCivilianPreview)delta=motion.Position-_pressPosition;
                }
                if(_dragMoved&&JumpNavigationActive)
                {
                    // No camera change, picking, redraw or mesh work
                    // while held. The cursor acknowledges the gesture.
                    _canvas.MouseDefaultCursorShape=Control.CursorShape.Drag;
                    _canvas.AcceptEvent();return;
                }
                if(_dragMoved)
                {
                    var scale=ProjectionScale();
                    PanView(-delta.X/scale,delta.Y/(scale*(ReliefActive?ReliefDragVerticalScale:1f)));
                    _hoverTile=null; RequestDragRedraw();
                }
            }
            else if(IndependentStrategic)
            {
                var hit=HitProvince(motion.Position)?.Row.Region.Id;
                if(hit!=_strategicHover){_strategicHover=hit;_canvas.QueueRedraw();}
            }
            else
            {
                var hit=Hit(motion.Position)?.Tile.State.Tile;
                if(hit!=_hoverTile)
                {
                    _hoverTile=hit;
                    ScheduleTerrainHover(hit,motion.Position);
                    if(ConstructionPlacementActive)_status.Text=PlacementQuoteReading(hit);
                    else if(PrimaryProspectingActive)_status.Text=PrimaryProspectReading(hit);
                    _canvas.QueueRedraw();
                }
            }
            _canvas.AcceptEvent();
            return;
        }
        if(@event is not InputEventMouseButton click) return;
        if(click.Pressed)ClearTerrainHover();
        if(click.ButtonIndex==MouseButton.Left)
        {
            if(click.Pressed) { _dragging=true; _dragMoved=false; _pressPosition=click.Position; }
            else
            {
                bool select=_dragging && !_dragMoved && click.Position.DistanceTo(_pressPosition)<=6f;
                bool jump=_dragging&&JumpNavigationActive&&click.Position.DistanceTo(_pressPosition)>6f;
                var displacement=click.Position-_pressPosition;
                // Clear capture before Refresh can re-layout or trigger focus
                // changes. An unmatched release never selects or pans.
                _dragging=false; _dragMoved=false;
                _canvas.MouseDefaultCursorShape=Control.CursorShape.Arrow;
                if(jump)
                {
                    var scale=ProjectionScale();
                    PanView(-displacement.X/scale,displacement.Y/(scale*ReliefDragVerticalScale));
                    _hoverTile=null;RequestMapRedraw();_canvas.AcceptEvent();return;
                }
                if(IndependentStrategic)
                {
                    if(select)SelectStrategicProvince(click.Position);
                    RequestMapRedraw();_canvas.AcceptEvent();return;
                }
                if(select)
                {
                    if(ConstructionPlacementActive)
                    {
                        ConfirmConstructionPlacement(Hit(click.Position)?.Tile.State.Tile);
                        RequestMapRedraw();_canvas.AcceptEvent();return;
                    }
                    CancelPrimaryProspecting();
                    if(RecomposedCivilianPreview&&!_geographyReview&&ReliefActive)
                    {
                        ReliefPresentation();
                        if(_playerRelief!.PickCivilianFigure(click.Position) is { } workerId&&
                            _state.Workers.FirstOrDefault(w=>w.Worker==workerId) is { } ownFigure)
                        {
                            _selected=ownFigure.Worker;_selectedTile=ownFigure.Tile;_actorSelected=true;
                            Refresh();
                            if(_workerContextEnabled&&!_atlas)OpenWorkerContext();
                            RequestMapRedraw();_canvas.AcceptEvent();return;
                        }
                    }
                    var hit=Hit(click.Position);
                    if(!_atlas&&!_geographyReview&&MilitaryPreview&&click.ShiftPressed)
                    {
                        if(HitMilitaryRiver(click.Position) is { } edge)
                        {
                            if(hit is not null)_selectedTile=hit.Tile.State.Tile;
                            SelectMilitaryRiver(edge);
                        }
                        else _status.Text="Shift+click a visible river.";
                        RefreshSelection();RequestMapRedraw();_canvas.AcceptEvent();return;
                    }
                    if(hit is not null)
                    {
                        // Unknown terrain is available for navigation only.
                        if(_geographyReview)
                        {
                            if(!RecomposedCivilianPreview)ClearLakeExpansion();
                            _reviewHydroTile=hit.Tile.State.Tile;
                            if(!RecomposedCivilianPreview)RefreshLakeReviewButtons();
                            _status.Text=$"GEOGRAPHY REVIEW | {hit.Tile.State.Terrain} | tile {hit.Tile.State.Tile.FineStrategicCellId.Value} | "+(RecomposedCivilianPreview?"F8 player view":"F10 hydrology | F8 player view");
                            if(_atlas)RecenterAt(click.Position);
                            RequestMapRedraw();_canvas.AcceptEvent();return;
                        }
                        _selectedTile=hit.Tile.State.Tile;
                        if(_atlas) RecenterAt(click.Position);
                        else
                        {
                            if(MilitaryPreview)SelectMilitaryAt(hit.Tile.State.Tile);
                            var own=_workerContextEnabled&&_actorSelected?
                                _state.Workers.FirstOrDefault(w=>w.Tile==hit.Tile.State.Tile&&w.Worker==_selected):null;
                            own??=_state.Workers.FirstOrDefault(w=>w.Tile==hit.Tile.State.Tile);
                            if(own is not null) { _selected=own.Worker; _actorSelected=true; Refresh();if(_workerContextEnabled)OpenWorkerContext(); }
                            else if(_workerContextEnabled){_workerContextDialog.Hide();_actorSelected=false;_moveArmed=false;}
                        }
                    }
                }
                if(_workerContextEnabled&&!_atlas&&!_geographyReview&&Hit(click.Position) is null){_workerContextDialog.Hide();_actorSelected=false;_moveArmed=false;}
                if(!_geographyReview)RefreshSelection();
                RequestMapRedraw();
            }
        }
        else if(click.Pressed && (click.ButtonIndex==MouseButton.WheelUp||click.ButtonIndex==MouseButton.WheelDown))
        {
            if(_dragging&&JumpNavigationActive)ResetMapPointer();
            float factor=click.ButtonIndex==MouseButton.WheelUp?1.12f:1f/1.12f;
            if(_atlas) _atlasZoom=Mathf.Clamp(_atlasZoom*factor,0.75f,3f);
            else _tacticalZoom=Mathf.Clamp(_tacticalZoom*factor,
                RecomposedCivilianPreview?StrategicMinZoom:.4f,RecomposedCivilianPreview?StrategicMaxZoom:2.5f);
            _hoverTile=null; RequestMapRedraw();
        }
        else if(click.Pressed && click.ButtonIndex==MouseButton.Right)
        {
            if(_dragging&&JumpNavigationActive)ResetMapPointer();
            if(ConstructionPlacementActive)
            {
                CancelConstructionPlacement();_status.Text="Placement cancelled; pending orders preserved.";
                RequestMapRedraw();_canvas.AcceptEvent();return;
            }
            if(_geographyReview){RecenterAt(click.Position);RequestMapRedraw();}
            else if(!_atlas && MilitaryPreview && _militaryMoveArmed)
            {
                if(click.ShiftPressed)
                {
                    if(HitMilitaryRiver(click.Position) is { } edge)TryMilitaryUi(()=>QueueMilitaryPosition(null,edge));
                    else _status.Text="Choose a visible river with Shift+right-click.";
                }
                else
                {
                    var hit=Hit(click.Position);
                    if(hit is not null)TryMilitaryUi(()=>QueueMilitaryMove(hit.Tile.State.Tile));
                }
            }
            else if(RecomposedCivilianPreview&&!_atlas&&_actorSelected)
            {
                // The selected actor defines the context. Right-click is
                // an order intent, never an implicit camera jump on failure.
                var hit=Hit(click.Position);
                if(hit is null)_status.Text="Choose a known adjacent destination.";
                else if(_workerContextEnabled&&
                    hit.Tile.State.Tile==_state.Workers.FirstOrDefault(w=>w.Worker==_selected)?.Tile)
                    _workerContextDialog.Hide();
                else if(_civilianEnergyEnabled&&!_moveArmed&&
                    hit.Tile.State.Tile==_state.Workers.FirstOrDefault(w=>w.Worker==_selected)?.Tile)
                    Execute(OpenRecomposedEnergy);
                else Execute(()=>{QueueRecomposedMove(hit.Tile.State.Tile);_moveArmed=false;if(_workerContextEnabled)_workerContextDialog.Hide();});
            }
            else if(!RecomposedCivilianPreview&&!_atlas && _moveArmed)
            {
                var hit=Hit(click.Position);
                if(hit is not null) Execute(()=>{_player.QueueMove(_selected,hit.Tile.State.Tile);_moveArmed=false;});
            }
            else { RecenterAt(click.Position); RequestMapRedraw(); }
        }
        else return;
        // Pointer gestures only draft; explicit turn publication remains separate.
        _canvas.AcceptEvent();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if(RecomposedCivilianPreview){RecomposedKey(@event);return;}
        if(_player is null || (MilitaryPreview&&_militaryDialog?.Visible==true) || _inspector.Visible || _ordersDialog.Visible || _economyDialog.Visible || _returningToMenu || _sessionMenu.Visible || _exitConfirm.Visible || (HasSaveControls && _loadConfirm.Visible) || _investmentDialog.Visible || _groundDialog.Visible || (ElectricalPreview && _electricalDialog.Visible) || @event is not InputEventKey {Pressed:true,Echo:false} key) return;
        if(key.Keycode==Key.F6 && _faultReviewOn is not null) ToggleFaultReview();
        else if(key.Keycode==Key.F10 && MilitaryPreview && _geographyReview) OpenHydrologyAudit();
        else if(key.Keycode==Key.F11 && MilitaryPreview && _geographyReview) ToggleLakeExpansion();
        else if(key.Keycode==Key.F9 && MilitaryPreview) TogglePerformanceProbe();
        else if(key.Keycode==Key.F8 && MilitaryPreview) ToggleGeographyReview();
        else if(key.Keycode==Key.F7 && ReliefActive) ToggleReliefPerspective();
        else if(key.Keycode==Key.Q) RotateView(15f);
        else if(key.Keycode==Key.R) RotateView(-15f);
        else if(key.Keycode==Key.N) SetViewBearing(0f);
        else if(key.Keycode==Key.E) Execute(AdvanceInteractive);
        else if(key.Keycode==Key.M) Execute(ToggleMap);
        else if(key.Keycode==Key.V) ToggleRelief();
        else if(key.Keycode==Key.B && ReliefActive) ToggleReliefVegetation();
        else if(key.Keycode==Key.H && ReliefActive) CycleReliefAmplitude();
        else if(key.Keycode==Key.P && ReliefActive) ToggleReliefPalette();
        else if(key.Keycode==Key.C && ReliefActive && DisplayMap.FaultReview is not null) ToggleCoastalMaterial();
        else if(key.Keycode==Key.G) Execute(ArmMove);
        else if(key.Keycode==Key.Escape) Execute(()=>{ _moveArmed=false; _militaryMoveArmed=false; _militarySelected=null; _selectedTile=null; _actorSelected=false; });
        else if(key.Keycode==Key.Tab) Execute(TogglePanels);
        else if(key.Keycode==Key.X && _actorSelected) Execute(CancelSelectedMove);
        else return;
        GetViewport().SetInputAsHandled();
    }

    // Exercise the actual default playable profile, not the tiny-price
    // legacy GUI regression fixture. No extra world or detached simulation.
    private async void RunNutritionSmoke()
    {
        try
        {
            for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            bool candidate=CalibrationCandidate;
            bool minerals=candidate || System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_MINERALS")=="1";
            bool sustainability=candidate || System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_SUSTAINABILITY")=="1";
            int commodityCount=minerals?20:8;
            bool baseline=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_BASELINE")=="1";
            bool cropSensitivity=candidate || System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_CROP_SURPLUS")=="1";
            bool paidGrowth=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_PAID_GROWTH")=="1";
            if(baseline && !sustainability)
                throw new InvalidOperationException("Calibration baseline requires the integrated sustainability profile.");
            if(paidGrowth && (!baseline || !cropSensitivity))
                throw new InvalidOperationException("Paid growth diagnostic requires the D2 sensitivity profile.");
            bool specialization=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_SPECIALIZATION")=="1";
            if(specialization && !paidGrowth)
                throw new InvalidOperationException("Specialization control requires the D3 paid growth diagnostic.");
            bool productiveInvestment=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_PRODUCTIVE_INVESTMENT")=="1";
            if(productiveInvestment && !specialization)
                throw new InvalidOperationException("Productive investment requires the D4 comparison trajectory.");
            bool spatialExchange=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_SPATIAL_EXCHANGE")=="1";
            if(spatialExchange && (!specialization || productiveInvestment))
                throw new InvalidOperationException("Spatial exchange requires D4 without the D6 investment.");
            bool logisticsInvestment=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_CALIBRATION_LOGISTICS_INVESTMENT")=="1";
            if(logisticsInvestment && !spatialExchange)
                throw new InvalidOperationException("Logistics investment requires the D8 spatial exchange trajectory.");
            PhysicalTacticalTileId? exchangeDestination=null;
            PhysicalTacticalEdgeId? exchangeEdge=null;
            const ulong logisticsMoneyMicro=500_000UL;
            const ulong investmentMicro=750_000UL;
            FoundationProductiveTarget? investmentTarget=null;
            // Evidence only: no purchase, occupation change or investment
            // is submitted for the human. Other civilizations keep the
            // normal playable AI policy, without any added AI budgets.
            void RecordBaseline(SuefPlayerEconomicReport report)
            {
                var row=report.History[^1];
                var worker=_state.Workers.Single();
                var growth=_player.Growth;
                if(!row.MaintenanceSettled || row.ObservedMaintenanceBurdenScaled!=row.MaintenanceDebitScaled ||
                    row.CashScaled!=_state.CashScaled || row.Population!=1 ||
                    report.Commodities.Count!=commodityCount || growth.PendingQuantity!=0UL ||
                    row.InfrastructureDebitScaled.Sign!=0 || row.GrowthDebitScaled.Sign!=0 ||
                    worker.HumanEfficiencyMicro is null)
                    throw new InvalidOperationException("Baseline requires a reconciled passive single-founder close.");
                var previous=report.History.Count>1?report.History[^2].CashScaled:System.Numerics.BigInteger.Zero;
                if(row.CashScaled!=previous+row.OperatingResultScaled ||
                    (row.CashScaled.Sign<=0 && growth.CanAddOne))
                    throw new InvalidOperationException("Primitive baseline cash/affordability does not reconcile.");
                GD.Print($"GA_SUEF_RECD1_ROW turn={row.Turn} cash_scaled={row.CashScaled} seller_scaled={row.SellerNetScaled} tax_scaled={row.RevenueTaxScaled} toll_scaled={row.TollIncomeScaled} maintenance_scaled={row.MaintenanceDebitScaled} operating_scaled={row.OperatingResultScaled} h_micro={worker.HumanEfficiencyMicro} population={row.Population} capital_micro={row.SurvivingCapitalMicro} loss_micro={row.CapitalLossMicro} occupation={worker.Occupation} item={worker.Commodity.Value} known_tiles={_state.Tiles.Count} next_purchase_micro={growth.NextPrice.ExactMoneyMicro} affordable={(growth.CanAddOne?1:0)}");
                foreach(var item in report.Commodities)
                {
                    if(!item.ReceivedMicro.HasValue || !item.MaintainedMicro.HasValue ||
                        !item.UnmetMicro.HasValue || !item.ExcessMicro.HasValue ||
                        item.DemandMicro!=item.MaintainedMicro.Value+item.UnmetMicro.Value ||
                        item.ReceivedMicro.Value!=item.MaintainedMicro.Value+item.ExcessMicro.Value)
                        throw new InvalidOperationException("Baseline requires exact per-commodity maintenance evidence.");
                    GD.Print($"GA_SUEF_RECD1_GOOD turn={row.Turn} item={item.Item.Value} produced_micro={item.ProducedMicro} demand_micro={item.DemandMicro} received_micro={item.ReceivedMicro} consumed_micro={item.MaintainedMicro} unmet_micro={item.UnmetMicro} excess_micro={item.ExcessMicro} exported_micro={item.ExportedMicro} imported_micro={item.ImportedMicro} seller_scaled={item.SellerNetScaled}");
                }
            }
            void RecordGrowth(SuefPlayerEconomicReport report)
            {
                var row=report.History[^1];
                var previous=report.History[^2];
                var growth=_player.Growth;
                var scale=GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
                var expectedDebit=row.Turn==6UL?1_000_000UL*scale:System.Numerics.BigInteger.Zero;
                var expectedInvestment=productiveInvestment&&row.Turn==9UL?investmentMicro*scale:
                    logisticsInvestment&&row.Turn==10UL?logisticsMoneyMicro*scale:System.Numerics.BigInteger.Zero;
                if(!row.MaintenanceSettled || row.ObservedMaintenanceBurdenScaled!=row.MaintenanceDebitScaled ||
                    row.CashScaled!=_state.CashScaled || row.Population!=2 ||
                    _state.Workers.Count!=2 || report.Commodities.Count!=commodityCount ||
                    row.InfrastructureDebitScaled!=expectedInvestment || row.GrowthDebitScaled!=expectedDebit ||
                    row.CashScaled!=previous.CashScaled+row.OperatingResultScaled-expectedDebit-expectedInvestment ||
                    growth.PendingQuantity!=0UL || growth.LifetimePurchases!=1UL ||
                    growth.NextPrice.ExactMoneyMicro!=2_000_000UL ||
                    (row.CashScaled.Sign<=0 && growth.CanAddOne))
                    throw new InvalidOperationException("Paid growth trajectory does not reconcile.");
                GD.Print($"GA_SUEF_RECD3_ROW turn={row.Turn} cash_scaled={row.CashScaled} seller_scaled={row.SellerNetScaled} tax_scaled={row.RevenueTaxScaled} toll_scaled={row.TollIncomeScaled} maintenance_scaled={row.MaintenanceDebitScaled} operating_scaled={row.OperatingResultScaled} growth_debit_scaled={row.GrowthDebitScaled} population={row.Population} next_purchase_micro={growth.NextPrice.ExactMoneyMicro} affordable={(growth.CanAddOne?1:0)}");
                if(spatialExchange && row.Turn>=9UL)
                {
                    var traveler=_state.Workers.Single(w=>w.Worker.Value!=1UL);
                    var resident=_state.Workers.Single(w=>w.Worker.Value==1UL);
                    if(report.Commodities.Any(r=>r.DomesticIntertileSoldMicro.Sign<0 ||
                        r.DomesticIntertileSoldMicro>r.DomesticSoldMicro || r.DomesticIntertileFreightScaled.Sign<0))
                        throw new InvalidOperationException("Invalid domestic spatial exchange evidence.");
                    var freight=report.Commodities.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.DomesticIntertileFreightScaled);
                    int goods=report.Commodities.Count(r=>r.DomesticIntertileSoldMicro.Sign>0);
                    GD.Print($"GA_SUEF_RECD8_ROW turn={row.Turn} cash_scaled={row.CashScaled} operating_scaled={row.OperatingResultScaled} domestic_freight_scaled={freight} traded_goods={goods} resident_node={resident.Tile.FineStrategicCellId.Value} traveler_node={traveler.Tile.FineStrategicCellId.Value} remaining_travel_micro={traveler.RemainingTravelMicro} arrived={(traveler.Tile==exchangeDestination&&!traveler.TravelDestination.HasValue?1:0)}");
                    foreach(var item in report.Commodities)
                        GD.Print($"GA_SUEF_RECD8_GOOD turn={row.Turn} item={item.Item.Value} intertile_sold_micro={item.DomesticIntertileSoldMicro} intertile_freight_scaled={item.DomesticIntertileFreightScaled}");
                }
                if(logisticsInvestment && row.Turn>=10UL)
                {
                    var project=_state.OwnGroundProjects.Single(p=>p.Edge==exchangeEdge&&!p.SuefRiverBank.HasValue);
                    var stock=_state.OwnCapital.Single(p=>p.Edge==exchangeEdge&&!p.RiverBank.HasValue);
                    if(!project.IsActivated || project.FundedMoneyMicro!=logisticsMoneyMicro ||
                        stock.CommissionedMoneyMicro!=logisticsMoneyMicro ||
                        row.CommissionedCapitalMicro!=logisticsMoneyMicro ||
                        row.SurvivingCapitalMicro!=stock.SurvivingMoneyMicro ||
                        row.SurvivingCapitalMicro+row.CumulativeCapitalLossMicro!=logisticsMoneyMicro ||
                        row.CapitalLossMicro!=row.CumulativeCapitalLossMicro-previous.CumulativeCapitalLossMicro ||
                        (row.Turn==10UL && (row.CapitalLossMicro.Sign!=0 || row.SurvivingCapitalMicro!=logisticsMoneyMicro)))
                        throw new InvalidOperationException("Logistics investment stock does not reconcile.");
                    var freight=report.Commodities.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.DomesticIntertileFreightScaled);
                    GD.Print($"GA_SUEF_RECD9_ROW turn={row.Turn} cash_scaled={row.CashScaled} operating_scaled={row.OperatingResultScaled} domestic_freight_scaled={freight} maintenance_scaled={row.MaintenanceDebitScaled} investment_scaled={row.InfrastructureDebitScaled} commissioned_micro={row.CommissionedCapitalMicro} surviving_micro={row.SurvivingCapitalMicro} loss_micro={row.CapitalLossMicro} cumulative_loss_micro={row.CumulativeCapitalLossMicro} work_micro={project.CompletedWorkMicro} required_work_micro={project.RequiredWorkMicro}");
                }
                if(productiveInvestment && row.Turn>=9UL)
                {
                    var project=_state.OwnProductiveProjects.Single(p=>p.Target==investmentTarget);
                    var stock=_state.OwnCapital.Single(p=>p.Target==investmentTarget);
                    if(!project.IsActivated || project.FundedMoneyMicro!=investmentMicro ||
                        stock.CommissionedMoneyMicro!=investmentMicro ||
                        row.CommissionedCapitalMicro!=investmentMicro ||
                        row.SurvivingCapitalMicro!=stock.SurvivingMoneyMicro ||
                        row.SurvivingCapitalMicro+row.CumulativeCapitalLossMicro!=investmentMicro ||
                        row.CapitalLossMicro!=row.CumulativeCapitalLossMicro-previous.CumulativeCapitalLossMicro ||
                        (row.Turn==9UL && (row.CapitalLossMicro.Sign!=0 || row.SurvivingCapitalMicro!=investmentMicro)))
                        throw new InvalidOperationException("Productive investment stock does not reconcile.");
                    GD.Print($"GA_SUEF_RECD6_ROW turn={row.Turn} cash_scaled={row.CashScaled} operating_scaled={row.OperatingResultScaled} maintenance_scaled={row.MaintenanceDebitScaled} investment_scaled={row.InfrastructureDebitScaled} commissioned_micro={row.CommissionedCapitalMicro} surviving_micro={row.SurvivingCapitalMicro} loss_micro={row.CapitalLossMicro} cumulative_loss_micro={row.CumulativeCapitalLossMicro} work_micro={project.CompletedWorkMicro} required_work_micro={project.RequiredWorkMicro}");
                }
                foreach(var worker in _state.Workers)
                {
                    if(worker.HumanEfficiencyMicro is null)
                        throw new InvalidOperationException("Paid growth requires actual worker efficiency evidence.");
                    GD.Print($"GA_SUEF_RECD3_WORKER turn={row.Turn} worker={worker.Worker.Value} h_micro={worker.HumanEfficiencyMicro} occupation={worker.Occupation} item={worker.Commodity.Value} activity={worker.Activity}");
                }
                foreach(var item in report.Commodities)
                {
                    if(!item.ReceivedMicro.HasValue || !item.MaintainedMicro.HasValue ||
                        !item.UnmetMicro.HasValue || !item.ExcessMicro.HasValue ||
                        item.DemandMicro!=item.MaintainedMicro.Value+item.UnmetMicro.Value ||
                        item.ReceivedMicro.Value!=item.MaintainedMicro.Value+item.ExcessMicro.Value)
                        throw new InvalidOperationException("Paid growth requires exact per-good maintenance.");
                    GD.Print($"GA_SUEF_RECD3_GOOD turn={row.Turn} item={item.Item.Value} produced_micro={item.ProducedMicro} demand_micro={item.DemandMicro} received_micro={item.ReceivedMicro} consumed_micro={item.MaintainedMicro} unmet_micro={item.UnmetMicro} excess_micro={item.ExcessMicro} exported_micro={item.ExportedMicro} imported_micro={item.ImportedMicro}");
                }
            }
            if(_state.Turn!=0UL || _state.Workers.Count!=1 ||
                _state.Workers[0].Occupation!=PhysicalWorkerOccupation.Agriculture ||
                _state.Workers[0].HumanEfficiencyMicro!=1_000_000)
                throw new InvalidOperationException("Default nutrition founder not initialized.");
            bool viableFounders=ApplicationCandidate && (_candidateGame?.Recipe.Version is 2U or 3U);
            if(viableFounders)
            {
                var founders=_candidateGame!.Game.Session.Current.Workers.Workers;
                if(founders.Count!=7 || founders.Any(w=>w.OutputMicroPerTurn<1_000_000UL ||
                    w.Occupation!=PhysicalWorkerOccupation.Agriculture) ||
                    _state.Workers[0].Tile.FineStrategicCellId.Value!=18589UL)
                    throw new InvalidOperationException("Recipe v2 default founder eligibility differs from characterized placement.");
                GD.Print($"GA_SUEF_RECJ6C1C_FOUNDERS recipe={_candidateGame!.Recipe.Version} count=7 minimum_micro=1000000");
            }
            for(ulong turn=1;turn<=2;turn++)
            {
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=turn || _state.Workers.Count!=1 ||
                    _state.Workers[0].HumanEfficiencyMicro is not { } h || h.Sign<=0 ||
                    _turn.Text!=turn.ToString())
                    throw new InvalidOperationException("Default nutrition close or HUD refresh failed.");
                var report=_player.EconomicReport();
                if(report.History.Count!=(int)turn || report.Commodities.Count!=commodityCount ||
                    report.History[^1].CashScaled!=_state.CashScaled)
                    throw new InvalidOperationException("Nutrition profile economic report mismatch.");
                if(sustainability)
                {
                    var last=report.History[^1];
                    if(!last.MaintenanceSettled || last.ObservedMaintenanceBurdenScaled!=last.MaintenanceDebitScaled ||
                        report.Commodities.Any(r=>!r.ReceivedMicro.HasValue || !r.MaintainedMicro.HasValue ||
                            !r.UnmetMicro.HasValue || !r.ExcessMicro.HasValue))
                        throw new InvalidOperationException("Integrated sustainability report lacks accepted settlement evidence.");
                    _economy.EmitSignal(Button.SignalName.Pressed);
                    if(!_economyDialog.Visible || !HasEconomicMetric("Maintenance debit") ||
                        !HasEconomicMetric("Surviving capital") ||
                        !_maintenanceTable.GetChildren().OfType<GridContainer>().Any(g=>g.GetChildCount()==5*(report.Commodities.Count+1)))
                        throw new InvalidOperationException("Integrated sustainability dialog missing.");
                    _economyDialog.Hide();
                    GD.Print($"GA_SUEF_RECC7B_CLOSE turn={turn} booked=true receipts=true dialog=true");
                }
                if(minerals)
                {
                    var ownTile=_state.Tiles.Single(t=>t.Tile==_state.Workers[0].Tile);
                    if(ownTile.LocalMinerals is null || _state.Tiles.Any(t=>t.Tile!=ownTile.Tile && t.LocalMinerals is not null))
                        throw new InvalidOperationException("Mineral disclosure must remain resident-local.");
                    GD.Print($"GA_SUEF_RECA5C_CLOSE turn={turn} own_h={h} commodities={commodityCount} resident_scope=true");
                }
                else GD.Print($"GA_SUEF_RECA4B_CLOSE turn={turn} own_h={h} default_profile=true");
                if(candidate)
                {
                    var expectedCash=System.Numerics.BigInteger.Parse(viableFounders?
                        (turn==1UL?"36367045320000":"1486369112520000"):
                        (turn==1UL?"528604752100000":"2718881244740000"));
                    var expectedH=viableFounders?(turn==1UL?1_119_661:1_184_759):(turn==1UL?1_141_923:1_220_268);
                    if(report.History[^1].CashScaled!=expectedCash || h!=expectedH ||
                        report.History[^1].CommissionedCapitalMicro.Sign!=0)
                        throw new InvalidOperationException("Calibration candidate differs from its recipe-specific opening trajectory.");
                    if(viableFounders) GD.Print($"GA_SUEF_RECJ6C1C_CLOSE turn={turn} cash_scaled={expectedCash} h_micro={h} recipe={_candidateGame!.Recipe.Version}");
                    else GD.Print($"GA_SUEF_RECD10_CLOSE turn={turn} cash_scaled={expectedCash} h_micro={h} experimental=true");
                }
                if(baseline) RecordBaseline(report);
            }
            if(ApplicationCandidate && candidate)
            {
                var candidateGame=_candidateGame??throw new InvalidOperationException("Missing trusted candidate session.");
                var config=candidateGame.Recipe.Compose();
                var game=candidateGame.Game;
                using var bytes=new System.IO.MemoryStream();
                SuefEconomicReplayArchive.Write(bytes,game.Session);
                var payload=bytes.ToArray();
                var hasher=new GlobalArena.Simulation.CanonicalWorldStateHasher();
                if(baseline)
                {
                    using var input=new System.IO.MemoryStream(payload,writable:false);
                    var restored=config.RestoreAcceptedPrepared(input,game.Geography);
                    if(!ReferenceEquals(restored.Geography,game.Geography) ||
                        restored.Session.Accepted.Count!=2 ||
                        !restored.Session.Accepted.Select(p=>p.Hash).SequenceEqual(game.Session.Accepted.Select(p=>p.Hash)) ||
                        hasher.Compute(restored.Session.Current)!=hasher.Compute(game.Session.Current))
                        throw new InvalidOperationException("Accepted replay restore differs from original.");
                    using var rewritten=new System.IO.MemoryStream();
                    SuefEconomicReplayArchive.Write(rewritten,restored.Session);
                    if(!payload.SequenceEqual(rewritten.ToArray()))
                        throw new InvalidOperationException("Accepted replay is not byte stable.");
                    // Early corruption rejection without additional replay closes.
                    var invalid=(byte[])payload.Clone();
                    invalid[0]^=1;
                    bool rejected=false;
                    try
                    {
                        using var corrupt=new System.IO.MemoryStream(invalid,writable:false);
                        config.RestoreAcceptedPrepared(corrupt,game.Geography);
                    }
                    catch(System.IO.InvalidDataException) { rejected=true; }
                    if(!rejected || hasher.Compute(restored.Session.Current)!=hasher.Compute(game.Session.Current))
                        throw new InvalidOperationException("Invalid replay was not safely rejected.");
                    GD.Print("GA_SUEF_RECJ4B_PASS accepted=2 hash=true byte_stable=true corrupt_rejected=true shared_geography=true");
                }
                if(!baseline)
                {
                    // Exercise a genuine unpublished native production choice,
                    // then continue both branches once after independent world regeneration.
                    var worker=_state.Workers.Single().Worker;
                    var choice=_player.ProductionChoices(worker).First();
                    _player.QueueProduction(worker,choice.Occupation,choice.Commodity);
                    var continuation=_player.CaptureContinuation();
                    if(!continuation.Ai.HasPriorRequests || continuation.Production.Count!=1)
                        throw new InvalidOperationException("Missing actual continuation evidence.");
                    using var pendingBytes=new System.IO.MemoryStream();
                    SuefPlayerContinuationArchive.Write(pendingBytes,config.World.Physical,continuation);
                    var pendingPayload=pendingBytes.ToArray();
                    using var pendingInput=new System.IO.MemoryStream(pendingPayload,writable:false);
                    var decoded=SuefPlayerContinuationArchive.Read(pendingInput,config.World.Physical);
                    // Independent actual disk load replaces the old shared-geography
                    // replay in this gate. Same two reconstructed closes.
                    string folder=System.IO.Path.GetDirectoryName(SavePath)!;
                    System.IO.Directory.CreateDirectory(folder);
                    SuefCandidateGame loaded;
                    try
                    {
                        string path=SavePath;
                        _menu.EmitSignal(Button.SignalName.Pressed);
                        if(!_sessionMenu.Visible || !_loadGame.Disabled)
                            throw new InvalidOperationException("Empty local slot menu state is invalid.");
                        _saveGame.EmitSignal(Button.SignalName.Pressed);
                        if(_sessionMenu.Visible || !System.IO.File.Exists(path) || !_status.Text.StartsWith("Saved game"))
                            throw new InvalidOperationException("Native save callback failed.");
                        _menu.EmitSignal(Button.SignalName.Pressed);
                        if(_loadGame.Disabled) throw new InvalidOperationException("Saved slot not enabled.");
                        _loadGame.EmitSignal(Button.SignalName.Pressed);
                        if(!_loadConfirm.Visible || _sessionMenu.Visible)
                            throw new InvalidOperationException("Native load confirmation missing.");
                        _loadConfirm.GetCancelButton().EmitSignal(Button.SignalName.Pressed);
                        for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                        if(!_sessionMenu.Visible || !ReferenceEquals(_player,candidateGame.Game.Player))
                            throw new InvalidOperationException("Canceled load changed current game.");
                        _loadGame.EmitSignal(Button.SignalName.Pressed);
                        _loadConfirm.GetOkButton().EmitSignal(Button.SignalName.Pressed);
                        for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                        loaded=_candidateGame??throw new InvalidOperationException("Native load missing.");
                        if(ReferenceEquals(loaded,candidateGame) || _state.Turn!=2UL ||
                            _state.PendingProduction.Count!=1 || _turn.Text!="2" ||
                            !_status.Text.StartsWith("Loaded saved game"))
                            throw new InvalidOperationException("Native load did not refresh restored HUD and pending orders.");
                        string second=System.IO.Path.Combine(folder,"rewrite.gasuef");
                        loaded.Save(second);
                        if(!System.IO.File.ReadAllBytes(path).SequenceEqual(System.IO.File.ReadAllBytes(second)))
                            throw new InvalidOperationException("Full save rewrite is not byte stable.");
                        var corrupt=System.IO.File.ReadAllBytes(path);
                        corrupt[^1]^=1;
                        System.IO.File.WriteAllBytes(path,corrupt);
                        _menu.EmitSignal(Button.SignalName.Pressed);
                        _loadGame.EmitSignal(Button.SignalName.Pressed);
                        _loadConfirm.GetOkButton().EmitSignal(Button.SignalName.Pressed);
                        if(!ReferenceEquals(_candidateGame,loaded) || !ReferenceEquals(_player,loaded.Game.Player) ||
                            !_status.Text.StartsWith("Load failed:") || _state.PendingProduction.Count!=1 ||
                            hasher.Compute(game.Session.Current)!=continuation.OpeningHash ||
                            hasher.Compute(loaded.Game.Session.Current)!=continuation.OpeningHash)
                            throw new InvalidOperationException("Corrupt native load did not preserve the live opening.");
                        GD.Print("GA_SUEF_RECJ4E_PASS native_save=true native_load=true cancel=true corrupt_preserved=true hud=true");
                    }
                    finally { System.IO.Directory.Delete(folder,recursive:true); }
                    var restored=loaded.Game;
                    var resumed=restored.Player;
                    if(loaded.Recipe!=candidateGame.Recipe || ReferenceEquals(restored.Geography,game.Geography) ||
                        restored.Session.Accepted.Count!=2 ||
                        !restored.Session.Accepted.Select(p=>p.Hash).SequenceEqual(game.Session.Accepted.Select(p=>p.Hash)) ||
                        hasher.Compute(restored.Session.Current)!=hasher.Compute(game.Session.Current))
                        throw new InvalidOperationException("Independent disk replay differs from original.");
                    using var rewritten=new System.IO.MemoryStream();
                    SuefEconomicReplayArchive.Write(rewritten,restored.Session);
                    if(!payload.SequenceEqual(rewritten.ToArray()))
                        throw new InvalidOperationException("Accepted replay is not byte stable.");
                    if(!decoded.Production.SequenceEqual(resumed.CaptureContinuation().Production))
                        throw new InvalidOperationException("Decoded intent differs from file load.");
                    GD.Print("GA_SUEF_RECJ4B_PASS accepted=2 hash=true byte_stable=true corrupt_rejected=true regenerated_geography=true");
                    GD.Print("GA_SUEF_RECJ4D_PASS disk=true regenerated=true byte_stable=true corruption_rejected=true");
                    using var pendingRewritten=new System.IO.MemoryStream();
                    SuefPlayerContinuationArchive.Write(pendingRewritten,config.World.Physical,resumed.CaptureContinuation());
                    if(!pendingPayload.SequenceEqual(pendingRewritten.ToArray()))
                        throw new InvalidOperationException("Continuation archive rewrite differs.");
                    GD.Print("GA_SUEF_RECJ4C2_PASS native_intent=true binary_roundtrip=true");
                    var roundtrip=resumed.CaptureContinuation();
                    if(!roundtrip.Production.SequenceEqual(continuation.Production) ||
                        !roundtrip.Ai.DeferredOwners.SequenceEqual(continuation.Ai.DeferredOwners) ||
                        !roundtrip.Ai.HasPriorRequests || resumed.Growth.PendingQuantity!=game.Player.Growth.PendingQuantity ||
                        hasher.Compute(restored.Session.Current)!=continuation.OpeningHash)
                        throw new InvalidOperationException("Player continuation did not preserve pending production or AI planning history.");
                    // An invalid opening must reject without advancing either branch.
                    bool wrongOpeningRejected=false;
                    try
                    {
                        SuefPlayerSession.RestoreContinuation(restored.Session,config.Human,config.Ai,
                            continuation with {Owner=new CivilizationId(2UL)});
                    }
                    catch(System.IO.InvalidDataException) { wrongOpeningRejected=true; }
                    if(!wrongOpeningRejected) throw new InvalidOperationException("Wrong continuation owner was accepted.");
                    game.Player.Advance();
                    _advance.EmitSignal(Button.SignalName.Pressed);
                    if(_state.Turn!=3UL || _turn.Text!="3")
                        throw new InvalidOperationException("Loaded native session did not advance.");
                    if(game.Session.Accepted.Count!=3 || restored.Session.Accepted.Count!=3 ||
                        hasher.Compute(game.Session.Current)!=hasher.Compute(restored.Session.Current) ||
                        !game.Session.Accepted[^1].Witness.OccupationOrders.Any(o=>o.Worker==worker && o.Occupation==choice.Occupation && o.Commodity==choice.Commodity) ||
                        game.Player.Snapshot().PendingProduction.Count!=0 || resumed.Snapshot().PendingProduction.Count!=0)
                        throw new InvalidOperationException("Restored player diverged on the next accepted turn.");
                    GD.Print("GA_SUEF_RECJ4C1_PASS pending_production=true ai_history=true next_turn_hash=true wrong_owner_rejected=true");
                }
            }
            if(candidate && viableFounders) GD.Print($"GA_SUEF_RECJ6C1C_PASS turns=2 recipe={_candidateGame!.Recipe.Version} candidate=true");
            else if(candidate) GD.Print("GA_SUEF_RECD10_PASS turns=2 candidate=true d2_parity=true experimental=true");
            if(sustainability)
                GD.Print("GA_SUEF_RECC7B_PASS turns=2 integrated=true actual_dialog=true");
            if(minerals)
                GD.Print("GA_SUEF_RECA5C_PASS turns=2 minerals=true nutrition=true native_callback=true report=true");
            else GD.Print("GA_SUEF_RECA4B_PASS turns=2 default_profile=true own_h=true native_callback=true");
            if(baseline)
            {
                for(ulong turn=3;turn<=12;turn++)
                {
                    if(paidGrowth && turn==6UL)
                    {
                        var before=_state.CashScaled;
                        if(_state.Turn!=5UL || !_player.Growth.CanAddOne || _buy.Disabled ||
                            _player.Growth.LifetimePurchases!=0UL ||
                            _player.Growth.NextPrice.ExactMoneyMicro!=1_000_000UL)
                            throw new InvalidOperationException("Expected D2 funded growth opening unavailable.");
                        _buy.EmitSignal(Button.SignalName.Pressed);
                        if(_state.CashScaled!=before || _state.Workers.Count!=1 ||
                            _player.Growth.PendingQuantity!=1UL ||
                            _player.Growth.PendingMoneyMicro!=1_000_000UL)
                            throw new InvalidOperationException("Purchase draft mutated accepted opening.");
                        GD.Print($"GA_SUEF_RECD3_ORDER opening=5 cash_scaled={before} quantity=1 price_micro=1000000");
                    }
                    if(specialization && turn==7UL)
                    {
                        var parent=_state.Workers.Single(w=>w.Worker.Value==1UL);
                        var newborn=_state.Workers.Single(w=>w.Worker!=parent.Worker);
                        var before=_state.CashScaled;
                        if(_state.Turn!=6UL || parent.Occupation!=PhysicalWorkerOccupation.Agriculture ||
                            !_player.ProductionChoices(newborn.Worker).Any(c=>c.Occupation==PhysicalWorkerOccupation.Agriculture&&c.Commodity==parent.Commodity))
                            throw new InvalidOperationException("Specialization control requires the local founder crop as a viable newborn choice.");
                        _player.QueueProduction(newborn.Worker,PhysicalWorkerOccupation.Agriculture,parent.Commodity);
                        Refresh();
                        if(_state.CashScaled!=before || _state.Workers.Count!=2 ||
                            _state.PendingProduction.Count!=1 || _state.PendingProduction[0].Worker!=newborn.Worker)
                            throw new InvalidOperationException("Specialization draft mutated accepted opening.");
                        GD.Print($"GA_SUEF_RECD4_ORDER opening=6 worker={newborn.Worker.Value} item={parent.Commodity.Value} cash_scaled={before}");
                    }
                    if(spatialExchange && turn==9UL)
                    {
                        var traveler=_state.Workers.Single(w=>w.Worker.Value!=1UL);
                        var before=_state.CashScaled;
                        if(_state.Turn!=8UL || before!=System.Numerics.BigInteger.Parse("14212545497540000"))
                            throw new InvalidOperationException("Expected D4 spatial exchange opening unavailable.");
                        // Deterministic adjacent known land, not an oracle for future output.
                        var choice=_player.GroundChoices(traveler.Worker)
                            .Where(c=>!c.IsCoastal&&!c.RiverBank.HasValue)
                            .OrderBy(c=>c.Neighbor.FineStrategicCellId.Value).First();
                        exchangeDestination=choice.Neighbor;
                        exchangeEdge=choice.Edge;
                        _player.QueueMove(traveler.Worker,choice.Neighbor);
                        Refresh();
                        if(_state.CashScaled!=before || _state.PendingMoves.Count!=1 ||
                            _state.Workers.Single(w=>w.Worker==traveler.Worker).Tile!=traveler.Tile)
                            throw new InvalidOperationException("Spatial exchange draft mutated accepted opening.");
                        GD.Print($"GA_SUEF_RECD8_ORDER opening=8 worker={traveler.Worker.Value} origin={traveler.Tile.FineStrategicCellId.Value} destination={choice.Neighbor.FineStrategicCellId.Value} cash_scaled={before}");
                    }
                    if(logisticsInvestment && turn==10UL)
                    {
                        var traveler=_state.Workers.Single(w=>w.Worker.Value!=1UL);
                        var resident=_state.Workers.Single(w=>w.Worker.Value==1UL);
                        var before=_state.CashScaled;
                        var previousReport=_player.EconomicReport();
                        var previousFreight=previousReport.Commodities.Aggregate(System.Numerics.BigInteger.Zero,
                            (sum,r)=>sum+r.DomesticIntertileFreightScaled);
                        if(_state.Turn!=9UL || before!=System.Numerics.BigInteger.Parse("9033289883085000") ||
                            previousFreight!=System.Numerics.BigInteger.Parse("5179255614455000") ||
                            traveler.Tile!=exchangeDestination || traveler.TravelDestination.HasValue ||
                            exchangeEdge is not { } edge || _state.OwnGroundProjects.Count!=0 ||
                            !_player.GroundChoices(traveler.Worker).Any(c=>c.Edge==edge&&c.Neighbor==resident.Tile&&
                                !c.IsCoastal&&!c.RiverBank.HasValue&&c.CanFund))
                            throw new InvalidOperationException("Expected D8 trading opening unavailable.");
                        _player.QueueGroundFunding(traveler.Worker,edge,logisticsMoneyMicro);
                        _player.QueueGroundWork(traveler.Worker,edge);
                        Refresh();
                        if(_state.CashScaled!=before || _state.PendingGroundFunding.Count!=1 ||
                            _state.PendingGroundWork.Count!=1 || _state.OwnGroundProjects.Count!=0)
                            throw new InvalidOperationException("Logistics draft mutated accepted opening.");
                        GD.Print($"GA_SUEF_RECD9_ORDER opening=9 worker={traveler.Worker.Value} money_micro={logisticsMoneyMicro} cash_scaled={before} prior_freight_scaled={previousFreight}");
                    }
                    if(productiveInvestment && turn==9UL)
                    {
                        var builder=_state.Workers.Single(w=>w.Worker.Value!=1UL);
                        var before=_state.CashScaled;
                        var target=new FoundationProductiveTarget(builder.Tile,FoundationProductiveActivity.Agriculture);
                        if(_state.Turn!=8UL || before!=System.Numerics.BigInteger.Parse("14212545497540000") ||
                            _state.OwnProductiveProjects.Count!=0 ||
                            !_player.ProductiveFundingChoices(builder.Worker).Contains(target))
                            throw new InvalidOperationException("Expected D4 stagnated investment opening unavailable.");
                        _player.QueueProductiveFunding(builder.Worker,target,investmentMicro);
                        _player.QueueProductiveWork(builder.Worker,target);
                        investmentTarget=target;
                        Refresh();
                        if(_state.CashScaled!=before || _state.PendingProductiveFunding.Count!=1 ||
                            _state.PendingProductiveWork.Count!=1 || _state.OwnProductiveProjects.Count!=0)
                            throw new InvalidOperationException("Investment draft mutated accepted opening.");
                        GD.Print($"GA_SUEF_RECD6_ORDER opening=8 worker={builder.Worker.Value} money_micro={investmentMicro} cash_scaled={before}");
                    }
                    _advance.EmitSignal(Button.SignalName.Pressed);
                    if(_state.Turn!=turn || _turn.Text!=turn.ToString())
                        throw new InvalidOperationException("Calibration baseline did not advance.");
                    if(specialization && turn==7UL &&
                        (!_state.Workers.All(w=>w.Occupation==PhysicalWorkerOccupation.Agriculture&&w.Commodity.Value==4U) ||
                            _state.PendingProduction.Count!=0))
                        throw new InvalidOperationException("Specialization order was not published at close 7.");
                    if(paidGrowth && turn>=6UL) RecordGrowth(_player.EconomicReport());
                    else RecordBaseline(_player.EconomicReport());
                }
                if(paidGrowth)
                {
                    var history=_player.EconomicReport().History;
                    if(logisticsInvestment)
                    {
                        var last=history[^1];
                        GD.Print($"GA_SUEF_RECD9_PASS turns=12 move_close=9 investment_close=10 population={last.Population} final_cash_scaled={last.CashScaled} final_operating_scaled={last.OperatingResultScaled} surviving_micro={last.SurvivingCapitalMicro} cumulative_loss_micro={last.CumulativeCapitalLossMicro} diagnostic_only=true");
                    }
                    else if(spatialExchange)
                    {
                        var last=history[^1];
                        var traveler=_state.Workers.Single(w=>w.Worker.Value!=1UL);
                        GD.Print($"GA_SUEF_RECD8_PASS turns=12 purchase_close=6 move_close=9 population={last.Population} final_cash_scaled={last.CashScaled} final_operating_scaled={last.OperatingResultScaled} arrived={(traveler.Tile==exchangeDestination&&!traveler.TravelDestination.HasValue?1:0)} diagnostic_only=true");
                    }
                    else if(productiveInvestment)
                    {
                        var last=history[^1];
                        GD.Print($"GA_SUEF_RECD6_PASS turns=12 purchase_close=6 investment_close=9 population={last.Population} final_cash_scaled={last.CashScaled} final_operating_scaled={last.OperatingResultScaled} surviving_micro={last.SurvivingCapitalMicro} cumulative_loss_micro={last.CumulativeCapitalLossMicro} diagnostic_only=true");
                    }
                    else if(specialization)
                    {
                        var specialized=_state.Workers.Count(w=>w.Occupation==PhysicalWorkerOccupation.Agriculture&&w.Commodity.Value==4U);
                        GD.Print($"GA_SUEF_RECD4_PASS turns=12 purchase_close=6 specialization_close=7 population={history[^1].Population} final_cash_scaled={history[^1].CashScaled} final_operating_scaled={history[^1].OperatingResultScaled} final_founder_crop_workers={specialized} diagnostic_only=true");
                    }
                    else GD.Print($"GA_SUEF_RECD3_PASS turns=12 purchase_close=6 population={history[^1].Population} final_cash_scaled={history[^1].CashScaled} final_operating_scaled={history[^1].OperatingResultScaled} next_purchase_micro={_player.Growth.NextPrice.ExactMoneyMicro} diagnostic_only=true");
                }
                else GD.Print("GA_SUEF_RECD1_PASS turns=12 passive_founder=true exact_cash=true exact_goods=true diagnostic_only=true");
                if(cropSensitivity && !paidGrowth)
                {
                    var history=_player.EconomicReport().History;
                    var positive=history.Count(r=>r.OperatingResultScaled.Sign>0);
                    GD.Print($"GA_SUEF_RECD2_PASS turns=12 positive_operating_turns={positive} final_cash_scaled={history[^1].CashScaled} final_h_micro={_state.Workers.Single().HumanEfficiencyMicro} affordable={(_player.Growth.CanAddOne?1:0)} diagnostic_only=true");
                }
            }
            GetTree().Quit();
        }
        catch(Exception e) { Fail(e); }
    }

    // Extend the existing native GUI scenario, not the economic fixture.
    // Synthetic presentation text must never enter the player session.
    private async Task AssertConstructionDialogLayout(AcceptDialog dialog,Label readout)
    {
        if(readout.GetParent().GetParent() is not ScrollContainer scroll ||
            scroll.GetParent()!=dialog)
            throw new InvalidOperationException("Construction content lacks a bounded scroll viewport.");
        // Allow the initial width-dependent layout and compact fit to settle.
        for(int frame=0;frame<4;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        var body=(VBoxContainer)readout.GetParent();
        float unused=scroll.Size.Y-body.GetCombinedMinimumSize().Y;
        if(unused>40f)
            throw new InvalidOperationException("Short construction dialog retains excessive unused height.");
        var compactSize=dialog.Size;
        var original=readout.Text;
        try
        {
            readout.Text=string.Join("\n",Enumerable.Repeat("Project funding | work progress | surviving capital",80));
            for(int frame=0;frame<3;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var available=GetViewport().GetVisibleRect().Size;
            var bar=scroll.GetVScrollBar();
            if(dialog.Size.X>available.X+1 || dialog.Size.Y>available.Y+1 ||
                scroll.Size.X<=0 || scroll.Size.Y<=0 || bar.MaxValue<=bar.Page ||
                dialog.Size!=compactSize)
                throw new InvalidOperationException("Long construction content does not scroll inside the stable viewport.");
            scroll.ScrollVertical=(int)Math.Max(0,bar.MaxValue-bar.Page);
            if(scroll.ScrollVertical<=0)
                throw new InvalidOperationException("Construction content cannot be scrolled.");
        }
        finally
        {
            readout.Text=original;
            scroll.ScrollVertical=0;
        }
        for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    }

    private async void RunSmoke()
    {
        try
        {
            for(int frame=0;frame<3;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var unitRect=_column.Unit.GetGlobalRect();
            var contextRect=_column.Context.GetGlobalRect();
            if(unitRect.Size.Y<GaOperationalColumnLayout.SelectionHeight ||
                contextRect.Size.Y<GaOperationalColumnLayout.SelectionHeight ||
                _column.Planet.IsVisibleInTree() ||
                _canvas.GetGlobalRect().End.X>unitRect.Position.X+1f)
                throw new InvalidOperationException("Map and stable column overlap or have invalid dimensions.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.Escape});
            for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            _column.Unit.AssertNeutralSelectionShell();
            _column.Context.AssertNeutralSelectionShell();
            if(_column.Unit.GetGlobalRect()!=unitRect || _column.Context.GetGlobalRect()!=contextRect ||
                _column.Planet.IsVisibleInTree())
                throw new InvalidOperationException("Selection changed fixed layout.");
            var own=Project().Tiles.Single(t=>t.Tile.State.Tile==_state.Workers[0].Tile);
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=own.Center});
            OnMapGuiInput(new InputEventMouseButton {Pressed=false,ButtonIndex=MouseButton.Left,Position=own.Center});
            if(!_actorSelected || _column.Unit.IsNeutral || _column.Context.IsNeutral || _state.PendingMoves.Count!=0)
                throw new InvalidOperationException("Unit re-selection did not restore original slots.");
            if(!ReferenceEquals(_unitPortrait.Texture,GaEntityArt.WorkerFor(_state.Owner.Value)) ||
                !ReferenceEquals(_terrainPortrait.Texture,GaSuefTerrainArt.Read(own.Tile.State.Terrain)))
                throw new InvalidOperationException("Original portrait mapping failed.");
            // Previously the smoke checked only slot rectangles, not the
            // selected card's children. Verify actual interactive bounds.
            for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var slotBounds=_column.Unit.GetGlobalRect().Grow(1f);
            var viewportBounds=new Rect2(Vector2.Zero,GetViewportRect().Size).Grow(1f);
            foreach(var control in new Control[]{_productionMenu,_investment,_unitDetails,_unitPortrait,_workers,_move,_cancelMove})
                if(!control.IsVisibleInTree() || !slotBounds.Encloses(control.GetGlobalRect()) ||
                    !viewportBounds.Encloses(control.GetGlobalRect()))
                    throw new InvalidOperationException($"Unit action outside visible slot: {control.Name} {control.GetGlobalRect()} vs {slotBounds}");
            var clickFocus=_navigation.Center(NorthAxis);
            var clickPoint=Project().Tiles.Single(t=>t.Tile.State.Tile==_state.Workers[0].Tile).Center;
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=clickPoint});
            OnMapGuiInput(new InputEventMouseButton {Pressed=false,ButtonIndex=MouseButton.Left,Position=clickPoint});
            OnMapGuiInput(new InputEventMouseMotion {Position=clickPoint+new Vector2(40,20),Relative=new Vector2(40,20)});
            if(_dragging || _navigation.Center(NorthAxis).DistanceSquaredTo(clickFocus)>1e-10f)
                throw new InvalidOperationException("Simple click followed by hover moved camera.");
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=clickPoint});
            OnMapGuiInput(new InputEventMouseMotion {Position=clickPoint+new Vector2(40,20),Relative=new Vector2(40,20)});
            if(_dragging || _navigation.Center(NorthAxis).DistanceSquaredTo(clickFocus)>1e-10f)
                throw new InvalidOperationException("Lost release caused phantom drag.");
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=clickPoint});
            ResetMapPointer();
            if(_dragging) throw new InvalidOperationException("Pointer reset failed.");
            GD.Print("GA_SUEF_LAB17_UX_PASS controls_inside=true click_stable=true lost_release=true reset=true");
            GaSuefTerrainArt.AssertCatalog();
            var inspectionBefore=_state;
            _unitDetails.EmitSignal(Button.SignalName.Pressed);
            if(!_inspector.Visible || _inspector.Title!="Worker details" ||
                !_inspector.DialogText.Contains($"Worker: {_selected.Value}") ||
                !_inspector.DialogText.Contains("Pending movement: None"))
                throw new InvalidOperationException("Worker inspector failed.");
            // Global game shortcuts must not advance while inspecting.
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.E});
            _inspector.Hide();
            _terrainDetails.EmitSignal(Button.SignalName.Pressed);
            if(!_inspector.Visible || _inspector.Title!="Terrain details" ||
                !_inspector.DialogText.Contains($"Terrain: {own.Tile.State.Terrain}") ||
                !_inspector.DialogText.Contains("Own workers present: 1"))
                throw new InvalidOperationException("Terrain inspector failed.");
            _inspector.Hide();
            if(!ReferenceEquals(inspectionBefore,_state) || _player.Snapshot().Turn!=inspectionBefore.Turn ||
                !_player.Snapshot().PendingMoves.SequenceEqual(inspectionBefore.PendingMoves))
                throw new InvalidOperationException("Inspector changed the player state.");

            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.Tab});
            if(_column.Visible) throw new InvalidOperationException("Panel toggle failed.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.Tab});
            for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_column.Visible || _column.Unit.GetGlobalRect()!=unitRect || _column.Context.GetGlobalRect()!=contextRect ||
                _column.Planet.IsVisibleInTree() || _turn.Text!="0" || _population.Text!="1" || _treasury.Text!="0")
                throw new InvalidOperationException("Restored shell or authoritative opening metrics failed.");
            if(_state.Turn!=0 || _state.Workers.Count!=1 || _buy.Disabled==false ||
                _map.Tiles.Count==0 || Project().Tiles.Count==0)
                throw new InvalidOperationException("Invalid initial scene.");
            var initial=_state;
            var center=_navigation.Center(NorthAxis);
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.M});
            if(!_atlas || _navigation.Center(NorthAxis).DistanceSquaredTo(center)>1e-10f ||
                _state.Turn!=initial.Turn || _state.CashScaled!=initial.CashScaled ||
                !_state.Tiles.SequenceEqual(initial.Tiles) || !_state.Workers.SequenceEqual(initial.Workers) ||
                _state.PendingMoves.Count!=0 || Project().Tiles.Count==0)
                throw new InvalidOperationException("Atlas mode changed focus or authority.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.M});
            if(_atlas || _navigation.Center(NorthAxis).DistanceSquaredTo(center)>1e-10f)
                throw new InvalidOperationException("Tactical return changed geographic focus.");
            var dragOrigin=Project().Origin;
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=dragOrigin});
            OnMapGuiInput(new InputEventMouseMotion {Position=dragOrigin+new Vector2(24,12),Relative=new Vector2(24,12),ButtonMask=MouseButtonMask.Left});
            OnMapGuiInput(new InputEventMouseButton {Pressed=false,ButtonIndex=MouseButton.Left,Position=dragOrigin+new Vector2(24,12)});
            if(_navigation.Center(NorthAxis).DistanceSquaredTo(center)<=1e-10f || _state.PendingMoves.Count!=0 ||
                _state.Turn!=0 || _state.CashScaled!=initial.CashScaled)
                throw new InvalidOperationException("Drag did not remain presentation-only.");
            FocusSelected();
            var openingWorker=_state.Workers.Single(w=>w.Worker==_selected);
            if(_productionChoices.Count==0) throw new InvalidOperationException("No viable alternative production in QA opening.");
            var chosen=_productionChoices[0];
            var openingCash=_state.CashScaled;
            _productionMenu.GetPopup().EmitSignal(PopupMenu.SignalName.IdPressed,1L);
            if(_state.PendingProduction.Count!=1 || _state.Workers.Single(w=>w.Worker==_selected)!=openingWorker ||
                _state.CashScaled!=openingCash || !_move.Disabled ||
                _unitReadout.Text!=$"{ItemReading(chosen.Commodity)} (pending)" ||
                !_unitReadout.TooltipText.Contains($"Committed activity: {CommittedWorkerActivity(openingWorker)}"))
                throw new InvalidOperationException("Production draft preview or committed state failed.");
            _orders.EmitSignal(Button.SignalName.Pressed);
            if(!_ordersReadout.Text.Contains("Production orders: 1"))
                throw new InvalidOperationException("Production summary missing.");
            _ordersDialog.Hide();
            _productionMenu.GetPopup().EmitSignal(PopupMenu.SignalName.IdPressed,0L);
            if(_state.PendingProduction.Count!=0 || _move.Disabled || _unitReadout.Text!=CommittedWorkerActivity(openingWorker))
                throw new InvalidOperationException("Cancel production did not restore activity and movement.");
            _productionMenu.GetPopup().EmitSignal(PopupMenu.SignalName.IdPressed,1L);
            _advance.EmitSignal(Button.SignalName.Pressed);
            var changedWorker=_state.Workers.Single(w=>w.Worker==_selected);
            if(changedWorker.Occupation!=chosen.Occupation || changedWorker.Commodity!=chosen.Commodity ||
                changedWorker.Tile!=openingWorker.Tile || _state.PendingProduction.Count!=0 ||
                _unitReadout.Text!=ItemReading(chosen.Commodity))
                throw new InvalidOperationException("Native production change did not publish.");
            if(_state.Turn!=1 || _state.CashScaled.Sign<=0 || _buy.Disabled)
                throw new InvalidOperationException("First real close or purchase eligibility missing.");
            _buy.EmitSignal(Button.SignalName.Pressed);
            if(_player.Growth.PendingQuantity!=1UL) throw new InvalidOperationException("Purchase callback failed.");
            var draftCash=_state.CashScaled;
            var lifetimeBefore=_player.Growth.LifetimePurchases;
            // Menu is modal and never a command boundary. Test against a
            // real outstanding purchase draft rather than an empty opening.
            var menuFocus=_navigation.Center(NorthAxis);
            var menuSelection=_selected;
            var menuReport=_player.EconomicReport();
            _menu.EmitSignal(Button.SignalName.Pressed);
            if(!_sessionMenu.Visible || !_sessionMenu.DialogText.Contains("Turn 1") ||
                !_sessionMenu.DialogText.Contains("Save / load"))
                throw new InvalidOperationException("Session menu unavailable.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.E});
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.M});
            _exitLab.EmitSignal(Button.SignalName.Pressed);
            if(!_exitConfirm.Visible || _sessionMenu.Visible || !_exitConfirm.DialogText.Contains("will be lost"))
                throw new InvalidOperationException("Exit confirmation unavailable.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.E});
            _exitConfirm.GetCancelButton().EmitSignal(Button.SignalName.Pressed);
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.E});
            for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(_returningToMenu || _exitConfirm.Visible || !_sessionMenu.Visible)
                throw new InvalidOperationException("Cancel exit did not return to menu.");
            _sessionMenu.GetOkButton().EmitSignal(Button.SignalName.Pressed);
            if(_sessionMenu.Visible || _state.Turn!=1UL || _state.CashScaled!=draftCash ||
                _player.Growth.PendingQuantity!=1UL || _player.Growth.LifetimePurchases!=lifetimeBefore ||
                _selected!=menuSelection || _atlas ||
                _navigation.Center(NorthAxis).DistanceSquaredTo(menuFocus)>1e-10f ||
                !ReferenceEquals(menuReport,_player.EconomicReport()))
                throw new InvalidOperationException("Menu changed accepted opening, drafts or navigation.");
            GD.Print("GA_SUEF_LAB16B_MENU_PASS resume=true modal=true exit_cancel=true drafts_preserved=true");
            _orders.EmitSignal(Button.SignalName.Pressed);
            if(!_ordersDialog.Visible || !_ordersReadout.Text.Contains("Worker purchases: 1") ||
                !_ordersReadout.Text.Contains($"Quoted purchase cost: {FormatMicro(_player.Growth.PendingMoneyMicro)}") ||
                _remove.Disabled || _cancelPurchases.Disabled)
                throw new InvalidOperationException("Native pending purchase display failed.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.E});
            _remove.EmitSignal(Button.SignalName.Pressed);
            if(_player.Growth.PendingQuantity!=0UL || !_remove.Disabled || !_cancelPurchases.Disabled)
                throw new InvalidOperationException("Remove purchase callback failed.");
            _ordersDialog.Hide();
            _buy.EmitSignal(Button.SignalName.Pressed);
            _orders.EmitSignal(Button.SignalName.Pressed);
            _cancelPurchases.EmitSignal(Button.SignalName.Pressed);
            if(_player.Growth.PendingQuantity!=0UL || _state.Turn!=1 ||
                _state.CashScaled!=draftCash || _player.Growth.LifetimePurchases!=lifetimeBefore ||
                !_ordersReadout.Text.Contains("Worker purchases: 0"))
                throw new InvalidOperationException("Cancel purchases changed committed state.");
            _ordersDialog.Hide();
            _buy.EmitSignal(Button.SignalName.Pressed);
            _investment.EmitSignal(Button.SignalName.Pressed);
            if(!_investmentDialog.Visible || _fundChoices.Count==0 || _fund.Disabled)
                throw new InvalidOperationException("Productive investment dialog unavailable.");
            await AssertConstructionDialogLayout(_investmentDialog,_investmentReadout);
            var fundedTarget=_fundChoices[0];
            _fundAmount.Text="0.000001";
            _fund.EmitSignal(Button.SignalName.Pressed);
            if(!_map.ProductiveAssets.Any(a=>a.Phase==SuefInfrastructurePhase.Draft && a.Target==fundedTarget))
                throw new InvalidOperationException("Productive draft map projection missing.");
            if(_state.PendingProductiveFunding.Count!=1 || _state.OwnProductiveProjects.Count!=0 ||
                _state.CashScaled!=draftCash || _player.Growth.PendingQuantity!=1UL)
                throw new InvalidOperationException("Investment draft changed committed state or purchases.");
            _queueWork.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveWork.Count!=1 || !_move.Disabled || _state.CashScaled!=draftCash ||
                _unitReadout.Text!=$"Build: {ProductiveName(fundedTarget)} (pending)")
                throw new InvalidOperationException("Work draft preview failed or changed committed cash.");
            _cancelWork.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveWork.Count!=0 || _move.Disabled ||
                _unitReadout.Text!=CommittedWorkerActivity(_state.Workers.Single(w=>w.Worker==_selected)))
                throw new InvalidOperationException("Work cancel did not restore activity.");
            _queueWork.EmitSignal(Button.SignalName.Pressed);
            _cancelFunding.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveWork.Count!=0 || _state.PendingProductiveFunding.Count!=0 || _player.Growth.PendingQuantity!=1UL)
                throw new InvalidOperationException("Investment cancel failed.");
            _fund.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveFunding.Count!=1) throw new InvalidOperationException("Investment requeue failed.");
            _investmentDialog.Hide();
            // Exercise an actual native map click on a neighboring land
            // polygon. Boundary identity proves adjacency, not route cost.
            var view=Project();
            var source=view.Tiles.Single(t=>t.Tile.State.Tile==_state.Workers[0].Tile);
            var target=view.Tiles.FirstOrDefault(t=>t.Tile.State.Tile!=source.Tile.State.Tile &&
                SuefTacticalMovementRules.EntryEffort(t.Tile.State.Terrain).HasValue &&
                t.Tile.Boundary.Intersect(source.Tile.Boundary).Count()==2);
            if(target is null) throw new InvalidOperationException("No visible land neighbor.");
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=target.Center});
            OnMapGuiInput(new InputEventMouseButton {Pressed=false,ButtonIndex=MouseButton.Left,Position=target.Center});
            if(_state.PendingMoves.Count!=0 || _selectedTile!=target.Tile.State.Tile)
                throw new InvalidOperationException("Selection must not schedule movement.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.G});
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Right,Position=target.Center});
            if(_state.PendingMoves.Count!=1 ||
                _unitReadout.Text!=$"Move → {target.Tile.State.Tile.FineStrategicCellId.Value} (pending)")
                throw new InvalidOperationException("Map move callback or activity preview failed.");
            _orders.EmitSignal(Button.SignalName.Pressed);
            if(!_ordersReadout.Text.Contains("Movement orders: 1") ||
                !_ordersReadout.Text.Contains($"Worker {_selected.Value}:"))
                throw new InvalidOperationException("Movement order summary failed.");
            _ordersDialog.Hide();
            _cancelMove.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingMoves.Count!=0 || _player.Growth.PendingQuantity!=1UL ||
                _state.CashScaled!=draftCash || _state.Turn!=1 ||
                _unitReadout.Text!=CommittedWorkerActivity(_state.Workers.Single(w=>w.Worker==_selected)))
                throw new InvalidOperationException("Cancel move did not restore activity and preserve committed state.");
            _UnhandledKeyInput(new InputEventKey {Pressed=true,Keycode=Key.G});
            OnMapGuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Right,Position=target.Center});
            if(_state.PendingMoves.Count!=1) throw new InvalidOperationException("Requeue after cancellation failed.");
            _unitDetails.EmitSignal(Button.SignalName.Pressed);
            if(!_inspector.DialogText.Contains($"Pending movement: {target.Tile.State.Tile.FineStrategicCellId.Value}"))
                throw new InvalidOperationException("Inspector did not reflect queued movement.");
            _inspector.Hide();
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=2 || _state.Workers.Count!=2 || _state.PendingMoves.Count!=0 ||
                _player.Growth.LifetimePurchases!=1UL || _player.Growth.PendingQuantity!=0UL ||
                !_state.Workers.Any(w=>w.Worker==_selected && w.Tile==target.Tile.State.Tile))
                throw new InvalidOperationException("Verified second close failed.");
            if(_turn.Text!="2" || _population.Text!="2" || _treasury.Text!=FormatMicro(_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro))
                throw new InvalidOperationException("Committed metrics did not refresh.");
            if(!_ordersReadout.Text.Contains("Worker purchases: 0") || !_ordersReadout.Text.Contains("Movement orders: 0"))
                throw new InvalidOperationException("Published orders did not clear.");
            var funded=_state.OwnProductiveProjects.Single();
            if(funded.Target!=fundedTarget || funded.Target.Node!=source.Tile.State.Tile ||
                funded.FundedMoneyMicro!=1UL || funded.IsActivated || funded.CompletedWorkMicro!=0UL ||
                _state.PendingProductiveFunding.Count!=0)
                throw new InvalidOperationException("Funded project did not publish as inactive capital.");
            if(!_map.ProductiveAssets.Any(a=>a.Target==funded.Target && a.Phase==SuefInfrastructurePhase.Funded))
                throw new InvalidOperationException("Funded map projection missing.");
            GD.Print("GA_SUEF_LAB14B1_FUND_PASS native=true deferred=true purchase_compatible=true inactive=true");
            GD.Print("GA_SUEF_LAB14A_PRODUCTION_PASS native=true local=true deferred=true cancel=true");
            GD.Print("GA_SUEF_LAB13E_ORDERS_PASS native=true cancel=true deferred=true cleared=true");
            GD.Print("GA_SUEF_LAB13D_INSPECT_PASS owner_projection=true read_only=true pending=true");
            GD.Print("GA_SUEF_LAB13C_ART_PASS discrete=true original_portraits=true glyphs=true cached=true");
            GD.Print("GA_SUEF_LAB13B_SHELL_PASS fixed_slots=true neutral=true map_separate=true panels=true own_metrics=true");
            GD.Print("GA_SUEF_LAB13A_NAV_PASS modes=true focus_preserved=true drag_read_only=true selection_read_only=true armed_move=true");
            GD.Print("GA_SUEF_LAB_PASS turn=2 workers=2 canonical=true scene=true");
            // Reuse the same world and accepted opening. Exercise same-turn
            // funding and actual work without dropping the earlier two-turn gate.
            _investment.EmitSignal(Button.SignalName.Pressed);
            if(_fundChoices.Count==0 || _fund.Disabled)
                throw new InvalidOperationException("No local target for same-turn build.");
            var newTarget=_fundChoices[_fundActivity.Selected];
            _fundAmount.Text="0.000001";
            _fund.EmitSignal(Button.SignalName.Pressed);
            var workIndex=_workChoices.ToList().IndexOf(newTarget);
            if(workIndex<0) throw new InvalidOperationException("Draft project not available for work.");
            _workTarget.Select(workIndex);
            _queueWork.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingProductiveWork.Count!=1 || _state.PendingProductiveFunding.Count!=1)
                throw new InvalidOperationException("Same-turn funding and work not queued.");
            _investmentDialog.Hide();
            _advance.EmitSignal(Button.SignalName.Pressed);
            var activated=_state.OwnProductiveProjects.Single(p=>p.Target==newTarget);
            if(_state.Turn!=3 || !activated.IsActivated || !activated.IsComplete ||
                activated.FundedMoneyMicro!=1UL || _state.PendingProductiveWork.Count!=0 ||
                _state.PendingProductiveFunding.Count!=0)
                throw new InvalidOperationException("Native same-turn productive work did not activate.");
            GD.Print("GA_SUEF_LAB14B2_WORK_PASS native=true same_turn=true cancel=true activated=true");
            _investment.EmitSignal(Button.SignalName.Pressed);
            _groundOpen.EmitSignal(Button.SignalName.Pressed);
            int groundIndex=_groundChoices.ToList().FindIndex(c=>!c.IsCoastal && !c.RiverBank.HasValue && c.CanFund);
            if(!_groundDialog.Visible || groundIndex<0)
                throw new InvalidOperationException("Known ground funding unavailable.");
            await AssertConstructionDialogLayout(_groundDialog,_groundReadout);
            GD.Print("GA_SUEF_RECE3_DIALOG_PASS bounded=true scroll=true productive=true logistics=true");
            GD.Print("GA_SUEF_RECG2_DIALOG_PASS compact=true overflow=true stable=true");
            _groundEdge.Select(groundIndex);
            UpdateGroundButtons();
            if(_groundFund.Disabled || !_groundEdge.GetItemText(groundIndex).StartsWith("Ground |"))
                throw new InvalidOperationException("Ground edge type display failed.");
            var edge=_groundChoices[_groundEdge.Selected].Edge;
            var previewState=_state;
            var centerBeforePreview=_navigation.Center(NorthAxis);
            var preview=GroundPreviewView();
            if(preview is null || SelectedGroundChoice() is not { } selectedPreview ||
                selectedPreview.Edge!=edge || !TryGroundBoundary(preview,selectedPreview,out var edgeFrom,out var edgeTo) ||
                edgeFrom==edgeTo)
                throw new InvalidOperationException("Selected edge preview lacks exact shared boundary.");
            int alternate=_groundChoices.ToList().FindIndex(c=>c.Edge!=edge);
            if(alternate<0) throw new InvalidOperationException("Expected alternate known edge in GUI fixture.");
            _groundEdge.Select(alternate);
            _groundEdge.EmitSignal(OptionButton.SignalName.ItemSelected,(long)alternate);
            if(SelectedGroundChoice() is not { } nextPreview || nextPreview.Edge==edge ||
                !TryGroundBoundary(preview,nextPreview,out var nextFrom,out var nextTo) ||
                (nextFrom==edgeFrom&&nextTo==edgeTo)||(nextFrom==edgeTo&&nextTo==edgeFrom) ||
                !ReferenceEquals(previewState,_state) || _navigation.Center(NorthAxis)!=centerBeforePreview)
                throw new InvalidOperationException("Edge preview selection must remain read-only and change geometry.");
            _groundEdge.Select(groundIndex);
            _groundEdge.EmitSignal(OptionButton.SignalName.ItemSelected,(long)groundIndex);
            GD.Print("GA_SUEF_RECE1_EDGE_PASS native_geometry=true selection=true read_only=true camera_preserved=true");
            var cashBeforeGround=_state.CashScaled;
            _groundAmount.Text="0.000001";
            _groundFund.EmitSignal(Button.SignalName.Pressed);
            _groundAssign.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingGroundFunding.Count!=1 || _state.PendingGroundWork.Count!=1 ||
                _state.CashScaled!=cashBeforeGround || !_move.Disabled ||
                _orders.Text!="Orders (2)" || !_ordersReadout.Text.Contains("Edge funding: 1 | Edge work: 1") ||
                !_ordersReadout.Text.Contains(EdgeOrderName(edge,null)) ||
                _unitReadout.Text!=$"Build: edge {edge.FineStrategicEdgeId.Value} (pending)")
                throw new InvalidOperationException("Ground draft or activity preview failed.");
            _groundCancel.EmitSignal(Button.SignalName.Pressed);
            if(_state.PendingGroundFunding.Count!=0 || _state.PendingGroundWork.Count!=0 || _move.Disabled ||
                _orders.Text!="Orders (0)" || !_ordersReadout.Text.Contains("Edge funding: 0 | Edge work: 0") ||
                _unitReadout.Text!=CommittedWorkerActivity(_state.Workers.Single(w=>w.Worker==_selected)))
                throw new InvalidOperationException("Ground cancel did not clear dependent work and restore activity.");
            GD.Print("GA_SUEF_RECG1_ACTIVITY_PASS production=true movement=true productive_work=true ground_work=true cancellation=true");
            _groundFund.EmitSignal(Button.SignalName.Pressed);
            _groundAssign.EmitSignal(Button.SignalName.Pressed);
            _groundDialog.Hide();
            _advance.EmitSignal(Button.SignalName.Pressed);
            var ground=_state.OwnGroundProjects.Single(p=>p.Edge==edge && !p.SuefRiverBank.HasValue);
            if(_state.Turn!=4 || !ground.IsActivated || !ground.IsComplete ||
                ground.FundedMoneyMicro!=1UL || _state.PendingGroundFunding.Count!=0 || _state.PendingGroundWork.Count!=0)
                throw new InvalidOperationException("Native ground project did not activate.");
            if(!_map.ProductiveAssets.Any(a=>a.Target==activated.Target && a.Phase==SuefInfrastructurePhase.Active) ||
                !_map.EdgeAssets.Any(a=>a.Edge==edge && !a.RiverBank.HasValue && a.Phase==SuefInfrastructurePhase.Active))
                throw new InvalidOperationException("Activated infrastructure map projection missing.");
            for(int frame=0;frame<2;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            _economy.EmitSignal(Button.SignalName.Pressed);
            if(!_economyDialog.Visible || _report?.History.Count!=4 ||
                _report.History[^1].CashScaled!=_state.CashScaled || _report.Commodities.Count!=8 ||
                !_economySummary.Text.Contains("Turn 4") ||
                !HasEconomicMetric("Operating result (booked)") ||
                !HasEconomicMetric("Surviving capital") ||
                _report.History[^1].SurvivingCapitalMicro!=2UL ||
                _report.History[^1].MaintenanceSettled)
                throw new InvalidOperationException("Accepted economic report missing.");
            if(ReportMicro(0)!="0" || ReportMicro(-1234567890)!="-1,234.56789" ||
                ReportMicro(1)!="0.000001" ||
                MoneyReading(GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)!="0.000001" ||
                ChartMoneyReading((System.Numerics.BigInteger)GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*1_000_000_000_000_000L)!="1.00e9" ||
                MoneyReading(GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*2+1)!="0.000002")
                throw new InvalidOperationException("Economic display scale or sign mismatch.");
            for(int frame=0;frame<3;frame++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var overviewScroll=(ScrollContainer)_economySummary.GetParent().GetParent();
            var overviewBar=overviewScroll.GetVScrollBar();
            var availableEconomyHeight=GetViewport().GetVisibleRect().Size.Y;
            // At normal desktop heights the standard overview must fit. On
            // smaller viewports the existing scroll fallback remains valid.
            if(availableEconomyHeight>=760f && overviewBar.MaxValue>overviewBar.Page+1f)
                throw new InvalidOperationException("Normal economic overview requires unnecessary vertical scrolling.");
            var economyState=_state;
            var economyReport=_report;
            if(_economyTabs.GetTabCount()!=3 || _economyTabs.CurrentTab!=0 ||
                !_economyTable.GetChildren().OfType<GridContainer>().Any(g=>g.GetChildCount()==7*(_report.Commodities.Count+1)))
                throw new InvalidOperationException("Economic overview or separate commodity table missing.");
            _economyTabs.CurrentTab=1;
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_economyTable.IsVisibleInTree() || _economySummary.IsVisibleInTree())
                throw new InvalidOperationException("Commodity tab did not isolate its content.");
            _economyTabs.CurrentTab=2;
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!_maintenanceTable.IsVisibleInTree() || _economyTable.IsVisibleInTree() ||
                !ReferenceEquals(economyState,_state) || !ReferenceEquals(economyReport,_report))
                throw new InvalidOperationException("Maintenance tab changed report or player state.");
            _economyDialog.Hide();
            GD.Print("GA_SUEF_RECE4_REPORT_PASS tabs=true separate=true read_only=true");
            GD.Print("GA_SUEF_RECE5_FORMAT_PASS scale=true sign=true micro=true chart_compact=true");
            GD.Print("GA_SUEF_RECG3_PANEL_PASS metrics=true formatting=true separate=true");
            if(_orders.Text!="Orders (0)" || !_ordersReadout.Text.Contains("Edge funding: 0 | Edge work: 0"))
                throw new InvalidOperationException("Published orders not cleared from summary.");
            _orders.EmitSignal(Button.SignalName.Pressed);
            if(!_ordersDialog.Visible || _ordersReadout.GetParent() is not ScrollContainer)
                throw new InvalidOperationException("Scrollable orders dialog unavailable.");
            _ordersDialog.Hide();
            GD.Print("GA_SUEF_LAB16C_ORDERS_PASS complete_count=true exact_edge=true scroll=true clear=true");
            GD.Print("GA_SUEF_LAB16A_ECONOMY_PASS accepted=true owner=true read_only=true");
            GD.Print("GA_SUEF_LAB14D_MAP_PASS draft=true funded=true active=true native_geometry=true");
            GD.Print("GA_SUEF_LAB14C1_GROUND_PASS native=true same_turn=true cancel=true activated=true");
            GetTree().Quit();
        }
        catch(Exception e) { Fail(e); }
    }

    private void Fail(Exception e)
    {
        GD.PushError("GA_SUEF_LAB_FAIL "+e);
        if(_status is not null) _status.Text=e.Message;
        if(_smoke || _nutritionSmoke || _territorialSmoke || _electricalSmoke || _reliefPlayerSmoke || _militaryVisualSmoke || _morphologyVisualSmoke || _recomposedSmoke) GetTree().Quit(1);
    }
}
