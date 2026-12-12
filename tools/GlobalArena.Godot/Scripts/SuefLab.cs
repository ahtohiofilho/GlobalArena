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
    private Label _status=null!,_summary=null!;
    private OptionButton _workers=null!;
    private Button _buy=null!,_remove=null!,_advance=null!;
    private bool _smoke;
    private const long RiverCutoff=1_000_000L;

    public override void _Ready()
    {
        _smoke=System.Environment.GetEnvironmentVariable("GA_SUEF_LAB_SMOKE")=="1";
        try
        {
            _player=CreatePlayer(_smoke);
            var hud=new VBoxContainer { Position=new Vector2(12,10) };
            AddChild(hud);
            _summary=new Label(); hud.AddChild(_summary);
            var bar=new HBoxContainer(); hud.AddChild(bar);
            _workers=new OptionButton(); bar.AddChild(_workers);
            _workers.ItemSelected+=index=>{
                if(index>=0 && index<_state.Workers.Count)
                { _selected=_state.Workers[(int)index].Worker; QueueRedraw(); }
            };
            Button Add(string label,Action action)
            {
                var b=new Button { Text=label }; bar.AddChild(b);
                b.Pressed+=()=>Execute(action);
                return b;
            }
            _buy=Add("+ Worker",()=>{ if(!_player.TryBuyWorker()) throw new InvalidOperationException("Purchase unavailable."); });
            _remove=Add("- Purchase",()=>_player.RemoveWorkerPurchase());
            Add("Cancel move",()=>_player.CancelMove(_selected));
            _advance=Add("End turn (E)",()=>_player.Advance());
            _status=new Label { Text="Select a worker; click an adjacent disclosed land tile. Experimental SUEF." };
            hud.AddChild(_status);
            Resized+=QueueRedraw;
            Refresh();
            GD.Print($"GA_SUEF_LAB_READY turn={_state.Turn} workers={_state.Workers.Count} tiles={_map.Tiles.Count}");
            if(_smoke) Callable.From(RunSmoke).CallDeferred();
        }
        catch(Exception e) { Fail(e); }
    }

    private static SuefPlayerSession CreatePlayer(bool smoke)
    {
        var owners=Enumerable.Range(1,7).Select(i=>new CivilizationId((ulong)i)).ToArray();
        var items=Enumerable.Range(1,8).Select(i=>new CommodityId((uint)i)).ToArray();
        // Explicit QA profile only; no production calibration. Smoke price
        // deliberately tiny to exercise the actual purchase callback.
        var demand=new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>items.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,i.Value<=2?1_000_000UL:1_250_000UL))));
        var cargo=new FoundationCommodityCargoConversionPolicy("suef-lab12d-qa",
            items.Select(i=>new FoundationCommodityCargoConversion(i,1_000_000UL)));
        var logistics=new SuefNaturalOpeningPolicy(
            new FoundationNaturalLogisticsCostPreview(250_000UL,0UL,0UL,100_000UL,125_000UL),
            new FoundationMonetaryConstructionPolicy(100UL,200UL,100UL,0UL),
            1_000_000UL,1_000_000UL,25_000UL,
            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
            1_000_000L,1_000_000UL,500_000UL);
        var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,cargo,
            owners.Select(o=>new FoundationPhysicalEconomicTaxRate(o,100U)).ToArray());
        var cycle=new SuefEconomicCyclePolicy(cargo,logistics.Sensitivity,logistics.RiverReferenceFlow,
            logistics.RiverReferenceCargo,logistics.SeaLearningCargo,1UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,250_000U,4U,2U);
        var rules=new SuefNewGameRules(new SuefPhysicalCalendarPolicy(5U),logistics,
            new SuefPrimaryProductionReferences(1_250_000UL,1_250_000UL,1_250_000UL),
            settlement,cycle,new SuefPurchasedGrowthPricePolicy(smoke?1UL:1_000_000UL),500U);
        var options=new SuefNewWorldOptions(20261013UL,new GoldbergParameters(48,0),
            new GoldbergParameters(8,0),35,new SuefRetentionProjectionProfile(500_000,50_000),500_000L);
        var ai=owners.Skip(1).Select(o=>new SuefAiGrowthRequest(o,smoke?1UL:8_000_000UL,
            0,16,MaxMigrationChecks:smoke?0:32)).ToArray();
        return SuefNewGame.Create(options,rules,new CivilizationRuntimeState(owners),owners[0],ai).Player;
    }

    private void Execute(Action action)
    {
        try { action(); Refresh(); _status.Text="Accepted input. End turn to publish pending orders."; }
        catch(Exception e) { _status.Text=e.Message; if(_smoke) GD.PushError("GA_SUEF_LAB_FAIL "+e); }
    }

    private void Refresh()
    {
        _state=_player.Snapshot(); _map=_player.Map(RiverCutoff);
        if(!_state.Workers.Any(w=>w.Worker==_selected)) _selected=_state.Workers[0].Worker;
        _workers.Clear();
        for(int i=0;i<_state.Workers.Count;i++)
        {
            var w=_state.Workers[i];
            _workers.AddItem($"Worker {w.Worker.Value} | {w.Activity} | {w.Occupation}");
            if(w.Worker==_selected) _workers.Select(i);
        }
        var growth=_player.Growth;
        var price=growth.NextPrice.ExactMoneyMicro?.ToString() ??
            $"{growth.NextPrice.InitialMoneyMicro} x 2^{growth.NextPrice.Exponent}";
        _summary.Text=$"SUEF LAB (QA) | Turn {_state.Turn} | Cash {_state.CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro} micro | Workers {_state.Workers.Count} | Purchases {growth.PendingQuantity} | Next {price} micro";
        _buy.Disabled=!growth.CanAddOne; _remove.Disabled=!growth.CanRemoveOne;
        QueueRedraw();
    }

    // Same canonical sphere, local orthographic view. Geometry coordinates
    // only, no independent terrain generation or clipped regional tiles.
    private sealed record ViewTile(SuefMapTile Tile,Vector2 Center,Vector2[] Polygon);
    private sealed record LocalView(IReadOnlyList<ViewTile> Tiles,Dictionary<StrategicVertexId,Vector2> Vertices);
    private LocalView Project()
    {
        var focus=_state.Workers.Single(w=>w.Worker==_selected).Tile;
        var center=_map.Tiles.Single(t=>t.State.Tile==focus).Center;
        static Vector3 V(SphericalPoint3 p)=>new((float)p.X,(float)p.Y,(float)p.Z);
        var normal=V(center);
        var north=Math.Abs(normal.Z)>0.9f?Vector3.Right:new Vector3(0,0,1);
        var right=north.Cross(normal).Normalized();
        var up=normal.Cross(right).Normalized();
        var origin=new Vector2(Size.X*0.5f,(Size.Y+100f)*0.5f);
        var scale=Math.Max(20f,Math.Min(Size.X,Size.Y-110f)*_map.Physical.M*0.15f);
        Vector2 Point(SphericalPoint3 p)
        { var v=V(p); return origin+new Vector2(v.Dot(right),-v.Dot(up))*scale; }
        bool Front(SphericalPoint3 p)=>V(p).Dot(normal)>0f;
        var vertices=_map.PhysicalVertices.Where(v=>Front(v.Position)).ToDictionary(v=>v.Id,v=>Point(v.Position));
        var tiles=_map.Tiles.Where(t=>Front(t.Center)&&t.Boundary.All(vertices.ContainsKey))
            .Select(t=>new ViewTile(t,Point(t.Center),t.Boundary.Select(id=>vertices[id]).ToArray())).ToArray();
        return new(tiles,vertices);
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

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero,Size),new Color("#14212c"));
        if(_map is null || _state is null || _state.Workers.Count==0) return;
        var view=Project();
        foreach(var tile in view.Tiles)
        {
            var color=Terrain(tile.Tile.State.Terrain);
            if(!tile.Tile.State.UnitVisible && !tile.Tile.State.CommercialVisible) color=color.Darkened(0.45f);
            DrawColoredPolygon(tile.Polygon,color);
            DrawPolyline(tile.Polygon.Append(tile.Polygon[0]).ToArray(),new Color("#243743"),1.5f,true);
        }
        foreach(var river in _map.Rivers)
            if(view.Vertices.TryGetValue(river.From,out var from)&&view.Vertices.TryGetValue(river.To,out var to))
                DrawLine(from,to,new Color("#53c5ef"),2.5f,true);
        var byTile=view.Tiles.ToDictionary(t=>t.Tile.State.Tile);
        foreach(var group in _state.Workers.GroupBy(w=>w.Tile))
            if(byTile.TryGetValue(group.Key,out var tile))
            {
                DrawCircle(tile.Center,GaCartographicStyle.SiteDiameter(group.Count())+2f,new Color("#f4d06f"));
                if(group.Any(w=>w.Worker==_selected))
                    DrawArc(tile.Center,12f,0,Mathf.Tau,32,Colors.White,2f,true);
            }
        foreach(var move in _state.PendingMoves)
            if(byTile.TryGetValue(move.Origin,out var a)&&byTile.TryGetValue(move.Target,out var b))
                DrawLine(a.Center,b.Center,Colors.White,3f,true);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if(_map is null || @event is not InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click || click.Position.Y<100f) return;
        var hit=Project().Tiles.FirstOrDefault(t=>Geometry2D.IsPointInPolygon(click.Position,t.Polygon));
        if(hit is null) return;
        var own=_state.Workers.FirstOrDefault(w=>w.Tile==hit.Tile.State.Tile);
        if(own is not null) { _selected=own.Worker; Refresh(); }
        else Execute(()=>_player.QueueMove(_selected,hit.Tile.State.Tile));
        AcceptEvent();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if(_player is null || @event is not InputEventKey {Pressed:true,Echo:false} key) return;
        if(key.Keycode==Key.E) Execute(()=>_player.Advance());
        else if(key.Keycode==Key.Escape) Execute(()=>_player.CancelMove(_selected));
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void RunSmoke()
    {
        try
        {
            if(_state.Turn!=0 || _state.Workers.Count!=1 || _buy.Disabled==false ||
                _map.Tiles.Count==0 || Project().Tiles.Count==0)
                throw new InvalidOperationException("Invalid initial scene.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=1 || _state.CashScaled.Sign<=0 || _buy.Disabled)
                throw new InvalidOperationException("First real close or purchase eligibility missing.");
            _buy.EmitSignal(Button.SignalName.Pressed);
            if(_player.Growth.PendingQuantity!=1UL) throw new InvalidOperationException("Purchase callback failed.");
            // Exercise an actual native map click on a neighboring land
            // polygon. Boundary identity proves adjacency, not route cost.
            var view=Project();
            var source=view.Tiles.Single(t=>t.Tile.State.Tile==_state.Workers[0].Tile);
            var target=view.Tiles.FirstOrDefault(t=>t.Tile.State.Tile!=source.Tile.State.Tile &&
                SuefTacticalMovementRules.EntryEffort(t.Tile.State.Terrain).HasValue &&
                t.Tile.Boundary.Intersect(source.Tile.Boundary).Count()==2);
            if(target is null) throw new InvalidOperationException("No visible land neighbor.");
            _GuiInput(new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,Position=target.Center});
            if(_state.PendingMoves.Count!=1) throw new InvalidOperationException("Map move callback failed.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=2 || _state.Workers.Count!=2 || _state.PendingMoves.Count!=0 ||
                _player.Growth.LifetimePurchases!=1UL || _player.Growth.PendingQuantity!=0UL ||
                !_state.Workers.Any(w=>w.Worker==_selected && w.Tile==target.Tile.State.Tile))
                throw new InvalidOperationException("Verified second close failed.");
            GD.Print("GA_SUEF_LAB_PASS turn=2 workers=2 canonical=true scene=true");
            GetTree().Quit();
        }
        catch(Exception e) { Fail(e); }
    }

    private void Fail(Exception e)
    {
        GD.PushError("GA_SUEF_LAB_FAIL "+e);
        if(_status is not null) _status.Text=e.Message;
        if(_smoke) GetTree().Quit(1);
    }
}
