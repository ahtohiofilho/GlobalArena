using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // G12 administrative presentation, independent of the G96 local renderer.
    // Only the recomposed civilian shell opts in; legacy laboratory scenes
    // retain their historical cartography and controls.
    private bool IndependentStrategic=>RecomposedCivilianPreview&&_atlas&&
        _map is not null&&_map.Regional==new GoldbergParameters(12,0);
    private int _strategicTheme;
    private OptionButton? _strategicThemeButton;
    private Label? _strategicInfo;
    private StrategicCellId? _strategicSelected,_strategicHover;

    private sealed class ProvinceRow
    {
        internal readonly SuefMapRegion Region;
        internal int Land,Water,OwnWorkers,Producing;
        internal Color LandSum,WaterSum;
        internal string? Name;
        internal ProvinceRow(SuefMapRegion region){Region=region;}
        internal int Disclosed=>Land+Water;
        internal Color Environment
        {
            get
            {
                bool land=Land>Water;
                int count=land?Land:Water;
                if(count==0)return new Color("#28343c");
                var sum=land?LandSum:WaterSum;
                return new Color(sum.R/count,sum.G/count,sum.B/count);
            }
        }
    }

    private sealed class StrategicRows
    {
        internal readonly SuefPlayerMap Source;
        internal readonly SuefPlayerSnapshot Snapshot;
        internal readonly ProvinceRow[] Rows;
        internal readonly Dictionary<StrategicVertexId,Vector3> Vertices;
        internal readonly Dictionary<PhysicalTacticalTileId,StrategicCellId> Membership=new();
        internal readonly Dictionary<PhysicalTacticalTileId,SphericalPoint3> Founders=new();
        internal StrategicRows(SuefLab lab,SuefPlayerMap source,SuefPlayerSnapshot snapshot)
        {
            Source=source;Snapshot=snapshot;
            var rows=source.Regions.ToDictionary(r=>r.Id,r=>new ProvinceRow(r));
            Vertices=source.RegionalVertices.ToDictionary(v=>v.Id,v=>V(v.Position));
            var founders=source.GeographyReview?lab._initialFounders.Select(f=>f.Tile).ToHashSet():new HashSet<PhysicalTacticalTileId>();
            // This one-time summary uses only disclosed map rows. In full
            // review the additional terrain is allowed, but no hidden names
            // or current foreign workers are inferred. Same canonical
            // lowest board ID as SuefProvincePresenceHistory for overlap.
            foreach(var tile in source.Tiles)
            {
                if(tile.Regions.Count==0)throw new InvalidOperationException("Missing province membership.");
                var id=tile.Regions[0];
                if(!rows.TryGetValue(id,out var row))throw new InvalidOperationException("Missing disclosed province.");
                Membership.Add(tile.State.Tile,id);
                var tint=lab.DisplayTileColor(tile);
                if(SuefTerrainClassifier.Surface(tile.State.Terrain)==FoundationFineSurfaceKind.Land)
                {row.Land++;row.LandSum+=tint;}
                else {row.Water++;row.WaterSum+=tint;}
                if(tile.State.ProvinceName is { } name)
                {
                    if(row.Name is not null&&row.Name!=name)throw new InvalidOperationException("Conflicting learned province names.");
                    row.Name=name;
                }
                if(founders.Contains(tile.State.Tile))Founders.Add(tile.State.Tile,tile.Center);
            }
            foreach(var worker in snapshot.Workers)
                if(Membership.TryGetValue(worker.Tile,out var province))
                {
                    var row=rows[province];row.OwnWorkers++;
                    if(worker.Activity==PhysicalWorkerActivity.Producing&&!worker.TravelDestination.HasValue)row.Producing++;
                }
            // A board can appear in the normal projection solely through an
            // overlapping member attributed to its lower canonical board.
            // Do not draw an extra province based on that overlap alone.
            Rows=rows.Values.Where(r=>source.GeographyReview||r.Disclosed>0)
                .OrderBy(r=>r.Region.Id.Value).ToArray();
        }
    }
    private sealed record ProvinceView(ProvinceRow Row,Vector2 Center,Vector2[] Polygon);
    private sealed record StrategicView(StrategicRows Source,Vector2 Origin,float Scale,IReadOnlyList<ProvinceView> Provinces);
    private StrategicRows? _strategicRows;
    private StrategicView? _strategicView;
    private (Vector2 Size,Vector3 Center,Vector3 North,float Scale) _strategicKey;

    private StrategicRows StrategicSource()
    {
        var source=DisplayMap;
        if(_strategicRows is null||!ReferenceEquals(source,_strategicRows.Source)||!ReferenceEquals(_state,_strategicRows.Snapshot))
        {
            using var perf=_perf.Measure(PerfPhase.StrategicSummary);
            _strategicRows=new(this,source,_state);_strategicView=null;
        }
        return _strategicRows;
    }

    private StrategicView ProjectStrategic()
    {
        using var perf=_perf.Measure(PerfPhase.Projection);
        var source=StrategicSource();
        var key=(_canvas.Size,_navigation.Center(NorthAxis),ViewNorth(_navigation),ProjectionScale());
        if(_strategicView is not null&&key==_strategicKey)return _strategicView;
        using var build=_perf.Measure(PerfPhase.StrategicProjection);
        var origin=key.Item1*.5f;float scale=key.Item4;
        var normal=key.Item2;var up=key.Item3;var right=up.Cross(normal).Normalized();
        Vector2 Point(Vector3 p)=>origin+new Vector2(p.Dot(right),-p.Dot(up))*scale;
        // Only G12 vertices are projected. No physical polygon or vertex
        // query, terrain mesh, tactical batch, or fine river scan on pan.
        var visible=new Dictionary<StrategicVertexId,Vector2>(source.Vertices.Count);
        foreach(var (id,point) in source.Vertices)
            if(point.Dot(normal)>0f)visible.Add(id,Point(point));
        var regions=new List<ProvinceView>(source.Rows.Length/2+8);
        foreach(var row in source.Rows)
        {
            var center=V(row.Region.Center);
            if(center.Dot(normal)<=0f||!row.Region.Boundary.All(visible.ContainsKey))continue;
            regions.Add(new(row,Point(center),row.Region.Boundary.Select(id=>visible[id]).ToArray()));
        }
        _strategicKey=key;return _strategicView=new(source,origin,scale,regions);
    }

    private bool TryStrategicPoint(SphericalPoint3 p,out Vector2 screen)
    {
        var center=_navigation.Center(NorthAxis);var north=ViewNorth(_navigation);
        var v=V(p);var right=north.Cross(center).Normalized();
        screen=_canvas.Size*.5f+new Vector2(v.Dot(right),-v.Dot(north))*ProjectionScale();
        return v.Dot(center)>0f;
    }

    private bool RecenterStrategic(Vector2 point)
    {
        var p=(point-_canvas.Size*.5f)/ProjectionScale();
        if(p.LengthSquared()>=1f)return false;
        var center=_navigation.Center(NorthAxis);var up=ViewNorth(_navigation);var right=up.Cross(center).Normalized();
        _navigation.SetCenter((center*Mathf.Sqrt(1f-p.LengthSquared())+right*p.X-up*p.Y).Normalized(),NorthAxis);
        return true;
    }

    private ProvinceView? HitProvince(Vector2 point)
    {
        using var perf=_perf.Measure(PerfPhase.Hit);
        return ProjectStrategic().Provinces.FirstOrDefault(r=>Geometry2D.IsPointInPolygon(point,r.Polygon));
    }

    private void SelectStrategicProvince(Vector2 point)
    {
        var hit=HitProvince(point);
        _strategicSelected=hit?.Row.Region.Id;
        if(hit is not null)
        {
            var row=hit.Row;
            _status.Text=$"{row.Name??$"Province {row.Region.Id.Value}"} | observed tiles {row.Disclosed} | own workers {row.OwnWorkers} | producing {row.Producing} | M: local view";
        }
        RecenterStrategic(point);
        RefreshStrategicControls();
    }

    private void ComposeStrategicControls(Container panel)
    {
        _strategicThemeButton=new OptionButton{FocusMode=FocusModeEnum.None,Visible=false};
        foreach(string text in new[]{"Physical summary","Civilian presence","Economic workforce"})_strategicThemeButton.AddItem(text);
        panel.AddChild(_strategicThemeButton);
        _strategicThemeButton.ItemSelected+=i=>SetStrategicTheme((int)i);
        _strategicInfo=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,Visible=false};
        panel.AddChild(_strategicInfo);
    }

    private void SetStrategicTheme(int theme)
    {
        if(!IndependentStrategic||theme<0||theme>2)return;
        _strategicTheme=theme;_strategicThemeButton?.Select(theme);
        RefreshStrategicControls();RequestMapRedraw();
    }

    private void RefreshStrategicControls()
    {
        if(_strategicThemeButton is null||_strategicInfo is null)return;
        bool show=IndependentStrategic;
        _strategicThemeButton.Visible=_strategicInfo.Visible=show;
        if(!show)return;
        _strategicInfo.Text=(_strategicTheme switch{
            0=>"G12 environmental summary of observed tiles; coarse coastlines.",
            1=>"Own civilian presence, not political sovereignty.",
            _=>"Own workers producing; not output, GDP or market flows."
        })+"\nUnobserved parts are not surveyed. Zoom for learned names. P changes theme.";
    }

    private Color ProvinceTint(ProvinceRow row)
    {
        var environment=row.Environment;
        if(_strategicTheme==0)return environment;
        var neutral=environment.Lerp(new Color("#39454c"),.62f);
        if(_strategicTheme==1)return row.OwnWorkers>0?
            neutral.Lerp(GaCivilizationVisualIdentity.ColorFor(_state.Owner.Value),.78f):neutral;
        if(row.Producing==0)return neutral;
        float weight=Mathf.Clamp(.25f+.18f*Mathf.Log(1f+row.Producing),.25f,.9f);
        return neutral.Lerp(new Color("#e3bc65"),weight);
    }

    private void DrawStrategicMap()
    {
        var view=ProjectStrategic();
        using var submit=_perf.Measure(PerfPhase.MapSubmit);
        _canvas.DrawCircle(view.Origin,view.Scale,GaGraphiteTokens.Recess);
        var font=ThemeDB.FallbackFont;
        foreach(var r in view.Provinces)
        {
            var row=r.Row;var color=ProvinceTint(row);
            _canvas.DrawColoredPolygon(r.Polygon,color);
            var outline=r.Polygon.Append(r.Polygon[0]).ToArray();
            bool selected=row.Region.Id==_strategicSelected,hover=row.Region.Id==_strategicHover;
            _canvas.DrawPolyline(outline,selected?GaGraphiteTokens.Attention:hover?Colors.White:new Color("#34454e"),
                selected||hover?2f:.8f,true);
            // Informational LOD only. No finer geometry at higher zoom.
            if(row.OwnWorkers>0)
            {
                float radius=3f+Mathf.Min(5f,Mathf.Sqrt(row.OwnWorkers));
                _canvas.DrawCircle(r.Center,radius+1f,Colors.Black);
                _canvas.DrawCircle(r.Center,radius,GaCivilizationVisualIdentity.ColorFor(_state.Owner.Value));
                if(_strategicTheme==2||_atlasZoom>=1.6f)
                {
                    string label=(_strategicTheme==2?row.Producing:row.OwnWorkers).ToString();
                    _canvas.DrawStringOutline(font,r.Center+new Vector2(radius+2,4),label,HorizontalAlignment.Left,-1,12,4,Colors.Black);
                    _canvas.DrawString(font,r.Center+new Vector2(radius+2,4),label,HorizontalAlignment.Left,-1,12,Colors.White);
                }
            }
            if((selected||hover||_atlasZoom>=1.8f)&&row.Name is { } name)
            {
                var pos=r.Center+new Vector2(5,-9);
                _canvas.DrawStringOutline(font,pos,name,HorizontalAlignment.Left,-1,12,4,Colors.Black);
                _canvas.DrawString(font,pos,name,HorizontalAlignment.Left,-1,12,Colors.White);
            }
        }
        // F8 alone permits exact initial founder diagnostics. Their point
        // positions are cached independently of all fine mesh geometry.
        if(_geographyReview)
            foreach(var founder in _initialFounders)
                if(view.Source.Founders.TryGetValue(founder.Tile,out var position)&&TryStrategicPoint(position,out var pos))
                {
                    var color=Color.FromHsv((float)(((founder.Owner.Value-1UL)*0.618033988749895)%1.0),0.72f,0.98f);
                    _canvas.DrawCircle(pos,10f,Colors.Black);_canvas.DrawCircle(pos,8f,color);
                    _canvas.DrawArc(pos,9f,0,Mathf.Tau,24,Colors.White,1.5f,true);
                    var label=founder.Owner.Value.ToString();var offset=new Vector2(11,-8);
                    _canvas.DrawStringOutline(font,pos+offset,label,HorizontalAlignment.Left,-1,16,5,Colors.Black);
                    _canvas.DrawString(font,pos+offset,label,HorizontalAlignment.Left,-1,16,Colors.White);
                }
        DrawViewCompass();
    }

    private void VerifyIndependentStrategic()
    {
        if(!IndependentStrategic)throw new InvalidOperationException("Missing independent G12 strategic path.");
        var source=StrategicSource();var view=ProjectStrategic();var originalTheme=_strategicTheme;
        if(source.Rows.Length>(int)DisplayMap.Regional.StrategicCellCount||
            source.Membership.Count!=DisplayMap.Tiles.Count||
            source.Rows.Sum(r=>r.Disclosed)!=DisplayMap.Tiles.Count||
            source.Rows.Sum(r=>r.OwnWorkers)!=_state.Workers.Count||
            (_geographyReview&&source.Rows.Length!=(int)DisplayMap.Regional.StrategicCellCount)||
            source.Rows.Sum(r=>r.Producing)!=_state.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing&&!w.TravelDestination.HasValue)||
            source.Vertices.Count!=DisplayMap.RegionalVertices.Count||
            view.Provinces.Count==0||view.Provinces.Count>source.Rows.Length||
            (_geographyReview?source.Founders.Count!=_initialFounders.Length:source.Founders.Count!=0))
            throw new InvalidOperationException("Strategic scope, counts, or founder contract failed.");
        if(!_geographyReview&&source.Rows.Any(r=>r.Disclosed==0||r.Name is { } name&&!_state.Tiles.Any(t=>t.ProvinceName==name)))
            throw new InvalidOperationException("Strategic summary exceeds disclosed data.");
        for(int i=0;i<3;i++)
        {
            SetStrategicTheme(i);
            if(!ReferenceEquals(view,ProjectStrategic()))throw new InvalidOperationException("Theme changed strategic geometry.");
        }
        SetStrategicTheme(originalTheme);
        if(!ReferenceEquals(source,StrategicSource()))throw new InvalidOperationException("Camera rebuilt strategic source.");
        // The normal opening and every accepted order remain outside this
        // viewer; the enclosing smoke checks the actual accepted hash.
        GD.Print($"GA_SUEF_STRATEGIC_SCOPE review={_geographyReview} provinces={source.Rows.Length} projected={view.Provinces.Count} physical_rows_once={source.Membership.Count}");
    }
}
