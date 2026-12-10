namespace Universal_Lift_Structure;

internal static class ULS_ControllerCoverHeat
{
    private const float EdgeBand = 0.35f;
    private const float PanelBand = 0.35f;

    private const float SeamHeat = 0.4f;

    private const float UnusableHeat = 0.3f;

    internal const float FrameFade = 0.85f;
    internal const float LampFade = 0.7f;

    internal const float HeatJitter = 0.5f;

    internal readonly record struct Sources(float north, float east, float south, float west, IntVec3 panelCell,
        int panelSide, float scale);

    internal static readonly Sources None = new Sources(0f, 0f, 0f, 0f, IntVec3.Invalid, -1, 0f);

    internal static Sources Resolve(Map map, Building_LiftController controller,
        ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges)
    {
        int groupId = controller.ControllerGroupId;
        ULS_ControllerGroupMapComponent comp = map.GetComponent<ULS_ControllerGroupMapComponent>();
        ULS_ControllerFrame.ResolveLook(map, comp, controller.def, groupId, out _, out bool usable);
        if (!comp.TryGetPanelPlacement(groupId, out IntVec3 panelCell, out int panelSide))
        {
            panelSide = -1;
        }

        return Of(edges, panelCell, panelSide, usable);
    }

    internal static Sources Of(ReadOnlySpan<ULS_ControllerFrame.EdgeKind> edges, IntVec3 panelCell, int panelSide,
        bool usable)
    {
        return new Sources(EdgeHeat(edges[0]), EdgeHeat(edges[1]), EdgeHeat(edges[2]), EdgeHeat(edges[3]),
            panelCell, panelSide, usable ? 1f : UnusableHeat);
    }

    internal static float CoverKeep(float frame, float lamp, float bury)
    {
        return (1f - FrameFade * frame * (1f - bury)) * (1f - LampFade * lamp);
    }

    internal static float JitterFloor(float frame, float lamp, float bury)
    {
        return CoverKeep(Math.Min(1f, frame * (1f + HeatJitter)), Math.Min(1f, lamp * (1f + HeatJitter)), bury);
    }

    internal static float Bury(ULS_CoverKind kind, float depth)
    {
        float t = Math.Clamp((depth - kind.buryStart) / (kind.buryEnd - kind.buryStart), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float EdgeHeat(ULS_ControllerFrame.EdgeKind kind)
    {
        return kind switch
        {
            ULS_ControllerFrame.EdgeKind.Exposed => 1f,
            ULS_ControllerFrame.EdgeKind.Seam => SeamHeat,
            ULS_ControllerFrame.EdgeKind.Linked => 0f
        };
    }

    internal static (float frame, float lamp) At(in Sources heat, IntVec3 cell, float u, float v)
    {
        float keep = (1f - heat.north * Ramp(1f - v, EdgeBand)) * (1f - heat.east * Ramp(1f - u, EdgeBand)) *
                     (1f - heat.south * Ramp(v, EdgeBand)) * (1f - heat.west * Ramp(u, EdgeBand));
        float frame = 1f - keep;

        float lamp = heat.panelSide >= 0
            ? Ramp(PanelDistance(heat.panelCell, heat.panelSide, cell.x + u, cell.z + v), PanelBand)
            : 0f;

        return (Math.Clamp(frame * heat.scale, 0f, 1f), Math.Clamp(lamp * heat.scale, 0f, 1f));
    }

    internal static float PanelDistance(IntVec3 panelCell, int panelSide, float x, float z)
    {
        float pu = x - panelCell.x;
        float pv = z - panelCell.z;
        (float along, float inward) = panelSide switch
        {
            0 => (pu, 1f - pv),
            1 => (pv, 1f - pu),
            2 => (pu, pv),
            _ => (pv, pu)
        };
        (float from, float to) = ULS_ControllerFrame.PanelSpanInCell(panelSide);
        float outside = Math.Max(0f, Math.Max(from - along, along - to));
        float depth = inward >= 0f ? inward : MathF.Max(0f, -inward - ULS_ControllerFrame.FrameWidth);
        return MathF.Sqrt(outside * outside + depth * depth);
    }

    private static float Ramp(float distance, float band)
    {
        return Math.Clamp(1f - Math.Max(0f, distance) / band, 0f, 1f);
    }
}
