using HarmonyLib;
using NightmareCore.StitchedAtlasGraphics;
using Verse;

namespace Universal_Lift_Structure.Compat.WithAquariums;

[ULS_PresentationPatch]
[HarmonyPatch(typeof(Graphic_LinkedStitched), nameof(Graphic_LinkedStitched.LinkDirectionsFor))]
internal static class Patch_StitchedLinkDirections
{
    private static bool Prepare()
    {
        if (AccessTools.DeclaredMethod(typeof(Graphic_LinkedStitched), nameof(Graphic_LinkedStitched.LinkDirectionsFor),
                [typeof(Graphic_Linked), typeof(Thing), typeof(IntVec3)]) != null)
        {
            return true;
        }

        ULS_LogText.Report("ULS_Log_Warning_Visual_Aquariums_StitchedLinkMissing",
            ULS_LogLocate.Member(ULS_LogLocate.Mod("Nightmare.Core"), "Graphic_LinkedStitched.LinkDirectionsFor"));
        return false;
    }

    private static bool Prefix(Thing thing, IntVec3 cell, ref ExtendedLinkDirections __result)
    {
        if (!ULS_LiftClipRenderer.TryGetTransitLinkMask(thing, cell, out int mask))
        {
            return true;
        }

        __result = ToStitched(mask);
        return false;
    }

    private static ExtendedLinkDirections ToStitched(int mask)
    {
        var directions = (ExtendedLinkDirections)(mask & 0xF);
        directions |= Diagonal(mask, 4, ExtendedLinkDirections.Down | ExtendedLinkDirections.Left,
            ExtendedLinkDirections.DownLeftDiagonal);
        directions |= Diagonal(mask, 5, ExtendedLinkDirections.Up | ExtendedLinkDirections.Left,
            ExtendedLinkDirections.UpLeftDiagonal);
        directions |= Diagonal(mask, 6, ExtendedLinkDirections.Up | ExtendedLinkDirections.Right,
            ExtendedLinkDirections.UpRightDiagonal);
        directions |= Diagonal(mask, 7, ExtendedLinkDirections.Right | ExtendedLinkDirections.Down,
            ExtendedLinkDirections.DownRightDiagonal);
        return directions;
    }

    private static ExtendedLinkDirections Diagonal(int mask, int bit, ExtendedLinkDirections sides,
        ExtendedLinkDirections diagonal)
    {
        var cardinal = (ExtendedLinkDirections)(mask & 0xF);
        return (mask & (1 << bit)) != 0 && (cardinal & sides) == sides ? diagonal : ExtendedLinkDirections.None;
    }
}
