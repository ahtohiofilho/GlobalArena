using System.Buffers.Binary;
using System.Security.Cryptography;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Versioned companion evidence for the accepted manual
/// specialization profile. Bind actual sparse rows to the exact prepared
/// native geography and accepted world hash; no legacy hash stream changes.
/// Replay reconstructs rows, never imports a caller-provided selection.</summary>
internal static class SuefTileSpecializationEvidence
{
    internal const uint FormatVersion=1U;
    internal static string Compute(FoundationTileSpecializationState state,
        SuefPreparedWorldGeography geography,WorldStateHash worldHash)
    {
        if(state.Parameters!=geography.PhysicalIdentity.PhysicalParameters)
            throw new ArgumentException("Foreign specialization topology.");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void U(ulong value)
        {
            Span<byte> b=stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(b,value);
            hash.AppendData(b);
        }
        U(0x4741535045433031UL); // GASPEC01
        U(FormatVersion);
        hash.AppendData(Convert.FromHexString(geography.Sha256Hex));
        U(worldHash.FormatVersion);
        hash.AppendData(Convert.FromHexString(worldHash.HexDigest));
        U((ulong)state.Rows.Count);
        foreach(var row in state.Rows)
        {
            U(row.Node.FineStrategicCellId.Value);
            U((ulong)row.Occupation);
            U(row.Item.Value);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
