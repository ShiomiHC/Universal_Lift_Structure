using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

internal static class ULS_PortalDoorPredicatePatching
{
    public static ULS_LogText.Part TryResolve(Type type, string methodName, Type[] parameters, out MethodBase target)
    {
        target = null;
        MethodInfo host = AccessTools.DeclaredMethod(type, methodName, parameters);
        if (host == null)
        {
            return ULS_LogLocate.VanillaMember(type.FullName + "." + methodName);
        }

        FieldInfo door = AccessTools.Field(typeof(Region), nameof(Region.door));
        List<MethodInfo> hits = PatchProcessor.GetOriginalInstructions(host)
            .Where(ins => ins.opcode == OpCodes.Ldftn)
            .Select(ins => ins.operand as MethodInfo)
            .Where(method => IsRegionPredicate(method) &&
                             PatchProcessor.GetOriginalInstructions(method).Any(ins => ins.LoadsField(door)))
            .ToList();
        if (hits.Count != 1)
        {
            return ULS_LogLocate.VanillaSite(type.FullName + "." + methodName, ULS_LogText.Fragment("ULS_Log_Frag_PortalDoor_PredicateCount"));
        }

        target = hits[0];
        return null;
    }

    public static void BlockIfClosed(Region to, ref bool result)
    {
        if (result && ULS_PassageRules.TryGetPortalPassage(to, out ULS_CellPassage passage) && !passage.PhysicallyOpen)
        {
            result = false;
        }
    }

    private static bool IsRegionPredicate(MethodInfo method)
    {
        if (method == null || method.ReturnType != typeof(bool))
        {
            return false;
        }

        ParameterInfo[] parameters = method.GetParameters();
        return parameters.Length == 2 &&
               parameters[0].ParameterType == typeof(Region) &&
               parameters[1].ParameterType == typeof(Region);
    }
}


[HarmonyPatch]
public static class Patch_Clamor_PortalDoor
{
    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        ULS_LogText.Part failure = ULS_PortalDoorPredicatePatching.TryResolve(typeof(GenClamor), nameof(GenClamor.DoClamor),
            new[] { typeof(Thing), typeof(IntVec3), typeof(float), typeof(GenClamor.ClamorEffect) }, out target);
        if (failure != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_ClamorPatchMissing", failure);
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static void Postfix(Region __1, ref bool __result) =>
        ULS_PortalDoorPredicatePatching.BlockIfClosed(__1, ref __result);
}


[HarmonyPatch]
public static class Patch_TradeBeacon_PortalDoor
{
    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        ULS_LogText.Part failure = ULS_PortalDoorPredicatePatching.TryResolve(typeof(Building_OrbitalTradeBeacon),
            nameof(Building_OrbitalTradeBeacon.TradeableCellsAround), new[] { typeof(IntVec3), typeof(Map) }, out target);
        if (failure != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_BeaconPatchMissing", failure);
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static void Postfix(Region __1, ref bool __result)
    {
        if (__result && ULS_PassageRules.TryGetPortalPassage(__1, out _))
        {
            __result = false;
        }
    }
}


[HarmonyPatch]
public static class Patch_StartFleeing_PortalDoor
{
    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        ULS_LogText.Part failure = ULS_PortalDoorPredicatePatching.TryResolve(typeof(SelfDefenseUtility),
            nameof(SelfDefenseUtility.ShouldStartFleeing), new[] { typeof(Pawn) }, out target);
        if (failure != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_FleeScanPatchMissing", failure);
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static void Postfix(Region __1, ref bool __result) =>
        ULS_PortalDoorPredicatePatching.BlockIfClosed(__1, ref __result);
}


[HarmonyPatch]
public static class Patch_FleeAllPawns_PortalDoor
{
    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        ULS_LogText.Part failure = ULS_PortalDoorPredicatePatching.TryResolve(typeof(JobGiver_FleeAllPawns),
            "TryGiveJob", new[] { typeof(Pawn) }, out target);
        if (failure != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_FleeScanPatchMissing", failure);
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static void Postfix(Region __1, ref bool __result) =>
        ULS_PortalDoorPredicatePatching.BlockIfClosed(__1, ref __result);
}
