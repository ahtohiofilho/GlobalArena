using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Presentation-only choice of one real adjacent land material.
/// No terrain reclassification, vegetation, production or ownership.</summary>
internal static class SuefCoastalMaterialDonor
{
    internal readonly record struct Candidate(StrategicCellId Cell,SuefTerrainKind Terrain,SuefLandCoverReading? Cover);

    // The direct neighbor of this radial fan sector wins, even if its
    // material is a minority around the water tile. An aquatic neighbor
    // cannot donate its own inherited tint (no recursive propagation).
    internal static StrategicCellId? SelectSector(Candidate across,StrategicCellId? predominant)
        =>SuefTerrainClassifier.Surface(across.Terrain)==FoundationFineSurfaceKind.Land?across.Cell:predominant;

    internal static StrategicCellId? Select(IEnumerable<Candidate> adjacent,bool environmental)
    {
        // Vote by the existing visual band, not exact continuous color.
        // Keep the distinct wetland material separate. The legacy palette
        // instead votes by its own terrain identity.
        (int Kind,int Value) Group(Candidate c)
        {
            if(!environmental||c.Cover is null)return (0,(int)c.Terrain);
            if(c.Terrain==SuefTerrainKind.Wetland)return (1,0);
            return (2,(int)c.Cover.Value.VisualBand);
        }
        return adjacent.Where(c=>SuefTerrainClassifier.Surface(c.Terrain)==FoundationFineSurfaceKind.Land)
            .GroupBy(Group)
            .OrderByDescending(g=>g.Count())
            .ThenBy(g=>g.Min(c=>c.Cell.Value))
            .Select(g=>(StrategicCellId?)g.OrderBy(c=>c.Cell.Value).First().Cell)
            .FirstOrDefault();
    }
}
