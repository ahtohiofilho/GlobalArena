using System.Xml.Linq;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab02BPreviewTests
{
    [Fact]
    public void PreviewUsesExactlyTheRealPhysicalNeighborhoodAndTerrain()
    {
        var physical = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12, 0));
        var world = SuefFineTerrainCandidate.Generate(physical, 20261012UL);
        var focus = physical.Cells.First(c => c.Kind != StrategicCellKind.Pentagon).Id;
        var expected = physical.Cells[checked((int)focus.Value - 1)]
            .AdjacentCellIds.Append(focus).Select(id => id.Value).Order().ToArray();
        string svg = SuefTerrainPreview.Render(world, focus, 1);
        Assert.Equal(svg, SuefTerrainPreview.Render(world, focus, 1));
        var root = XDocument.Parse(svg).Root!;
        XNamespace ns = "http://www.w3.org/2000/svg";
        var polygons = root.Elements(ns + "polygon").ToArray();
        Assert.Equal(expected, polygons.Select(p => (ulong)p.Attribute("data-tile-id")!).ToArray());
        foreach (var p in polygons)
        {
            var tile = world.Tiles[checked((int)(ulong)p.Attribute("data-tile-id")! - 1)];
            Assert.Equal(tile.TerrainCandidate.ToString(), (string?)p.Attribute("data-terrain"));
            Assert.Equal(tile.SurfaceCandidate.ToString(), (string?)p.Attribute("data-surface"));
            Assert.Equal(physical.Cells[checked((int)tile.Id.FineStrategicCellId.Value - 1)].IncidentVertexIds.Count,
                ((string)p.Attribute("points")!).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
        }
    }
}
