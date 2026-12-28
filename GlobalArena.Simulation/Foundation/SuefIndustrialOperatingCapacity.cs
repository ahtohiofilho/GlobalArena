using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Renewable operating throughput, distinct from surviving installed capital.
// Accepted receipts from cycle t constrain readiness for t+1, like fuel.
// No stored electricity, new allocation, investment or cash debit.
internal static class SuefIndustrialOperatingCapacity
{
    internal sealed record Reading(SuefMilitaryIndustryCapacity Installed,
        BigInteger FulfilledNumerator,BigInteger FulfilledDenominator)
    {
        internal BigInteger Available=>Scale(Installed.SurvivingMoneyMicro,FulfilledNumerator,FulfilledDenominator);
    }

    internal static BigInteger Scale(BigInteger installed,BigInteger fulfilled,BigInteger demand)
    {
        if(installed.Sign<0||demand.Sign<=0||fulfilled.Sign<0||fulfilled>demand)
            throw new ArgumentException("Invalid industrial operating capacity.");
        return installed*fulfilled/demand;
    }

    internal static IReadOnlyList<Reading> Read(WorldState accepted,CivilizationId owner,
        SuefIndustrialMaintenancePolicy? policy,SuefRealizedMaintenance.Reading? receipts)
    {
        if(!accepted.Civilizations.Civilizations.Contains(owner)||
            (policy is not null&&(receipts is null||receipts.SourceCycle!=accepted.Revision)))
            throw new InvalidOperationException("Require actual accepted operating receipts.");
        var power=(receipts?.IndustrialElectricityShares??Array.Empty<SuefRealizedMaintenance.Share>())
            .Where(s=>s.Asset.Owner==owner&&s.Asset.Industry.HasValue)
            .ToDictionary(s=>(s.Asset.Node,s.Asset.Industry!.Value));
        var result=new List<Reading>();
        foreach(var installed in SuefMilitaryIndustry.Read(accepted.Treasury,owner))
        {
            if(policy?.RequiresOperatingElectricity(installed.Family)!=true)
            {
                result.Add(new(installed,BigInteger.One,BigInteger.One));
                continue;
            }
            // No previous positive claim/receipt means no demonstrated
            // readiness, including newly commissioned capacity at this site.
            if(!power.TryGetValue((installed.Node,installed.Family),out var share))
            {
                result.Add(new(installed,BigInteger.Zero,BigInteger.One));
                continue;
            }
            BigInteger demand=(BigInteger)share.Asset.DemandMicro*share.Denominator;
            if(share.Asset.Item!=FoundationElectricityCommodity.Item||demand.Sign<=0||
                share.UnmetNumerator.Sign<0||share.MaintainedNumerator.Sign<0||
                share.MaintainedNumerator+share.UnmetNumerator!=demand)
                throw new InvalidOperationException("Invalid industrial operating electricity evidence.");
            result.Add(new(installed,share.MaintainedNumerator,demand));
        }
        return result.AsReadOnly();
    }
}
