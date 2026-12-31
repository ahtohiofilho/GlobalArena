using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Explicit laboratory profile; not a host default or measured land-use
// coefficient. A common full G96 cell reference is bound once, not
// independently normalized to each tile or its dry fraction.
internal sealed class SuefTerritorialTrialCalibration
{
    internal const ulong PlanADensity=16;
    internal const uint PlanAExtentMicro=500_000;
    internal BigInteger ReferenceFullCellArea {get;}
    internal ulong WorkersPerReferenceCell {get;}
    internal uint ExtentMicro {get;}
    internal BigInteger WorkerArea {get;}

    private SuefTerritorialTrialCalibration(BigInteger referenceFullCellArea,
        ulong workersPerReferenceCell,uint extentMicro)
    {
        if(extentMicro>FoundationTileProductivityLaw.Whole)
            throw new ArgumentOutOfRangeException(nameof(extentMicro));
        ReferenceFullCellArea=referenceFullCellArea;
        WorkersPerReferenceCell=workersPerReferenceCell;
        ExtentMicro=extentMicro;
        WorkerArea=FoundationTerritorialFootprintProxy.ReferenceWorkerArea(referenceFullCellArea,workersPerReferenceCell);
    }

    internal static SuefTerritorialTrialCalibration PlanAForAudit(BigInteger referenceFullCellArea)
        =>new(referenceFullCellArea,PlanADensity,PlanAExtentMicro);

    internal static SuefTerritorialTrialCalibration CompareForAudit(BigInteger referenceFullCellArea,
        ulong density,uint extentMicro)=>new(referenceFullCellArea,density,extentMicro);

    internal FoundationSharedSurfaceProductivity.Claim Project(ulong activity,
        ulong commissionedMoneyMicro,ulong survivingMoneyMicro,ulong capitalReferenceMoneyMicro,
        BigInteger effortMicro,BigInteger workNumerator,ulong naturalOutputMicro)
        =>FoundationTerritorialFootprintProxy.Project(activity,WorkerArea,commissionedMoneyMicro,
            survivingMoneyMicro,capitalReferenceMoneyMicro,effortMicro,workNumerator,naturalOutputMicro,ExtentMicro);
}
