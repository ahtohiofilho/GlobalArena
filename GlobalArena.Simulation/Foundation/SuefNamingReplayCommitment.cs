using System.Security.Cryptography;
using System.Text;

namespace GlobalArena.Simulation.Foundation;

// Replay-only naming contract. Keep it separate from economic world hashes.
// Changing a catalogue, grammar, seed rule, province presence rule or
// knowledge rule requires an explicit version change or historical adapter.
internal static class SuefNamingReplayCommitment
{
    internal const uint Version=1U;
    internal const uint PresenceVersion=1U;
    internal const int DigestLength=32;

    internal static void WriteVersions(BinaryWriter w)
    {
        w.Write(Version);
        w.Write(SuefPersonalNameCatalogue.Version);
        w.Write(SuefPersonalNameGrammar.Version);
        w.Write(SuefPersonalNameAssignment.Version);
        w.Write(SuefToponymCatalogue.Version);
        w.Write(SuefProvinceNameAssignment.Version);
        w.Write(PresenceVersion);
        w.Write(SuefLearnedProvinceNames.Version);
    }

    internal static void RequireVersions(BinaryReader r)
    {
        using var expected=new MemoryStream();
        using(var w=new BinaryWriter(expected,Encoding.UTF8,leaveOpen:true))WriteVersions(w);
        byte[] versions=expected.ToArray();
        if(!r.ReadBytes(versions.Length).SequenceEqual(versions))
            throw new InvalidDataException("Unsupported civilian naming policy versions.");
    }

    internal static byte[] Compute(SuefRecomposedFirstPublication publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        using var bytes=new MemoryStream();
        using(var w=new BinaryWriter(bytes,Encoding.UTF8,leaveOpen:true))
        {
            w.Write("GA-SUEF-NAMING");
            WriteVersions(w);
            w.Write(publication.Hash.FormatVersion);
            w.Write(publication.Hash.HexDigest);
            ulong seed=publication.NamingWorldSeed;
            w.Write(seed);
            var observations=publication.State.SuefExploration!.Observations.OrderBy(o=>o.Worker.Value).ToArray();
            w.Write(observations.Length);
            foreach(var observation in observations)
            {
                var name=SuefPersonalNameAssignment.Worker(seed,observation);
                w.Write(observation.Worker.Value);
                w.Write(observation.LinguisticOriginOwner.Value);
                w.Write((uint)name.Matrix);
                w.Write((byte)name.Form);
                w.Write(name.DisplayName);
            }
            var presence=publication.ProvincePresence;
            w.Write(presence is not null);
            if(presence is not null)
            {
                var assignment=presence.Assignment;
                w.Write(assignment.ProvinceCount);
                w.Write(assignment.Names.Count);
                foreach(var row in assignment.Names.Values.OrderBy(n=>n.Province.Value))
                {
                    w.Write(row.Province.Value);w.Write(row.FirstOwner.Value);
                    w.Write((uint)row.Matrix);w.Write(row.DisplayName);
                }
            }
            // Include all historical observers, not only current roster,
            // so elimination does not silently erase committed knowledge.
            var owners=publication.LearnedProvinceNames.Observers;
            w.Write(owners.Count);
            foreach(var owner in owners)
            {
                w.Write(owner.Value);
                var provinces=publication.LearnedProvinceNames.For(owner);
                w.Write(provinces.Count);
                foreach(var province in provinces)w.Write(province.Value);
            }
        }
        bytes.Position=0;
        return SHA256.HashData(bytes);
    }
}
