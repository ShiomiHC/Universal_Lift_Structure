using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

[StaticConstructorOnStartup]
internal static class ULS_IsoRimPowerState
{
    internal const string PowerOff = "ULS_PowerOff";

    private static readonly HashSet<ThingDef> poweredDefs = new();

    static ULS_IsoRimPowerState()
    {
        ModContentPack content = LoadedModManager.GetMod<UniversalLiftStructureMod>().Content;
        foreach (IsoRim.ModelDef model in DefDatabase<IsoRim.ModelDef>.AllDefsListForReading)
        {
            if (model.modContentPack != content || model.byState == null)
            {
                continue;
            }

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(model.thingDef);
            if (def == null || !def.HasComp<CompPowerTrader>())
            {
                throw new InvalidOperationException(ULS_LogText.ThrowText("ULS_Log_Throw_Visual_IsoRim_ModelStateMissingPowerComp",
                    model.defName, model.thingDef, PowerOff));
            }

            poweredDefs.Add(def);
        }

        IsoRim.Api.AddModelState(new Func<Thing, string>(StateOf));
    }

    internal static string StateOf(Thing thing)
    {
        if (!poweredDefs.Contains(thing.def))
        {
            return null;
        }

        return ((ThingWithComps)thing).GetComp<CompPowerTrader>().PowerOn ? null : PowerOff;
    }
}
