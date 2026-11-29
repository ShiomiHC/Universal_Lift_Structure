using System.Reflection;

namespace Universal_Lift_Structure;

[HarmonyPatch(typeof(RoyalTitlePermitWorker_CallShuttle), "GetReportFromCell")]
public static class Patch_ShuttleLanding_IgnoreController
{
    [HarmonyPostfix]
    public static void GetReportFromCell_Postfix(IntVec3 cell, Map map, bool interactionSpot,
        ThingDef shuttleDef, ref string __result)
    {
        if (__result == null)
        {
            return;
        }

        if (!cell.InBounds(map))
        {
            return;
        }

        if (cell.Fogged(map))
        {
            return;
        }

        if (!cell.Walkable(map))
        {
            return;
        }

        if (!cell.GetAffordances(map).Contains(ThingDefOf.Shuttle.terrainAffordanceNeeded))
        {
            return;
        }

        RoofDef roof = cell.GetRoof(map);
        if (roof != null && (roof.isNatural || roof.isThickRoof))
        {
            return;
        }

        List<Thing> thingList = cell.GetThingList(map);
        bool hasController = false;
        for (int i = 0; i < thingList.Count; i++)
        {
            Thing thing = thingList[i];

            if (thing is Building_LiftController)
            {
                hasController = true;
                continue;
            }

            if (thing is IActiveTransporter
                || thing is Skyfaller
                || (thing.def.category == ThingCategory.Building && !thing.def.building.isPowerConduit))
            {
                return;
            }

            PlantProperties plant = thing.def.plant;
            if (plant != null && plant.IsTree)
            {
                return;
            }
        }

        if (hasController)
        {
            __result = null;
        }
    }

}

[HarmonyPatch(typeof(DropCellFinder), nameof(DropCellFinder.SkyfallerCanLandAt))]
public static class Patch_SkyfallerLanding_IgnoreController
{
    private delegate bool IsSafeDropSpotHandler(IntVec3 cell, Map map, Faction faction, IntVec2? size,
        int distToEdge, int distToHostiles, int distToFires, IntVec3? interactionCell);

    private static IsSafeDropSpotHandler IsSafeDropSpotFast;

    public static bool Prepare()
    {
        MethodInfo method = AccessTools.Method(
            typeof(DropCellFinder),
            "IsSafeDropSpot",
            new[]
            {
                typeof(IntVec3),
                typeof(Map),
                typeof(Faction),
                typeof(IntVec2?),
                typeof(int),
                typeof(int),
                typeof(int),
                typeof(IntVec3?)
            });
        if (method == null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_ShuttleLanding_NoSafeDropSpot", ULS_LogLocate.VanillaMember("DropCellFinder.IsSafeDropSpot"));
            return false;
        }

        IsSafeDropSpotFast = (IsSafeDropSpotHandler)method.CreateDelegate(typeof(IsSafeDropSpotHandler));
        return true;
    }

    [HarmonyPostfix]
    public static void SkyfallerCanLandAt_Postfix(IntVec3 c, Map map, IntVec2 size, Faction faction,
        ref bool __result)
    {
        if (__result)
        {
            return;
        }

        CellRect cellRect = GenAdj.OccupiedRect(c, Rot4.North, size);

        if (!cellRect.InBounds(map))
        {
            return;
        }

        bool hasController = false;
        foreach (IntVec3 item in cellRect)
        {
            List<Thing> thingList = item.GetThingList(map);
            for (int i = 0; i < thingList.Count; i++)
            {
                Thing thing = thingList[i];

                if (thing is Building_LiftController)
                {
                    hasController = true;
                    continue;
                }

                if (thing is IActiveTransporter || thing is Skyfaller)
                {
                    return;
                }

                if (thing.def.preventSkyfallersLandingOn)
                {
                    return;
                }

                ThingCategory category = thing.def.category;
                if (category == ThingCategory.Item || category == ThingCategory.Building)
                {
                    return;
                }
            }
        }

        if (!hasController)
        {
            return;
        }

        if (!IsSafeDropSpotFast(c, map, faction, size, 5, 35, 15, null))
        {
            return;
        }

        __result = true;
    }
}
