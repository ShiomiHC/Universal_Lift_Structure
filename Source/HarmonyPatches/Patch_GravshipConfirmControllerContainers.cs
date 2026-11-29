using System.Reflection;
using System.Reflection.Emit;

namespace Universal_Lift_Structure;

[ULS_PresentationPatch(staticAppearance: true)]
[HarmonyPatch(typeof(GravshipUtility), nameof(GravshipUtility.PreLaunchConfirmation))]
public static class Patch_GravshipConfirmControllerContainers
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        ConstructorInfo listCtor = AccessTools.Constructor(typeof(List<Thing>), Type.EmptyTypes);
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        List<int> sites = Enumerable.Range(0, codes.Count)
            .Where(i => codes[i].opcode == OpCodes.Newobj && Equals(codes[i].operand, listCtor)).ToList();
        if (sites.Count != 1)
        {
            ULS_LogText.Report("ULS_Log_Warning_Visual_GravshipConfirm_ListSites", ULS_LogLocate.VanillaSite("GravshipUtility.PreLaunchConfirmation", ULS_LogText.Fragment("ULS_Log_Frag_GravshipConfirm_ListSite")));
            return codes;
        }

        codes.InsertRange(sites[0] + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.Call(typeof(Patch_GravshipConfirmControllerContainers), nameof(AddLeftBehind))
        });
        return codes;
    }

    internal static List<Thing> AddLeftBehind(List<Thing> leftBehind, Building_GravEngine engine)
    {
        if (ULS_ControllerContainerMapComponent.For(engine.Map) is not { } component)
        {
            return leftBehind;
        }

        HashSet<IntVec3> connected = engine.AllConnectedSubstructure;
        IReadOnlyList<Thing_ULS_ControllerContainer> containers = component.AllContainers;
        for (int i = 0; i < containers.Count; i++)
        {
            IReadOnlyList<ULS_LoweredRecord> records = containers[i].Records;
            for (int j = 0; j < records.Count; j++)
            {
                ULS_LoweredRecord record = records[j];
                if (record.thing is not { } lowered)
                {
                    continue;
                }

                CellRect footprint = ULS_LoweredPlacement.Footprint(record);
                if (WorthListing(lowered, record, engine) && !AllValid(footprint, engine) && TouchesAny(footprint, connected))
                {
                    leftBehind.Add(lowered);
                }
            }
        }

        return leftBehind;
    }

    private static bool AllValid(CellRect footprint, Building_GravEngine engine)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (!engine.ValidSubstructureAt(cell))
            {
                return false;
            }
        }

        return true;
    }

    private static bool WorthListing(Thing lowered, ULS_LoweredRecord record, Building_GravEngine engine)
    {
        return ULS_LoweredContents.KindOf(lowered) switch
        {
            ULS_LoweredKind.OtherCollectible => false,
            ULS_LoweredKind.Pawn => lowered.Faction == Faction.OfPlayer && engine.ValidSubstructureAt(ULS_LoweredPlacement.Anchor(record)),
            _ => true
        };
    }

    private static bool TouchesAny(CellRect footprint, HashSet<IntVec3> cells)
    {
        foreach (IntVec3 cell in footprint)
        {
            if (cells.Contains(cell))
            {
                return true;
            }
        }

        return false;
    }
}
