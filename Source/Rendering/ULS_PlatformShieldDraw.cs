using System.Reflection;

namespace Universal_Lift_Structure;

[StaticConstructorOnStartup]
internal static class ULS_PlatformShieldDraw
{
    private static readonly Material BubbleMat =
        MaterialPool.MatFrom("Other/ShieldBubble", ShaderDatabase.Transparent);

    private static class KeepDisplayFields
    {
        internal static readonly AccessTools.FieldRef<CompShield, int> LastKeepDisplayTick =
            ResolveIntField("lastKeepDisplayTick");

        internal static readonly AccessTools.FieldRef<CompShield, int> KeepDisplayingTicks =
            ResolveIntField("KeepDisplayingTicks");
    }

    internal static void Draw(Pawn pawn, ULS_LoweredRecord record, Vector3 restPos)
    {
        DrawBuiltIn(pawn, record, restPos);
        if (pawn.apparel == null)
        {
            return;
        }

        List<Apparel> worn = pawn.apparel.WornApparel;
        for (int i = 0; i < worn.Count; i++)
        {
            if (worn[i].GetComp<CompShield>() is { } comp)
            {
                DrawBubble(pawn, record, comp, restPos);
            }
        }
    }

    internal static void DrawBuiltIn(Pawn pawn, ULS_LoweredRecord record, Vector3 restPos)
    {
        if (pawn.GetComp<CompShield>() is { } builtIn)
        {
            DrawBubble(pawn, record, builtIn, restPos);
        }
    }

    private static void DrawBubble(Pawn pawn, ULS_LoweredRecord record, CompShield comp, Vector3 restPos)
    {
        if (comp.ShieldState != ShieldState.Active || !ShouldDisplay(pawn, record, comp))
        {
            return;
        }

        float size = float.Lerp(comp.Props.minDrawSize, comp.Props.maxDrawSize, Math.Clamp(comp.Energy, 0f, 1f));
        Vector3 position = restPos;
        position.y = AltitudeLayer.MoteOverhead.AltitudeFor();
        float angle = Rand.RangeSeeded(0, 360, Gen.HashCombineInt(comp.parent.thingIDNumber, RealTime.frameCount));
        Matrix4x4 matrix = Matrix4x4.TRS(position, Quaternion.AngleAxis(angle, Vector3.up),
            new Vector3(size, 1f, size));
        Mesh mesh = MeshPool.plane10;
        ULS_PlatformPawnDraw.Rewrite(ref mesh, ref matrix, BubbleMat, applySink: true);
        ULS_MeshDraw.Draw(mesh, matrix, BubbleMat);
    }

    private static bool ShouldDisplay(Pawn pawn, ULS_LoweredRecord record, CompShield comp)
    {
        if (pawn.Dead || pawn.Downed)
        {
            return false;
        }

        if (pawn.InAggroMentalState || record is { drafted: true })
        {
            return true;
        }

        if (pawn.Faction.HostileTo(Faction.OfPlayer) && !pawn.IsPrisoner)
        {
            return true;
        }

        return Find.TickManager.TicksGame <
               KeepDisplayFields.LastKeepDisplayTick(comp) + KeepDisplayFields.KeepDisplayingTicks(comp);
    }

    private static AccessTools.FieldRef<CompShield, int> ResolveIntField(string name)
    {
        FieldInfo field = AccessTools.Field(typeof(CompShield), name);
        if (field == null || field.FieldType != typeof(int))
        {
            throw new MissingFieldException(nameof(CompShield), name);
        }

        return AccessTools.FieldRefAccess<CompShield, int>(field);
    }
}
