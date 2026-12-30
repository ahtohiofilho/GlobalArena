using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private enum TerrainLens { Crop, Wood, Stone }
    private PanelContainer? _terrainLensBar;
    private readonly Dictionary<TerrainLens,Button> _terrainLensButtons=new();
    private TerrainLens? _previewLens,_fixedLens;
    private TerrainLens? ActiveTerrainLens=>_previewLens??_fixedLens;
    private PanelContainer? _terrainHoverPanel;
    private Label _terrainCropName=null!;
    private readonly Dictionary<TerrainLens,Label> _terrainHoverValues=new();
    private readonly Dictionary<TerrainLens,ProgressBar> _terrainHoverBars=new();
    private const double TerrainFullReference=2d;
    private global::Godot.Timer _terrainHoverTimer=null!;
    private PhysicalTacticalTileId? _terrainHoverTarget;
    private Vector2 _terrainHoverPoint;
    private ulong _terrainInformationTurn=ulong.MaxValue;
    private readonly Dictionary<PhysicalTacticalTileId,SuefPrimaryProspect?> _terrainInformation=new();
    private readonly HashSet<PhysicalTacticalTileId> _terrainLensPending=new();
    private bool _terrainLensFillQueued;
    private const int TerrainLensBatch=128;
    private StyleBoxFlat? _terrainMarkerSurface;
    private int _terrainMarkerDraws,_terrainTintDraws;
    private bool TerrainInformationEnabled=>_terrainLensBar is not null&&_workerContextEnabled&&
        !_atlas&&!_geographyReview&&_state is not null;

    private void ComposeTerrainInformation(Control root)
    {
        _terrainLensBar=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Stop};
        _terrainLensBar.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Instrument));
        root.AddChild(_terrainLensBar);
        _terrainLensBar.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        _terrainLensBar.GrowHorizontal=GrowDirection.Begin;_terrainLensBar.GrowVertical=GrowDirection.Begin;
        _terrainLensBar.OffsetLeft=_terrainLensBar.OffsetRight=-8;
        _terrainLensBar.OffsetTop=_terrainLensBar.OffsetBottom=-76;
        // A fixed icon-only strip: no changing label or content width
        // under the mouse. Hover descriptions live in native tooltips.
        var actions=new HBoxContainer();_terrainLensBar.AddChild(actions);
        actions.AddThemeConstantOverride("separation",4);
        foreach(var lens in Enum.GetValues<TerrainLens>())
        {
            var b=new Button{FocusMode=FocusModeEnum.None,
                TooltipText=$"{LensName(lens)} | natural units / worker-turn\nHover to preview; click to pin. Wide view: full tint = 2+."};
            GaResourceIconography.StyleLensButton(b,Glyph(lens));
            actions.AddChild(b);_terrainLensButtons.Add(lens,b);
            b.MouseEntered+=()=>{_previewLens=lens;RefreshTerrainLensLegend();RequestMapRedraw();};
            b.MouseExited+=()=>{if(_previewLens==lens)_previewLens=null;RefreshTerrainLensLegend();RequestMapRedraw();};
            b.Pressed+=()=>{_fixedLens=_fixedLens==lens?null:lens;RefreshTerrainLensLegend();RequestMapRedraw();};
        }
        _terrainHoverPanel=new PanelContainer{Visible=false,MouseFilter=MouseFilterEnum.Ignore};
        _terrainHoverPanel.AddThemeStyleboxOverride("panel",GaAtlasMaterial.Surface(GaAtlasSurface.Tooltip));
        _canvas.AddChild(_terrainHoverPanel);
        var info=new VBoxContainer{MouseFilter=MouseFilterEnum.Ignore,CustomMinimumSize=new Vector2(190,0)};
        info.AddThemeConstantOverride("separation",5);
        _terrainHoverPanel.AddChild(info);
        var heading=new Label{Text="Natural / worker-turn",MouseFilter=MouseFilterEnum.Ignore};
        GaAtlasMaterial.Title(heading);info.AddChild(heading);
        GaAtlasMaterial.Rule(info);
        foreach(var lens in Enum.GetValues<TerrainLens>())
        {
            var line=new HBoxContainer{MouseFilter=MouseFilterEnum.Ignore};info.AddChild(line);
            var icon=new TextureRect{Texture=GaResourceIconography.Get(Glyph(lens)),
                ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize=new Vector2(28,28),Modulate=LensColor(lens),MouseFilter=MouseFilterEnum.Ignore};
            line.AddChild(icon);
            var column=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,MouseFilter=MouseFilterEnum.Ignore};
            column.AddThemeConstantOverride("separation",2);line.AddChild(column);
            var reading=new HBoxContainer{MouseFilter=MouseFilterEnum.Ignore};column.AddChild(reading);
            if(lens==TerrainLens.Crop)
            {
                _terrainCropName=new Label{MouseFilter=MouseFilterEnum.Ignore,SizeFlagsHorizontal=SizeFlags.ExpandFill};
                reading.AddChild(_terrainCropName);
            }
            var value=new Label{MouseFilter=MouseFilterEnum.Ignore,SizeFlagsHorizontal=SizeFlags.ExpandFill,
                HorizontalAlignment=HorizontalAlignment.Right};
            reading.AddChild(value);_terrainHoverValues.Add(lens,value);
            var bar=new ProgressBar{MouseFilter=MouseFilterEnum.Ignore,ShowPercentage=false,
                MinValue=0,MaxValue=TerrainFullReference,Step=0,CustomMinimumSize=new Vector2(0,5)};
            bar.AddThemeStyleboxOverride("background",GaVisualFoundation.HudFlat(new Color("#41494b"),Colors.Transparent,2,0));
            bar.AddThemeStyleboxOverride("fill",GaVisualFoundation.HudFlat(LensColor(lens),Colors.Transparent,2,0));
            column.AddChild(bar);_terrainHoverBars.Add(lens,bar);
        }
        _terrainHoverTimer=new global::Godot.Timer{OneShot=true,WaitTime=.3};
        AddChild(_terrainHoverTimer);
        _terrainHoverTimer.Timeout+=PublishTerrainHover;
    }

    private static string LensName(TerrainLens lens)=>lens switch
    {TerrainLens.Crop=>"Crops",TerrainLens.Wood=>"Wood",_=>"Stone"};
    private static ulong LensValue(SuefPrimaryProspect row,TerrainLens lens)=>lens switch
    {TerrainLens.Crop=>row.CropMicro,TerrainLens.Wood=>row.WoodMicro,_=>row.StoneMicro};
    private static GaResourceGlyph Glyph(TerrainLens lens)=>lens switch
    {TerrainLens.Crop=>GaResourceGlyph.Crop,TerrainLens.Wood=>GaResourceGlyph.Wood,_=>GaResourceGlyph.Stone};
    private static Color LensColor(TerrainLens lens)=>GaResourceIconography.Ink(Glyph(lens));
    private static string NaturalReading(ulong value)=>(value/1_000_000d).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture);

    private void RefreshTerrainLensLegend()
    {
        if(_terrainLensBar is null)return;
        foreach(var pair in _terrainLensButtons)
            pair.Value.SetPressedNoSignal(_fixedLens==pair.Key);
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
        _terrainCropName.Text=ItemReading(row.BestCrop);
        foreach(var lens in Enum.GetValues<TerrainLens>())
        {
            ulong value=LensValue(row,lens);
            _terrainHoverValues[lens].Text=NaturalReading(value);
            _terrainHoverBars[lens].Value=Math.Min(TerrainFullReference,value/1_000_000d);
        }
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
        // A near-view marker conveys the quantity without painting over
        // trees, buildings or the worker. Wide views keep a light heatmap.
        if(_tacticalZoom>=.65f)
        {
            var label=NaturalReading(value);
            var font=ThemeDB.FallbackFont;
            float textWidth=Mathf.Ceil(font.GetStringSize(label,HorizontalAlignment.Left,-1,12).X);
            float width=Mathf.Max(54f,textWidth+30f);
            if(TerrainMarkerFits(tile,width))
            {
                var at=tile.Center.Round()+new Vector2(0,22);
                var rect=new Rect2(at-new Vector2(width*.5f,11),new Vector2(width,22));
                _terrainMarkerSurface??=GaAtlasMaterial.Surface(GaAtlasSurface.Marker);
                _canvas.DrawStyleBox(_terrainMarkerSurface,rect);
                _canvas.DrawTextureRect(GaResourceIconography.Get(Glyph(lens)),
                    new Rect2(rect.Position+new Vector2(5,3),new Vector2(16,16)),false,color);
                _canvas.DrawString(font,rect.Position+new Vector2(25,15),label,
                    HorizontalAlignment.Left,-1,12,Colors.White);
                _terrainMarkerDraws++;
                return;
            }
        }
        if(value>0)
        {
            float fraction=(float)Math.Min(1d,value/(1_000_000d*TerrainFullReference));
            _canvas.DrawColoredPolygon(tile.Polygon,new Color(color.R,color.G,color.B,.06f+.24f*fraction));
            _terrainTintDraws++;
        }
    }

    private static bool TerrainMarkerFits(ViewTile tile,float width)
    {
        // Screen-space LOD: small or heavily foreshortened tiles must
        // not accumulate unreadable labels. No new projection or query.
        float minX=float.PositiveInfinity,minY=float.PositiveInfinity;
        float maxX=float.NegativeInfinity,maxY=float.NegativeInfinity;
        foreach(var point in tile.Polygon)
        {
            minX=Mathf.Min(minX,point.X);maxX=Mathf.Max(maxX,point.X);
            minY=Mathf.Min(minY,point.Y);maxY=Mathf.Max(maxY,point.Y);
        }
        return tile.Center.X-minX>=width*.5f+2f&&maxX-tile.Center.X>=width*.5f+2f&&
            maxY-tile.Center.Y>=35f&&maxY-minY>=58f;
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
