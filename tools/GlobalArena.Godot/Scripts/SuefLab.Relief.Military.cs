using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private void DrawMilitaryTokens(IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles)
    {
        foreach(var group in _map.MilitaryUnits.GroupBy(u=>u.Tile))
        {
            if(!tiles.TryGetValue(group.Key,out var tile))continue;
            var owners=group.GroupBy(u=>u.Owner).OrderBy(g=>g.Key.Value).ToArray();
            for(int i=0;i<owners.Length;i++)
            {
                var p=tile.Center+new Vector2((i-(owners.Length-1)*0.5f)*15,-15);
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

        private void BuildMilitary(SuefPlayerMap source,IReadOnlyDictionary<PhysicalTacticalTileId,SiteGeometry> sites)
        {
            ClearMilitary();
            var up=_camera.GlobalTransform.Basis.Y.Normalized();
            var right=_camera.GlobalTransform.Basis.X.Normalized();
            foreach(var tile in source.MilitaryUnits.GroupBy(u=>u.Tile))
            {
                if(!sites.TryGetValue(tile.Key,out var site))continue;
                var groups=tile.GroupBy(u=>(u.Owner,u.Kind)).OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Kind).ToArray();
                for(int i=0;i<groups.Length;i++)
                {
                    var group=groups[i];float k=site.Footprint;
                    float pixel=0.007f*k*Math.Min(1f,3f/groups.Length);
                    var anchor=site.Center+right*((i-(groups.Length-1)*0.5f)*0.29f*k)+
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
            if(!_representedMilitary.SetEquals(source.MilitaryUnits.Where(u=>local.Contains(u.Tile)).Select(u=>u.Unit)))
                throw new InvalidOperationException("Military figure scope differs from disclosed projection.");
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
            var family=SuefIndustrialFamily.Infantry;
            _player.AdvanceWithMilitaryIndustryOrders(new[]{new SuefIndustrialFundingOrder(_state.Owner,worker.Tile,family,capital)},
                new[]{new SuefIndustrialWorkOrder(worker.Worker,1UL)});Refresh();
            for(int i=0;i<6&&!_state.OwnIndustrialProjects.Any(p=>p.Node==worker.Tile&&p.Family==family&&p.Activated);i++)
            {
                _player.AdvanceWithMilitaryIndustryOrders(Array.Empty<SuefIndustrialFundingOrder>(),new[]{new SuefIndustrialWorkOrder(worker.Worker,1UL)});Refresh();
            }
            if(!_state.OwnIndustrialProjects.Any(p=>p.Node==worker.Tile&&p.Family==family&&p.Activated))
                throw new InvalidOperationException("Military factory did not commission.");
            _selected=worker.Worker;FocusSelected();
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
            _playerRelief!.VerifyMilitary(_map,ReliefPresentation());
            if(_playerRelief.MilitaryFigureUnits!=0)throw new InvalidOperationException("Factory invented a unit.");
            await Capture("10_military_factory");
            // The native purchase validates province membership, money and
            // installed opening throughput. No fixture grant or fake unit.
            _player.AdvanceWithMilitaryPurchase(worker.Tile,tile.Regions[0],1U);Refresh();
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
            GD.Print("GA_SUEF_MILITARY_VISUAL_PASS native_purchase=true projection=true strategic=true authority=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }
}
