using Godot;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private void OpenHydrologyAudit()
    {
        if(!_geographyReview||_reviewHydroTile is not { } tile)
        {
            _status.Text="In full geography review (F8), click a lake first.";
            return;
        }
        var report=_player.ReviewLakeHydrology(DisplayMap,tile);
        if(report is null)
        {
            _status.Text="Select a retained lake in an equilibrium or matured geography.";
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
        var message=string.Join("\n",rows);
        _inspector.Title="Lake hydrology (review only)";
        _inspector.DialogText=message;
        _inspector.PopupCentered(new Vector2I(920,520));
        GD.Print("GA_SUEF_HYDRO_AUDIT "+message.Replace("\n"," | "));
        foreach(var contact in report.ComponentContacts)
            GD.Print($"GA_SUEF_HYDRO_CONTACT {Edge(contact)} from={contact.Residual.From.Value} to={contact.Residual.To.Value}");
        foreach(var reach in report.OutletPath)
            GD.Print($"GA_SUEF_HYDRO_PATH {Edge(reach.Reading)} from={reach.Reading.Residual.From.Value} to={reach.Reading.Residual.To.Value} visible={reach.Materialized} mouth={reach.ReceivingMouthRaw}/{reach.RequiredMouthRaw} branch={reach.BranchMouthRaw} return={reach.SameLakeReturn}");
    }
}
