using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // The actual river midpoint is shared with the river/trade layer.
    // Both endpoints must be present in this local projection.
    private static Vector2? MilitaryScreenAnchor(SuefMapMilitaryUnit unit,LocalView view,
        IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,SuefMapRiver> rivers)
    {
        if(unit.TilePosition is { } tile&&tiles.TryGetValue(tile,out var row))return row.Center;
        if(unit.River is { } edge&&rivers.TryGetValue(edge,out var river)&&
            view.Vertices.TryGetValue(river.From,out var a)&&view.Vertices.TryGetValue(river.To,out var b))
            return (a+b)*0.5f;
        return null;
    }

    private void DrawMilitaryTokens(LocalView view,IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles)
    {
        var rivers=_map.Rivers.ToDictionary(r=>r.Edge);
        foreach(var group in _map.MilitaryUnits.GroupBy(u=>(u.TilePosition,u.River)))
        {
            if(MilitaryScreenAnchor(group.First(),view,tiles,rivers) is not { } center)continue;
            var owners=group.GroupBy(u=>u.Owner).OrderBy(g=>g.Key.Value).ToArray();
            for(int i=0;i<owners.Length;i++)
            {
                var p=center+new Vector2((i-(owners.Length-1)*0.5f)*15,group.Key.River.HasValue?0:-15);
                _canvas.DrawRect(new Rect2(p-new Vector2(6,5),new Vector2(12,10)),GaCivilizationVisualIdentity.ColorFor(owners[i].Key.Value));
                _canvas.DrawRect(new Rect2(p-new Vector2(6,5),new Vector2(12,10)),Colors.White,false,1);
            }
        }
    }

    private sealed partial class PlayerRelief
    {
        private readonly Node3D _militaryLayer;
        private readonly HashSet<MilitaryUnitId> _representedMilitary=new();
        private readonly Dictionary<SuefMilitaryFigureKind,Texture2D> _militaryTextures=new();

        private void ClearMilitary()
        {
            foreach(var child in _militaryLayer.GetChildren()){_militaryLayer.RemoveChild(child);child.QueueFree();}
            _representedMilitary.Clear();
        }
        private Texture2D MilitaryTexture(SuefMilitaryFigureKind kind)
        {
            if(_militaryTextures.TryGetValue(kind,out var texture))return texture;
            var name=kind switch
            {
                SuefMilitaryFigureKind.Infantry=>"infantry",SuefMilitaryFigureKind.Armor=>"armor",
                SuefMilitaryFigureKind.Naval=>"naval",SuefMilitaryFigureKind.Air=>"air",
                _=>"token"
            };
            texture=GD.Load<Texture2D>("res://Art/ReliefLab/"+name+".svg");
            _militaryTextures.Add(kind,texture);return texture;
        }

        private void BuildMilitary(SuefPlayerMap source,IReadOnlyDictionary<PhysicalTacticalTileId,SiteGeometry> sites,
            IReadOnlyDictionary<StrategicVertexId,Vector3> positions)
        {
            ClearMilitary();
            if(!source.MilitaryUnits.Any())return;
            var up=_camera.GlobalTransform.Basis.Y.Normalized();
            var right=_camera.GlobalTransform.Basis.X.Normalized();
            var rivers=source.Rivers.ToDictionary(r=>r.Edge);
            foreach(var tile in source.MilitaryUnits.GroupBy(u=>(u.TilePosition,u.River)))
            {
                Vector3 center;float footprint;
                if(tile.Key.TilePosition is { } at&&sites.TryGetValue(at,out var site))
                {center=site.Center;footprint=site.Footprint;}
                else if(tile.Key.River is { } edge&&rivers.TryGetValue(edge,out var river)&&
                    positions.TryGetValue(river.From,out var a)&&positions.TryGetValue(river.To,out var b))
                {
                    center=(a+b)*0.5f;
                    footprint=new Vector2(a.X-b.X,a.Z-b.Z).Length()*1.75f;
                }
                else continue;
                if(footprint<=0f)continue;
                var groups=tile.GroupBy(u=>(u.Owner,u.Kind)).OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Kind).ToArray();
                for(int i=0;i<groups.Length;i++)
                {
                    var group=groups[i];float k=footprint;
                    float pixel=0.007f*k*Math.Min(1f,3f/groups.Length);
                    var anchor=center+right*((i-(groups.Length-1)*0.5f)*0.29f*k)+
                        Vector3.Up*(group.Key.Kind==SuefMilitaryFigureKind.Air?0.8f*k:0.09f*k);
                    var sprite=new Sprite3D{Texture=MilitaryTexture(group.Key.Kind),Billboard=BaseMaterial3D.BillboardModeEnum.Enabled,
                        PixelSize=pixel,Shaded=false,Centered=true,NoDepthTest=false,
                        Position=anchor+up*(48f*pixel)};
                    var badge=new Label3D{Text=group.Count()>1?$"×{group.Count()}":"●",
                        Billboard=BaseMaterial3D.BillboardModeEnum.Enabled,FontSize=32,OutlineSize=10,
                        PixelSize=0.004f*k,Modulate=GaCivilizationVisualIdentity.ColorFor(group.Key.Owner.Value),
                        OutlineModulate=Colors.Black,NoDepthTest=false,Position=anchor+up*(110f*pixel)};
                    _militaryLayer.AddChild(sprite);_militaryLayer.AddChild(badge);
                    foreach(var u in group)_representedMilitary.Add(u.Unit);
                }
            }
        }

        internal void VerifyMilitary(SuefPlayerMap source,LocalView view)
        {
            var local=view.Tiles.Select(t=>t.Tile.State.Tile).ToHashSet();
            var rivers=source.Rivers.ToDictionary(r=>r.Edge);
            bool InView(SuefMapMilitaryUnit u)=>u.TilePosition is { } tile?local.Contains(tile):
                u.River is { } edge&&rivers.TryGetValue(edge,out var river)&&
                view.Vertices.ContainsKey(river.From)&&view.Vertices.ContainsKey(river.To);
            if(!_representedMilitary.SetEquals(source.MilitaryUnits.Where(InView).Select(u=>u.Unit)))
                throw new InvalidOperationException("Military figure scope differs from disclosed projection.");
        }
        // Detached presentation fixture only. No player state or map
        // authority is modified. Exercise the same token/relief paths
        // even when the native purchase smoke begins far from rivers.
        internal void VerifyRiverMilitaryGeometry(SuefPlayerMap source,CivilizationId owner)
        {
            var river=source.Rivers.FirstOrDefault()??new SuefMapRiver(
                new PhysicalTacticalEdgeId(source.Physical,new StrategicEdgeId(1UL)),
                new StrategicVertexId(1UL),new StrategicVertexId(2UL),1L,default);
            var figure=new SuefMapMilitaryUnit(new MilitaryUnitId(ulong.MaxValue),owner,river.Edge,
                SuefMilitaryFigureKind.Naval,6U,1_000_000UL);
            var fixture=source with {Rivers=new[]{river},MilitaryUnits=new[]{figure}};
            var sites=new Dictionary<PhysicalTacticalTileId,SiteGeometry>();
            var positions=new Dictionary<StrategicVertexId,Vector3>{
                {river.From,new Vector3(1,2,3)},{river.To,new Vector3(5,4,7)}};
            var screen=new Dictionary<StrategicVertexId,Vector2>{
                {river.From,new Vector2(10,20)},{river.To,new Vector2(30,40)}};
            var view=new LocalView(Array.Empty<ViewTile>(),screen,Array.Empty<Vector2[]>(),Vector2.Zero,1f);
            var byTile=new Dictionary<PhysicalTacticalTileId,ViewTile>();
            if(MilitaryScreenAnchor(figure,view,byTile,new Dictionary<PhysicalTacticalEdgeId,SuefMapRiver>{{river.Edge,river}})
                !=new Vector2(20,30))throw new InvalidOperationException("River token is not on its edge midpoint.");
            // Exact same projected vertices as the visible river stroke.
            // A failed Shift pick never falls back to a bank tile.
            if(PickMilitaryRiver(fixture,view,new Vector2(20,30))!=river.Edge||
                PickMilitaryRiver(fixture,view,new Vector2(80,90)).HasValue||
                PickMilitaryRiver(fixture with {Rivers=Array.Empty<SuefMapRiver>()},view,new Vector2(20,30)).HasValue)
                throw new InvalidOperationException("River pick differs from disclosed geometry.");
            var bank=new PhysicalTacticalTileId(source.Physical,new StrategicCellId(1UL));
            var ashore=new SuefMapMilitaryUnit(figure.Unit,owner,bank,SuefMilitaryFigureKind.Infantry,1U,1_000_000UL);
            int publications=0;
            var launch=CreateMilitaryMoveDraft(ashore,null,river.Edge,()=>publications++);
            var land=CreateMilitaryMoveDraft(figure,bank,null,()=>publications++);
            if(publications!=0||launch.Origin!=bank||launch.OriginRiver.HasValue||
                launch.TargetRiver!=river.Edge||launch.Target.HasValue||land.OriginRiver!=river.Edge||
                land.Origin.HasValue||land.Target!=bank||land.TargetRiver.HasValue)
                throw new InvalidOperationException("Qualified draft aliased a bank or published eagerly.");
            launch.Publish();
            if(publications!=1)throw new InvalidOperationException("Qualified draft did not publish once on invocation.");
            bool rejected=false;
            try{_=CreateMilitaryMoveDraft(figure with {OwnRemainingTravelMicro=250_000UL},bank,null,()=>publications++);}
            catch(InvalidOperationException){rejected=true;}
            if(!rejected||publications!=1)throw new InvalidOperationException("Pending journey allowed replacement.");
            BuildMilitary(fixture,sites,positions);
            VerifyMilitary(fixture,view);
            if(MilitaryFigureUnits!=1||_militaryLayer.GetChildCount()!=2)
                throw new InvalidOperationException("River figure requires no bank site.");
            var sprite=_militaryLayer.GetChildren().OfType<Sprite3D>().Single();
            float k=new Vector2(4,4).Length()*1.75f;
            var expected=(positions[river.From]+positions[river.To])*0.5f+Vector3.Up*(0.09f*k)
                +_camera.GlobalTransform.Basis.Y.Normalized()*(48f*0.007f*k);
            if(sprite.Position.DistanceSquaredTo(expected)>1e-8f)
                throw new InvalidOperationException("River relief anchor differs from its physical midpoint.");
            positions.Remove(river.To);screen.Remove(river.To);
            if(PickMilitaryRiver(fixture,view,new Vector2(20,30)).HasValue)
                throw new InvalidOperationException("Clipped river remained selectable.");
            BuildMilitary(fixture,sites,positions);VerifyMilitary(fixture,view);
            if(MilitaryFigureUnits!=0)throw new InvalidOperationException("Incomplete river geometry leaked a figure.");
            ClearMilitary();
            GD.Print("GA_SUEF_RIVER_FIGURE_PASS midpoint=true bank_independent=true clipped=true");
            GD.Print("GA_SUEF_RIVER_ORDER_PASS pick=true clipped=true inert=true qualified=true pending=true");
        }

        internal int MilitaryFigureUnits=>_representedMilitary.Count;
    }

    private async void RunMilitaryVisualSmoke()
    {
        try
        {
            async System.Threading.Tasks.Task Capture(string name)
            {
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                var dir=System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PLAYER_CAPTURE_DIR");
                if(string.IsNullOrEmpty(dir))return;
                System.IO.Directory.CreateDirectory(dir);
                if(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir,name+".png"))!=Error.Ok)
                    throw new InvalidOperationException("Military capture failed.");
            }
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(_map.MilitaryUnits.Count!=0)throw new InvalidOperationException("Unexpected opening military figures.");
            const ulong capital=500_000UL,price=250_000UL;
            var required=GlobalArenaMoneyScale.FromMoneyMicro(capital+price);
            while(_state.CashScaled<required&&_state.Turn<24UL)
            {
                var next=_state.Turn+1UL;_advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=next)throw new InvalidOperationException("Military funding opening failed: "+_status.Text);
            }
            if(_state.CashScaled<required)throw new InvalidOperationException("Military fixture did not earn purchase and construction cash.");
            var worker=_state.Workers.First(w=>w.Activity==PhysicalWorkerActivity.Producing);
            var tile=_map.Tiles.Single(t=>t.State.Tile==worker.Tile);
            var funding=_player.MilitaryIndustryFundingForUnit(worker.Tile,1U,capital);
            _selected=worker.Worker;_selectedTile=worker.Tile;_actorSelected=true;
            var draftOpening=_player.CaptureContinuation().OpeningHash;
            _militaryOpen.EmitSignal(Button.SignalName.Pressed);
            _militaryType.Select(0);_militaryMoney.Text="0.5";
            _militaryFactory.EmitSignal(Button.SignalName.Pressed);
            if(_militaryDraft is null||_player.CaptureContinuation().OpeningHash!=draftOpening||_state.OwnIndustrialProjects.Count!=0)
                throw new InvalidOperationException("Factory UI did not create an inert draft.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_militaryDraft is not null)throw new InvalidOperationException("Factory draft failed to publish: "+_status.Text);
            for(int i=0;i<6&&!_state.OwnIndustrialProjects.Any(p=>p.Matches(funding)&&p.Activated);i++)
            {
                _militaryOpen.EmitSignal(Button.SignalName.Pressed);_militaryType.Select(0);
                _militaryContinue.EmitSignal(Button.SignalName.Pressed);
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_militaryDraft is not null)throw new InvalidOperationException("Factory work failed: "+_status.Text);
            }
            if(!_state.OwnIndustrialProjects.Any(p=>p.Matches(funding)&&p.Activated))
                throw new InvalidOperationException("Military factory did not commission.");
            _selected=worker.Worker;FocusSelected();
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
            _playerRelief!.VerifyMilitary(_map,ReliefPresentation());
            if(_playerRelief.MilitaryFigureUnits!=0)throw new InvalidOperationException("Factory invented a unit.");
            await Capture("10_military_factory");
            // The native purchase validates province membership, money and
            // installed opening throughput. No fixture grant or fake unit.
            draftOpening=_player.CaptureContinuation().OpeningHash;
            _militaryOpen.EmitSignal(Button.SignalName.Pressed);_militaryType.Select(0);_militaryProvince.Select(0);
            _militaryBuy.EmitSignal(Button.SignalName.Pressed);
            if(_militaryDraft is null||_map.MilitaryUnits.Count!=0||_player.CaptureContinuation().OpeningHash!=draftOpening)
                throw new InvalidOperationException("Purchase UI mutated opening.");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_militaryDraft is not null)throw new InvalidOperationException("Purchase draft failed: "+_status.Text);
            var unit=_map.MilitaryUnits.Single(u=>u.Owner==_state.Owner);
            if(unit.OwnType!=1U||unit.Tile!=worker.Tile||unit.Kind!=SuefMilitaryFigureKind.Infantry)
                throw new InvalidOperationException("Native purchase not projected.");
            _playerRelief.VerifyMilitary(_map,ReliefPresentation());
            if(_playerRelief.MilitaryFigureUnits!=1)throw new InvalidOperationException("Native infantry missing from relief.");
            var before=_player.CaptureContinuation().OpeningHash;
            await Capture("11_military_infantry");
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.M});await Capture("12_military_atlas");
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.M});
            _playerRelief.VerifyMilitary(_map,ReliefPresentation());
            if(_player.CaptureContinuation().OpeningHash!=before)throw new InvalidOperationException("Military presentation changed authority.");
            // Select a real own unit through the military dialog, arm
            // movement, use the same right-click handler as the player.
            var origin=_map.Tiles.Single(t=>t.State.Tile==unit.Tile);
            var candidates=ReliefPresentation().Tiles.Where(t=>t.Tile.State.Tile!=unit.Tile&&
                t.Tile.Boundary.Intersect(origin.Boundary).Count()==2&&
                t.Tile.State.Terrain is not (SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater))
                .Where(t=>_playerRelief.Pick(t.Center)==t.Tile.State.Tile).ToArray();
            if(candidates.Length==0)throw new InvalidOperationException("No known adjacent land for military UI smoke.");
            _militaryOpen.EmitSignal(Button.SignalName.Pressed);_militaryOwn.Select(0);
            _militaryArm.EmitSignal(Button.SignalName.Pressed);
            OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=candidates[0].Center});
            if(_militaryDraft is null||_player.CaptureContinuation().OpeningHash!=before)
                throw new InvalidOperationException("Military right-click failed to queue inert draft.");
            await Capture("13_military_move_draft");
            // Cancellation must not advance or relocate. Requeue and
            // publish using the normal end-turn button.
            _militaryOpen.EmitSignal(Button.SignalName.Pressed);_militaryCancel.EmitSignal(Button.SignalName.Pressed);_militaryDialog.Hide();
            if(_militaryDraft is not null||_player.CaptureContinuation().OpeningHash!=before)
                throw new InvalidOperationException("Military cancellation mutated authority.");
            bool moved=false;
            foreach(var candidate in candidates)
            {
                _militaryOpen.EmitSignal(Button.SignalName.Pressed);_militaryOwn.Select(0);_militaryArm.EmitSignal(Button.SignalName.Pressed);
                OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=candidate.Center});
                if(_militaryDraft is null)throw new InvalidOperationException("Military requeue failed.");
                var turn=_state.Turn;
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn==turn)
                {
                    if(_militaryDraft is null||_player.CaptureContinuation().OpeningHash!=before)
                        throw new InvalidOperationException("Rejected military turn lost intent or changed authority.");
                    GD.Print("GA_SUEF_MILITARY_MOVE_REJECT "+_status.Text);
                    CancelMilitaryDraft();RefreshOrders();RefreshMilitaryButton();continue;
                }
                if(_state.Turn!=turn+1UL||_militaryDraft is not null||
                    !_map.MilitaryUnits.Any(u=>u.Unit==unit.Unit&&u.Tile==candidate.Tile.State.Tile))
                    throw new InvalidOperationException("Accepted military movement differs from destination.");
                moved=true;break;
            }
            if(!moved)throw new InvalidOperationException("No admitted adjacent military movement.");
            _playerRelief.VerifyMilitary(_map,ReliefPresentation());
            await Capture("14_military_moved");
            await VerifyGeographyReview(Capture);
            _playerRelief.VerifyRiverMilitaryGeometry(_map,_state.Owner);
            GD.Print("GA_SUEF_MILITARY_ORDERS_PASS factory=true purchase=true draft=true cancel=true move=true");
            GD.Print("GA_SUEF_MILITARY_VISUAL_PASS native_purchase=true projection=true strategic=true authority=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }
}
