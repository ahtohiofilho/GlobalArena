using Godot;
using System.Numerics;
using Vector2=Godot.Vector2;
using Vector3=Godot.Vector3;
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
        internal BigInteger Gross,Net,Freight,Tolls,Tax,ExportCargo,ImportCargo;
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
        internal readonly SuefProvincialSale[] Flows;
        internal readonly Vector3[] RiverSegments;
        internal readonly BigInteger PeakGross,PeakCargo;
        internal StrategicRows(SuefLab lab,SuefPlayerMap source,SuefPlayerSnapshot snapshot)
        {
            Source=source;Snapshot=snapshot;
            RiverSegments=StrategicRiverSegments(source);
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
            // The accepted player report is identical in normal and
            // diagnostic view; no market replay or geography-based inference.
            foreach(var sale in snapshot.ProvincialSales)
            {
                var origin=rows[sale.Origin];var destination=rows[sale.Destination];
                origin.Gross+=sale.GrossScaled;origin.Net+=sale.NetScaled;
                origin.Freight+=sale.FreightScaled;origin.Tolls+=sale.TollScaled;origin.Tax+=sale.TaxScaled;
                if(sale.Origin!=sale.Destination)
                {
                    origin.ExportCargo+=sale.CargoMicro;destination.ImportCargo+=sale.CargoMicro;
                }
            }
            Flows=snapshot.ProvincialSales.Where(s=>s.Origin!=s.Destination&&s.CargoMicro>0)
                .OrderByDescending(s=>s.CargoMicro).ThenBy(s=>s.Origin.Value).ThenBy(s=>s.Destination.Value).ToArray();
            PeakCargo=Flows.Length==0?BigInteger.Zero:Flows[0].CargoMicro;
            PeakGross=rows.Count==0?BigInteger.Zero:rows.Values.Max(r=>r.Gross);
            // A board can appear in the normal projection solely through an
            // overlapping member attributed to its lower canonical board.
            // Do not draw an extra province based on that overlap alone.
            Rows=rows.Values.Where(r=>source.GeographyReview||r.Disclosed>0)
                .OrderBy(r=>r.Region.Id.Value).ToArray();
        }
    }
    private sealed record ProvinceView(ProvinceRow Row,Vector2 Center,Vector2[] Polygon);
    private sealed record StrategicView(StrategicRows Source,Vector2 Origin,float Scale,IReadOnlyList<ProvinceView> Provinces,Vector2[] Rivers);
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
        // Only G12 vertices are projected here. The independent cached
        // physical raster needs no fine polygon traversal on pan.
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
        var rivers=ProjectStrategicRivers(source.RiverSegments,normal,up,right,origin,scale);
        _strategicKey=key;return _strategicView=new(source,origin,scale,regions,rivers);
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
            if(_provinceCard is null||_geographyReview)
                _status.Text=$"{row.Name??$"Province {row.Region.Id.Value}"} | observed tiles {row.Disclosed} | own workers {row.OwnWorkers} | producing {row.Producing} | M: local view";
            else _status.Text="M: tactical view";
        }
        RecenterStrategic(point);
        RefreshStrategicControls();
    }

    private void ComposeStrategicControls(Container panel)
    {
        _strategicThemeButton=new OptionButton{FocusMode=FocusModeEnum.None,Visible=false};
        foreach(string text in new[]{"Physical summary","Civilian presence","Economic workforce","Settled commerce"})_strategicThemeButton.AddItem(text);
        panel.AddChild(_strategicThemeButton);
        _strategicThemeButton.ItemSelected+=i=>SetStrategicTheme((int)i);
        _strategicInfo=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart,Visible=false};
        panel.AddChild(_strategicInfo);
    }

    private void SetStrategicTheme(int theme)
    {
        if(!IndependentStrategic||theme<0||theme>3)return;
        _strategicTheme=theme;_strategicThemeButton?.Select(theme);
        RefreshStrategicControls();RequestMapRedraw();
    }

    private void RefreshStrategicControls()
    {
        RefreshAtlasWorkspace();
        RefreshProvinceCard();
        if(_strategicThemeButton is null||_strategicInfo is null)return;
        bool show=IndependentStrategic;
        _strategicThemeButton.Visible=_strategicInfo.Visible=show;
        if(!show)return;
        _strategicInfo.Text=(_strategicTheme switch{
            0=>"Physical terrain and rivers from disclosed fine cells; G12 outlines identify provinces.",
            1=>"Own civilian presence, not political sovereignty.",
            2=>"Own workers producing; not output, GDP or market flows.",
            _=>$"Turn {_state.Turn}: observed own sales. Fill = gross revenue; arrows = interprovincial cargo (not routes). Zoom for more flows."
        })+"\nUnobserved parts are not surveyed. P changes theme.";
        if(_state.ElectricalReport is { } report&&_strategicSelected is { } selectedProvince)
        {
            var energy=report.Provinces.FirstOrDefault(p=>p.Province==selectedProvince);
            if(energy is not null)
                _strategicInfo.Text+="\nOwn provincial electricity (last close): "+RecomposedEnergyTotals(energy.Totals);
        }
        if(_strategicTheme==3)
        {
            var source=StrategicSource();
            var row=_strategicSelected is { } selected?source.Rows.FirstOrDefault(r=>r.Region.Id==selected):null;
            if(row is not null)
                _strategicInfo.Text+=$"\n{row.Name??$"Province {row.Region.Id.Value}"}\nGross: {CommerceMoney(row.Gross)} | seller net: {CommerceMoney(row.Net)}\nFreight: {CommerceMoney(row.Freight)} | tolls: {CommerceMoney(row.Tolls)} | tax: {CommerceMoney(row.Tax)}\nOutgoing / incoming own-sales cargo: {FormatMicro(row.ExportCargo)} / {FormatMicro(row.ImportCargo)}";
            else if(source.PeakGross==0)_strategicInfo.Text+="\nNo observed sales in this close.";
        }
    }

    private static string CommerceMoney(BigInteger value)
        =>FormatMicro(value/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);

    private Color ProvinceTint(ProvinceRow row,StrategicRows source)
    {
        var environment=row.Environment;
        if(_strategicTheme==0)return environment;
        var neutral=environment.Lerp(new Color("#39454c"),.62f);
        if(_strategicTheme==1)return row.OwnWorkers>0?
            neutral.Lerp(GaCivilizationVisualIdentity.ColorFor(_state.Owner.Value),.78f):neutral;
        if(_strategicTheme==3)
        {
            if(row.Gross<=0||source.PeakGross<=0)return neutral;
            float relative=(float)((double)row.Gross/(double)source.PeakGross);
            return neutral.Lerp(new Color("#e3bc65"),.25f+.65f*Mathf.Sqrt(relative));
        }
        if(row.Producing==0)return neutral;
        float weight=Mathf.Clamp(.25f+.18f*Mathf.Log(1f+row.Producing),.25f,.9f);
        return neutral.Lerp(new Color("#e3bc65"),weight);
    }

    private void DrawStrategicMap()
    {
        var view=ProjectStrategic();
        using var submit=_perf.Measure(PerfPhase.MapSubmit);
        bool physical=_strategicTheme==0;
        if(physical)
        {
            ShowStrategicPhysical(view);
            if(view.Rivers.Length>0)_canvas.DrawMultiline(view.Rivers,new Color("#21669a"),1.4f,true);
        }
        else _canvas.DrawCircle(view.Origin,view.Scale,GaGraphiteTokens.Recess);
        var font=ThemeDB.FallbackFont;
        foreach(var r in view.Provinces)
        {
            var row=r.Row;var color=ProvinceTint(row,view.Source);
            if(!physical)_canvas.DrawColoredPolygon(r.Polygon,color);
            var outline=r.Polygon.Append(r.Polygon[0]).ToArray();
            bool selected=row.Region.Id==_strategicSelected,hover=row.Region.Id==_strategicHover;
            _canvas.DrawPolyline(outline,selected?GaGraphiteTokens.Attention:hover?Colors.White:new Color("#34454e"),
                selected||hover?2f:.8f,true);
            // Administrative markers remain independent of physical raster resolution.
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
        }
        if(_strategicTheme==3)DrawProvincialFlows(view);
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
        // Names overlay all province fills, arrows and founder markers.
        void DrawName(ProvinceView r)
        {
            if(r.Row.Name is not { } name)return;
            var pos=r.Center+new Vector2(5,-9);
            _canvas.DrawStringOutline(font,pos,name,HorizontalAlignment.Left,-1,12,4,Colors.Black);
            _canvas.DrawString(font,pos,name,HorizontalAlignment.Left,-1,12,Colors.White);
        }
        foreach(var r in view.Provinces)
            if(r.Row.Region.Id!=_strategicSelected&&
                (r.Row.Region.Id==_strategicHover||_atlasZoom>=1.8f))DrawName(r);
        foreach(var r in view.Provinces)
            if(r.Row.Region.Id==_strategicSelected)DrawName(r);
        DrawViewCompass();
    }

    private void DrawProvincialFlows(StrategicView view)
    {
        if(view.Source.Flows.Length==0)return;
        var visible=view.Provinces.ToDictionary(r=>r.Row.Region.Id,r=>r.Center);
        int limit=_atlasZoom<1.2f?12:_atlasZoom<1.8f?32:int.MaxValue,drawn=0;
        foreach(var flow in view.Source.Flows)
        {
            bool selected=_strategicSelected==flow.Origin||_strategicSelected==flow.Destination;
            if(!selected&&drawn>=limit)continue;
            if(!visible.TryGetValue(flow.Origin,out var a)||!visible.TryGetValue(flow.Destination,out var b))continue;
            var delta=b-a;float length=delta.Length();
            if(length<2f)continue;
            var axis=delta/length;var side=new Vector2(-axis.Y,axis.X);
            // Offset each directed chord to the right of its travel;
            // reverse sales stay separately visible. These are analytical
            // OD connections, not geographic freight paths or claims.
            float offset=Mathf.Min(3f,length*.12f);
            a+=side*offset;b+=side*offset;
            float width=1f+4f*Mathf.Sqrt((float)((double)flow.CargoMicro/(double)view.Source.PeakCargo));
            var tint=selected?new Color("#f5d78c"):new Color("#75d89b");
            _canvas.DrawLine(a,b,new Color("#26323a"),width+2f,true);
            _canvas.DrawLine(a,b,tint,width,true);
            var tip=a.Lerp(b,.72f);
            float head=Mathf.Min(7f,length*.25f);
            _canvas.DrawColoredPolygon(new[]{tip,tip-axis*head+side*head*.55f,tip-axis*head-side*head*.55f},tint);
            if(!selected)drawn++;
        }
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
        if(source.Rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Gross)!=
            _state.ProvincialSales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.GrossScaled)||
            source.Rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Net)!=
            _state.ProvincialSales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled)||
            source.Flows.Length!=_state.ProvincialSales.Count(r=>r.Origin!=r.Destination&&r.CargoMicro>0))
            throw new InvalidOperationException("Strategic commerce differs from accepted player report.");
        for(int i=0;i<4;i++)
        {
            SetStrategicTheme(i);
            if(!ReferenceEquals(view,ProjectStrategic()))throw new InvalidOperationException("Theme changed strategic geometry.");
        }
        SetStrategicTheme(originalTheme);
        if(!ReferenceEquals(source,StrategicSource()))throw new InvalidOperationException("Camera rebuilt strategic source.");
        VerifyStrategicPhysical(source);
        VerifyStrategicRivers(source,view);
        // The normal opening and every accepted order remain outside this
        // viewer; the enclosing smoke checks the actual accepted hash.
        GD.Print($"GA_SUEF_STRATEGIC_SCOPE review={_geographyReview} provinces={source.Rows.Length} projected={view.Provinces.Count} physical_rows_once={source.Membership.Count}");
    }
}
