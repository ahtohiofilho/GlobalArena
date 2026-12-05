using System;
using System.Linq;
using Godot;
using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Godot;

public partial class GlobePreview
{
    private FoundationFineBoundaryHydrology? _r243fBoundary;
    private FoundationFineDepressionPotential? _r243fDepressions;
    private StrategicSphericalGeometry? _r243fGeometry;
    private MeshInstance3D? _r243fOverlay;
    private Label? _r243fLegend;
    private Button? _r243fNextProfile;
    private int _r243fMode;
    private bool _r243lIntegrated;
    private bool _r243vIntegrated;
    private FoundationFineRiverThermalNavigation? _r243vThermal;
    private FoundationFineAquaticTopology? _r243vAquatic;
    private bool _r243oCompare;
    private bool _r243pThermalCompare;
    private bool _r243qThermalCompare;
    private long _r243qRetained;
    private long _r243pRetained;
    private long _r243pOriginal;
    private int R243ComparisonCount => _r243pThermalCompare && !_r243qThermalCompare ? 2 : 3;
    private FoundationBoundaryHydrologyEdge[][]? _r243oFlows;
    private StrategicCellId[]? _r243oPotentialTiles;
    private int _r243oComponents;
    private const long R243OFlowMinimum = 500_000L;
    private FoundationFineRiverThresholds[] R243ActiveProfiles => _r243lIntegrated
        ? R243LProfiles : R243FProfiles;
    private static readonly FoundationFineRiverThresholds[] R243LProfiles =
    {
        FoundationFineRiverThresholds.R243GProvisionalG18,
        new(500_000L, 1_000_000L, 100_000L),
        new(1_000_000L, 2_000_000L, 100_000L),
        new(2_000_000L, 4_000_000L, 100_000L)
    };
    private static readonly FoundationFineRiverThresholds[] R243FProfiles =
    {
        new(500_000L, 1_000_000L, 100_000L),
        new(1_000_000L, 2_000_000L, 100_000L),
        new(2_000_000L, 4_000_000L, 100_000L)
    };

