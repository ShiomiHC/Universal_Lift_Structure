using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

internal static class ULS_PortalDoorCollectorPatching
{
    private static MethodInfo doorSetAdd;

    private static MethodInfo addRealDoorMethod;

    public static bool AddRealDoor(HashSet<Building_Door> doors, Building_Door door)
    {
        return door != null && doors.Add(door);
    }

    public static ULS_LogText.Part TryResolve(Type type, string methodName, out MethodBase target)
    {
        doorSetAdd ??= AccessTools.Method(typeof(HashSet<Building_Door>), nameof(HashSet<Building_Door>.Add));
        addRealDoorMethod ??= AccessTools.Method(typeof(ULS_PortalDoorCollectorPatching), nameof(AddRealDoor));

        target = AccessTools.Method(type, methodName);
        if (target == null)
        {
            return ULS_LogLocate.VanillaMember(type.FullName + "." + methodName);
        }

        int hits = PatchProcessor.GetOriginalInstructions(target).Count(ins => ins.Calls(doorSetAdd));
        if (hits != 1)
        {
            target = null;
            return ULS_LogLocate.VanillaSite(type.FullName + "." + methodName, ULS_LogText.Fragment("ULS_Log_Frag_PortalDoor_AddCallCount"));
        }

        return null;
    }

    public static IEnumerable<CodeInstruction> ReplaceDoorAdd(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction ins in instructions)
        {
            if (ins.Calls(doorSetAdd))
            {
                ins.opcode = OpCodes.Call;
                ins.operand = addRealDoorMethod;
            }

            yield return ins;
        }
    }
}


[HarmonyPatch]
public static class Patch_ContainmentStrength_PortalDoors
{
    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        ULS_LogText.Part failure = ULS_PortalDoorCollectorPatching.TryResolve(
            typeof(StatWorker_ContainmentStrength), "CalculateDoorStats", out target);
        if (failure != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_ContainmentPatchMissing", failure);
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        => ULS_PortalDoorCollectorPatching.ReplaceDoorAdd(instructions);
}


[HarmonyPatch]
public static class Patch_PrisonBreakMtb_PortalDoors
{
    private static MethodBase target;

    public static bool Prepare(MethodBase original)
    {
        if (original != null)
        {
            return true;
        }

        ULS_LogText.Part failure = ULS_PortalDoorCollectorPatching.TryResolve(
            typeof(PrisonBreakUtility), nameof(PrisonBreakUtility.InitiatePrisonBreakMtbDays), out target);
        if (failure != null)
        {
            ULS_LogText.Report("ULS_Log_Error_Gameplay_PortalDoor_PrisonBreakPatchMissing", failure);
            return false;
        }

        return true;
    }

    public static MethodBase TargetMethod() => target;

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        => ULS_PortalDoorCollectorPatching.ReplaceDoorAdd(instructions);
}
