using System;
using System.Collections.Generic;
using IsoRim;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimCoverDraw
{
    private readonly ULS_IsoRimLiftPresenter presenter;

    internal ULS_IsoRimCoverDraw(ULS_IsoRimLiftPresenter presenter)
    {
        this.presenter = presenter;
    }

    private readonly List<ULS_CoverClosePlate> coverPlateScratch = new();

    private readonly List<ULS_CoverCloseRib> coverRibScratch = new();

    internal void DrawCoverClose(ULS_GroupDrawContext context, CellRect viewRect)
    {
        ULS_IsoRimRunState state = presenter.StateFor(context.run);
        ulong key = presenter.PlatformDraw.PlatformModelKey(context);
        if (key != state.coverKey)
        {
            RebuildCoverSources(context, state);
            state.coverKey = key;
        }

        ULS_CoverCloseLayout.Collect(context.memberCells, context.coverSlide01, coverPlateScratch, coverRibScratch);
        if (context.coverSlide01 != state.coverSlide)
        {
            AssembleCoverClose(state);
            state.coverSlide = context.coverSlide01;
        }

        if (!state.memberRect.Overlaps(viewRect))
        {
            return;
        }

        float drop = ULS_CoverCloseLayout.TravelDrop * (1f - context.coverLift01);
        Matrix4x4 matrix = Matrix4x4.Translate(new Vector3(0f, -drop / View3D.Squash, 0f));
        using (new ULS_IsoRimLiftScope(0f))
        {
            foreach (LayerSubMesh sub in state.coverOut)
            {
                if (sub.tris.Count > 0)
                {
                    ULS_IsoRimLiftBake.DrawPart(sub.mesh, matrix, sub.material);
                }
            }
        }

        float coverTop = ULS_IsoRimControllerModel.Cover.maxY - drop;
        float altitude = ULS_ControllerFrame.ShaftCoverPlateAltitude;
        foreach (ULS_CoverClosePlate plate in coverPlateScratch)
        {
            IntVec3 cell = plate.cell;
            if (!ULS_Utility.TryGetControllerAt(context.map, cell, out Building_LiftController member))
            {
                continue;
            }

            using (new ULS_IsoRimLiftScope(presenter.DeckLift(context.map, cell) + coverTop))
            {
                ULS_ControllerFrame.DrawCoverPlateCover(context.map, member, cell,
                    ULS_CoverCloseLayout.PlateKeepSteps(plate, ULS_TransitCoverDraw.KeepSteps),
                    Matrix4x4.Translate(new Vector3(cell.x + 0.5f, altitude, cell.z + 0.5f + plate.offsetNorth)));
            }
        }
    }

    private void RebuildCoverSources(ULS_GroupDrawContext context, ULS_IsoRimRunState state)
    {
        DisposeCoverClose(state);
        Map map = context.map;
        Section section = map.mapDrawer.SectionAt(context.members[0].Position);
        foreach (Building_LiftController member in context.members)
        {
            if (!ULS_IsoRimPlatformDraw.PlatformPlateDrawable(map, member))
            {
                continue;
            }

            IntVec3 cell = member.Position;
            float deckLift = presenter.DeckLift(map, cell);
            ULS_IsoRimLiftBake.Baked plate = ULS_IsoRimLiftBake.BakeParts(section,
                layer =>
                {
                    Span<ULS_ControllerFrame.EdgeKind> edges = stackalloc ULS_ControllerFrame.EdgeKind[4];
                    Span<ULS_ControllerFrame.CornerKind> corners = stackalloc ULS_ControllerFrame.CornerKind[4];
                    ULS_ControllerFrame.Classify(map, cell, member.ControllerGroupId, edges, corners);
                    ULS_IsoRimControllerModel.WriteCover(layer, member, cell, edges,
                        ULS_ControllerFrame.SeamCornerMask(map, cell, member.ControllerGroupId, edges, corners), deckLift,
                        ULS_AutoGroupUtility.IsAutoControllerDef(member.def));
                });
            if (plate != null)
            {
                state.coverPlates[cell] = plate;
            }

            ULS_IsoRimLiftBake.Baked rib = ULS_IsoRimLiftBake.BakeParts(section,
                layer => ULS_IsoRimControllerModel.WriteRib(layer, member, cell,
                    deckLift - ULS_CoverCloseLayout.RibHeight));
            if (rib != null)
            {
                state.coverRibs[cell] = rib;
            }
        }
    }

    private void AssembleCoverClose(ULS_IsoRimRunState state)
    {
        foreach (LayerSubMesh sub in state.coverOut)
        {
            sub.Clear(MeshParts.All);
        }

        foreach (ULS_CoverCloseRib rib in coverRibScratch)
        {
            if (state.coverRibs.TryGetValue(rib.cell, out ULS_IsoRimLiftBake.Baked baked))
            {
                ULS_IsoRimCoverClip.Append(baked, state.coverOut, new Vector3(rib.offsetEast, 0f, 0f), alongX: true,
                    rib.eastBound);
            }
        }

        foreach (ULS_CoverClosePlate plate in coverPlateScratch)
        {
            if (state.coverPlates.TryGetValue(plate.cell, out ULS_IsoRimLiftBake.Baked baked))
            {
                ULS_IsoRimCoverClip.Append(baked, state.coverOut, new Vector3(0f, 0f, plate.offsetNorth),
                    alongX: false, plate.northBound);
            }
        }

        foreach (LayerSubMesh sub in state.coverOut)
        {
            if (sub.tris.Count > 0)
            {
                sub.FinalizeMesh(MeshParts.All);
            }
        }
    }

    internal static void DisposeCoverClose(ULS_IsoRimRunState state)
    {
        foreach (ULS_IsoRimLiftBake.Baked baked in state.coverPlates.Values)
        {
            baked.Dispose();
        }

        foreach (ULS_IsoRimLiftBake.Baked baked in state.coverRibs.Values)
        {
            baked.Dispose();
        }

        foreach (LayerSubMesh sub in state.coverOut)
        {
            sub.mesh.Dispose();
        }

        state.coverPlates.Clear();
        state.coverRibs.Clear();
        state.coverOut.Clear();
        state.coverKey = 0;
        state.coverSlide = float.NaN;
    }
}
