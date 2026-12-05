using System;
using System.Linq;
using Godot;
using GlobalArena.World;

namespace GlobalArena.Godot;

// Presentation-only palette for the homologated B.2 classified reaches.
internal static class GaRiverCartography
{
    internal static Color Tint(FoundationFineRiverKind kind) =>
        kind == FoundationFineRiverKind.NavigableCandidate
            ? new Color(0.20f, 1f, 0.92f) : new Color(0.12f, 0.49f, 1f);
}

public partial class GlobePreview
{
    internal FoundationFineRiverThermalNavigation? R243WCartography { get; private set; }
    private MeshInstance3D? _r243wRivers;

    internal (Mesh Mesh, Material? Material)? ReadR243WRiverMesh() =>
        _r243wRivers?.Mesh is { } mesh ? (mesh, _r243wRivers.MaterialOverride) : null;

    private void ConfigureR243WCartography(WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, StrategicSphericalGeometry geometry)
    {
        // R243X: signed fine-first normal views include the homologated rivers.
        // Diagnostic launches replace normal cartography rather than stack it,
        // so their existing OFF state and comparisons remain uncontaminated.
        if (new[]
        {
            "GA_NEXT_R243F_HYDROLOGY",
            "GA_NEXT_R243L_INTEGRATED_HYDROLOGY",
            "GA_NEXT_R243O_COMPARE_HYDROLOGY",
            "GA_NEXT_R243P_THERMAL_COMPARE",
            "GA_NEXT_R243Q_THERMAL_COMPARE",
            "GA_NEXT_R243V_INTEGRATED_HYDROLOGY"
        }.Any(flag => System.Environment.GetEnvironmentVariable(flag) == "1"))
        {
            R243WCartography = null;
            if (_r243wRivers is not null)
            {
                _r243wRivers.Visible = false;
                _r243wRivers.Mesh = null;
            }
            return;
        }
        R243WCartography = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        float width = 0.09f / MathF.Sqrt(geometry.Cells.Count);
        int count = 0;
        foreach (var row in R243WCartography.Readings)
        {
            if (row.Kind == FoundationFineRiverKind.NotCanonized) continue;
            var f = row.Hydraulic.Edge.Flow;
            var a = ToGodot(geometry.GetVertex(f.From).Position).Normalized();
            var b = ToGodot(geometry.GetVertex(f.To).Position).Normalized();
            var side = a.Cross(b).Normalized() * width;
            const float radius = 1.0025f;
            var p = (a-side).Normalized()*radius; var q = (a+side).Normalized()*radius;
            var r = (b+side).Normalized()*radius; var s = (b-side).Normalized()*radius;
            var color = GaRiverCartography.Tint(row.Kind);
            AddVertex(tool,p,color); AddVertex(tool,q,color); AddVertex(tool,r,color);
            AddVertex(tool,p,color); AddVertex(tool,r,color); AddVertex(tool,s,color);
            count++;
        }
        _r243wRivers ??= new MeshInstance3D
        {
            Name = "R243WAtlasRivers",
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            }
        };
        if (_r243wRivers.GetParent() is null) _planet!.AddChild(_r243wRivers);
        _r243wRivers.Mesh = count == 0 ? null : tool.Commit();
        tool.Dispose();
        RefreshR243WCartographyVisibility();
        GD.Print($"GA_NEXT_R243W_ATLAS_RIVERS_READY rivers={count} navigable={R243WCartography.Readings.Count(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)} source=signed_fine");
    }

    private void RefreshR243WCartographyVisibility()
    {
        if (_r243wRivers is not null)
            _r243wRivers.Visible = _mapMode == SignedG18MapMode && _r243wRivers.Mesh is not null;
    }
}

public partial class TacticalContextPreview
{
    private FoundationFineRiverThermalNavigation? _r243wCartography;
    private PhysicalTacticalIncidenceMap? _r243wIncidence;
    private MeshInstance3D? _r243wTacticalRivers;

    internal void BindR243WRivers(FoundationFineRiverThermalNavigation? source, PhysicalTacticalIncidenceMap incidence)
    {
        _r243wCartography = source;
        _r243wIncidence = source is null ? null : incidence;
    }

    private void RebuildR243WRivers()
    {
        if (_r243wCartography is null || _r243wIncidence is null || _cachedFineWorld is null || _world is null) return;
        var geometry = _cachedFineWorld.StrategicSphericalGeometry;
        var topology = _r243wIncidence.FineTopology;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        int count = 0, nav = 0;
        foreach (var row in _r243wCartography.Readings)
        {
            if (row.Kind == FoundationFineRiverKind.NotCanonized) continue;
            var f = row.Hydraulic.Edge.Flow;
            var e = topology.Edges[checked((int)f.Edge.Value - 1)];
            if (!e.IncidentCellIds.Any(id => _renderedPhysicalTileIds.Contains(id.Value))) continue;
            var va = geometry.GetVertex(f.From).Position;
            var vb = geometry.GetVertex(f.To).Position;
            if (ConvertPoint(va).Dot(_surfaceNormal) <= 0.00001f ||
                ConvertPoint(vb).Dot(_surfaceNormal) <= 0.00001f) continue;
            var a = Flatten(va); var b = Flatten(vb);
            var d = b-a;
            // A visual fraction of the local projected edge only. No
            // rendered length is used by any gameplay or routing rule.
            var side = new Vector3(-d.Z,0,d.X) * 0.035f;
            var color = GaRiverCartography.Tint(row.Kind);
            AddColored(tool,a-side,color); AddColored(tool,a+side,color); AddColored(tool,b+side,color);
            AddColored(tool,a-side,color); AddColored(tool,b+side,color); AddColored(tool,b-side,color);
            count++;
            if (row.Kind == FoundationFineRiverKind.NavigableCandidate) nav++;
        }
        if (_r243wTacticalRivers is null)
        {
            var mat = MakeCoplanarOverlayMaterial();
            mat.RenderPriority = 0;
            _r243wTacticalRivers = new MeshInstance3D { Name = "R243WTacticalRivers", MaterialOverride = mat };
            _world.AddChild(_r243wTacticalRivers);
        }
        var old = _r243wTacticalRivers.Mesh;
        _r243wTacticalRivers.Mesh = count == 0 ? null : tool.Commit();
        tool.Dispose();
        old?.Dispose();
        GD.Print($"GA_NEXT_R243W_TACTICAL_RIVERS_READY resident_rivers={count} navigable={nav} source=shared_atlas");
    }
}
