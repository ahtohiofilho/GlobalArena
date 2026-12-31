using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Detached sensitivity model, NOT measured land-use coefficients.
// The only spatial scale is an explicit common reference area per
// worker-turn. The active technical optimum supplies a dimensionless
// capacity proxy, not hectares. No defaults, currency-to-land price,
// commodity-pair weights, runtime admission or change to the old law.
internal static class FoundationTerritorialFootprintProxy
{
    internal sealed record Footprint(BigInteger InstalledArea,
        BigInteger AdditionalOperatingArea,BigInteger TotalRequestedArea);

    // Nominal COMMISSIONED structural stock determines the proxy for
    // permanent extent; surviving stock still determines productivity.
    // Idle assets and degraded equipment do not silently release land.
    // A real demolition/reclamation law is a separate future decision.
    // extentMicro=0: baseline footprint, upgrades intensify only.
    // extentMicro=1e6: all extra technical capacity is extensive.
    // Intermediate values are sensitivity cases, not calibrated facts.
    // F = a*[1 + e*(sqrt(1+I/R)-1)] if commissioned I>0, else 0.
    // O = max(0, ceil(a*N)-F), so work within installed area is counted once.
    internal static Footprint Read(BigInteger referenceWorkerArea,ulong commissionedMoneyMicro,
        ulong capitalReferenceMoneyMicro,BigInteger effortMicro,uint extentMicro)
    {
        BigInteger u=FoundationTileProductivityLaw.Whole;
        if(referenceWorkerArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(referenceWorkerArea));
        if(capitalReferenceMoneyMicro==0UL)throw new ArgumentOutOfRangeException(nameof(capitalReferenceMoneyMicro));
        if(effortMicro.Sign<0)throw new ArgumentOutOfRangeException(nameof(effortMicro));
        if(extentMicro>FoundationTileProductivityLaw.Whole)throw new ArgumentOutOfRangeException(nameof(extentMicro));
        BigInteger fixedArea=0;
        if(commissionedMoneyMicro!=0UL)
        {
            BigInteger r=capitalReferenceMoneyMicro;
            BigInteger b=referenceWorkerArea*extentMicro;
            // Floor only at the common area quantum, not at sqrt or
            // normalized capital precision. b is integer, so the root
            // floor before subtracting b and dividing by u is exact.
            BigInteger extra=(FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                b*b*(r+commissionedMoneyMicro)/r)-b)/u;
            fixedArea=referenceWorkerArea+extra;
        }
        BigInteger operational=(referenceWorkerArea*effortMicro+u-1)/u;
        BigInteger additional=BigInteger.Max(BigInteger.Zero,operational-fixedArea);
        return new(fixedArea,additional,fixedArea+additional);
    }

    internal static FoundationSharedSurfaceProductivity.Claim Project(ulong activity,
        BigInteger referenceWorkerArea,ulong commissionedMoneyMicro,ulong survivingMoneyMicro,
        ulong capitalReferenceMoneyMicro,BigInteger effortMicro,BigInteger workNumerator,
        ulong naturalOutputMicro,uint extentMicro)
    {
        if(activity==0UL||survivingMoneyMicro>commissionedMoneyMicro||workNumerator.Sign<0||
            effortMicro.IsZero&&!workNumerator.IsZero)
            throw new ArgumentException("Require consistent canonical activity, commissioned and surviving stock and work.");
        var area=Read(referenceWorkerArea,commissionedMoneyMicro,capitalReferenceMoneyMicro,effortMicro,extentMicro);
        return new(activity,area.InstalledArea,area.AdditionalOperatingArea,effortMicro,workNumerator,
            naturalOutputMicro,survivingMoneyMicro,capitalReferenceMoneyMicro);
    }

    // Scenario scale derived from an EXPLICIT representative full-cell
    // area and worker density. Never rescale to the local dry remainder.
    internal static BigInteger ReferenceWorkerArea(BigInteger referenceFullCellArea,ulong workersPerReferenceCell)
    {
        if(referenceFullCellArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(referenceFullCellArea));
        if(workersPerReferenceCell==0UL)throw new ArgumentOutOfRangeException(nameof(workersPerReferenceCell));
        return (referenceFullCellArea+workersPerReferenceCell-1)/workersPerReferenceCell;
    }
}
