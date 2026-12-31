using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private readonly Dictionary<PhysicalTacticalTileId,SuefPrimaryProspect> _primaryProspects=new();
    private readonly Dictionary<PhysicalTacticalTileId,SuefSpatialDevelopmentSignals.Neighbor> _spatialProspects=new();
    private PhysicalWorkerId _prospectingWorker;
    private ulong _prospectingTurn;
    private SuefPrimaryProspect? _prospectingOrigin;
    private ulong _prospectingBestCrop;
    private bool PrimaryProspectingActive=>_primaryProspects.Count!=0&&_workerContextEnabled&&
        !_atlas&&!_geographyReview&&_actorSelected&&_selected==_prospectingWorker&&_state.Turn==_prospectingTurn;

    private void CancelPrimaryProspecting()
    {
        _primaryProspects.Clear();_spatialProspects.Clear();_prospectingOrigin=null;_prospectingBestCrop=0;
    }

    // Exact comparisons on the existing natural reference, not prices,
    // realized yield or a recommendation to move. No new thresholds.
    private static string ProspectComparison(ulong value,ulong origin)
        =>value>origin?"higher":value<origin?"lower":"same";
    private static bool BestLocalCrop(ulong value,ulong maximum)=>value>0&&value==maximum;
    private bool BestLocalCropSite(PhysicalTacticalTileId tile)
        =>_primaryProspects.TryGetValue(tile,out var row)&&BestLocalCrop(row.CropMicro,_prospectingBestCrop);

    // Neighbour polygons share projected boundaries. Paint ordinary
    // candidates first and the best positive sites last, independently
    // of tile enumeration order. All tied best sites have equal priority.
    private static IEnumerable<SuefPrimaryProspect> ProspectOutlineOrder(
        IEnumerable<SuefPrimaryProspect> rows,ulong maximum)
        =>rows.OrderBy(row=>BestLocalCrop(row.CropMicro,maximum))
            .ThenBy(row=>row.Tile.FineStrategicCellId.Value);

    private void DrawPrimaryProspectOutlines(IReadOnlyDictionary<PhysicalTacticalTileId,ViewTile> visible)
    {
        if(!PrimaryProspectingActive)return;
        foreach(var row in ProspectOutlineOrder(_primaryProspects.Values,_prospectingBestCrop))
        {
            if(!visible.TryGetValue(row.Tile,out var tile))continue;
            var outline=tile.Polygon.Append(tile.Polygon[0]).ToArray();
            _canvas.DrawPolyline(outline,
                BestLocalCropSite(row.Tile)?new Color("#87c49a"):new Color("#e8ba6c"),2.5f,true);
        }
    }

    private string PrimaryProspectReading(PhysicalTacticalTileId? tile)
    {
        if(tile is { } target&&_primaryProspects.TryGetValue(target,out var row)&&_prospectingOrigin is { } origin)
        {
            string Compare(ulong value,ulong current)=>target==origin.Tile?"":$" ({ProspectComparison(value,current)})";
            string site=target==origin.Tile?"Current site":"vs current site";
            string best=BestLocalCropSite(target)?" | Best local crop":"";
            string logistics=_spatialProspects.TryGetValue(target,out var signal)?
                $" | Crossing {FormatMicro(signal.CrossingTimeMicro)} turns | Free freight/unit {FormatMicro(signal.OwnCapitalFreightMicroPerWholeCargo)}":string.Empty;
            return $"Natural / worker-turn | {site}{best} | {ItemReading(row.BestCrop)} {FormatMicro(row.CropMicro)}{Compare(row.CropMicro,origin.CropMicro)} | Wood {FormatMicro(row.WoodMicro)}{Compare(row.WoodMicro,origin.WoodMicro)} | Stone {FormatMicro(row.StoneMicro)}{Compare(row.StoneMicro,origin.StoneMicro)}{logistics}";
        }
        return "Natural yields: gold = disclosed sites, green = highest positive local crop yield (ties included). Hover to compare; right-click to move; Esc exits.";
    }

    private void BeginPrimaryProspecting()
    {
        if(!_workerContextEnabled||_atlas||_geographyReview||!_actorSelected)return;
        CancelConstructionPlacement();
        CancelPrimaryProspecting();
        foreach(var row in WorkerContextSession.ReadPrimaryProspects(_selected))
            _primaryProspects.Add(row.Tile,row);
        if(_continuousTerritorial&&WorkerContextSession.ReadSpatialDevelopment(_selected) is { } spatial)
            foreach(var row in spatial.Neighbors)_spatialProspects.Add(row.Natural.Tile,row);
        _prospectingWorker=_selected;
        _prospectingTurn=_state.Turn;
        var local=_state.Workers.Single(w=>w.Worker==_selected).Tile;
        _prospectingOrigin=_primaryProspects.GetValueOrDefault(local);
        _prospectingBestCrop=_primaryProspects.Count==0?0:_primaryProspects.Values.Max(row=>row.CropMicro);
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
