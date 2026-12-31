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

    // A road menu row identifies an action and tier, not an edge or an
    // estimated price. Each endpoint keeps its own authoritative quote.
    private static bool SameRoadPlacement(SuefWorkerContextChoice a,SuefWorkerContextChoice b)=>
        a.RoadNeighbor.HasValue&&b.RoadNeighbor.HasValue&&a.Worker==b.Worker&&
        a.Action==b.Action&&a.NextLevel==b.NextLevel;

    private IEnumerable<SuefWorkerContextChoice> RoadPlacementChoices(SuefWorkerContextChoice selected)=>
        _workerContextQuotes.Where(choice=>SameRoadPlacement(choice,selected)&&CanQueueContextChoice(choice));

    private string PlacementQuoteReading(PhysicalTacticalTileId? tile)
    {
        if(tile is { } target&&_placementTargets.TryGetValue(target,out var quote))
        {
            var impact=FoodAssignmentImpact(quote);
            return $"{WorkerContextName(quote)} | cash {FormatMicro(quote.MoneyMicro)} | work {FormatMicro(quote.WorkMicro)} worker-turns | click to queue"+
                (impact.Length==0?"":" | "+impact);
        }
        return $"Placement: {_placementTargets.Count} available target(s). Hover for exact quote; left-click to queue. Right-click/Esc cancels.";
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
        // Road placement uses every admitted endpoint for the action/tier,
        // without projecting the representative row's cost onto other edges.
        // Productive construction is still restricted to the worker's tile.
        if(selected.RoadNeighbor.HasValue)
        {
            foreach(var choice in RoadPlacementChoices(selected))
                _placementTargets.Add(choice.RoadNeighbor!.Value,choice);
        }
        else
            _placementTargets.Add(selected.Target.Node,selected);
        if(!ConstructionPlacementActive)
        {
            _status.Text="No admitted construction target.";
            return;
        }
        _moveArmed=false;
        _workerContextDialog.Hide();
        _status.Text=PlacementQuoteReading(_hoverTile);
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
