using System.Collections.Generic;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimPrintCapture
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    internal ULS_IsoRimPrintCapture(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private readonly Stack<(Map map, List<ULS_IsoRimLiftBake.StagedThing> staged)> captureStaged = new();

    private readonly Stack<List<ULS_IsoRimLiftBake.StagedThing>> spareCaptureStaged = new();

    private readonly List<IntVec3> captureCellScratch = new();

    internal void BeginCapture(ULS_GroupLiftRun run, Thing thing)
    {
        Map map = UnityData.IsInMainThread && presenter.Accepts(run) ? thing.Map : null;
        List<ULS_IsoRimLiftBake.StagedThing> staged = spareCaptureStaged.Count > 0 ? spareCaptureStaged.Pop() : new();
        captureStaged.Push((map, staged));
        if (map == null)
        {
            return;
        }

        captureCellScratch.Clear();
        foreach (IntVec3 c in thing.OccupiedRect().ExpandedBy(1))
        {
            captureCellScratch.Add(c);
        }

        ULS_IsoRimLiftBake.StageTray(run, map, captureCellScratch, staged);
        ULS_IsoRimLiftBake.StageSpawned(map, thing, staged);
        captureCellScratch.Clear();
    }

    internal void EndCapture()
    {
        (Map map, List<ULS_IsoRimLiftBake.StagedThing> staged) = captureStaged.Pop();
        if (map != null)
        {
            ULS_IsoRimLiftBake.Unstage(map, staged);
        }

        spareCaptureStaged.Push(staged);
    }
}
