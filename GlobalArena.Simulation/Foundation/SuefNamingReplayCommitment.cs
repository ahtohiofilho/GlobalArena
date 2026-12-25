using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;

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
            throw new InvalidDataException("Unsupported naming policy versions.");
    }

    internal static byte[] Compute(SuefRecomposedFirstPublication publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        return ComputeCore(publication.State,publication.Hash,publication.NamingWorldSeed,
            publication.ProvincePresence,publication.LearnedProvinceNames,false);
    }

    internal static byte[] ComputeNative(SuefConsecutiveEconomicSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        var naming=session.ReadProvinceNaming();
        return ComputeCore(state,new CanonicalWorldStateHasher().Compute(state),
            session.CurrentProvider.Geography.PhysicalIdentity.Seed,naming.Presence,naming.Learned,true);
    }

    private static byte[] ComputeCore(WorldState state,WorldStateHash hash,ulong seed,
        SuefProvincePresenceHistory? presence,SuefLearnedProvinceNames learned,bool native)
    {
        using var bytes=new MemoryStream();
        using(var w=new BinaryWriter(bytes,Encoding.UTF8,leaveOpen:true))
        {
            w.Write(native?"GA-SUEF-NATIVE-NAMING":"GA-SUEF-NAMING");
            WriteVersions(w);
            w.Write(hash.FormatVersion);
            w.Write(hash.HexDigest);
            w.Write(seed);
            var observations=state.SuefExploration!.Observations.OrderBy(o=>o.Worker.Value).ToArray();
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
            var owners=learned.Observers;
            w.Write(owners.Count);
            foreach(var owner in owners)
            {
                w.Write(owner.Value);
                var provinces=learned.For(owner);
                w.Write(provinces.Count);
                foreach(var province in provinces)w.Write(province.Value);
            }
            // Native commitment is domain-separated from the unchanged
            // civilian v2 digest. Commander names are presentation only.
            if(native)
            {
                var units=state.Warfare.Units.Where(u=>u.IsActiveSuefUnit).OrderBy(u=>u.Id.Value).ToArray();
                w.Write(units.Length);
                foreach(var unit in units)
                {
                    var name=SuefPersonalNameAssignment.Commander(seed,unit.Id,unit.Owner);
                    w.Write(unit.Id.Value);w.Write(unit.Owner.Value);
                    w.Write((uint)name.Matrix);w.Write((byte)name.Form);w.Write(name.DisplayName);
                }
            }
        }
        bytes.Position=0;
        return SHA256.HashData(bytes);
    }
}
