using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private readonly Dictionary<PhysicalTacticalTileId,SuefPrimaryProspect> _primaryProspects=new();
    private PhysicalWorkerId _prospectingWorker;
    private ulong _prospectingTurn;
    private bool PrimaryProspectingActive=>_primaryProspects.Count!=0&&_workerContextEnabled&&
        !_atlas&&!_geographyReview&&_actorSelected&&_selected==_prospectingWorker&&_state.Turn==_prospectingTurn;

    private void CancelPrimaryProspecting()=>_primaryProspects.Clear();

    private string PrimaryProspectReading(PhysicalTacticalTileId? tile)
    {
        if(tile is { } target&&_primaryProspects.TryGetValue(target,out var row))
            return $"Natural reference / worker-turn | {ItemReading(row.BestCrop)} {FormatMicro(row.CropMicro)} | Wood {FormatMicro(row.WoodMicro)} | Stone {FormatMicro(row.StoneMicro)}";
        return "Prospecting: hover outlined sites for natural yields. Right-click to move; Esc exits.";
    }

    private void BeginPrimaryProspecting()
    {
        if(!_workerContextEnabled||_atlas||_geographyReview||!_actorSelected)return;
        CancelConstructionPlacement();
        CancelPrimaryProspecting();
        foreach(var row in WorkerContextSession.ReadPrimaryProspects(_selected))
            _primaryProspects.Add(row.Tile,row);
        _prospectingWorker=_selected;
        _prospectingTurn=_state.Turn;
        if(!PrimaryProspectingActive)
        {
            _status.Text="No disclosed local resource assessment.";
            return;
        }
        _workerContextDialog.Hide();
        _status.Text=PrimaryProspectReading(_hoverTile);
        RequestMapRedraw();
    }
}
