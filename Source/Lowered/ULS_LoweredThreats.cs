using Verse.AI.Group;

namespace Universal_Lift_Structure;

internal static class ULS_LoweredThreats
{
    internal static bool TransferFromPlatform(Building_HoldingPlatform platform)
    {
        if (platform.ParentHolder is not Thing_ULS_ControllerContainer container)
        {
            return false;
        }

        if (platform.HeldPawn is not { } entity)
        {
            return true;
        }

        entity.Drawer.renderer.SetAnimation(null);
        CompHoldingPlatformTarget comp = entity.GetComp<CompHoldingPlatformTarget>();
        comp?.Notify_ReleasedFromPlatform();
        Building_LiftController controller = ULS_LoweredSubtree.ControllerFor(platform);
        if (controller == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Loss_LoweredNewThing_NoController", platform.Position, entity.LabelCap);
            return true;
        }

        if (!controller.LowerInThing(entity, container, IntVec3.Invalid, out ULS_LoweredRecord record, stowedTray: ULS_LoweredNewThings.StowedTrayOf(platform)))
        {
            return true;
        }

        record.entityBreakout = true;
        if (comp != null)
        {
            comp.targetHolder = null;
            comp.isEscaping = false;
        }

        return true;
    }

    internal static void AfterRelease(Thing thing)
    {
        if (thing is Pawn { Spawned: true, Dead: false } pawn && pawn.GetLord() == null &&
            pawn.TryGetComp<CompMetalhorror>() is { } metalhorror)
        {
            metalhorror.FindOrCreateEmergedLord();
        }
    }
}
