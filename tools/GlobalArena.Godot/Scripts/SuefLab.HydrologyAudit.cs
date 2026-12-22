using Godot;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private Dictionary<StrategicCellId,SuefExpandedLakeTile>? _reviewExpansion;
    private bool _showReviewExpansion;
    private Button? _lakeReviewButton,_lakeOverlayButton;

    private void RefreshLakeReviewButtons()
    {
        if(_lakeReviewButton is not null)
        {
            _lakeReviewButton.Visible=_geographyReview&&_faultReviewOn is null;
            _lakeReviewButton.Disabled=!_reviewHydroTile.HasValue;
        }
        if(_lakeOverlayButton is not null)
            _lakeOverlayButton.Visible=_geographyReview&&_reviewExpansion is not null;
    }

    private void ClearLakeExpansion()
    {
        _reviewExpansion=null;_showReviewExpansion=false;
        RefreshLakeReviewButtons();
    }

    private void ToggleLakeExpansion()
    {
        if(_faultReviewOn is not null){_status.Text="Fault review: donor lake expansion disabled.";return;}
        if(_reviewExpansion is null){_status.Text="Select a lake and press F10 first.";return;}
        _showReviewExpansion=!_showReviewExpansion;
        _status.Text=_showReviewExpansion?"EXPERIMENTAL LAKE FOOTPRINT — not applied | F11 original map":
            "Original geography | F11 experimental footprint";
        RequestMapRedraw();
    }

    private void DrawLakeExpansion(ViewTile tile)
    {
        if(!_geographyReview||!_showReviewExpansion||_reviewExpansion is null||
            !_reviewExpansion.TryGetValue(tile.Tile.State.Tile.FineStrategicCellId,out var wet)||
            SuefTerrainClassifier.Surface(tile.Tile.State.Terrain)!=FoundationFineSurfaceKind.Land)return;
        var fill=new Color(0.15f,0.65f,0.85f,wet.WholeWater?0.88f:0.28f+0.30f*wet.AreaMicro/1_000_000f);
        _canvas.DrawColoredPolygon(tile.Polygon,fill);
        if(wet.WholeWater)_canvas.DrawPolyline(tile.Polygon.Append(tile.Polygon[0]).ToArray(),new Color("#b4f2ff"),1.5f,true);
    }

    private void OpenHydrologyAudit()
    {
        try { OpenHydrologyAuditCore(); }
        catch(Exception e)
        {
            _status.Text="Lake hydrology failed: "+e.Message;
            GD.PushError("GA_SUEF_HYDRO_ERROR "+e);
        }
    }

    private void OpenHydrologyAuditCore()
    {
        if(DisplayMap.FaultReview is { } fault)
        {
            if(_reviewHydroTile is not { } selected)
            {
                _status.Text="Click a fault-review tile, then F10.";
                return;
            }
            var reading=SuefFaultTileInspection.Read(fault,selected.FineStrategicCellId);
            var faultMessage=SuefFaultTileInspection.Format(reading);
            _inspector.Title="Water / relief — prepared fault review";
            _inspector.DialogText=faultMessage;
            _inspector.PopupCentered(new Vector2I(1050,620));
            GD.Print("GA_FAULT_TILE_INSPECT "+faultMessage.Replace("\n"," | "));
            return;
        }
        if(!_geographyReview||_reviewHydroTile is not { } tile)
        {
            _status.Text="In full geography review (F8), click a lake first.";
            return;
        }
        GD.Print($"GA_SUEF_HYDRO_REQUEST tile={tile.FineStrategicCellId.Value}");
        ClearLakeExpansion();
        var report=_player.ReviewLakeHydrology(DisplayMap,tile,includeExpansion:true);
        if(report is null)
        {
            _status.Text=$"Tile {tile.FineStrategicCellId.Value}: no retained lake equilibrium.";
            _inspector.Title="Lake hydrology (review only)";
            _inspector.DialogText=_status.Text+" Select an inland retained lake, not ocean water.";
            _inspector.PopupCentered(new Vector2I(540,180));
            GD.Print("GA_SUEF_HYDRO_NO_BALANCE "+_status.Text);
            return;
        }
        var b=report.Equilibrium.Balance;
        string M(long raw)=>FormattableString.Invariant($"{raw/1_000_000.0:F3} M");
        string N(double value)=>FormattableString.Invariant($"{value:F1}");
        string Edge(SuefIntegratedRiverReading r)=>$"E{r.Residual.Edge.Value}: {M(r.Residual.FlowRaw)} ({r.Role})";
        var first=report.OutletPath.FirstOrDefault();
        var dryGaps=report.OutletPath.Where(r=>r.Reading.IsRiver&&!r.Materialized).ToArray();
        var firstGap=dryGaps.Length==0?"None on raw outlet path":
            Edge(dryGaps[0].Reading)+$"; mouth {M(dryGaps[0].ReceivingMouthRaw)} / {M(dryGaps[0].RequiredMouthRaw)}, branch {M(dryGaps[0].BranchMouthRaw)}"+
            (dryGaps[0].SameLakeReturn?" (same-lake return)":"");
        var maturity=report.OriginalOutletIncision is { } cut?
            $"{cut.MaturityMicro/1_000_000.0:P0}; incision {cut.DepthRaw} raw":
            "No original incision matched to final outlet";
        var contacts=report.ComponentContacts.Where(r=>DisplayMap.Rivers.Any(x=>x.Edge.FineStrategicEdgeId==r.Residual.Edge)).ToArray();
        var rows=new List<string>{
            $"Tile {report.SelectedTile.Value} | Lake component: {report.ComponentTiles} tiles / {report.ComponentBasins} basin(s)",
            $"Selected basin {report.Equilibrium.Basin.Value}: {report.BasinLakeTiles} mapped lake tiles",
            $"Supply {M(b.SupplyRaw)} = local {M(report.LocalSupplyRaw)} + imported {M(report.ImportedSupplyRaw)}",
            $"Loss {M(b.LossRaw)} = mapped {M(report.LossOnMappedLakeRaw)} + partial/other {M(report.LossOutsideMappedLakeRaw)}",
            $"Outlet {M(b.OutletRaw)} | Balance error {b.SupplyRaw-b.LossRaw-b.OutletRaw}",
            $"Level / spill (2x height raw): {b.LevelSumRaw} / {report.Equilibrium.SpillLevelSumRaw}",
            $"Wet area {N(b.AreaMicro/1_000_000.0)} tile-equivalents | Mean depth ~{N(report.MeanDepthRaw)} raw",
            $"Storage index {b.StorageSumRaw} | Maturity: {maturity}",
            $"Ocean connection (canonical): {report.CanonicalOceanConnection?.ToString()??"Unavailable"}",
            $"Outlet E{report.Equilibrium.OutletEdge.Value}: {first.Reading.Role}, materialized={first.Materialized}",
            $"First nonmaterialized dry reach: {firstGap}",
            $"Raw path: {report.OutletPath.Count} reaches; coast V{report.CoastalTerminal.Value}, receipt {M(report.CoastalReceiptRaw)}",
            $"Materialized component contacts: {contacts.Length}; strongest: "+
                (contacts.Length==0?"None":string.Join("; ",contacts.Take(3).Select(Edge))),
            "Flow / depth / storage use internal indices, not SI units. Basin totals are not component totals. Full trace in Godot log."
        };
        if(report.HydraulicCandidate is { } h)
        {
            var candidate=h.Candidate;
            rows.Add($"Experimental finite outlet (not applied): head {(candidate.LevelSumRaw-h.OriginalLevelSumRaw)/2.0:F1} raw; area {N(candidate.AreaMicro/1_000_000.0)} tile-equivalents; outflow {M(candidate.OutletRaw)}");
            rows.Add($"Candidate additional tiles {h.AdditionalCandidateTiles}; topology review={h.RequiresTopologyReview}; alternative boundary level {h.AlternativeSillSumRaw?.ToString()??"none"}");
        }
        if(report.ConnectedExpansion is { } x)
        {
            var e=x.Result.Balance;
            _reviewExpansion=x.Tiles.ToDictionary(t=>t.Tile);
            _showReviewExpansion=true;
            RefreshLakeReviewButtons();
            var land=DisplayMap.Tiles.Where(t=>SuefTerrainClassifier.Surface(t.State.Terrain)==FoundationFineSurfaceKind.Land)
                .Select(t=>t.State.Tile.FineStrategicCellId).ToHashSet();
            int newWhole=x.Tiles.Count(t=>t.WholeWater&&land.Contains(t.Tile));
            rows.Add($"CONNECTED EXPANSION (not applied): area {N(x.OriginalAreaMicro/1_000_000.0)} -> {N(e.AreaMicro/1_000_000.0)} tile-equivalents; {newWhole} additional whole water tiles");
            rows.Add($"Stage {e.LevelSumRaw}; loss {M(e.LossRaw)}; discharge {M(e.OutletRaw)} across {x.Result.Outlets.Count(o=>o.FlowRaw>0)} exits; unresolved {M(e.UnresolvedRaw)}");
            rows.Add($"Other basin contacts {x.OtherBasinContacts}; local approximation, no downstream re-route. Close dialog; F11 compares overlay (solid blue: whole; transparent: partial).");
            _status.Text="EXPERIMENTAL LAKE FOOTPRINT — not applied | F11 original map";
            RequestMapRedraw();
        }
        var message=string.Join("\n",rows);
        _inspector.Title="Lake hydrology (review only)";
        _inspector.DialogText=message;
        _inspector.PopupCentered(new Vector2I(1050,650));
        GD.Print("GA_SUEF_HYDRO_AUDIT "+message.Replace("\n"," | "));
        foreach(var contact in report.ComponentContacts)
            GD.Print($"GA_SUEF_HYDRO_CONTACT {Edge(contact)} from={contact.Residual.From.Value} to={contact.Residual.To.Value}");
        foreach(var reach in report.OutletPath)
            GD.Print($"GA_SUEF_HYDRO_PATH {Edge(reach.Reading)} from={reach.Reading.Residual.From.Value} to={reach.Reading.Residual.To.Value} visible={reach.Materialized} mouth={reach.ReceivingMouthRaw}/{reach.RequiredMouthRaw} branch={reach.BranchMouthRaw} return={reach.SameLakeReturn}");
    }
}
