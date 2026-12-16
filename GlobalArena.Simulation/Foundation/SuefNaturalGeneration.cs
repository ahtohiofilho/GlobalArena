using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Natural indices derate the opening commissioned nameplate, before
// dispatch. No change to price, finance, or installed capital. Thermal and
// nuclear fuel/refrigeration remain explicit future industrial inputs.
internal static class SuefNaturalGeneration
{
    internal static int Factor(FoundationGeneratorFamily family,PhysicalTacticalTileId node,
        PhysicalTacticalEdgeId? hydroEdge,SuefNaturalEnergyGeography atlas)
    {
        var site=atlas.At(node);
        return family switch
        {
            FoundationGeneratorFamily.Solar=>site.SolarMicro,
            FoundationGeneratorFamily.Wind=>site.WindMicro,
            FoundationGeneratorFamily.Geothermal=>site.GeothermalMicro??0,
            FoundationGeneratorFamily.Hydro=>hydroEdge is { } e?atlas.RiverAt(e)?.PotentialMicro??0:0,
            FoundationGeneratorFamily.Thermal or FoundationGeneratorFamily.Nuclear=>SuefNaturalEnergyGeography.Scale,
            _=>throw new ArgumentOutOfRangeException(nameof(family))
        };
    }
    internal static ulong Available(FoundationGeneratorFleet fleet,FoundationGeneratorProject plant,SuefNaturalEnergyGeography atlas)
        =>checked((ulong)((UInt128)fleet.RatedCapacity(plant)*(uint)Factor(plant.Family,plant.Node,plant.HydroEdge,atlas)/
            SuefNaturalEnergyGeography.Scale));
}
