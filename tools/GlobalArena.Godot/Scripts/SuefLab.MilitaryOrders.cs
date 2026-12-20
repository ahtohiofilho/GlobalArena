using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // The isolated preview has no persistence. Keep one explicit military
    // intention until the normal End Turn publishes it with civilian drafts.
    // No optimistic simulation, treasury debit, or movement on a UI click.
    private sealed record MilitaryDraft(string Description,Action Publish,PhysicalTacticalTileId? Origin=null,PhysicalTacticalTileId? Target=null);
    private MilitaryDraft? _militaryDraft;
    private MilitaryUnitId? _militarySelected;
    private bool _militaryMoveArmed;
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
        _moveArmed=false;_militaryMoveArmed=false;
    }

    private void CancelMilitaryDraft()
    {
        _militaryDraft=null;_militaryMoveArmed=false;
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
            if(i>=0&&i<_militaryOwnRows.Count){_militarySelected=_militaryOwnRows[(int)i].Unit;RequestMapRedraw();}
        };
        _militaryArm=Command("Arm movement — right-click destination",ArmMilitaryMove);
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
        foreach(var u in _militaryOwnRows)_militaryOwn.AddItem($"{u.Kind} #{u.Unit.Value} | {MilitaryPositionName(u)}");
        int selected=Array.FindIndex(_militaryOwnRows.ToArray(),u=>u.Unit==_militarySelected);
        if(selected>=0)_militaryOwn.Select(selected);
        _militaryContactRows=_map.MilitaryUnits.Where(u=>u.Owner!=_state.Owner&&(u.TilePosition==_militarySite||u.River is { } edge&&_map.Rivers.Any(r=>r.Edge==edge&&tile.Boundary.Contains(r.From)&&tile.Boundary.Contains(r.To)))).ToArray();_militaryContact.Clear();
        foreach(var u in _militaryContactRows)_militaryContact.AddItem($"{u.Kind} #{u.Unit.Value} | civ {u.Owner.Value} | {MilitaryPositionName(u)}");
        bool free=_militaryDraft is null&&!_atlas;
        _militaryFactory.Disabled=_militaryContinue.Disabled=!free||worker?.Tile!=_militarySite||_militaryTypes.Count==0;
        _militaryBuy.Disabled=!free||_militaryTypes.Count==0||_militaryProvinces.Count==0;
        _militaryArm.Disabled=!free||_militaryOwnRows.Count==0;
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
        if(!MilitaryPreview||_atlas||_militaryDraft is not null)
            throw new InvalidOperationException("Cancel the existing military draft or return to tactical view.");
        _militaryDraft=draft;_militaryMoveArmed=false;_moveArmed=false;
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
        var unit=_map.MilitaryUnits.FirstOrDefault(u=>u.TilePosition==tile&&u.Owner==_state.Owner);
        if(unit is not null)_militarySelected=unit.Unit;
    }
    private void ArmMilitaryMove()
    {
        if(_atlas||_militaryDraft is not null)throw new InvalidOperationException("Military draft slot unavailable.");
        var own=MilitaryOwn();
        if(!own.TilePosition.HasValue)throw new InvalidOperationException("River movement orders are not yet enabled.");
        _militarySelected=own.Unit;_moveArmed=false;_militaryMoveArmed=true;
        _militaryDialog.Hide();RequestMapRedraw();_status.Text="Military move armed: right-click a known destination.";
    }
    private void QueueMilitaryMove(PhysicalTacticalTileId destination)
    {
        var unit=_map.MilitaryUnits.Single(u=>u.Unit==_militarySelected&&u.Owner==_state.Owner);
        if(!unit.TilePosition.HasValue)throw new InvalidOperationException("River movement orders are not yet enabled.");
        if(unit.Tile==destination)throw new ArgumentException("Choose a different destination.");
        SetMilitaryDraft(new($"Move unit {unit.Unit.Value} to {destination.FineStrategicCellId.Value}",
            ()=>_player.AdvanceWithMilitaryMove(unit.Unit,unit.Tile,destination),unit.Tile,destination));
    }
    private void QueueMilitaryEngagement()
    {
        var attacker=MilitaryOwn();var defender=MilitaryContact();
        SetMilitaryDraft(new($"Engage contact {defender.Unit.Value} with {attacker.Unit.Value}",
            ()=>_player.AdvanceWithMilitaryEngagement(attacker.Unit,defender.Unit),attacker.TilePosition,defender.TilePosition));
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
        if(_militaryDraft is {Origin:{ } from,Target:{ } to}&&tiles.TryGetValue(from,out var a)&&tiles.TryGetValue(to,out var b))
            _canvas.DrawLine(a.Center,b.Center,new Color("#ffd27a"),3f,true);
    }
}
