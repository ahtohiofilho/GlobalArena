using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public enum FoundationThematicMetric { NaturalCropPotential }
public enum FoundationThematicUnit { OutputMicroPerReferenceWholeTurn }
public enum FoundationThematicObservation { Unknown, NotApplicable, Observed }

public readonly record struct FoundationThematicNodeReading(
    PhysicalTacticalTileId Node, FoundationThematicMetric Metric, CommodityId Commodity,
    FoundationThematicUnit Unit, FoundationThematicObservation Observation, ulong? Value);

/// <summary>Static, owner-scoped projection of signed natural geography.
/// Reference effort and base yield are normalization only, not current output.
/// The caller must supply an authorized geographic visibility snapshot;
/// this class never grants knowledge or looks up another owner's observations.</summary>
public sealed class FoundationThematicCropLayer
{
    public const ulong ReferenceBaseYieldMicro = 1_000_000UL;
    private readonly FoundationAgriculturalProductionPolicy _natural;
    private readonly FoundationFineFirstPhysicalGeography _geography;
    private readonly HashSet<PhysicalTacticalTileId> _known;
    public RuntimeWorldBinding WorldBinding { get; }
    public CivilizationId Viewer { get; }

    public FoundationThematicCropLayer(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        RuntimeWorldBinding binding, CivilizationId viewer,
        IEnumerable<PhysicalTacticalTileId> authorizedKnownNodes)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(authorizedKnownNodes);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography);
        if (!binding.HasMineralWorldIdentity ||
            binding != RuntimeWorldBinding.FromFineFirst(world, incidence, geography, identity))
            throw new ArgumentException("Thematic layer requires its signed geography.", nameof(binding));
        WorldBinding = binding;
        Viewer = viewer;
        _geography = geography;
        _known = authorizedKnownNodes.ToHashSet();
        foreach (var node in _known) ValidateNode(node);
        var crops = Enum.GetValues<CropId>().ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        _natural = new FoundationAgriculturalProductionPolicy(geography, incidence, crops, ReferenceBaseYieldMicro);
    }

    private void ValidateNode(PhysicalTacticalTileId node)
    {
        if (!node.IsValid || node.FineGoldbergParameters != _geography.FineParameters ||
            node.FineStrategicCellId.Value > (ulong)_geography.FineElevationRaw.Count)
            throw new ArgumentOutOfRangeException(nameof(node));
    }

    // First public layer: wheat. More catalog entries require a separate gate.
    public FoundationThematicNodeReading ReadWheat(PhysicalTacticalTileId node)
    {
        ValidateNode(node);
        const CropId crop = CropId.Wheat;
        var item = new CommodityId((uint)crop + 2U);
        FoundationThematicNodeReading Reading(FoundationThematicObservation observation, ulong? value) =>
            new(node, FoundationThematicMetric.NaturalCropPotential, item,
                FoundationThematicUnit.OutputMicroPerReferenceWholeTurn, observation, value);
        if (!_known.Contains(node)) return Reading(FoundationThematicObservation.Unknown, null);
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        if (_geography.SurfaceAtIndex(index) != FoundationFineSurfaceKind.Land)
            return Reading(FoundationThematicObservation.NotApplicable, null);
        return Reading(FoundationThematicObservation.Observed, _natural.Resolve(node, crop).WholeTurnOutput);
    }
}
