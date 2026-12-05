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
        _r243lIntegrated = System.Environment.GetEnvironmentVariable("GA_NEXT_R243L_INTEGRATED_HYDROLOGY") == "1";
        if (!_r243lIntegrated && System.Environment.GetEnvironmentVariable("GA_NEXT_R243F_HYDROLOGY") != "1") return;
        var identity = binding.HasMineralWorldIdentity
            ? FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography)
            : FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, geography);
        if (binding != RuntimeWorldBinding.FromFineFirst(world, incidence, geography, identity))
            throw new InvalidOperationException("Hydrology diagnostic requires matching signed terrain.");
        var hydrology = FoundationFineHydrology.Generate(world, incidence, geography);
        _r243fBoundary = FoundationFineBoundaryHydrology.Generate(hydrology);
        _r243fDepressions = FoundationFineDepressionPotential.Generate(hydrology, _r243fBoundary);
        _r243fGeometry = geometry;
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
                Text = "NEXT PROFILE / OFF",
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
        _r243fMode = (_r243fMode + 1) % (R243ActiveProfiles.Length + 1);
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
}
