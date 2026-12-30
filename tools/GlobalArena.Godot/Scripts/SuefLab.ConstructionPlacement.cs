using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // A transient placement is not an economic draft. Only a click on an
    // admitted target may transfer a quote to the existing draft ledger.
    private readonly Dictionary<PhysicalTacticalTileId,SuefWorkerContextChoice> _placementTargets=new();
    private bool ConstructionPlacementActive=>_placementTargets.Count!=0;

    private static bool IsPlacementChoice(SuefWorkerContextChoice choice)=>
        choice.Action is SuefWorkerContextAction.Cultivate or SuefWorkerContextAction.Upgrade
            or SuefWorkerContextAction.ContinueConstruction or SuefWorkerContextAction.BuildRoad
            or SuefWorkerContextAction.ContinueRoad;

    private void CancelConstructionPlacement()
    {
        _placementTargets.Clear();
    }

    private void BeginConstructionPlacement(SuefWorkerContextChoice selected)
    {
        if(_atlas||_geographyReview||!_actorSelected||selected.Worker!=_selected||
            !IsPlacementChoice(selected)||!CanQueueContextChoice(selected))
        {
            _status.Text="Select an available local construction order.";
            return;
        }
        CancelConstructionPlacement();
        // Roads may be placed on any quoted adjacent endpoint at the same
        // tier, price and effort. A productive site remains the worker's
        // current tile. No remote construction or new economic admission.
        foreach(var choice in _workerContextChoices)
        {
            if(choice.Worker!=selected.Worker||choice.Action!=selected.Action||
                choice.NextLevel!=selected.NextLevel||choice.MoneyMicro!=selected.MoneyMicro||
                choice.WorkMicro!=selected.WorkMicro||!CanQueueContextChoice(choice))continue;
            if(selected.RoadNeighbor.HasValue)
            {
                if(choice.RoadNeighbor is { } neighbor)_placementTargets[neighbor]=choice;
            }
            else if(choice==selected)_placementTargets[choice.Target.Node]=choice;
        }
        if(!ConstructionPlacementActive)
        {
            _status.Text="No admitted construction target.";
            return;
        }
        _moveArmed=false;
        _workerContextDialog.Hide();
        _status.Text="Placement: left-click a highlighted target. Right-click or Esc cancels.";
        RequestMapRedraw();
    }

    private void ConfirmConstructionPlacement(PhysicalTacticalTileId? tile)
    {
        if(tile is not { } target||!_placementTargets.TryGetValue(target,out var choice))
        {
            _status.Text="Choose a highlighted construction target. Right-click cancels.";
            return;
        }
        // Admission is checked again by the existing authority before any
        // replacement of a worker's draft. Invalid targets retain old orders.
        Execute(()=>{
            CommitWorkerContextChoice(choice);
            CancelConstructionPlacement();
        });
    }
}
