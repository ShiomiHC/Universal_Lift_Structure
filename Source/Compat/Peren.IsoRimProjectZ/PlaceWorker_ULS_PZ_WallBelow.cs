using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimProjectZ;

public class PlaceWorker_ULS_PZ_WallBelow : PlaceWorker
{
    private static readonly AccessTools.FieldRef<BuildableDef, List<PlaceWorker>> InstantiatedWorkers =
        AccessTools.FieldRefAccess<BuildableDef, List<PlaceWorker>>("placeWorkersInstantiatedInt");

    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map,
        Thing thingToIgnore = null, Thing thing = null)
    {
        if (map != null && loc.InBounds(map) && ULS_PZ_WallBelow.Missing(map, loc))
        {
            return new AcceptanceReport("ULS_Place_Rejected_NoSupportBelow".Translate());
        }

        return AcceptanceReport.WasAccepted;
    }

    internal static void AttachToControllerDefs()
    {
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (!Building_LiftController.IsControllerDef(def))
            {
                continue;
            }

            def.placeWorkers ??= new List<System.Type>();
            def.placeWorkers.Add(typeof(PlaceWorker_ULS_PZ_WallBelow));
            InstantiatedWorkers(def)?.Add(new PlaceWorker_ULS_PZ_WallBelow());
        }
    }
}