    // Trusted local diagnostic only. This is not the gameplay visibility
    // model, and it never exposes another civilization's economy.
    private void ConfigureR243FHydrology(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        RuntimeWorldBinding binding, StrategicSphericalGeometry geometry)
    {
        _r243vIntegrated = System.Environment.GetEnvironmentVariable("GA_NEXT_R243V_INTEGRATED_HYDROLOGY") == "1";
        _r243lIntegrated = System.Environment.GetEnvironmentVariable("GA_NEXT_R243L_INTEGRATED_HYDROLOGY") == "1";
        _r243qThermalCompare = System.Environment.GetEnvironmentVariable("GA_NEXT_R243Q_THERMAL_COMPARE") == "1";
        _r243pThermalCompare = _r243qThermalCompare || System.Environment.GetEnvironmentVariable("GA_NEXT_R243P_THERMAL_COMPARE") == "1";
        _r243oCompare = _r243pThermalCompare || System.Environment.GetEnvironmentVariable("GA_NEXT_R243O_COMPARE_HYDROLOGY") == "1";
        if (!_r243vIntegrated && !_r243oCompare && !_r243lIntegrated && System.Environment.GetEnvironmentVariable("GA_NEXT_R243F_HYDROLOGY") != "1") return;
        var identity = binding.HasMineralWorldIdentity
            ? FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography)
            : FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, geography);
        if (binding != RuntimeWorldBinding.FromFineFirst(world, incidence, geography, identity))
            throw new InvalidOperationException("Hydrology diagnostic requires matching signed terrain.");
        var hydrology = FoundationFineHydrology.Generate(world, incidence, geography);
        _r243fBoundary = FoundationFineBoundaryHydrology.Generate(hydrology);
        _r243fDepressions = FoundationFineDepressionPotential.Generate(hydrology, _r243fBoundary);
        _r243fGeometry = geometry;
        if (_r243vIntegrated)
        {
            _r243vThermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
            _r243vAquatic = FoundationFineAquaticTopology.GenerateSpillThermal(world, incidence, geography);
            if (_r243vThermal.SourceIdentity != _r243fBoundary.SourceIdentity ||
                _r243vAquatic.SourceIdentity != _r243vThermal.SourceIdentity || !_r243vAquatic.UsesSpillThermal ||
                !_r243vAquatic.Locations.Where(n => n.Kind == FoundationAquaticLocationKind.RiverEdge)
                    .Select(n => n.Ordinal).SequenceEqual(_r243vThermal.Readings
                    .Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)
                    .Select(r => r.Hydraulic.Edge.Flow.Edge.Value)))
                throw new InvalidOperationException("Integrated visual requires identical signed B.2 candidate sets.");
        }
        else if (_r243oCompare)
        {
            var spill = FoundationFineSpillDrainage.Generate(hydrology);
            var basins = FoundationFineSpillBasinDrainage.Generate(hydrology);
            if (spill.SourceIdentity != _r243fBoundary.SourceIdentity ||
                basins.SourceIdentity != _r243fBoundary.SourceIdentity)
                throw new InvalidOperationException("Hydrology comparison requires a common signed source.");
            _r243oFlows = new[]
            {
                _r243fBoundary.Edges.ToArray(),
                spill.Edges.Select(e => e.Flow).ToArray(),
                basins.Edges.Select(e => e.Flow).ToArray()
            };
            _r243oPotentialTiles = basins.Basins.SelectMany(b => b.PotentialWholeTiles)
                .Distinct().OrderBy(c => c.Value).ToArray();
            _r243oComponents = basins.Basins.Count;
            if (_r243pThermalCompare)
            {
                var thermal = FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true);
                var thermalBasins = FoundationFineSpillBasinDrainage.Generate(thermal);
                if (thermalBasins.SourceIdentity != basins.SourceIdentity)
                    throw new InvalidOperationException("Thermal comparison requires matching terrain.");
                _r243pRetained = Enumerable.Range(0, thermal.Fields.Count).Sum(i => thermal.RetainedRunoff.GetRawValue(i));
                _r243pOriginal = basins.CoastalRunoffRaw;
                if (thermalBasins.CoastalRunoffRaw + _r243pRetained != _r243pOriginal)
                    throw new InvalidOperationException("Thermal comparison runoff imbalance.");
                _r243oFlows = new[] { basins.Edges.Select(e => e.Flow).ToArray(),
                    thermalBasins.Edges.Select(e => e.Flow).ToArray() };
                if (_r243qThermalCompare)
                {
                    var q = FoundationFineHydrology.Generate(world, incidence, geography,
                        thermalRunoff: true, thermalProfile: FoundationThermalRunoffProfile.R243Q);
                    var qBasins = FoundationFineSpillBasinDrainage.Generate(q);
                    _r243qRetained = Enumerable.Range(0, q.Fields.Count).Sum(i => q.RetainedRunoff.GetRawValue(i));
                    if (qBasins.SourceIdentity != basins.SourceIdentity ||
                        qBasins.CoastalRunoffRaw + _r243qRetained != _r243pOriginal)
                        throw new InvalidOperationException("R243Q thermal comparison identity or runoff imbalance.");
                    _r243oFlows = new[] { _r243oFlows[0], _r243oFlows[1],
                        qBasins.Edges.Select(e => e.Flow).ToArray() };
                }
            }
        }
        _r243fOverlay ??= new MeshInstance3D
        {
            Name = "R243FHydrologyOverlay",
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            }
        };
        if (_r243fOverlay.GetParent() is null) _planet!.AddChild(_r243fOverlay);
        _r243fLegend ??= new Label
        {
            Name = "R243FHydrologyLegend",
            Position = new Vector2(12f, 12f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 10
        };
        _r243fLegend.AddThemeColorOverride("font_color", Colors.White);
        _r243fLegend.AddThemeColorOverride("font_shadow_color", Colors.Black);
        _r243fLegend.AddThemeConstantOverride("shadow_offset_x", 1);
        _r243fLegend.AddThemeConstantOverride("shadow_offset_y", 1);
        if (_r243fLegend.GetParent() is null) AddChild(_r243fLegend);
        if (_r243fNextProfile is null)
        {
            _r243fNextProfile = new Button
            {
                Name = "R243FHydrologyNextProfile",
                Text = _r243vIntegrated ? "NEXT HYDROLOGY / OFF" : _r243pThermalCompare ? "NEXT THERMAL / OFF" : _r243oCompare ? "NEXT MODEL / OFF" : "NEXT PROFILE / OFF",
                Position = new Vector2(12f, 82f),
                CustomMinimumSize = new Vector2(168f, 30f),
                MouseFilter = Control.MouseFilterEnum.Stop,
                FocusMode = Control.FocusModeEnum.None,
                ZIndex = 10
            };
            _r243fNextProfile.Pressed += () => { CycleR243FHydrology(); };
            AddChild(_r243fNextProfile);
        }
        _r243fMode = 1;
        RebuildR243FHydrology();
    }

    private bool CycleR243FHydrology()
    {
        if (_r243fBoundary is null || _mapMode != SignedG18MapMode) return false;
        _r243fMode = (_r243fMode + 1) % (_r243vIntegrated ? 4 : _r243oCompare ? R243ComparisonCount + 1 : R243ActiveProfiles.Length + 1);
        RebuildR243FHydrology();
        return true;
    }

    private void RefreshR243FHydrologyVisibility()
    {
        bool visible = _mapMode == SignedG18MapMode && _r243fMode != 0;
        if (_r243fOverlay is not null) _r243fOverlay.Visible = visible;
        if (_r243fNextProfile is not null)
            _r243fNextProfile.Visible = _mapMode == SignedG18MapMode;
        if (_r243fLegend is not null)
        {
            _r243fLegend.Visible = _mapMode == SignedG18MapMode;
            if (_r243fMode == 0) _r243fLegend.Text = "HYDROLOGY QA | OFF";
        }
    }

    private void RebuildR243FHydrology()
    {
        if (_r243fBoundary is null || _r243fDepressions is null ||
            _r243fGeometry is null || _r243fOverlay is null || _r243fLegend is null) return;
        if (_r243fMode == 0)
        {
            RefreshR243FHydrologyVisibility();
            return;
        }
        if (_r243vIntegrated)
        {
            RebuildR243VHydrology();
            return;
        }
        if (_r243oCompare)
        {
            RebuildR243OHydrologyComparison();
            return;
        }
        var profile = R243ActiveProfiles[_r243fMode - 1];
        var classified = FoundationFineRiverClassification.Generate(_r243fBoundary, profile);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        int rivers = 0, navigable = 0, depressions = 0;
        // Width is relative to fine-cell scale, not physical river width.
        float width = 0.09f / MathF.Sqrt(_r243fGeometry.Cells.Count);
        Vector3 Point(StrategicVertexId id) =>
            ToGodot(_r243fGeometry.GetVertex(id).Position).Normalized();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            AddVertex(tool, a, color); AddVertex(tool, b, color); AddVertex(tool, c, color);
            AddVertex(tool, a, color); AddVertex(tool, c, color); AddVertex(tool, d, color);
        }
        foreach (var r in classified.Readings)
        {
            if (r.Kind == FoundationFineRiverKind.NotCanonized) continue;
            bool nav = r.Kind == FoundationFineRiverKind.NavigableCandidate;
            rivers++;
            if (nav) navigable++;
            var a = Point(r.Flow.From);
            var b = Point(r.Flow.To);
            var side = a.Cross(b).Normalized() * width * (nav ? 2.3f : 1f);
            const float radius = 1.0025f;
            Quad((a-side).Normalized()*radius, (a+side).Normalized()*radius,
                (b+side).Normalized()*radius, (b-side).Normalized()*radius,
                nav ? new Color(0.20f, 1f, 0.92f) : new Color(0.12f, 0.49f, 1f));
        }
        foreach (var d in _r243fDepressions.Readings)
        {
            if (d.RetentionDepthSumRaw <= 0L) continue;
            depressions++;
            var p = Point(d.Vertex);
            var axis = MathF.Abs(p.Dot(Vector3.Up)) > 0.9f ? Vector3.Right : Vector3.Up;
            var u = p.Cross(axis).Normalized() * width * 2.5f;
            var v = p.Cross(u).Normalized() * width * 2.5f;
            const float radius = 1.0035f;
            Quad((p+u).Normalized()*radius, (p+v).Normalized()*radius,
                (p-u).Normalized()*radius, (p-v).Normalized()*radius,
                new Color(1f, 0.74f, 0.16f));
        }
        _r243fOverlay.Mesh = rivers + depressions == 0 ? null : (tool.Commit() ??
            throw new InvalidOperationException("Hydrology diagnostic mesh is empty."));
        string profileName = _r243lIntegrated && _r243fMode == 1 ? " | R243G CALIBRATED" : "";
        _r243fLegend.Text = $"HYDROLOGY QA {_r243fMode}/{R243ActiveProfiles.Length}{profileName}\n" +
            $"Blue: river {rivers-navigable} | Cyan: navigation candidate {navigable}\n" +
            $"Amber: retention potential {depressions} (not lakes)";
        RefreshR243FHydrologyVisibility();
        GD.Print($"GA_NEXT_R243F_HYDROLOGY_READY profile={_r243fMode} rivers={rivers} navigable={navigable} depressions={depressions} source=signed_fine");
        if (_r243lIntegrated && _r243fMode == 1)
            GD.Print($"GA_NEXT_R243L_HYDROLOGY_READY river_min={profile.RiverMinimumFlowRaw} nav_min={profile.NavigableMinimumFlowRaw} drop_max={profile.NavigableMaximumDropSumRaw} canonical={rivers} navigable={navigable} depressions={depressions} source=signed_fine");
    }

    // The three alternatives use exactly the same visibility threshold,
    // colour and width. No navigation or ice decision is made here.
    private void RebuildR243OHydrologyComparison()
    {
        if (_r243oFlows is null || _r243oPotentialTiles is null ||
            _r243fGeometry is null || _r243fOverlay is null || _r243fLegend is null) return;
        var geometry = _r243fGeometry;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        float width = 0.09f / MathF.Sqrt(geometry.Cells.Count);
        var riverColor = new Color(0.20f, 0.77f, 1f);
        var tileColor = new Color(1f, 0.70f, 0.20f);
        Vector3 Point(StrategicVertexId id) =>
            ToGodot(geometry.GetVertex(id).Position).Normalized();
        bool showTiles = _r243pThermalCompare || _r243fMode == 3;
        int tileCount = showTiles ? _r243oPotentialTiles.Length : 0;
        if (showTiles)
        {
            // Diagnostic coverage only, not a new water surface or lake.
            // Use an inset so the underlying tile boundary stays visible.
            foreach (var id in _r243oPotentialTiles)
            {
                var cell = geometry.GetCell(id);
                var center = ToGodot(cell.Center).Normalized();
                Vector3 Inset(StrategicVertexId v) =>
                    center.Lerp(Point(v), 0.82f).Normalized() * 1.0016f;
                for (int i = 0; i < cell.BoundaryVertexIds.Count; i++)
                {
                    AddVertex(tool, center * 1.0016f, tileColor);
                    AddVertex(tool, Inset(cell.BoundaryVertexIds[i]), tileColor);
                    AddVertex(tool, Inset(cell.BoundaryVertexIds[(i + 1) % cell.BoundaryVertexIds.Count]), tileColor);
                }
            }
        }
        int rivers = 0;
        foreach (var flow in _r243oFlows[_r243fMode - 1])
        {
            if (flow.FlowRaw < R243OFlowMinimum) continue;
            rivers++;
            var a = Point(flow.From);
            var b = Point(flow.To);
            var side = a.Cross(b).Normalized() * width;
            const float radius = 1.0025f;
            var p = (a - side).Normalized() * radius;
            var q = (a + side).Normalized() * radius;
            var r = (b + side).Normalized() * radius;
            var s = (b - side).Normalized() * radius;
            AddVertex(tool, p, riverColor); AddVertex(tool, q, riverColor); AddVertex(tool, r, riverColor);
            AddVertex(tool, p, riverColor); AddVertex(tool, r, riverColor); AddVertex(tool, s, riverColor);
        }
        _r243fOverlay.Mesh = rivers + tileCount == 0 ? null : (tool.Commit() ??
            throw new InvalidOperationException("Hydrology comparison mesh is empty."));
        string model = _r243pThermalCompare
            ? (_r243qThermalCompare
                ? (_r243fMode switch { 1 => "B.2 ORIGINAL", 2 => "B.2 R243P", _ => "B.2 R243Q" })
                : (_r243fMode == 1 ? "B.2 ORIGINAL" : "B.2 THERMAL"))
            : _r243fMode switch { 1 => "A", 2 => "B.1", _ => "B.2" };
        _r243fLegend.Text = $"HYDROLOGY COMPARE | {model} ({_r243fMode}/{R243ComparisonCount})\n" +
            $"Blue: river {rivers} | Flow min: {R243OFlowMinimum}\n" +
            (showTiles ? $"Amber: potential tiles {tileCount} | Components {_r243oComponents}" :
                "Navigation / ice classification excluded");
        RefreshR243FHydrologyVisibility();
        GD.Print($"GA_NEXT_R243O_COMPARE_READY model={model} canonical={rivers} potential_tiles={tileCount} source=signed_fine");
        if (_r243pThermalCompare)
        {
            long retained = _r243fMode switch { 2 => _r243pRetained, 3 => _r243qRetained, _ => 0 };
            _r243fLegend.Text += $" | Retained: {(100.0 * retained / Math.Max(1L, _r243pOriginal)):F1}%";
            if (_r243qThermalCompare)
                GD.Print($"GA_NEXT_R243Q_COMPARE_READY mode={_r243fMode} canonical={rivers} original={_r243pOriginal} retained={retained}");
            else
                GD.Print($"GA_NEXT_R243P_COMPARE_READY mode={_r243fMode} canonical={rivers} original={_r243pOriginal} retained={retained}");
        }
    }

    // Presentation only: all identities and navigation decisions come from
    // the R243S/R243U logical graph. Width is exactly the R243Q visual
    // baseline, never a physical distance or a transport coefficient.
    private void RebuildR243VHydrology()
    {
        if (_r243vThermal is null || _r243vAquatic is null ||
            _r243fGeometry is null || _r243fOverlay is null || _r243fLegend is null) return;
        var geometry = _r243fGeometry;
        var thermal = _r243vThermal;
        var aquatic = _r243vAquatic;
        bool plain = _r243fMode == 2;
        bool connections = _r243fMode == 3;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        float width = 0.09f / MathF.Sqrt(geometry.Cells.Count);
        var plainColor = new Color(0.20f, 0.77f, 1f);
        var nonNavColor = new Color(0.12f, 0.49f, 1f);
        var navColor = new Color(0.20f, 1f, 0.92f);
        var amber = new Color(1f, 0.70f, 0.20f);
        var accessColor = new Color(0.65f, 0.89f, 0.60f);
        var mouthColor = new Color(0.90f, 0.97f, 1f);
        Vector3 Point(StrategicVertexId id) => ToGodot(geometry.GetVertex(id).Position).Normalized();
        Vector3 Center(StrategicCellId id) => ToGodot(geometry.GetCell(id).Center).Normalized();
        void Ribbon(Vector3 a, Vector3 b, float w, float radius, Color color)
        {
            var side = a.Cross(b).Normalized() * w;
            var p = (a - side).Normalized() * radius;
            var q = (a + side).Normalized() * radius;
            var r = (b + side).Normalized() * radius;
            var s = (b - side).Normalized() * radius;
            AddVertex(tool, p, color); AddVertex(tool, q, color); AddVertex(tool, r, color);
            AddVertex(tool, p, color); AddVertex(tool, r, color); AddVertex(tool, s, color);
        }
        var potential = thermal.Drainage.Basins.SelectMany(b => b.PotentialWholeTiles)
            .Distinct().OrderBy(c => c.Value).ToArray();
        foreach (var id in potential)
        {
            var cell = geometry.GetCell(id);
            var center = Center(id);
            Vector3 Inset(StrategicVertexId v) => center.Lerp(Point(v), 0.82f).Normalized() * 1.0016f;
            for (int i = 0; i < cell.BoundaryVertexIds.Count; i++)
            {
                AddVertex(tool, center * 1.0016f, amber);
                AddVertex(tool, Inset(cell.BoundaryVertexIds[i]), amber);
                AddVertex(tool, Inset(cell.BoundaryVertexIds[(i + 1) % cell.BoundaryVertexIds.Count]), amber);
            }
        }
        int rivers = 0, nav = 0, restricted = 0;
        foreach (var row in thermal.Readings)
        {
            if (row.Kind == FoundationFineRiverKind.NotCanonized) continue;
            rivers++;
            bool navigable = row.Kind == FoundationFineRiverKind.NavigableCandidate;
            if (navigable) nav++;
            else if (row.Hydraulic.Kind == FoundationFineRiverKind.NavigableCandidate) restricted++;
            var f = row.Hydraulic.Edge.Flow;
            Ribbon(Point(f.From), Point(f.To), width, 1.0025f,
                plain ? plainColor : navigable ? navColor : nonNavColor);
        }
        var byRiver = thermal.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)
            .ToDictionary(r => r.Hydraulic.Edge.Flow.Edge.Value);
        var banks = aquatic.BankAccesses.Where(a => a.Water.Kind == FoundationAquaticLocationKind.RiverEdge).ToArray();
        var mouths = aquatic.Links.Where(l => l.A.Kind != l.B.Kind).ToArray();
        if (connections)
        {
            foreach (var access in banks)
            {
                var f = byRiver[access.Water.Ordinal].Hydraulic.Edge.Flow;
                var midpoint = (Point(f.From) + Point(f.To)).Normalized();
                Ribbon(Center(access.Land), midpoint, width * 0.50f, 1.0020f, accessColor);
            }
            foreach (var mouth in mouths)
            {
                var river = mouth.A.Kind == FoundationAquaticLocationKind.RiverEdge ? mouth.A : mouth.B;
                var sea = mouth.A.Kind == FoundationAquaticLocationKind.SeaTile ? mouth.A : mouth.B;
                var f = byRiver[river.Ordinal].Hydraulic.Edge.Flow;
                Ribbon(Point(f.To), Center(new StrategicCellId(sea.Ordinal)), width * 0.65f, 1.0030f, mouthColor);
            }
        }
        _r243fOverlay.Mesh = rivers + potential.Length == 0 ? null : (tool.Commit() ??
            throw new InvalidOperationException("Integrated hydrology diagnostic mesh is empty."));
        string mode = plain ? "R243Q BASELINE" : connections ? "CONNECTIONS" : "NAVIGATION";
        _r243fLegend.Text = $"HYDROLOGY B.2 | {mode} ({_r243fMode}/3)\n" +
            (plain ? $"Blue: all rivers {rivers} | Amber: potential tiles {potential.Length}" :
                $"Blue: {rivers-nav} | Cyan: {nav} | Cold restricted: {restricted}") + "\n" +
            (connections ? $"Green: river bank accesses {banks.Length} | White: sea links {mouths.Length}" :
                $"Amber: potential tiles {potential.Length} | Components {thermal.Drainage.Basins.Count}");
        RefreshR243FHydrologyVisibility();
        GD.Print($"GA_NEXT_R243V_HYDROLOGY_READY mode={_r243fMode} canonical={rivers} navigable={nav} cold_restricted={restricted} river_banks={banks.Length} sea_links={mouths.Length} potential_tiles={potential.Length} components={thermal.Drainage.Basins.Count} source=signed_fine");
    }
}
