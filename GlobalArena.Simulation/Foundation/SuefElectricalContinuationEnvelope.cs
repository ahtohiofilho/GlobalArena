using System.Text;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// New recipe only. Preserve historical player/territorial archive formats.
internal static class SuefElectricalContinuationEnvelope
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFE2");
    private const int MaxLocalBytes=8*1024*1024-256;
    internal static void Write(Stream destination,GoldbergParameters physical,SuefPlayerContinuation value)
    {
        using var local=new MemoryStream();
        SuefTerritorialContinuationEnvelope.Write(local,physical,value with {
            ElectricalFunding=Array.Empty<SuefElectricalFundingOrder>(),ElectricalWork=Array.Empty<SuefElectricalWorkOrder>()});
        if(local.Length<=0 || local.Length>MaxLocalBytes ||
            value.ElectricalFunding.Count>1 || value.ElectricalWork.Count>1 ||
            value.ElectricalFunding.Count>value.ElectricalWork.Count)
            throw new InvalidDataException("Electrical continuation outside supported bounds.");
        using var w=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        w.Write(Magic);w.Write((int)local.Length);w.Write(local.ToArray());
        SuefElectricalOrderEncoding.Write(w,value.ElectricalFunding,value.ElectricalWork);
    }

    internal static SuefPlayerContinuation Read(Stream source,GoldbergParameters physical,SuefConsecutiveEconomicSession session)
    {
        using var r=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            if(!r.ReadBytes(Magic.Length).SequenceEqual(Magic))throw new InvalidDataException("Invalid electrical continuation.");
            int size=r.ReadInt32();
            if(size<=0 || size>MaxLocalBytes)throw new InvalidDataException("Invalid electrical continuation length.");
            var bytes=r.ReadBytes(size);
            if(bytes.Length!=size)throw new EndOfStreamException();
            using var local=new MemoryStream(bytes,writable:false);
            var intent=SuefTerritorialContinuationEnvelope.Read(local,physical,session);
            var (funding,work)=SuefElectricalOrderEncoding.Read(r,physical,n=>{
                if(n<0||n>1)throw new InvalidDataException("Only one electrical construction draft is supported.");
            });
            if(funding.Length>work.Length || source.ReadByte()!=-1)throw new InvalidDataException("Invalid electrical continuation rows.");
            return intent with {ElectricalFunding=Array.AsReadOnly(funding),ElectricalWork=Array.AsReadOnly(work)};
        }
        catch(Exception ex) when(ex is ArgumentException or EndOfStreamException or OverflowException)
        {throw new InvalidDataException("Invalid or truncated electrical continuation.",ex);}
    }
}
