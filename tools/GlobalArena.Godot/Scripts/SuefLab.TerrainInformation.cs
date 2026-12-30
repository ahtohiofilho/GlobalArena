using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private enum TerrainLens { Crop, Wood, Stone }
    private PanelContainer? _terrainLensBar;
    private Label _terrainLensLegend=null!;
    private readonly Dictionary<TerrainLens,Button> _terrainLensButtons=new();
    private TerrainLens? _previewLens,_fixedLens;
    private TerrainLens? ActiveTerrainLens=>_previewLens??_fixedLens;
    private PanelContainer? _terrainHoverPanel;
    private Label _terrainHoverText=null!;
    private global::Godot.Timer _terrainHoverTimer=null!;
    private PhysicalTacticalTileId? _terrainHoverTarget;
    private Vector2 _terrainHoverPoint;
    private ulong _terrainInformationTurn=ulong.MaxValue;
    private readonly Dictionary<PhysicalTacticalTileId,SuefPrimaryProspect?> _terrainInformation=new();
    private readonly HashSet<PhysicalTacticalTileId> _terrainLensPending=new();
    private bool _terrainLensFillQueued;
    private const int TerrainLensBatch=128;
    private bool TerrainInformationEnabled=>_terrainLensBar is not null&&_workerContextEnabled&&
        !_atlas&&!_geographyReview&&_state is not null;

    private void ComposeTerrainInformation(Control root)
    {
        _terrainLensBar=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop};
        _terrainLensBar.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudObjectSurface());
        root.AddChild(_terrainLensBar);
        _terrainLensBar.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        _terrainLensBar.GrowHorizontal=GrowDirection.Begin;_terrainLensBar.GrowVertical=GrowDirection.Begin;
        _terrainLensBar.OffsetLeft=_terrainLensBar.OffsetRight=-8;
        _terrainLensBar.OffsetTop=_terrainLensBar.OffsetBottom=-76;
        var body=new VBoxContainer();_terrainLensBar.AddChild(body);
        _terrainLensLegend=new Label{Text="Natural resources | hover or pin"};
        body.AddChild(_terrainLensLegend);
        var actions=new HBoxContainer();body.AddChild(actions);
        foreach(var lens in Enum.GetValues<TerrainLens>())
        {
            var b=new Button{Text=LensName(lens),FocusMode=FocusModeEnum.None,
                TooltipText="Hover to preview; click to pin or unpin."};
            GaVisualFoundation.StyleHudAction(b);actions.AddChild(b);_terrainLensButtons.Add(lens,b);
            b.MouseEntered+=()=>{_previewLens=lens;RefreshTerrainLensLegend();RequestMapRedraw();};
            b.MouseExited+=()=>{if(_previewLens==lens)_previewLens=null;RefreshTerrainLensLegend();RequestMapRedraw();};
            b.Pressed+=()=>{_fixedLens=_fixedLens==lens?null:lens;RefreshTerrainLensLegend();RequestMapRedraw();};
        }
        _terrainHoverPanel=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Ignore};
        _terrainHoverPanel.AddThemeStyleboxOverride("panel",GaVisualFoundation.HudObjectSurface());
        _canvas.AddChild(_terrainHoverPanel);
        _terrainHoverText=new Label{MouseFilter=MouseFilterEnum.Ignore};
        _terrainHoverPanel.AddChild(_terrainHoverText);
        _terrainHoverTimer=new global::Godot.Timer{OneShot=true,WaitTime=.3};
        AddChild(_terrainHoverTimer);
        _terrainHoverTimer.Timeout+=PublishTerrainHover;
    }

    private static string LensName(TerrainLens lens)=>lens switch
    {TerrainLens.Crop=>"Crops",TerrainLens.Wood=>"Wood",_=>"Stone"};
    private static ulong LensValue(SuefPrimaryProspect row,TerrainLens lens)=>lens switch
    {TerrainLens.Crop=>row.CropMicro,TerrainLens.Wood=>row.WoodMicro,_=>row.StoneMicro};
    private static Color LensColor(TerrainLens lens)=>lens switch
    {TerrainLens.Crop=>new Color("#e3cc76"),TerrainLens.Wood=>new Color("#87c49a"),_=>new Color("#b9c7de")};

    private void RefreshTerrainLensLegend()
    {
        if(_terrainLensBar is null)return;
        foreach(var pair in _terrainLensButtons)
            pair.Value.Text=(_fixedLens==pair.Key?"[":"")+LensName(pair.Key)+(_fixedLens==pair.Key?"]":"");
        _terrainLensLegend.Text=ActiveTerrainLens is { } lens?
            $"{LensName(lens)} | natural units / worker-turn (full tint = 1+)":
            "Natural resources | hover or pin";
    }

    private void RefreshTerrainInformationContext()
    {
        if(_terrainLensBar is null)return;
        if(_terrainInformationTurn!=_state.Turn)
        {
            _terrainInformationTurn=_state.Turn;
            _terrainInformation.Clear();_terrainLensPending.Clear();
            ClearTerrainHover();
        }
        _terrainLensBar.Visible=TerrainInformationEnabled;
        if(!TerrainInformationEnabled)
        {
            _previewLens=null;_terrainLensPending.Clear();ClearTerrainHover();RefreshTerrainLensLegend();
        }
    }

    private SuefPrimaryProspect? CachedTerrain(PhysicalTacticalTileId tile)
    {
        if(!_terrainInformation.TryGetValue(tile,out var row))
        {
            row=WorkerContextSession.ReadPrimaryTerrain(tile);
            _terrainInformation.Add(tile,row);
        }
        return row;
    }

    private void ClearTerrainHover()
    {
        if(_terrainHoverPanel is null)return;
        _terrainHoverTarget=null;_terrainHoverTimer.Stop();_terrainHoverPanel.Hide();
    }

    private void ScheduleTerrainHover(PhysicalTacticalTileId? tile,Vector2 point)
    {
        ClearTerrainHover();
        if(!TerrainInformationEnabled||tile is null||ConstructionPlacementActive||PrimaryProspectingActive)return;
        _terrainHoverTarget=tile;_terrainHoverPoint=point;_terrainHoverTimer.Start();
    }

    private void PublishTerrainHover()
    {
        if(!TerrainInformationEnabled||ConstructionPlacementActive||PrimaryProspectingActive||_dragging||
            _terrainHoverTarget is not { } tile||tile!=_hoverTile)return;
        if(CachedTerrain(tile) is not { } row)return;
        _terrainHoverText.Text=$"Tile {tile.FineStrategicCellId.Value} | Natural / worker-turn\n"+
            $"Best crop: {ItemReading(row.BestCrop)}  {FormatMicro(row.CropMicro)}\n"+
            $"Wood  {FormatMicro(row.WoodMicro)}\nStone  {FormatMicro(row.StoneMicro)}";
        _terrainHoverPanel!.ResetSize();
        _terrainHoverPanel.Show();
        var size=_terrainHoverPanel.GetCombinedMinimumSize();
        var p=_terrainHoverPoint+new Vector2(18,18);
        if(p.X+size.X>_canvas.Size.X-8)p.X=_terrainHoverPoint.X-size.X-18;
        if(p.Y+size.Y>_canvas.Size.Y-8)p.Y=_terrainHoverPoint.Y-size.Y-18;
        _terrainHoverPanel.Position=new Vector2(Mathf.Clamp(p.X,8,Mathf.Max(8,_canvas.Size.X-size.X-8)),
            Mathf.Clamp(p.Y,8,Mathf.Max(8,_canvas.Size.Y-size.Y-8)));
    }

    // The draw path reads only cached values. Missing visible sites enter
    // a bounded deferred batch; no market evaluation, global scan or
    // resource sampling in the draw loop.
    private void DrawTerrainLens(ViewTile tile)
    {
        if(!TerrainInformationEnabled||ConstructionPlacementActive||PrimaryProspectingActive||ActiveTerrainLens is not { } lens||
            !new Rect2(Vector2.Zero,_canvas.Size).HasPoint(tile.Center))return;
        var id=tile.Tile.State.Tile;
        if(!_terrainInformation.TryGetValue(id,out var row))
        {
            if(_terrainLensPending.Count<TerrainLensBatch)_terrainLensPending.Add(id);
            if(!_terrainLensFillQueued&&_terrainLensPending.Count>0)
            {
                _terrainLensFillQueued=true;
                Callable.From(FillTerrainLens).CallDeferred();
            }
            return;
        }
        if(row is null)return;
        ulong value=LensValue(row,lens);
        var color=LensColor(lens);
        float fraction=Mathf.Clamp((float)value/1_000_000f,0f,1f);
        if(value>0)
            _canvas.DrawColoredPolygon(tile.Polygon,new Color(color.R,color.G,color.B,.12f+.50f*fraction));
        // At close zoom retain a readable numeric witness, including zero
        // and values above the fixed one-unit tint reference.
        if(_tacticalZoom>=.65f)
        {
            var label=(value/1_000_000d).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture);
            var at=tile.Center.Round()+new Vector2(-20,22);
            _canvas.DrawStringOutline(ThemeDB.FallbackFont,at,label,HorizontalAlignment.Center,40,12,4,Colors.Black);
            _canvas.DrawString(ThemeDB.FallbackFont,at,label,HorizontalAlignment.Center,40,12,Colors.White);
        }
    }

    private void FillTerrainLens()
    {
        _terrainLensFillQueued=false;
        if(!TerrainInformationEnabled||ConstructionPlacementActive||PrimaryProspectingActive||ActiveTerrainLens is null)
        {_terrainLensPending.Clear();return;}
        foreach(var id in _terrainLensPending)CachedTerrain(id);
        _terrainLensPending.Clear();
        RequestMapRedraw();
    }
}
