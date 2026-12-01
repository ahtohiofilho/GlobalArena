using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GlobalArena.World;

/// <summary>Canonical mineral evidence, including inaccessible marine
/// deposits. All integers are big-endian; no floating-point encoding.
/// A digest is derived only from the immutable Worldgen-owned field.
/// </summary>
internal static class FoundationPlanetaryMineralCanonicalSignature
{
    internal static string Compute(FoundationFineFirstPhysicalGeography fine)
    {
        var field = fine.MineralField;
        var projection = fine.Minerals;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void I(int value)
        {
            Span<byte> b = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(b, value);
            hash.AppendData(b);
        }
        void L(long value)
        {
            Span<byte> b = stackalloc byte[8];
            BinaryPrimitives.WriteInt64BigEndian(b, value);
            hash.AppendData(b);
        }
        void U(ulong value)
        {
            Span<byte> b = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(b, value);
            hash.AppendData(b);
        }
        U(0x47414D494E455231UL); // GAMINER1
        I(1); // mineral signature encoding
        I(FoundationPlanetaryMineralField.AlgorithmVersion);
        I(FoundationPlanetaryMineralTileProjection.ProjectionVersion);
        I(FoundationPlanetaryMineralField.Scale);
        I(FoundationPlanetaryMineralTileProjection.SamplesPerFocus);
        L(FoundationPlanetaryMineralTileProjection.PlanetAreaPico);
        U(field.Seed);
        I(projection.Parameters.M);
        I(projection.Parameters.N);
        I(projection.NodeCount);
        var profiles = FoundationPlanetaryMineralField.Profiles;
        I(profiles.Count);
        foreach (var p in profiles)
        {
            I((int)p.Id);
            I(p.FocusCount);
            I(p.NominalAreaMicro);
            I(p.SpatialFillPermille);
        }
        I(field.Foci.Count);
        foreach (var f in field.Foci)
        {
            I((int)f.Mineral); I(f.Ordinal); I(f.X); I(f.Y); I(f.Z);
            I(f.EnvelopeAreaMicro); I(f.PeakGradeMicro); U(f.ShapeSeed);
        }
        I(projection.Contributions.Count);
        foreach (var c in projection.Contributions)
        {
            I((int)c.Mineral); I(c.FocusOrdinal); I(c.NodeIndex);
            L(c.AreaPico); I(c.PeakGradeMicro);
        }
        for (int i = 0; i < projection.NodeCount; i++)
        {
            I((int)fine.SurfaceAtIndex(i));
            foreach (var p in profiles)
            {
                var raw = projection.GetGeological(i, p.Id);
                var access = projection.GetTerrestrial(i, p.Id);
                L(raw.AreaPico); I(raw.PeakGradeMicro);
                L(access.AreaPico); I(access.PeakGradeMicro);
            }
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
