using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GlobalArena.World;

/// <summary>Versioned session-geography identity for the recomposed candidate.
/// Deliberately not RuntimeWorldBinding: existing genesis, providers and replay
/// must not mistake this surface for the native donor. Computed from the
/// prepared physical candidate and the donor's canonical regional incidence.
/// No rules, capital, visibility or dynamic state are bound here.</summary>
public sealed record SuefRecomposedGeographyBinding
{
    public const int SignatureFormatVersion=2002;
    public int FormatVersion=>SignatureFormatVersion;
    public string Sha256Hex {get;}
    public string PhysicalSha256Hex {get;}
    public GoldbergParameters PhysicalParameters {get;}
    public GoldbergParameters RegionalParameters {get;}

    private SuefRecomposedGeographyBinding(SuefPreparedFaultWorld world)
    {
        PhysicalSha256Hex=world.Sha256Hex;
        PhysicalParameters=world.Topology.Parameters;
        RegionalParameters=world.Donor.RegionalTopology.Parameters;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void U(ulong value)
        {
            Span<byte> bytes=stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(bytes,value);
            hash.AppendData(bytes);
        }
        U(0x53554546464C5431UL); // SUEFFLT1: distinct session domain
        U(SignatureFormatVersion);
        U(checked((ulong)world.PhysicalFormatVersion));
        U(SuefPreparedWorldGeography.SignatureFormatVersion);
        hash.AppendData(Convert.FromHexString(PhysicalSha256Hex));
        // The native session digest includes actual regional topology and
        // positive-area boards as well as the immutable donor provenance.
        hash.AppendData(Convert.FromHexString(world.Donor.Sha256Hex));
        Sha256Hex=Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    public static SuefRecomposedGeographyBinding FromPrepared(SuefPreparedFaultWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new(world);
    }

    public void RequireExact(SuefRecomposedGeographyBinding other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if(this!=other)
            throw new InvalidOperationException("Foreign recomposed session geography.");
    }
}
