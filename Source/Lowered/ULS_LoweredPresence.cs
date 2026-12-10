using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

internal static class ULS_LoweredPresence
{
    private static readonly MethodInfo SpawnedOrAnyParentSpawnedGetter =
        AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.SpawnedOrAnyParentSpawned));

    private static readonly MethodInfo PresentMethod =
        AccessTools.Method(typeof(ULS_LoweredPresence), nameof(Present));

    internal static bool Present(Thing thing)
    {
        return thing.SpawnedOrAnyParentSpawned || InComponentContainer(thing);
    }

    internal static bool InComponentContainer(Thing thing)
    {
        for (IThingHolder holder = thing.ParentHolder; holder != null; holder = holder.ParentHolder)
        {
            if (holder is Thing_ULS_ControllerContainer { Component: not null })
            {
                return true;
            }
        }

        return false;
    }

    internal static IEnumerable<CodeInstruction> Retarget(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(SpawnedOrAnyParentSpawnedGetter))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = PresentMethod;
                replaced++;
            }

            yield return instruction;
        }

        if (replaced == 0)
        {
            throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Gameplay_LoweredPresence_NoReadSite",
                ULS_LogLocate.VanillaSite(original.DeclaringType?.FullName + "." + original.Name,
                    ULS_LogText.Fragment("ULS_Log_Frag_LoweredPresence_ReadSite"))));
        }
    }

    internal static Thing MoteParentThing(Thing studied)
    {
        return studied.ParentHolder is Thing_ULS_ControllerContainer
            ? ULS_LoweredSubtree.ControllerFor(studied)
            : studied.ParentHolder as Thing;
    }

    internal static Thing SpawnedParentOrController(Thing thing)
    {
        return thing.SpawnedParentOrMe ?? (InComponentContainer(thing) ? ULS_LoweredSubtree.ControllerFor(thing) : null);
    }
}
