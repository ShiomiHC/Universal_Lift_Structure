using IsoRim;
using RimWorld;
using UnityEngine;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal sealed class ULS_IsoRimLoweredContentGhost
{
    private readonly ULS_IsoRimGhostBake bake;
    private readonly ULS_IsoRimLoweredGhost loweredGhost;

    internal ULS_IsoRimLoweredContentGhost(ULS_IsoRimGhostBake bake, ULS_IsoRimLoweredGhost loweredGhost)
    {
        this.bake = bake;
        this.loweredGhost = loweredGhost;
    }

    internal bool TryDraw(Building_LiftController controller, Thing thing, IntVec3 rootCell, Rot4 rot,
        in ULS_ContentDrawPose pose)
    {
        if (!ULS_IsoRimLoweredGhost.GhostsReady)
        {
            return false;
        }

        if (thing is Frame frame)
        {
            return loweredGhost.TryDrawFrame(controller, frame, rootCell, rot, content: true, pose);
        }

        ThingForm form = Forms.For(thing);
        switch (form.form)
        {
            case Form3D.Model when form.model is { HasModel: true } && form.model.def.shape == ModelShape.Tube:
                return bake.TryDraw(controller, thing, rootCell, rot, pose, ULS_IsoRimGhostBake.Kind.Tube, out _);
            case Form3D.Model when form.model is { HasModel: true } && form.model.def.shape != ModelShape.Tube:
                return bake.TryDraw(controller, thing, rootCell, rot, pose, ULS_IsoRimGhostBake.Kind.Model, out _);
            case Form3D.Extruded when form.height > 0.004f && thing.Graphic is not Graphic_Linked:
                if (!bake.TryDraw(controller, thing, rootCell, rot, pose, ULS_IsoRimGhostBake.Kind.Recolor,
                        out float top))
                {
                    return false;
                }

                ULS_GhostRenderer.DrawLoweredContentSprite(thing, rootCell, rot, pose,
                    ULS_IsoRimLoweredGhost.ExtrudedTopLift(top));
                return true;
            case Form3D.Worn:
                return bake.TryDraw(controller, thing, rootCell, rot, pose, ULS_IsoRimGhostBake.Kind.Recolor, out _);
            case Form3D.Block:
                loweredGhost.DrawBoxes(thing, rootCell, rot, form.height, ULS_IsoRimLiftBake.BaseHeight(thing),
                    frame: false);
                return true;
            default:
                return false;
        }
    }
}
