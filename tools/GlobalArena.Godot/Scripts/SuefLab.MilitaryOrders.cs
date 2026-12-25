using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // The isolated preview has no persistence. Keep one explicit military
    // intention until the normal End Turn publishes it with civilian drafts.
    // Map gestures may replace a draft for the same unit, never another unit's.
    // No optimistic simulation, treasury debit, or movement on a UI click.
    private sealed record MilitaryDraft(string Description,Action Publish,PhysicalTacticalTileId? Origin=null,PhysicalTacticalTileId? Target=null,
        PhysicalTacticalEdgeId? OriginRiver=null,PhysicalTacticalEdgeId? TargetRiver=null,MilitaryUnitId? Unit=null);
    private MilitaryDraft? _militaryDraft;
    private MilitaryUnitId? _militarySelected;
    private Button _militaryOpen=null!,_militaryFactory=null!,_militaryContinue=null!,_militaryBuy=null!,_militaryArm=null!,_militaryEngage=null!,_militaryHostile=null!,_militaryCancel=null!;
    private AcceptDialog _militaryDialog=null!;
    private Label _militaryContext=null!;
    private OptionButton _militaryType=null!,_militaryProvince=null!,_militaryOwn=null!,_militaryContact=null!;
    private LineEdit _militaryMoney=null!;
    private IReadOnlyList<SuefPlayerMilitaryType> _militaryTypes=Array.Empty<SuefPlayerMilitaryType>();
    private IReadOnlyList<SuefMapMilitaryUnit> _militaryOwnRows=Array.Empty<SuefMapMilitaryUnit>(),_militaryContactRows=Array.Empty<SuefMapMilitaryUnit>();
    private IReadOnlyList<StrategicCellId> _militaryProvinces=Array.Empty<StrategicCellId>();
    private PhysicalTacticalTileId _militarySite;

    private void AdvanceInteractive()
    {
        if(_militaryDraft is { } draft)
        {
            draft.Publish(); // native admission; exception retains the draft
            _militaryDraft=null;
        }
        else _player.Advance();
        _moveArmed=false;
    }

    private void CancelMilitaryDraft()
    {
        _militaryDraft=null;
    }

    private void RefreshMilitaryButton()
    {
        if(_militarySelected.HasValue&&!_map.MilitaryUnits.Any(u=>u.Unit==_militarySelected&&u.Owner==_state.Owner))
            _militarySelected=null;
        _militaryOpen.Text=_militaryDraft is null?"Military":"Military *";
        _militaryOpen.TooltipText=_militaryDraft?.Description??"Military production and orders";
    }

    private void ComposeMilitaryOrders()
    {
        _militaryDialog=new AcceptDialog{Title="Military orders — preview",Exclusive=true,OkButtonText="Close"};
        AddChild(_militaryDialog);
        var body=new VBoxContainer{CustomMinimumSize=new Vector2(500,0)};
        _militaryDialog.AddChild(body);
        _militaryContext=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};body.AddChild(_militaryContext);
        OptionButton Choice(string caption)
        {
            body.AddChild(new Label{Text=caption});
            var option=new OptionButton();body.AddChild(option);return option;
        }
        Button Command(string label,Action action)
        {
            var button=new Button{Text=label};body.AddChild(button);
            button.Pressed+=()=>TryMilitaryUi(action);return button;
        }
        _militaryType=Choice("Unit / required factory family");
        _militaryProvince=Choice("Administrative province for purchase");
        _militaryMoney=new LineEdit{Text="0.5",PlaceholderText="Factory investment (money)"};body.AddChild(_militaryMoney);
        _militaryFactory=Command("Queue factory funding + work",()=>QueueMilitaryFactory(false));
        _militaryContinue=Command("Queue work on unfinished factory",()=>QueueMilitaryFactory(true));
        _militaryBuy=Command("Queue unit purchase",QueueMilitaryPurchase);
        _militaryOwn=Choice("Own unit to command");
        _militaryOwn.ItemSelected+=i=>{
            if(i>=0&&i<_militaryOwnRows.Count){_militarySelected=_militaryOwnRows[(int)i].Unit;_moveArmed=false;RequestMapRedraw();}
        };
        _militaryArm=Command("Select unit on map (optional)",SelectMilitaryForMap);
        _militaryContact=Choice("Detected foreign contact at selected tile");
        _militaryEngage=Command("Queue engagement",QueueMilitaryEngagement);
        _militaryHostile=Command("Queue declaration of hostility",QueueMilitaryHostility);
        _militaryCancel=Command("Cancel military draft",()=>{CancelMilitaryDraft();RefreshOrders();RefreshMilitaryButton();RequestMapRedraw();OpenMilitaryOrders();});
    }

    private void OpenMilitaryOrders()
    {
        if(!MilitaryPreview)return;
        var worker=_state.Workers.FirstOrDefault(w=>w.Worker==_selected);
        var tile=_map.Tiles.FirstOrDefault(t=>t.State.Tile==_selectedTile)??_map.Tiles.FirstOrDefault(t=>t.State.Tile==worker?.Tile);
        if(tile is null){_status.Text="Select a known tile.";return;}
        _militarySite=tile.State.Tile;
        _militaryContext.Text=$"Tile {_militarySite.FineStrategicCellId.Value} | worker {(worker is null?"none":worker.Worker.Value.ToString())}\n"+
            $"Draft: {_militaryDraft?.Description??"None"}. One military action per turn in this preview.";
        _militaryTypes=_player.MilitaryTypes();_militaryType.Clear();
        foreach(var type in _militaryTypes)
            _militaryType.AddItem($"{type.Name} / {type.Family} | {FormatMicro(type.PriceMoneyMicro)}");
        _militaryProvinces=tile.Regions;_militaryProvince.Clear();
        foreach(var province in _militaryProvinces)_militaryProvince.AddItem($"Province {province.Value}");
        _militaryOwnRows=_map.MilitaryUnits.Where(u=>u.Owner==_state.Owner).ToArray();_militaryOwn.Clear();
        foreach(var u in _militaryOwnRows)_militaryOwn.AddItem($"{u.Kind} | {MilitaryPositionName(u)}"+
            (u.OwnCommanderName is { } commander?$" | Commander: {commander}":$" | #{u.Unit.Value}")+
            (u.OwnRemainingTravelMicro is { } remaining?$" | travelling ({remaining/1_000_000.0:F2} turns left)":""));
        if(_militaryVisualSmoke&&_militaryOwnRows.Count>0)
        {
            for(int i=0;i<_militaryOwnRows.Count;i++)
            {
                string? commander=_militaryOwnRows[i].OwnCommanderName;
                if(string.IsNullOrWhiteSpace(commander)||!_militaryOwn.GetItemText(i).Contains("Commander: "+commander))
                    throw new InvalidOperationException("Actual own commander name was not presented.");
            }
            GD.Print("GA_SUEF_COMMANDER_PRESENTATION_PASS");
        }
        int selected=Array.FindIndex(_militaryOwnRows.ToArray(),u=>u.Unit==_militarySelected);
        if(selected>=0)_militaryOwn.Select(selected);
        _militaryContactRows=_map.MilitaryUnits.Where(u=>u.Owner!=_state.Owner&&(u.TilePosition==_militarySite||u.River is { } edge&&_map.Rivers.Any(r=>r.Edge==edge&&tile.Boundary.Contains(r.From)&&tile.Boundary.Contains(r.To)))).ToArray();_militaryContact.Clear();
        foreach(var u in _militaryContactRows)_militaryContact.AddItem($"{u.Kind} #{u.Unit.Value} | civ {u.Owner.Value} | {MilitaryPositionName(u)}");
        bool free=_militaryDraft is null&&!_atlas;
        _militaryFactory.Disabled=_militaryContinue.Disabled=!free||worker?.Tile!=_militarySite||_militaryTypes.Count==0;
        _militaryBuy.Disabled=!free||_militaryTypes.Count==0||_militaryProvinces.Count==0;
        _militaryArm.Disabled=_atlas||_militaryOwnRows.Count==0;
        _militaryEngage.Disabled=!free||_militaryOwnRows.Count==0||_militaryContactRows.Count==0;
        _militaryHostile.Disabled=!free||_militaryContactRows.Count==0;
        _militaryCancel.Disabled=_militaryDraft is null;
        if(!_militaryDialog.Visible)_militaryDialog.PopupCentered();
    }

    private void TryMilitaryUi(Action action)
    {
        try{action();}
        catch(Exception e){_status.Text=e.Message;if(_militaryDialog.Visible)_militaryContext.Text=e.Message;}
    }

    private SuefPlayerMilitaryType MilitaryType()=>_militaryType.Selected>=0&&_militaryType.Selected<_militaryTypes.Count?
        _militaryTypes[_militaryType.Selected]:throw new InvalidOperationException("Choose a unit type.");
    private SuefMapMilitaryUnit MilitaryOwn()=>_militaryOwn.Selected>=0&&_militaryOwn.Selected<_militaryOwnRows.Count?
        _militaryOwnRows[_militaryOwn.Selected]:throw new InvalidOperationException("Choose an own unit.");
    private SuefMapMilitaryUnit MilitaryContact()=>_militaryContact.Selected>=0&&_militaryContact.Selected<_militaryContactRows.Count?
        _militaryContactRows[_militaryContact.Selected]:throw new InvalidOperationException("Choose a detected contact.");

    private void SetMilitaryDraft(MilitaryDraft draft)
    {
        if(!MilitaryPreview||_atlas||_geographyReview)
            throw new InvalidOperationException("Return to tactical player view.");
        if(_militaryDraft is { } previous&&(!draft.Unit.HasValue||previous.Unit!=draft.Unit))
            throw new InvalidOperationException("One military action per turn in this preview. Cancel the other draft first.");
        _militaryDraft=draft;_moveArmed=false;
        _militaryDialog.Hide();RefreshOrders();RefreshMilitaryButton();RequestMapRedraw();
        _status.Text=draft.Description+" — pending End Turn.";
    }

    private void QueueMilitaryFactory(bool continuing)
    {
        var type=MilitaryType();var node=_militarySite;var worker=_selected;
        if(!_state.Workers.Any(w=>w.Worker==worker&&w.Tile==node))throw new InvalidOperationException("Select a worker at the factory site.");
        ulong amount=0;
        if(!continuing&&!TryReadFundingMoney(_militaryMoney.Text,out amount))throw new ArgumentException("Enter positive factory funding.");
        SetMilitaryDraft(new($"{(continuing?"Continue":"Build")} {type.Family} at {node.FineStrategicCellId.Value}",
            ()=>_player.AdvanceWithMilitaryFactory(worker,node,type.Type,amount)));
    }
    private void QueueMilitaryPurchase()
    {
        var type=MilitaryType();var node=_militarySite;
        if(_militaryProvince.Selected<0||_militaryProvince.Selected>=_militaryProvinces.Count)throw new ArgumentException("Choose a province.");
        var province=_militaryProvinces[_militaryProvince.Selected];
        SetMilitaryDraft(new($"Purchase {type.Name} at {node.FineStrategicCellId.Value}",()=>_player.AdvanceWithMilitaryPurchase(node,province,type.Type)));
    }
    private static string MilitaryPositionName(SuefMapMilitaryUnit unit)=>unit.River is { } edge
        ?$"river {edge.FineStrategicEdgeId.Value}":$"tile {unit.Tile.FineStrategicCellId.Value}";
    private void SelectMilitaryAt(PhysicalTacticalTileId tile)
    {
        var unit=_map.MilitaryUnits.Where(u=>u.TilePosition==tile&&u.Owner==_state.Owner)
            .OrderBy(u=>u.Unit.Value).FirstOrDefault();
        _militarySelected=unit?.Unit;
        if(unit is not null)_moveArmed=false;
    }
    // Explicit river picking keeps the ordinary tile action unambiguous,
    // even where a visible river runs through a small relief polygon.
    private static PhysicalTacticalEdgeId? PickMilitaryRiver(SuefPlayerMap map,LocalView view,Vector2 point)
    {
        const float tolerance=10f; // presentation pixels, not a simulation radius
        PhysicalTacticalEdgeId? best=null;float distance=tolerance*tolerance;
        foreach(var river in map.Rivers.OrderBy(r=>r.Edge.FineStrategicEdgeId.Value))
        {
            if(!view.Vertices.TryGetValue(river.From,out var a)||!view.Vertices.TryGetValue(river.To,out var b))continue;
            var ab=b-a;float length=ab.LengthSquared();if(length<=1e-6f)continue;
            float t=Mathf.Clamp((point-a).Dot(ab)/length,0f,1f);
            float d=point.DistanceSquaredTo(a+t*ab);
            if(d<distance){distance=d;best=river.Edge;}
        }
        return best;
    }
    private PhysicalTacticalEdgeId? HitMilitaryRiver(Vector2 point)
        =>PickMilitaryRiver(_map,ReliefActive?ReliefPresentation():Project(),point);
    private void SelectMilitaryRiver(PhysicalTacticalEdgeId edge)
    {
        var unit=_map.MilitaryUnits.Where(u=>u.River==edge&&u.Owner==_state.Owner)
            .OrderBy(u=>u.Unit.Value).FirstOrDefault();
        _militarySelected=unit?.Unit;
        if(unit is null){_status.Text=$"River {edge.FineStrategicEdgeId.Value} — no own unit.";return;}
        _moveArmed=false;_status.Text=$"Selected {unit.Kind} #{unit.Unit.Value} on river {edge.FineStrategicEdgeId.Value}.";
    }
    private void SelectMilitaryForMap()
    {
        if(_atlas||_geographyReview)throw new InvalidOperationException("Return to tactical player view.");
        _militarySelected=MilitaryOwn().Unit;_moveArmed=false;
        _militaryDialog.Hide();RequestMapRedraw();
        _status.Text="Right-click to move or attack a detected enemy; Shift+right-click a visible river.";
    }

    // Resolve intent from the owner-scoped map, not the hidden world.
    // Diplomacy only distinguishes an enemy from a neutral/ally; native
    // admission still decides range, movement, combat and transport.
    private static SuefMapMilitaryUnit? MilitaryEnemyAt(IEnumerable<SuefMapMilitaryUnit> visible,
        CivilizationId owner,PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? river,
        Func<CivilizationId,bool> isEnemy)
        =>visible.Where(u=>u.Owner!=owner&&u.TilePosition==tile&&u.River==river&&isEnemy(u.Owner))
            .OrderBy(u=>u.Unit.Value).FirstOrDefault();

    private void QueueMilitaryContext(PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? river)
    {
        if(tile.HasValue==river.HasValue)throw new ArgumentException("Choose exactly one destination.");
        var own=_map.MilitaryUnits.Single(u=>u.Unit==_militarySelected&&u.Owner==_state.Owner);
        var enemy=MilitaryEnemyAt(_map.MilitaryUnits,_state.Owner,tile,river,_player.IsMilitaryEnemy);
        if(enemy is not null)
            SetMilitaryDraft(CreateMilitaryEngagementDraft(own,enemy,()=>_player.AdvanceWithMilitaryEngagement(own.Unit,enemy.Unit)));
        else QueueMilitaryPosition(tile,river);
    }
    private void QueueMilitaryPosition(PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? river)
    {
        if(tile.HasValue==river.HasValue)throw new ArgumentException("Choose exactly one destination.");
        if(river.HasValue&&!_map.Rivers.Any(r=>r.Edge==river.Value))
            throw new InvalidOperationException("Choose a disclosed river.");
        var unit=_map.MilitaryUnits.Single(u=>u.Unit==_militarySelected&&u.Owner==_state.Owner);
        SetMilitaryDraft(CreateMilitaryMoveDraft(unit,tile,river,
            ()=>_player.AdvanceWithQualifiedMilitaryMove(unit.Unit,unit.TilePosition,unit.River,tile,river)));
    }

    private static MilitaryDraft CreateMilitaryMoveDraft(SuefMapMilitaryUnit unit,
        PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? river,Action publish)
    {
        if(tile.HasValue==river.HasValue)throw new ArgumentException("Choose exactly one destination.");
        if(unit.OwnRemainingTravelMicro.HasValue)throw new InvalidOperationException("Unit already has pending travel.");
        if(unit.TilePosition==tile&&unit.River==river)throw new ArgumentException("Choose a different destination.");
        string target=river is { } edge?$"river {edge.FineStrategicEdgeId.Value}":$"tile {tile!.Value.FineStrategicCellId.Value}";
        return new($"Move unit {unit.Unit.Value} to {target}",publish,
            unit.TilePosition,tile,unit.River,river,unit.Unit);
    }
    private static MilitaryDraft CreateMilitaryEngagementDraft(SuefMapMilitaryUnit attacker,SuefMapMilitaryUnit defender,Action publish)
        =>new($"Engage contact {defender.Unit.Value} with {attacker.Unit.Value}",publish,
            attacker.TilePosition,defender.TilePosition,attacker.River,defender.River,attacker.Unit);
    private void QueueMilitaryEngagement()
    {
        var attacker=MilitaryOwn();var defender=MilitaryContact();
        SetMilitaryDraft(CreateMilitaryEngagementDraft(attacker,defender,
            ()=>_player.AdvanceWithMilitaryEngagement(attacker.Unit,defender.Unit)));
    }
    private void QueueMilitaryHostility()
    {
        var contact=MilitaryContact();
        SetMilitaryDraft(new($"Declare hostility toward civilization {contact.Owner.Value}",
            ()=>_player.AdvanceWithMilitaryHostility(contact.Owner)));
    }
    private void DrawMilitarySelection(LocalView view,IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> tiles)
    {
        var unit=_map.MilitaryUnits.FirstOrDefault(u=>u.Unit==_militarySelected&&u.Owner==_state.Owner);
        if(unit is not null&&MilitaryScreenAnchor(unit,view,tiles,_map.Rivers.ToDictionary(r=>r.Edge)) is { } center)
            _canvas.DrawArc(center,17f,0,Mathf.Tau,32,new Color("#ffd27a"),2f,true);
        if(_militaryDraft is { } draft)
        {
            var rivers=_map.Rivers.ToDictionary(r=>r.Edge);
            Vector2? Anchor(PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? edge)
            {
                if(tile is { } t&&tiles.TryGetValue(t,out var row))return row.Center;
                if(edge is { } e&&rivers.TryGetValue(e,out var r)&&
                    view.Vertices.TryGetValue(r.From,out var a)&&view.Vertices.TryGetValue(r.To,out var b))return (a+b)*0.5f;
                return null;
            }
            if(Anchor(draft.Origin,draft.OriginRiver) is { } from&&Anchor(draft.Target,draft.TargetRiver) is { } to)
                _canvas.DrawLine(from,to,new Color("#ffd27a"),3f,true);
        }
    }
}
